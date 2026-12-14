using Fusion;
using UnityEngine;

namespace CSLowPoly
{
    /// <summary>
    /// Optional Host-spawned Networked Practice Bot (F5) for testing Headshots, 3s Respawn,
    /// 2s Spawn Protection visual glow, Killfeed, and Team Score solo or in 2v2 sessions.
    /// </summary>
    public class CSPracticeBot : NetworkBehaviour
    {
        [SerializeField] private MatchConfigSO _matchConfig;
        [SerializeField] private CSCharacterVisuals _visuals;
        [SerializeField] private CSHitbox[] _hitboxes;
        [SerializeField] private float _patrolSpeed = 2.8f;
        [SerializeField] private float _patrolAmplitude = 3.2f;

        [Networked] public byte TeamByte { get; set; }
        [Networked] public int Health { get; set; }
        [Networked] public NetworkBool IsAlive { get; set; }
        [Networked] public TickTimer RespawnTimer { get; set; }
        [Networked] public TickTimer SpawnProtectionTimer { get; set; }
        [Networked] public NetworkString<_16> BotName { get; set; }
        [Networked] private Vector3 PatrolOrigin { get; set; }
        [Networked] private float PatrolPhase { get; set; }
        [Networked] private float FacingYaw { get; set; }

        public TeamSide Team => (TeamSide)TeamByte;
        public bool HasSpawnProtection => Runner != null && !SpawnProtectionTimer.ExpiredOrNotRunning(Runner);

        private bool _wasAliveRender;
        private byte _lastTeamRender;

        private void Awake()
        {
            if (_visuals == null) _visuals = GetComponent<CSCharacterVisuals>();
            if (_hitboxes == null || _hitboxes.Length == 0)
            {
                _hitboxes = GetComponentsInChildren<CSHitbox>(true);
            }
            for (int i = 0; i < _hitboxes.Length; i++)
            {
                if (_hitboxes[i] != null)
                {
                    _hitboxes[i].ConfigureBot(this, _hitboxes[i].Zone);
                }
            }
        }

        public void InitializeBotServer(TeamSide team, Vector3 patrolCenter, float yawDeg, string nameStr)
        {
            TeamByte = (byte)team;
            BotName = nameStr;
            PatrolOrigin = patrolCenter;
            FacingYaw = yawDeg;
            PatrolPhase = Random.Range(0f, 6.28f);
            RespawnBotServer();
        }

        public override void Spawned()
        {
            if (_visuals != null && CSMatchManager.Instance != null)
            {
                _visuals.InitializeWorldWeapons(CSMatchManager.Instance.Weapons);
                _visuals.SetActiveWorldWeapon(2); // Hold AK-47
            }
            _wasAliveRender = IsAlive;
            _lastTeamRender = TeamByte;
            ApplyVisualState();
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority) return;

            if (!IsAlive)
            {
                if (RespawnTimer.Expired(Runner))
                {
                    RespawnBotServer();
                }
                return;
            }

            // Smooth lateral strafe patrol for realistic headshot & recoil target practice
            PatrolPhase += Runner.DeltaTime * 1.45f;
            float offset = Mathf.Sin(PatrolPhase) * _patrolAmplitude;
            Vector3 targetPos = PatrolOrigin + Vector3.right * offset;
            transform.SetPositionAndRotation(targetPos, Quaternion.Euler(0f, FacingYaw, 0f));
        }

        public override void Render()
        {
            if (_wasAliveRender != IsAlive || _lastTeamRender != TeamByte)
            {
                _wasAliveRender = IsAlive;
                _lastTeamRender = TeamByte;
                ApplyVisualState();
            }

            if (_visuals != null && IsAlive)
            {
                float speed = Mathf.Abs(Mathf.Cos(PatrolPhase)) * _patrolSpeed;
                _visuals.UpdateProceduralPose(speed, false, 0f, true, Time.deltaTime);
                _visuals.UpdateSpawnShieldVisual(HasSpawnProtection);
            }
        }

        private void RespawnBotServer()
        {
            Health = _matchConfig != null ? _matchConfig.MaxHealth : 100;
            IsAlive = true;
            RespawnTimer = TickTimer.None;
            float protSec = _matchConfig != null ? _matchConfig.SpawnProtectionSeconds : 2.0f;
            SpawnProtectionTimer = TickTimer.CreateFromSeconds(Runner, protSec);
            transform.SetPositionAndRotation(PatrolOrigin, Quaternion.Euler(0f, FacingYaw, 0f));
        }

        public void ApplyDamageServer(int damage, HitZone zone, CSPlayerController attacker, int weaponSlot)
        {
            if (!Object.HasStateAuthority || !IsAlive || damage <= 0) return;
            if (HasSpawnProtection) return;
            if (attacker != null && attacker.Team == Team) return;

            Health = Mathf.Max(0, Health - damage);
            bool killed = Health <= 0;

            PlayerRef attackerRef = attacker != null ? attacker.Object.InputAuthority : PlayerRef.None;
            RPC_NotifyBotHit(damage, (byte)zone, killed, attackerRef);

            if (killed)
            {
                IsAlive = false;
                float delay = _matchConfig != null ? _matchConfig.RespawnDelaySeconds : 3.0f;
                RespawnTimer = TickTimer.CreateFromSeconds(Runner, delay);

                if (CSMatchManager.Instance != null)
                {
                    CSMatchManager.Instance.RecordBotKill(attacker, BotName.ToString(), Team, weaponSlot, zone == HitZone.Head);
                }
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_NotifyBotHit(int damage, byte zoneByte, bool isKill, PlayerRef attackerRef)
        {
            if (Runner != null && Runner.LocalPlayer == attackerRef)
            {
                bool isHs = (HitZone)zoneByte == HitZone.Head;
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

        private void ApplyVisualState()
        {
            bool alive = IsAlive;
            if (_hitboxes != null)
            {
                for (int i = 0; i < _hitboxes.Length; i++)
                {
                    if (_hitboxes[i] != null) _hitboxes[i].SetHitboxActive(alive);
                }
            }
            if (_visuals != null)
            {
                _visuals.SetTeamAndVisibility(Team, false, alive);
                _visuals.SetActiveWorldWeapon(2);
            }
        }
    }
}
