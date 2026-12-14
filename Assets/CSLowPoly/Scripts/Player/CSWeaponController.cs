using Fusion;
using UnityEngine;

namespace CSLowPoly
{
    /// <summary>
    /// Data-driven 5-Weapon CS 1.6 Combat System (USP, MP5, AK-47, AWP + Combat Knife)
    /// with sculpted Low-Poly First-Person Tactical Arms & Hands (auto-colored CT vs T sleeves!).
    /// Clean WeaponState FSM, deterministic CS 1.6 recoil patterns, zero-GC RaycastNonAlloc,
    /// 2-stage AWP Scope, and Knife Slash (LMB) / Heavy Stab (RMB).
    /// </summary>
    public class CSWeaponController : NetworkBehaviour
    {
        private const int WeaponSlotCount = 5;

        [SerializeField] private WeaponDatabaseSO _weaponDatabase;
        [SerializeField] private Transform _viewmodelPivot;
        [SerializeField] private LayerMask _hitLayers = ~0;

        [Header("First-Person Team Sleeve Materials")]
        [SerializeField] private Material _ctSleeveMat;
        [SerializeField] private Material _ctCuffMat;
        [SerializeField] private Material _tSleeveMat;
        [SerializeField] private Material _tCuffMat;

        // ---------------- Networked Weapon State ----------------
        [Networked] public int CurrentSlot { get; set; }
        [Networked] public byte StateByte { get; set; }
        [Networked, Capacity(5)] public NetworkArray<int> MagAmmo => default;
        [Networked, Capacity(5)] public NetworkArray<int> ReserveAmmo => default;
        [Networked] public TickTimer StateTimer { get; set; }
        [Networked] public TickTimer FireCooldown { get; set; }
        [Networked] public int SprayShotCount { get; set; }
        [Networked] public float DynamicSpreadDeg { get; set; }
        [Networked] public byte ScopeLevel { get; set; }

        public WeaponState CurrentState => (WeaponState)StateByte;
        public WeaponDataSO CurrentWeapon => _weaponDatabase != null ? _weaponDatabase.GetBySlot(CurrentSlot) : null;
        public int CurrentMagAmmo => MagAmmo.Get(Mathf.Clamp(CurrentSlot, 0, WeaponSlotCount - 1));
        public int CurrentReserveAmmo => ReserveAmmo.Get(Mathf.Clamp(CurrentSlot, 0, WeaponSlotCount - 1));
        public float CurrentMoveSpeedMultiplier => CurrentWeapon != null ? CurrentWeapon.MoveSpeedMultiplier : 1f;
        public bool IsScoped => ScopeLevel > 0 && CurrentWeapon != null && CurrentWeapon.SupportsScope;
        public float ReloadProgress
        {
            get
            {
                if (CurrentState != WeaponState.Reloading || CurrentWeapon == null || Runner == null) return 0f;
                float rem = StateTimer.RemainingTime(Runner) ?? 0f;
                return Mathf.Clamp01(1f - rem / Mathf.Max(0.05f, CurrentWeapon.ReloadDuration));
            }
        }

        private CSPlayerController _player;
        private GameObject[] _viewmodelContainers;
        private MeshRenderer[] _fpArmRenderers;
        private int _renderedSlot = -1;
        private byte _renderedScopeLevel;
        private TeamSide _appliedSleeveTeam = TeamSide.None;

        // Viewmodel procedural animation (recoil kick, walk bob, reload dip, equip raise, melee slash/stab)
        private float _vmKickZ;
        private float _vmKickPitch;
        private float _vmBobPhase;
        private float _vmEquipBlend;
        private float _meleeSwingTimer;
        private float _meleeSwingDuration = 0.28f;
        private bool _meleeWasHeavy;
        private Vector3 _cachedVmPos;

        // Pre-allocated raycast buffer (zero GC in combat!)
        private readonly RaycastHit[] _raycastHits = new RaycastHit[16];

        private void Awake()
        {
            _player = GetComponent<CSPlayerController>();
        }

        public override void Spawned()
        {
            if (Object.HasStateAuthority)
            {
                ResetWeaponsOnRespawnServer();
            }

            if (Object.HasInputAuthority)
            {
                BuildLocalViewmodels();
            }

            SyncWeaponVisuals(true);
        }

        private void BuildLocalViewmodels()
        {
            if (_viewmodelPivot == null || _weaponDatabase == null || _viewmodelContainers != null) return;

            int count = _weaponDatabase.Count;
            _viewmodelContainers = new GameObject[count];
            var armRenderList = new System.Collections.Generic.List<MeshRenderer>(count);

            for (int i = 0; i < count; i++)
            {
                WeaponDataSO data = _weaponDatabase.GetBySlot(i);
                if (data == null) continue;

                var container = new GameObject($"VM_Slot_{i}_{data.WeaponId}");
                container.transform.SetParent(_viewmodelPivot, false);
                container.transform.localPosition = Vector3.zero;
                container.transform.localRotation = Quaternion.Euler(data.ViewmodelEuler);
                container.transform.localScale = Vector3.one;

                // 1) Weapon mesh
                if (data.WeaponModelPrefab != null)
                {
                    GameObject wGo = Instantiate(data.WeaponModelPrefab, container.transform);
                    wGo.name = $"Mesh_{data.WeaponId}";
                    wGo.transform.localPosition = Vector3.zero;
                    wGo.transform.localRotation = Quaternion.identity;
                    wGo.transform.localScale = Vector3.one;
                    DisableShadowCasting(wGo);
                }

                // 2) Matched Low-Poly First-Person Tactical Arms & Hands
                if (data.FpArmsPrefab != null)
                {
                    GameObject armGo = Instantiate(data.FpArmsPrefab, container.transform);
                    armGo.name = $"FPArms_{data.WeaponId}";
                    armGo.transform.localPosition = data.FpArmsLocalOffset;
                    armGo.transform.localRotation = Quaternion.identity;
                    armGo.transform.localScale = Vector3.one;
                    DisableShadowCasting(armGo);

                    var armMrs = armGo.GetComponentsInChildren<MeshRenderer>(true);
                    for (int r = 0; r < armMrs.Length; r++)
                    {
                        armRenderList.Add(armMrs[r]);
                    }
                }

                container.SetActive(false);
                _viewmodelContainers[i] = container;
            }

            _fpArmRenderers = armRenderList.ToArray();
            ApplyTeamSleeveMaterials(_player != null ? _player.Team : TeamSide.CT);
        }

        private static void DisableShadowCasting(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                renderers[r].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void ApplyTeamSleeveMaterials(TeamSide team)
        {
            if (team == TeamSide.None || _fpArmRenderers == null || _appliedSleeveTeam == team) return;
            _appliedSleeveTeam = team;

            Material sleeveTarget = team == TeamSide.CT ? _ctSleeveMat : _tSleeveMat;
            Material cuffTarget   = team == TeamSide.CT ? _ctCuffMat   : _tCuffMat;
            if (sleeveTarget == null || cuffTarget == null) return;

            for (int i = 0; i < _fpArmRenderers.Length; i++)
            {
                MeshRenderer mr = _fpArmRenderers[i];
                if (mr == null) continue;
                Material[] mats = mr.sharedMaterials;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) continue;
                    string mn = mats[m].name;
                    if (mn.StartsWith("M_FPArm_Sleeve"))
                    {
                        mats[m] = sleeveTarget;
                        changed = true;
                    }
                    else if (mn.StartsWith("M_FPArm_Cuff"))
                    {
                        mats[m] = cuffTarget;
                        changed = true;
                    }
                }
                if (changed) mr.sharedMaterials = mats;
            }
        }

        public void ResetWeaponsOnRespawnServer()
        {
            if (!Object.HasStateAuthority || _weaponDatabase == null) return;

            int count = Mathf.Min(WeaponSlotCount, _weaponDatabase.Count);
            for (int i = 0; i < count; i++)
            {
                WeaponDataSO w = _weaponDatabase.GetBySlot(i);
                if (w != null)
                {
                    MagAmmo.Set(i, w.MagazineSize);
                    ReserveAmmo.Set(i, w.MaxReserveAmmo);
                }
            }

            CurrentSlot = 2; // Start with iconic AK-47 (keys 1-5 freely switchable!)
            ScopeLevel = 0;
            SprayShotCount = 0;
            DynamicSpreadDeg = 0f;
            FireCooldown = TickTimer.None;
            TransitionState(WeaponState.Idle, 0f);
        }

        public void OnAliveStateChanged(bool alive)
        {
            if (!alive)
            {
                if (_viewmodelPivot != null) _viewmodelPivot.gameObject.SetActive(false);
                if (Object != null && Object.HasInputAuthority && CSNetworkBootstrap.Instance != null)
                {
                    CSNetworkBootstrap.Instance.SetScopeSensitivityMultiplier(1f);
                }
            }
            else
            {
                SyncWeaponVisuals(true);
            }
        }

        // ---------------- Clean State Machine with Enter/Exit Handlers ----------------

        private void TransitionState(WeaponState nextState, float durationSeconds)
        {
            WeaponState prevState = CurrentState;
            if (prevState != nextState)
            {
                OnExitState(prevState);
            }

            StateByte = (byte)nextState;
            StateTimer = durationSeconds > 0f
                ? TickTimer.CreateFromSeconds(Runner, durationSeconds)
                : TickTimer.None;

            OnEnterState(nextState);
        }

        private void OnExitState(WeaponState oldState)
        {
            // Clean exit hook
        }

        private void OnEnterState(WeaponState newState)
        {
            if (newState == WeaponState.Reloading || newState == WeaponState.Equipping)
            {
                ScopeLevel = 0;
                SprayShotCount = 0;
            }
        }

        // ---------------- Networked Combat Tick ----------------

        public void ProcessWeaponInput(in CSNetworkInput input, NetworkButtons prevButtons, float dt)
        {
            WeaponDataSO weapon = CurrentWeapon;
            if (weapon == null) return;

            int maxSlots = _weaponDatabase != null ? Mathf.Min(WeaponSlotCount, _weaponDatabase.Count) : 4;

            // 1. Weapon switch (Keys 1..5 or Mouse Wheel)
            int requestedSlot = -1;
            if (input.Buttons.WasPressed(prevButtons, CSInputButton.Weapon1)) requestedSlot = 0;
            else if (input.Buttons.WasPressed(prevButtons, CSInputButton.Weapon2)) requestedSlot = 1;
            else if (input.Buttons.WasPressed(prevButtons, CSInputButton.Weapon3)) requestedSlot = 2;
            else if (input.Buttons.WasPressed(prevButtons, CSInputButton.Weapon4)) requestedSlot = 3;
            else if (input.Buttons.WasPressed(prevButtons, CSInputButton.Weapon5) && maxSlots >= 5) requestedSlot = 4;
            else if (input.Buttons.WasPressed(prevButtons, CSInputButton.NextWeapon)) requestedSlot = (CurrentSlot + 1) % maxSlots;
            else if (input.Buttons.WasPressed(prevButtons, CSInputButton.PrevWeapon)) requestedSlot = (CurrentSlot + maxSlots - 1) % maxSlots;

            if (requestedSlot >= 0 && requestedSlot != CurrentSlot)
            {
                CurrentSlot = requestedSlot;
                weapon = CurrentWeapon;
                DynamicSpreadDeg = 0f;
                TransitionState(WeaponState.Equipping, weapon != null ? weapon.EquipDuration : 0.35f);
                return;
            }

            // 2. Recover dynamic recoil spread smoothly
            if (DynamicSpreadDeg > 0f)
            {
                DynamicSpreadDeg = Mathf.MoveTowards(DynamicSpreadDeg, 0f, weapon.SpreadRecoveryPerSec * dt);
                if (DynamicSpreadDeg <= 0.05f) SprayShotCount = 0;
            }

            // 3. Process state timers
            switch (CurrentState)
            {
                case WeaponState.Equipping:
                    if (StateTimer.ExpiredOrNotRunning(Runner)) TransitionState(WeaponState.Idle, 0f);
                    return;

                case WeaponState.Reloading:
                    if (StateTimer.ExpiredOrNotRunning(Runner))
                    {
                        CompleteReload(weapon);
                        TransitionState(WeaponState.Idle, 0f);
                    }
                    return;

                case WeaponState.Firing:
                    if (FireCooldown.ExpiredOrNotRunning(Runner)) TransitionState(WeaponState.Idle, 0f);
                    break;
            }

            // 4. Melee Knife Branch (LMB = Fast Slash, RMB = Heavy Stab!)
            if (weapon.IsMelee)
            {
                bool lightSlash = input.Buttons.IsSet(CSInputButton.Fire);
                bool heavyStab  = input.Buttons.WasPressed(prevButtons, CSInputButton.Scope);
                if ((lightSlash || heavyStab) && FireCooldown.ExpiredOrNotRunning(Runner))
                {
                    ExecuteMeleeAttack(weapon, heavyStab);
                }
                return;
            }

            // 5. Sniper Scope toggle (Right Click)
            if (weapon.SupportsScope && input.Buttons.WasPressed(prevButtons, CSInputButton.Scope))
            {
                ScopeLevel = (byte)((ScopeLevel + 1) % 3);
                if (Object.HasInputAuthority && Runner.IsForward && ProceduralGunAudio.Instance != null)
                {
                    ProceduralGunAudio.Instance.PlayScope();
                }
            }

            // 6. Reload trigger
            int mag = CurrentMagAmmo;
            int reserve = CurrentReserveAmmo;
            if (input.Buttons.WasPressed(prevButtons, CSInputButton.Reload) && mag < weapon.MagazineSize && reserve > 0)
            {
                TransitionState(WeaponState.Reloading, weapon.ReloadDuration);
                if (Object.HasInputAuthority && Runner.IsForward && ProceduralGunAudio.Instance != null)
                {
                    ProceduralGunAudio.Instance.PlayReload();
                }
                return;
            }

            // 7. Gun Firing logic
            bool fireRequested = weapon.FireMode == WeaponFireMode.FullAuto
                ? input.Buttons.IsSet(CSInputButton.Fire)
                : input.Buttons.WasPressed(prevButtons, CSInputButton.Fire);

            if (fireRequested && FireCooldown.ExpiredOrNotRunning(Runner))
            {
                if (mag <= 0)
                {
                    if (reserve > 0)
                    {
                        TransitionState(WeaponState.Reloading, weapon.ReloadDuration);
                        if (Object.HasInputAuthority && Runner.IsForward && ProceduralGunAudio.Instance != null)
                        {
                            ProceduralGunAudio.Instance.PlayReload();
                        }
                    }
                    else if (Object.HasInputAuthority && Runner.IsForward && ProceduralGunAudio.Instance != null)
                    {
                        ProceduralGunAudio.Instance.PlayEmptyClick();
                    }
                    return;
                }

                ExecuteShot(weapon);
            }
        }

        private void CompleteReload(WeaponDataSO weapon)
        {
            int slot = CurrentSlot;
            int mag = MagAmmo.Get(slot);
            int reserve = ReserveAmmo.Get(slot);
            int needed = weapon.MagazineSize - mag;
            int transfer = Mathf.Min(needed, reserve);
            MagAmmo.Set(slot, mag + transfer);
            ReserveAmmo.Set(slot, reserve - transfer);
        }

        private void ExecuteMeleeAttack(WeaponDataSO weapon, bool isHeavyStab)
        {
            if (Object.HasStateAuthority && _player != null)
            {
                _player.ClearSpawnProtectionServer();
            }

            float cooldown = isHeavyStab ? weapon.SecondaryMeleeInterval : weapon.FireInterval;
            FireCooldown = TickTimer.CreateFromSeconds(Runner, cooldown);
            TransitionState(WeaponState.Firing, cooldown);

            Quaternion aimRot = Quaternion.Euler(_player.AimPitch, _player.AimYaw, 0f);
            Vector3 origin = _player.EyeWorldPosition;
            Vector3 dir = aimRot * Vector3.forward;
            float range = weapon.MaxRange;

            Physics.SyncTransforms();
            int hitCount = Physics.SphereCastNonAlloc(origin, 0.18f, dir, _raycastHits, range, _hitLayers, QueryTriggerInteraction.Ignore);
            float bestDist = range + 1f;
            bool foundHit = false;
            RaycastHit bestHit = default;
            CSHitbox bestHitbox = null;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _raycastHits[i];
                if (h.collider == null) continue;
                if (h.collider is CharacterController) continue;
                CSHitbox hb = h.collider.GetComponent<CSHitbox>();
                if (hb != null && hb.Owner == _player) continue;
                if (h.collider.transform.root == transform) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    bestHitbox = hb;
                    foundHit = true;
                }
            }

            bool hitFlesh = bestHitbox != null && (bestHitbox.Owner != null || bestHitbox.BotOwner != null);
            ImpactSurfaceType surface = DetermineSurfaceType(foundHit, hitFlesh, foundHit ? bestHit.collider : null);

            if (Object.HasStateAuthority && bestHitbox != null)
            {
                int baseDmg = isHeavyStab ? weapon.SecondaryMeleeDamage : weapon.BaseDamage;
                int finalDmg = bestHitbox.Zone == HitZone.Head ? Mathf.RoundToInt(baseDmg * weapon.HeadshotMultiplier) : baseDmg;

                if (bestHitbox.Owner != null)
                {
                    bestHitbox.Owner.ApplyDamageServer(finalDmg, bestHitbox.Zone, _player, CurrentSlot, bestHit.point, bestHit.normal);
                }
                else if (bestHitbox.TryGetComponentInParentBot(out CSPracticeBot bot))
                {
                    bot.ApplyDamageServer(finalDmg, bestHitbox.Zone, _player, CurrentSlot);
                }
            }

            if (Object.HasInputAuthority && Runner.IsForward)
            {
                _meleeWasHeavy = isHeavyStab;
                _meleeSwingDuration = isHeavyStab ? 0.34f : 0.24f;
                _meleeSwingTimer = _meleeSwingDuration;
                _player.AddCameraKick(isHeavyStab ? 1.8f : 0.8f, foundHit ? 0.18f : 0.05f);

                PlayMeleeEffects(origin + dir * 0.6f, foundHit ? bestHit.point : origin + dir * range, foundHit ? bestHit.normal : -dir, foundHit, surface, isHeavyStab, true);
            }

            if (Object.HasStateAuthority)
            {
                RPC_BroadcastMeleeVisuals(foundHit ? bestHit.point : origin + dir * range, foundHit ? bestHit.normal : -dir, foundHit, (byte)surface, isHeavyStab);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BroadcastMeleeVisuals(Vector3 hitPoint, Vector3 hitNormal, bool hasImpact, byte surfaceByte, bool isHeavy)
        {
            if (Object.HasInputAuthority) return;
            PlayMeleeEffects(transform.position + Vector3.up * 1.4f, hitPoint, hitNormal, hasImpact, (ImpactSurfaceType)surfaceByte, isHeavy, false);
        }

        private void PlayMeleeEffects(Vector3 originPos, Vector3 hitPoint, Vector3 hitNormal, bool hasImpact, ImpactSurfaceType surface, bool isHeavy, bool isLocal)
        {
            if (ProceduralGunAudio.Instance != null)
            {
                if (hasImpact) ProceduralGunAudio.Instance.PlayKnifeHit(hitPoint, isLocal);
                else ProceduralGunAudio.Instance.PlayKnifeSwing(originPos, isLocal, isHeavy);
            }
            if (hasImpact && VfxPoolManager.Instance != null)
            {
                VfxPoolManager.Instance.SpawnImpact(hitPoint, hitNormal, surface);
            }
        }

        private void ExecuteShot(WeaponDataSO weapon)
        {
            int slot = CurrentSlot;
            MagAmmo.Set(slot, Mathf.Max(0, MagAmmo.Get(slot) - 1));

            if (Object.HasStateAuthority && _player != null)
            {
                _player.ClearSpawnProtectionServer();
            }

            FireCooldown = TickTimer.CreateFromSeconds(Runner, weapon.FireInterval);
            TransitionState(WeaponState.Firing, weapon.FireInterval);

            float totalSpread = ComputeEffectiveSpreadDeg(weapon);
            Vector2 recoilKick = weapon.GetRecoilKick(SprayShotCount);

            int seed = Runner.Tick.Raw * 73856093 ^ (slot * 19349663) ^ (SprayShotCount * 83492791);
            float randYaw = DeterministicRange(seed, -totalSpread, totalSpread);
            float randPitch = DeterministicRange(seed + 17, -totalSpread, totalSpread);

            Quaternion aimRot = Quaternion.Euler(_player.AimPitch - recoilKick.y * 0.45f + randPitch,
                                                 _player.AimYaw + recoilKick.x * 0.45f + randYaw, 0f);
            Vector3 rayOrigin = _player.EyeWorldPosition;
            Vector3 rayDir = aimRot * Vector3.forward;

            Physics.SyncTransforms();
            int hitCount = Physics.RaycastNonAlloc(rayOrigin, rayDir, _raycastHits, weapon.MaxRange, _hitLayers, QueryTriggerInteraction.Ignore);

            float closestDist = weapon.MaxRange;
            bool foundHit = false;
            RaycastHit bestHit = default;
            CSHitbox bestHitbox = null;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _raycastHits[i];
                if (h.collider == null) continue;
                if (h.collider is CharacterController) continue;

                CSHitbox hb = h.collider.GetComponent<CSHitbox>();
                if (hb != null && hb.Owner == _player) continue;
                if (h.collider.transform.root == transform) continue;

                if (h.distance < closestDist)
                {
                    closestDist = h.distance;
                    bestHit = h;
                    bestHitbox = hb;
                    foundHit = true;
                }
            }

            Vector3 endPoint = foundHit ? bestHit.point : rayOrigin + rayDir * weapon.MaxRange;
            Vector3 hitNormal = foundHit ? bestHit.normal : -rayDir;
            bool hitFlesh = bestHitbox != null && (bestHitbox.Owner != null || bestHitbox.BotOwner != null);
            ImpactSurfaceType surface = DetermineSurfaceType(foundHit, hitFlesh, foundHit ? bestHit.collider : null);

            if (Object.HasStateAuthority && bestHitbox != null)
            {
                int dmg = weapon.ComputeDamage(bestHitbox.Zone);
                if (bestHitbox.Owner != null)
                {
                    bestHitbox.Owner.ApplyDamageServer(dmg, bestHitbox.Zone, _player, slot, endPoint, hitNormal);
                }
                else if (bestHitbox.TryGetComponentInParentBot(out CSPracticeBot bot))
                {
                    bot.ApplyDamageServer(dmg, bestHitbox.Zone, _player, slot);
                }
            }

            SprayShotCount++;
            DynamicSpreadDeg = Mathf.Min(weapon.MaxSpreadDeg, DynamicSpreadDeg + weapon.SpreadPerShotDeg);

            if (weapon.SupportsScope && weapon.UnscopeAfterShot && ScopeLevel > 0)
            {
                ScopeLevel = 0;
            }

            if (Object.HasInputAuthority && Runner.IsForward)
            {
                _vmKickZ = Mathf.Min(_vmKickZ + weapon.VisualKickBack, 0.12f);
                _vmKickPitch = Mathf.Min(_vmKickPitch + weapon.VisualKickUpDeg, 14f);
                _player.AddCameraKick(weapon.CameraPunchPitch, 0.16f);

                if (CSNetworkBootstrap.Instance != null)
                {
                    CSNetworkBootstrap.Instance.AddRecoilKickToLook(recoilKick.x * 0.65f, recoilKick.y * 0.70f);
                }

                PlayShotEffects(slot, GetMuzzleWorldPosition(weapon, true), endPoint, hitNormal, foundHit, surface, true);
            }

            if (Object.HasStateAuthority)
            {
                RPC_BroadcastShotVisuals((byte)slot, endPoint, hitNormal, foundHit, (byte)surface);
            }
        }

        private static ImpactSurfaceType DetermineSurfaceType(bool foundHit, bool hitFlesh, Collider col)
        {
            if (!foundHit) return ImpactSurfaceType.Stone;
            if (hitFlesh) return ImpactSurfaceType.Flesh;
            if (col != null)
            {
                string n = col.name;
                if (n.Contains("Props") || n.Contains("Crate") || n.Contains("Door"))
                {
                    return ImpactSurfaceType.Wood;
                }
            }
            return ImpactSurfaceType.Stone;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BroadcastShotVisuals(byte slotByte, Vector3 endPoint, Vector3 hitNormal, bool hasImpact, byte surfaceByte)
        {
            if (Object.HasInputAuthority) return;
            WeaponDataSO weapon = _weaponDatabase != null ? _weaponDatabase.GetBySlot(slotByte) : null;
            Vector3 muzzle = GetMuzzleWorldPosition(weapon, false);
            PlayShotEffects(slotByte, muzzle, endPoint, hitNormal, hasImpact, (ImpactSurfaceType)surfaceByte, false);
        }

        private void PlayShotEffects(int slot, Vector3 muzzlePos, Vector3 endPoint, Vector3 hitNormal, bool hasImpact, ImpactSurfaceType surface, bool isLocal)
        {
            if (VfxPoolManager.Instance != null)
            {
                VfxPoolManager.Instance.SpawnTracer(muzzlePos, endPoint);
                if (!IsScoped || !isLocal)
                {
                    Vector3 dir = endPoint - muzzlePos;
                    Quaternion rot = dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : transform.rotation;
                    VfxPoolManager.Instance.SpawnMuzzleFlash(muzzlePos, rot);

                    Vector3 ejectPos = isLocal && _viewmodelPivot != null
                        ? _viewmodelPivot.TransformPoint(new Vector3(0.05f, 0.03f, 0.14f))
                        : muzzlePos - transform.forward * 0.35f + transform.right * 0.08f;
                    VfxPoolManager.Instance.SpawnShellCasing(ejectPos, transform.right, Vector3.up, transform.position.y);
                }
                if (hasImpact)
                {
                    VfxPoolManager.Instance.SpawnImpact(endPoint, hitNormal, surface);
                }
            }

            if (ProceduralGunAudio.Instance != null)
            {
                WeaponDataSO w = _weaponDatabase != null ? _weaponDatabase.GetBySlot(slot) : null;
                ProceduralGunAudio.Instance.PlayWeaponShot(slot, muzzlePos, isLocal, w != null ? w.AudioVolume : 0.7f);
            }
        }

        private Vector3 GetMuzzleWorldPosition(WeaponDataSO weapon, bool isLocal)
        {
            if (isLocal && _viewmodelPivot != null && weapon != null)
            {
                return _viewmodelPivot.TransformPoint(new Vector3(0f, 0.04f, 0.55f));
            }
            Vector3 basePos = _player.CameraPivot != null ? _player.CameraPivot.position : transform.position + Vector3.up * 1.45f;
            return basePos + transform.forward * 0.65f + transform.right * 0.18f - Vector3.up * 0.12f;
        }

        public float ComputeEffectiveSpreadDeg(WeaponDataSO weapon)
        {
            if (weapon == null || weapon.IsMelee) return 0.1f;
            float spread = weapon.BaseSpreadDeg + DynamicSpreadDeg;

            if (weapon.SupportsScope && ScopeLevel == 0)
            {
                spread += weapon.UnscopedSpreadPenaltyDeg;
            }

            float speedNorm = Mathf.Clamp01(_player.HorizontalSpeed / 5.8f);
            spread += speedNorm * weapon.MoveSpreadPenaltyDeg;
            if (!_player.IsGroundedNet) spread += weapon.JumpSpreadPenaltyDeg;
            if (_player.IsCrouching) spread *= weapon.CrouchSpreadMultiplier;
            return Mathf.Min(spread, weapon.MaxSpreadDeg + weapon.JumpSpreadPenaltyDeg);
        }

        public float GetTargetCameraFov(float defaultFov)
        {
            WeaponDataSO w = CurrentWeapon;
            if (w == null || !w.SupportsScope || ScopeLevel == 0) return defaultFov;
            return ScopeLevel == 1 ? w.ScopeFov1 : w.ScopeFov2;
        }

        public override void Render()
        {
            SyncWeaponVisuals(false);

            if (!Object.HasInputAuthority || !_player.IsAlive) return;

            // Keep FP arm sleeves synced to assigned CT / T team
            if (_appliedSleeveTeam != _player.Team)
            {
                ApplyTeamSleeveMaterials(_player.Team);
            }

            float dt = Time.deltaTime;
            WeaponDataSO w = CurrentWeapon;
            if (w == null || _viewmodelPivot == null) return;

            if (CSNetworkBootstrap.Instance != null)
            {
                float sensMult = IsScoped ? (ScopeLevel == 2 ? w.ScopeSensitivityMultiplier * 0.55f : w.ScopeSensitivityMultiplier) : 1f;
                CSNetworkBootstrap.Instance.SetScopeSensitivityMultiplier(sensMult);
            }

            bool showVm = !IsScoped;
            if (_viewmodelPivot.gameObject.activeSelf != showVm)
            {
                _viewmodelPivot.gameObject.SetActive(showVm);
            }
            if (!showVm) return;

            _vmKickZ = Mathf.Lerp(_vmKickZ, 0f, 1f - Mathf.Exp(-18f * dt));
            _vmKickPitch = Mathf.Lerp(_vmKickPitch, 0f, 1f - Mathf.Exp(-16f * dt));

            float speedNorm = Mathf.Clamp01(_player.HorizontalSpeed / 6f);
            if (_player.IsGroundedNet && speedNorm > 0.08f)
            {
                _vmBobPhase += dt * (7.5f + speedNorm * 4f);
            }
            float bobX = Mathf.Cos(_vmBobPhase) * 0.010f * speedNorm;
            float bobY = Mathf.Abs(Mathf.Sin(_vmBobPhase)) * 0.012f * speedNorm;

            float extraX = 0f;
            float extraY = 0f;
            float extraZ = 0f;
            float extraPitch = 0f;
            float extraYaw = 0f;
            float extraRoll = 0f;

            // Knife Slash / Heavy Stab Viewmodel Animation
            if (_meleeSwingTimer > 0f)
            {
                _meleeSwingTimer = Mathf.Max(0f, _meleeSwingTimer - dt);
                float t = 1f - (_meleeSwingTimer / Mathf.Max(0.05f, _meleeSwingDuration));
                float arc = Mathf.Sin(t * Mathf.PI);
                if (_meleeWasHeavy)
                {
                    // Forward lethal CS 1.6 thrust stab
                    extraZ = 0.18f * arc;
                    extraY = -0.04f * arc;
                    extraPitch = 16f * arc;
                    extraRoll = -18f * arc;
                }
                else
                {
                    // Crisp diagonal slash sweep across screen
                    extraX = -0.16f * arc;
                    extraY = -0.05f * arc;
                    extraZ = 0.09f * arc;
                    extraYaw = -34f * arc;
                    extraRoll = 38f * arc;
                }
            }

            if (CurrentState == WeaponState.Reloading)
            {
                float p = ReloadProgress;
                float curve = Mathf.Sin(p * Mathf.PI);
                extraY -= 0.14f * curve;
                extraRoll -= 26f * curve;
            }
            else if (CurrentState == WeaponState.Equipping)
            {
                _vmEquipBlend = Mathf.MoveTowards(_vmEquipBlend, 0f, dt * 3.8f);
                extraY -= 0.20f * _vmEquipBlend;
                extraPitch += 18f * _vmEquipBlend;
            }

            Vector3 baseOff = w.ViewmodelOffset;
            _cachedVmPos.Set(baseOff.x + bobX + extraX, baseOff.y - bobY + extraY, baseOff.z - _vmKickZ + extraZ);
            _viewmodelPivot.localPosition = _cachedVmPos;
            _viewmodelPivot.localRotation = Quaternion.Euler(-_vmKickPitch + extraPitch, extraYaw, extraRoll);
        }

        private void SyncWeaponVisuals(bool force)
        {
            if (!force && _renderedSlot == CurrentSlot && _renderedScopeLevel == ScopeLevel) return;
            _renderedSlot = CurrentSlot;
            _renderedScopeLevel = ScopeLevel;
            _vmEquipBlend = 1f;

            if (_viewmodelContainers != null)
            {
                for (int i = 0; i < _viewmodelContainers.Length; i++)
                {
                    if (_viewmodelContainers[i] != null)
                    {
                        _viewmodelContainers[i].SetActive(i == CurrentSlot);
                    }
                }
            }

            if (_player != null && _player.Visuals != null)
            {
                _player.Visuals.SetActiveWorldWeapon(CurrentSlot);
            }
        }

        private static float DeterministicRange(int seed, float min, float max)
        {
            uint x = (uint)seed;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            float t = (x & 0x00FFFFFFu) / (float)0x01000000u;
            return Mathf.Lerp(min, max, t);
        }
    }
}
