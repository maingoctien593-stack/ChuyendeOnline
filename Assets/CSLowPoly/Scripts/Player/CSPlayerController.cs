using Fusion;
using UnityEngine;

namespace CSLowPoly
{
    /// <summary>
    /// Authoritative Photon Fusion 2 CS 1.6 FPS Player Controller.
    /// Handles crisp movement (Walk, Crouch, Jump with Coyote Time & Input Buffer),
    /// Head/Body Hitboxes, Spawn Protection I-Frames, TDM Respawn, and Local Camera + Shake.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class CSPlayerController : NetworkBehaviour
    {
        public static CSPlayerController LocalPlayer { get; private set; }

        [Header("Config & References")]
        [SerializeField] private MatchConfigSO _matchConfig;
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private AudioListener _audioListener;
        [SerializeField] private CSCharacterVisuals _visuals;
        [SerializeField] private CSWeaponController _weaponController;
        [SerializeField] private CSHitbox[] _hitboxes;
        [SerializeField] private Transform _headHitboxTransform;
        [SerializeField] private Transform _bodyHitboxTransform;

        // ---------------- Networked State ----------------
        [Networked] public byte TeamByte { get; set; }
        [Networked] public int Health { get; set; }
        [Networked] public NetworkBool IsAlive { get; set; }
        [Networked] public NetworkBool IsCrouching { get; set; }
        [Networked] public NetworkBool IsGroundedNet { get; set; }
        [Networked] public float AimYaw { get; set; }
        [Networked] public float AimPitch { get; set; }
        [Networked] public Vector3 Velocity { get; set; }
        [Networked] public TickTimer RespawnTimer { get; set; }
        [Networked] public TickTimer SpawnProtectionTimer { get; set; }
        [Networked] public int Kills { get; set; }
        [Networked] public int Deaths { get; set; }
        [Networked] public NetworkString<_16> PlayerName { get; set; }
        [Networked] public NetworkString<_16> LastKillerName { get; set; }
        [Networked] public byte LastKillerWeaponSlot { get; set; }
        [Networked] public NetworkBool LastDeathWasHeadshot { get; set; }

        // Movement responsiveness timers (Coyote Time & Jump Input Buffer per combat-design skill)
        [Networked] private TickTimer CoyoteTimer { get; set; }
        [Networked] private TickTimer JumpBufferTimer { get; set; }
        [Networked] private NetworkButtons PreviousButtons { get; set; }

        public TeamSide Team => (TeamSide)TeamByte;
        public bool HasSpawnProtection => Runner != null && !SpawnProtectionTimer.ExpiredOrNotRunning(Runner);
        public float SpawnProtectionRemaining => Runner != null ? (SpawnProtectionTimer.RemainingTime(Runner) ?? 0f) : 0f;
        public float SpawnProtectionDuration => _matchConfig != null ? _matchConfig.SpawnProtectionSeconds : 2.0f;
        public float RespawnDuration => _matchConfig != null ? _matchConfig.RespawnDelaySeconds : 3.0f;
        public Camera PlayerCamera => _playerCamera;
        public Transform CameraPivot => _cameraPivot;
        public Vector3 EyeWorldPosition
        {
            get
            {
                if (_cameraPivot != null && Object != null && Object.HasInputAuthority)
                {
                    return _cameraPivot.position;
                }
                float standEye = _matchConfig != null ? _matchConfig.StandEyeHeight : 1.62f;
                float crouchEye = _matchConfig != null ? _matchConfig.CrouchEyeHeight : 1.02f;
                return transform.position + Vector3.up * (IsCrouching ? crouchEye : standEye);
            }
        }
        public CSWeaponController WeaponController => _weaponController;
        public CSCharacterVisuals Visuals => _visuals;
        public float HorizontalSpeed => new Vector2(Velocity.x, Velocity.z).magnitude;

        private CharacterController _cc;
        private float _currentEyeHeight = 1.62f;
        private float _cameraShakeTrauma;
        private float _cameraPunchPitch;
        private float _cameraPunchVel;
        private float _defaultFov = 75f;
        private float _currentFov = 75f;
        private bool _wasAliveRender;
        private byte _lastTeamRender;
        private float _deathCamBlend;

        private Vector3 _cachedMoveDir;
        private Vector3 _cachedHitboxPos;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (_weaponController == null) _weaponController = GetComponent<CSWeaponController>();
            if (_visuals == null) _visuals = GetComponent<CSCharacterVisuals>();
            if (_hitboxes == null || _hitboxes.Length == 0)
            {
                _hitboxes = GetComponentsInChildren<CSHitbox>(true);
            }
            for (int i = 0; i < _hitboxes.Length; i++)
            {
                if (_hitboxes[i] != null)
                {
                    _hitboxes[i].Configure(this, _hitboxes[i].Zone);
                }
            }
        }

        public void InitializeOnServer(TeamSide team, Vector3 spawnPos, float spawnYaw, string defaultName)
        {
            TeamByte = (byte)team;
            PlayerName = defaultName;
            Kills = 0;
            Deaths = 0;
            AimYaw = spawnYaw;
            AimPitch = 0f;
            RespawnAtPositionServer(spawnPos, spawnYaw, sendLookRpc: false);
        }

        public override void Spawned()
        {
            if (CSMatchManager.Instance != null)
            {
                CSMatchManager.Instance.RegisterPlayer(this);
            }

            if (_visuals != null && CSMatchManager.Instance != null)
            {
                _visuals.InitializeWorldWeapons(CSMatchManager.Instance.Weapons);
            }

            bool isLocal = Object.HasInputAuthority;
            if (isLocal)
            {
                LocalPlayer = this;
                if (_playerCamera != null)
                {
                    _playerCamera.enabled = true;
                    _defaultFov = _playerCamera.fieldOfView;
                    _currentFov = _defaultFov;
                }
                if (_audioListener != null) _audioListener.enabled = true;

                // Disable any scene lobby camera while playing
                Camera lobbyCam = Camera.main;
                if (lobbyCam != null && lobbyCam != _playerCamera)
                {
                    lobbyCam.gameObject.SetActive(false);
                }

                if (CSNetworkBootstrap.Instance != null)
                {
                    CSNetworkBootstrap.Instance.SetInitialLookAngles(AimYaw, 0f);
                    RPC_SetPlayerName(CSNetworkBootstrap.Instance.LocalPlayerName);
                }
            }
            else
            {
                if (_playerCamera != null) _playerCamera.enabled = false;
                if (_audioListener != null) _audioListener.enabled = false;
            }

            _wasAliveRender = IsAlive;
            _lastTeamRender = TeamByte;
            ApplyVisualAndHitboxState();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (CSMatchManager.Instance != null)
            {
                CSMatchManager.Instance.UnregisterPlayer(this);
            }
            if (LocalPlayer == this)
            {
                LocalPlayer = null;
            }
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_SetPlayerName(string desiredName)
        {
            if (!string.IsNullOrWhiteSpace(desiredName))
            {
                PlayerName = desiredName.Length > 15 ? desiredName.Substring(0, 15) : desiredName;
            }
        }

        public override void FixedUpdateNetwork()
        {
            float dt = Runner.DeltaTime;

            // Server respawn loop
            if (!IsAlive)
            {
                if (Object.HasStateAuthority && RespawnTimer.Expired(Runner))
                {
                    Vector3 spawnPos = new Vector3(0f, 0.2f, Team == TeamSide.CT ? -18.5f : 18.5f);
                    float spawnYaw = Team == TeamSide.CT ? 0f : 180f;
                    if (CSMatchManager.Instance != null)
                    {
                        CSMatchManager.Instance.GetSpawnPose(Team, out spawnPos, out spawnYaw);
                    }
                    RespawnAtPositionServer(spawnPos, spawnYaw);
                }
                return;
            }

            // Freeze movement when match ends
            if (CSMatchManager.Instance != null && CSMatchManager.Instance.IsMatchOver)
            {
                Velocity = Vector3.zero;
                return;
            }

            if (GetInput(out CSNetworkInput input))
            {
                ProcessMovement(input, dt);
                if (_weaponController != null)
                {
                    _weaponController.ProcessWeaponInput(input, PreviousButtons, dt);
                }
                PreviousButtons = input.Buttons;
            }
        }

        private void ProcessMovement(in CSNetworkInput input, float dt)
        {
            AimYaw = input.Yaw;
            AimPitch = Mathf.Clamp(input.Pitch, -85f, 85f);
            transform.rotation = Quaternion.Euler(0f, AimYaw, 0f);

            float standH = _matchConfig != null ? _matchConfig.StandHeight : 1.80f;
            float crouchH = _matchConfig != null ? _matchConfig.CrouchHeight : 1.18f;

            bool wantsCrouch = input.Buttons.IsSet(CSInputButton.Crouch);
            if (!wantsCrouch && IsCrouching)
            {
                // Ensure headroom before standing up
                bool blockedAbove = Physics.SphereCast(transform.position + Vector3.up * (crouchH - 0.25f), 0.28f, Vector3.up, out _, standH - crouchH + 0.05f);
                IsCrouching = blockedAbove;
            }
            else
            {
                IsCrouching = wantsCrouch;
            }

            float targetH = IsCrouching ? crouchH : standH;
            if (Mathf.Abs(_cc.height - targetH) > 0.005f)
            {
                _cc.height = targetH;
                _cc.center = new Vector3(0f, targetH * 0.5f, 0f);
            }

            // Update hitbox vertical alignment when crouching
            UpdateHitboxOffsets();

            // Ground check + Coyote Time
            bool grounded = _cc.isGrounded;
            IsGroundedNet = grounded;
            float coyoteSec = _matchConfig != null ? _matchConfig.CoyoteTimeSeconds : 0.10f;
            float jumpBufSec = _matchConfig != null ? _matchConfig.JumpBufferSeconds : 0.12f;

            if (grounded)
            {
                CoyoteTimer = TickTimer.CreateFromSeconds(Runner, coyoteSec);
            }

            if (input.Buttons.WasPressed(PreviousButtons, CSInputButton.Jump))
            {
                JumpBufferTimer = TickTimer.CreateFromSeconds(Runner, jumpBufSec);
            }

            // Compute CS 1.6 target speed (weapon weight * walk/crouch modifiers)
            float baseSpeed = _matchConfig != null ? _matchConfig.BaseMoveSpeed : 6.4f;
            float weaponMult = _weaponController != null ? _weaponController.CurrentMoveSpeedMultiplier : 1f;
            float stanceMult = IsCrouching
                ? (_matchConfig != null ? _matchConfig.CrouchSpeedMultiplier : 0.48f)
                : (input.Buttons.IsSet(CSInputButton.Walk) ? (_matchConfig != null ? _matchConfig.WalkSpeedMultiplier : 0.56f) : 1f);
            float maxSpeed = baseSpeed * weaponMult * stanceMult;

            Quaternion yawRot = Quaternion.Euler(0f, AimYaw, 0f);
            Vector3 fwd = yawRot * Vector3.forward;
            Vector3 right = yawRot * Vector3.right;
            _cachedMoveDir = fwd * input.MoveDirection.y + right * input.MoveDirection.x;
            if (_cachedMoveDir.sqrMagnitude > 1f) _cachedMoveDir.Normalize();

            Vector3 vel = Velocity;
            Vector3 horizVel = new Vector3(vel.x, 0f, vel.z);

            if (grounded)
            {
                float friction = _matchConfig != null ? _matchConfig.GroundFriction : 14f;
                float accel = _matchConfig != null ? _matchConfig.GroundAcceleration : 42f;
                Vector3 desiredVel = _cachedMoveDir * maxSpeed;
                float rate = _cachedMoveDir.sqrMagnitude > 0.01f ? accel : friction;
                horizVel = Vector3.MoveTowards(horizVel, desiredVel, rate * dt);
                if (vel.y < 0f) vel.y = -2f;
            }
            else
            {
                float airAccel = _matchConfig != null ? _matchConfig.AirAcceleration : 12f;
                Vector3 desiredVel = _cachedMoveDir * maxSpeed;
                horizVel = Vector3.MoveTowards(horizVel, desiredVel, airAccel * dt);
            }

            // Execute buffered Jump if within Coyote Time
            bool canJump = grounded || !CoyoteTimer.ExpiredOrNotRunning(Runner);
            bool hasBufferedJump = !JumpBufferTimer.ExpiredOrNotRunning(Runner);
            if (canJump && hasBufferedJump)
            {
                vel.y = _matchConfig != null ? _matchConfig.JumpVelocity : 5.6f;
                CoyoteTimer = TickTimer.None;
                JumpBufferTimer = TickTimer.None;
                IsGroundedNet = false;
            }

            float gravity = _matchConfig != null ? _matchConfig.Gravity : -17.5f;
            vel.y += gravity * dt;

            vel.x = horizVel.x;
            vel.z = horizVel.z;
            Velocity = vel;

            _cc.Move(vel * dt);
        }

        private void UpdateHitboxOffsets()
        {
            float crouchShift = IsCrouching ? -0.42f : 0f;
            if (_headHitboxTransform != null)
            {
                _cachedHitboxPos.Set(0f, 1.64f + crouchShift, 0f);
                _headHitboxTransform.localPosition = _cachedHitboxPos;
            }
            if (_bodyHitboxTransform != null)
            {
                _cachedHitboxPos.Set(0f, 0.90f + crouchShift * 0.6f, 0f);
                _bodyHitboxTransform.localPosition = _cachedHitboxPos;
            }
        }

        public override void Render()
        {
            if (_wasAliveRender != IsAlive || _lastTeamRender != TeamByte)
            {
                _wasAliveRender = IsAlive;
                _lastTeamRender = TeamByte;
                ApplyVisualAndHitboxState();
            }

            float dt = Time.deltaTime;
            float standEye = _matchConfig != null ? _matchConfig.StandEyeHeight : 1.62f;
            float crouchEye = _matchConfig != null ? _matchConfig.CrouchEyeHeight : 1.02f;
            float lerpSpd = _matchConfig != null ? _matchConfig.CrouchLerpSpeed : 14f;
            float targetEye = IsCrouching ? crouchEye : standEye;
            _currentEyeHeight = Mathf.Lerp(_currentEyeHeight, targetEye, 1f - Mathf.Exp(-lerpSpd * dt));

            if (Object.HasInputAuthority)
            {
                RenderLocalCamera(dt);
            }

            if (_visuals != null)
            {
                _visuals.UpdateProceduralPose(HorizontalSpeed, IsCrouching, AimPitch, IsGroundedNet, dt);
                _visuals.UpdateSpawnShieldVisual(HasSpawnProtection);
            }
        }

        private void RenderLocalCamera(float dt)
        {
            if (_cameraPivot == null) return;

            // Smooth Death Camera drop & roll tilt during 3s respawn countdown
            if (!IsAlive)
            {
                _deathCamBlend = Mathf.MoveTowards(_deathCamBlend, 1f, dt * 3.8f);
                float deadEye = Mathf.Lerp(_currentEyeHeight, 0.32f, _deathCamBlend);
                _cameraPivot.localPosition = new Vector3(0f, deadEye, 0f);
                _cameraPivot.localRotation = Quaternion.Euler(Mathf.Lerp(AimPitch, -18f, _deathCamBlend), 0f, _deathCamBlend * 32f);
                if (_playerCamera != null)
                {
                    _currentFov = Mathf.Lerp(_currentFov, _defaultFov, 1f - Mathf.Exp(-14f * dt));
                    _playerCamera.fieldOfView = _currentFov;
                }
                return;
            }

            _deathCamBlend = 0f;

            // Smooth spring-back camera recoil punch & damage trauma shake
            _cameraPunchPitch = Mathf.SmoothDamp(_cameraPunchPitch, 0f, ref _cameraPunchVel, 0.08f);
            _cameraShakeTrauma = Mathf.MoveTowards(_cameraShakeTrauma, 0f, dt * 3.2f);
            float shakeAmp = _cameraShakeTrauma * _cameraShakeTrauma * 2.2f;
            float shakeX = (Mathf.PerlinNoise(Time.time * 32f, 0.5f) - 0.5f) * shakeAmp;
            float shakeY = (Mathf.PerlinNoise(0.5f, Time.time * 32f) - 0.5f) * shakeAmp;

            float yaw = CSNetworkBootstrap.Instance != null ? CSNetworkBootstrap.Instance.LocalYaw : AimYaw;
            float pitch = CSNetworkBootstrap.Instance != null ? CSNetworkBootstrap.Instance.LocalPitch : AimPitch;

            // Rotate body immediately on local client for zero-latency aiming feel
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _cameraPivot.localPosition = new Vector3(0f, _currentEyeHeight, 0f);
            _cameraPivot.localRotation = Quaternion.Euler(Mathf.Clamp(pitch - _cameraPunchPitch + shakeX, -88f, 88f), shakeY, 0f);

            // Smooth FOV zoom for AWP scope
            if (_playerCamera != null && _weaponController != null)
            {
                float targetFov = _weaponController.GetTargetCameraFov(_defaultFov);
                _currentFov = Mathf.Lerp(_currentFov, targetFov, 1f - Mathf.Exp(-22f * dt));
                _playerCamera.fieldOfView = _currentFov;
            }
        }

        public void AddCameraKick(float punchPitchDeg, float shakeTrauma)
        {
            _cameraPunchPitch = Mathf.Min(_cameraPunchPitch + punchPitchDeg, 9f);
            _cameraShakeTrauma = Mathf.Clamp01(_cameraShakeTrauma + shakeTrauma);
        }

        private void ApplyVisualAndHitboxState()
        {
            bool isLocal = Object != null && Object.HasInputAuthority;
            bool alive = IsAlive;

            if (_cc != null) _cc.enabled = alive;

            if (_hitboxes != null)
            {
                for (int i = 0; i < _hitboxes.Length; i++)
                {
                    if (_hitboxes[i] != null)
                    {
                        _hitboxes[i].SetHitboxActive(alive);
                    }
                }
            }

            if (_visuals != null)
            {
                _visuals.SetTeamAndVisibility(Team, isLocal, alive);
            }

            if (_weaponController != null)
            {
                _weaponController.OnAliveStateChanged(alive);
            }
        }

        // ---------------- Server Combat & Respawn ----------------

        public void ApplyDamageServer(int damage, HitZone zone, CSPlayerController attacker, int weaponSlot, Vector3 hitPoint, Vector3 hitNormal)
        {
            if (!Object.HasStateAuthority || !IsAlive || damage <= 0) return;

            // Explicit i-frame duration check (combat-design skill)
            if (HasSpawnProtection) return;

            // Friendly fire off in 2v2 casual TDM
            if (attacker != null && attacker != this && attacker.Team == Team) return;

            Health = Mathf.Max(0, Health - damage);
            bool killed = Health <= 0;

            RPC_OnDamagedFeedback(damage, (byte)zone, killed, attacker != null ? attacker.Object.InputAuthority : PlayerRef.None);

            if (killed)
            {
                IsAlive = false;
                Deaths++;
                Velocity = Vector3.zero;
                LastKillerName = attacker != null ? attacker.PlayerName : (NetworkString<_16>)"Enemy";
                LastKillerWeaponSlot = (byte)weaponSlot;
                LastDeathWasHeadshot = zone == HitZone.Head;
                float delay = _matchConfig != null ? _matchConfig.RespawnDelaySeconds : 3.0f;
                RespawnTimer = TickTimer.CreateFromSeconds(Runner, delay);

                if (CSMatchManager.Instance != null)
                {
                    CSMatchManager.Instance.RecordKill(attacker, this, weaponSlot, zone == HitZone.Head);
                }
            }
        }

        public void ClearSpawnProtectionServer()
        {
            if (Object.HasStateAuthority && HasSpawnProtection)
            {
                SpawnProtectionTimer = TickTimer.None;
            }
        }

        public void AddKillServer()
        {
            if (Object.HasStateAuthority) Kills++;
        }

        public void ResetStatsAndRespawnServer()
        {
            if (!Object.HasStateAuthority) return;
            Kills = 0;
            Deaths = 0;
            Vector3 spawnPos = new Vector3(0f, 0.2f, Team == TeamSide.CT ? -18.5f : 18.5f);
            float spawnYaw = Team == TeamSide.CT ? 0f : 180f;
            if (CSMatchManager.Instance != null)
            {
                CSMatchManager.Instance.GetSpawnPose(Team, out spawnPos, out spawnYaw);
            }
            RespawnAtPositionServer(spawnPos, spawnYaw);
        }

        private void RespawnAtPositionServer(Vector3 spawnPos, float spawnYaw, bool sendLookRpc = true)
        {
            Health = _matchConfig != null ? _matchConfig.MaxHealth : 100;
            IsAlive = true;
            IsCrouching = false;
            Velocity = Vector3.zero;
            AimYaw = spawnYaw;
            AimPitch = 0f;

            float protSec = _matchConfig != null ? _matchConfig.SpawnProtectionSeconds : 2.0f;
            SpawnProtectionTimer = TickTimer.CreateFromSeconds(Runner, protSec);
            RespawnTimer = TickTimer.None;

            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(spawnPos, Quaternion.Euler(0f, spawnYaw, 0f));
            if (_cc != null) _cc.enabled = true;

            if (_weaponController != null)
            {
                _weaponController.ResetWeaponsOnRespawnServer();
            }

            if (sendLookRpc)
            {
                RPC_SyncRespawnLook(spawnYaw);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        private void RPC_SyncRespawnLook(float spawnYaw)
        {
            if (CSNetworkBootstrap.Instance != null)
            {
                CSNetworkBootstrap.Instance.SetInitialLookAngles(spawnYaw, 0f);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_OnDamagedFeedback(int damage, byte zoneByte, bool isKill, PlayerRef attackerRef)
        {
            HitZone zone = (HitZone)zoneByte;

            // Victim camera screen shake & damage vignette
            if (Object.HasInputAuthority)
            {
                AddCameraKick(zone == HitZone.Head ? 4.2f : 2.0f, zone == HitZone.Head ? 0.65f : 0.35f);
                CSGameEvents.RaiseLocalDamageTaken(Mathf.Clamp01(damage / 100f));
            }

            // Attacker hitmarker & crisp headshot dink audio
            if (Runner != null && Runner.LocalPlayer == attackerRef && !Object.HasInputAuthority)
            {
                bool isHs = zone == HitZone.Head;
                if (ProceduralGunAudio.Instance != null)
                {
                    ProceduralGunAudio.Instance.PlayHitConfirm(isHs);
                }
                CSGameEvents.RaiseLocalHit(new HitConfirmData
                {
                    IsHeadshot = isHs,
                    IsKill = isKill,
                    Damage = damage
                });
            }
        }
    }
}
