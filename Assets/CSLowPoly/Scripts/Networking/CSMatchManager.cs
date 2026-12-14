using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace CSLowPoly
{
    /// <summary>
    /// Server-authoritative 2v2 Team Deathmatch Match Manager (scores, timer, balanced team & spawn assignment).
    /// </summary>
    public class CSMatchManager : NetworkBehaviour
    {
        public static CSMatchManager Instance { get; private set; }

        [SerializeField] private MatchConfigSO _matchConfig;
        [SerializeField] private WeaponDatabaseSO _weaponDatabase;

        [Header("Team Spawn Points (auto-populated from scene if empty)")]
        [SerializeField] private Vector3[] _ctSpawnPositions = new Vector3[]
        {
            new Vector3(-3.2f, 0.1f, -18.5f),
            new Vector3( 3.2f, 0.1f, -18.5f),
            new Vector3(-6.2f, 0.1f, -19.2f),
            new Vector3( 6.2f, 0.1f, -19.2f),
        };

        [SerializeField] private Vector3[] _tSpawnPositions = new Vector3[]
        {
            new Vector3(-3.2f, 0.1f, 18.5f),
            new Vector3( 3.2f, 0.1f, 18.5f),
            new Vector3(-6.2f, 0.1f, 19.2f),
            new Vector3( 6.2f, 0.1f, 19.2f),
        };

        [Networked] public int CTScore { get; set; }
        [Networked] public int TScore { get; set; }
        [Networked] public TickTimer MatchTimer { get; set; }
        [Networked] public NetworkBool IsMatchOver { get; set; }
        [Networked] public byte WinningTeamByte { get; set; }

        public MatchConfigSO Config => _matchConfig;
        public WeaponDatabaseSO Weapons => _weaponDatabase;
        public TeamSide WinningTeam => (TeamSide)WinningTeamByte;
        public int ScoreLimit => _matchConfig != null ? _matchConfig.ScoreLimit : 20;

        private readonly List<CSPlayerController> _registeredPlayers = new List<CSPlayerController>(4);
        private TeamSide _lastAssignedTeam = TeamSide.None;
        private int _ctSpawnCursor;
        private int _tSpawnCursor;

        public IReadOnlyList<CSPlayerController> Players => _registeredPlayers;

        private void Awake()
        {
            Instance = this;
        }

        public override void Spawned()
        {
            Instance = this;

            // Register any players that spawned before MatchManager became ready
            var existingPlayers = FindObjectsByType<CSPlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < existingPlayers.Length; i++)
            {
                var p = existingPlayers[i];
                if (p != null && p.Object != null && p.Object.IsValid)
                {
                    RegisterPlayer(p);
                }
            }

            if (Object.HasStateAuthority)
            {
                StartNewMatch();
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
        }

        public void RegisterPlayer(CSPlayerController player)
        {
            if (!_registeredPlayers.Contains(player))
            {
                _registeredPlayers.Add(player);
            }
        }

        public void UnregisterPlayer(CSPlayerController player)
        {
            _registeredPlayers.Remove(player);
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority) return;

            if (!IsMatchOver && MatchTimer.Expired(Runner))
            {
                FinishMatch();
            }
        }

        public TeamSide ChooseBalancedTeam()
        {
            int ctCount = 0;
            int tCount = 0;
            for (int i = _registeredPlayers.Count - 1; i >= 0; i--)
            {
                var p = _registeredPlayers[i];
                if (p == null || p.Object == null || !p.Object.IsValid)
                {
                    _registeredPlayers.RemoveAt(i);
                    continue;
                }
                if (p.Team == TeamSide.CT) ctCount++;
                else if (p.Team == TeamSide.T) tCount++;
            }

            TeamSide chosen;
            if (ctCount < tCount)
            {
                chosen = TeamSide.CT;
            }
            else if (tCount < ctCount)
            {
                chosen = TeamSide.T;
            }
            else
            {
                // Tied (including 0v0 or 1v1): always alternate to the opposite team of the previous join
                chosen = _lastAssignedTeam == TeamSide.CT ? TeamSide.T : TeamSide.CT;
            }

            _lastAssignedTeam = chosen;
            return chosen;
        }

        public void RecordAssignedTeam(TeamSide team)
        {
            if (team == TeamSide.CT || team == TeamSide.T)
            {
                _lastAssignedTeam = team;
            }
        }

        public void GetSpawnPose(TeamSide team, out Vector3 position, out float yawDegrees)
        {
            // Smart anti-spawn-camp selection: pick spawn point furthest from any living enemy
            Vector3[] pool = team == TeamSide.CT ? _ctSpawnPositions : _tSpawnPositions;
            yawDegrees = team == TeamSide.CT ? 0f : 180f;

            int bestIndex = (team == TeamSide.CT ? _ctSpawnCursor++ : _tSpawnCursor++) % pool.Length;
            float bestMinDistSq = -1f;

            for (int i = 0; i < pool.Length; i++)
            {
                Vector3 candidate = pool[i];
                float nearestEnemySq = float.MaxValue;
                bool hasEnemy = false;

                for (int p = 0; p < _registeredPlayers.Count; p++)
                {
                    var other = _registeredPlayers[p];
                    if (other == null || other.Object == null || !other.Object.IsValid || !other.IsAlive) continue;
                    if (other.Team == team)
                    {
                        // Penalize spawn points occupied right on top of a teammate
                        if ((other.transform.position - candidate).sqrMagnitude < 2.25f)
                        {
                            nearestEnemySq = Mathf.Min(nearestEnemySq, 1f);
                            hasEnemy = true;
                        }
                        continue;
                    }
                    float dSq = (other.transform.position - candidate).sqrMagnitude;
                    if (dSq < nearestEnemySq) nearestEnemySq = dSq;
                    hasEnemy = true;
                }

                if (hasEnemy && nearestEnemySq > bestMinDistSq)
                {
                    bestMinDistSq = nearestEnemySq;
                    bestIndex = i;
                }
            }

            position = pool[bestIndex];
        }

        public void RecordBotKill(CSPlayerController killer, string victimName, TeamSide victimTeam, int weaponSlot, bool isHeadshot)
        {
            if (!Object.HasStateAuthority || IsMatchOver) return;

            if (killer != null && killer.Team != victimTeam)
            {
                killer.AddKillServer();
                if (killer.Team == TeamSide.CT) CTScore++;
                else if (killer.Team == TeamSide.T) TScore++;
            }

            string killerName = killer != null ? killer.PlayerName.ToString() : "World";
            byte killerTeam = killer != null ? (byte)killer.Team : (byte)TeamSide.None;
            RPC_BroadcastKillFeed(killerName, killerTeam, victimName, (byte)victimTeam, (byte)weaponSlot, isHeadshot);

            if (CTScore >= ScoreLimit || TScore >= ScoreLimit)
            {
                FinishMatch();
            }
        }

        public void RecordKill(CSPlayerController killer, CSPlayerController victim, int weaponSlot, bool isHeadshot)
        {
            if (!Object.HasStateAuthority || IsMatchOver) return;

            if (killer != null && killer != victim && killer.Team != victim.Team)
            {
                killer.AddKillServer();
                if (killer.Team == TeamSide.CT) CTScore++;
                else if (killer.Team == TeamSide.T) TScore++;
            }

            string killerName = killer != null ? killer.PlayerName.ToString() : "World";
            byte killerTeam = killer != null ? (byte)killer.Team : (byte)TeamSide.None;
            string victimName = victim != null ? victim.PlayerName.ToString() : "Player";
            byte victimTeam = victim != null ? (byte)victim.Team : (byte)TeamSide.None;

            RPC_BroadcastKillFeed(killerName, killerTeam, victimName, victimTeam, (byte)weaponSlot, isHeadshot);

            int limit = _matchConfig != null ? _matchConfig.ScoreLimit : 20;
            if (CTScore >= limit || TScore >= limit)
            {
                FinishMatch();
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BroadcastKillFeed(string killerName, byte killerTeam, string victimName, byte victimTeam, byte weaponSlot, bool isHeadshot)
        {
            string weaponName = "GUN";
            if (_weaponDatabase != null)
            {
                var w = _weaponDatabase.GetBySlot(weaponSlot);
                if (w != null) weaponName = w.DisplayName;
            }

            CSGameEvents.RaiseKillFeed(new KillFeedEntry
            {
                KillerName = killerName,
                KillerTeam = (TeamSide)killerTeam,
                VictimName = victimName,
                VictimTeam = (TeamSide)victimTeam,
                WeaponName = weaponName,
                IsHeadshot = isHeadshot,
                ExpireTime = Time.time + 5.5f
            });
        }

        public void StartNewMatch()
        {
            if (!Object.HasStateAuthority) return;

            CTScore = 0;
            TScore = 0;
            IsMatchOver = false;
            WinningTeamByte = (byte)TeamSide.None;
            float duration = _matchConfig != null ? _matchConfig.MatchDurationSeconds : 300f;
            MatchTimer = TickTimer.CreateFromSeconds(Runner, duration);

            for (int i = 0; i < _registeredPlayers.Count; i++)
            {
                var p = _registeredPlayers[i];
                if (p != null && p.Object != null && p.Object.IsValid)
                {
                    p.ResetStatsAndRespawnServer();
                }
            }
        }

        private void FinishMatch()
        {
            IsMatchOver = true;
            if (CTScore > TScore) WinningTeamByte = (byte)TeamSide.CT;
            else if (TScore > CTScore) WinningTeamByte = (byte)TeamSide.T;
            else WinningTeamByte = (byte)TeamSide.None;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_RequestRematch()
        {
            if (IsMatchOver)
            {
                StartNewMatch();
            }
        }
    }
}
