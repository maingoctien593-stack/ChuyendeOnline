using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace CSLowPoly
{
    /// <summary>
    /// Handles 4-player Photon Fusion 2 Quick Host/Join lobby, player spawning,
    /// and zero-allocation Input System polling for buttery-smooth FPS controls.
    /// </summary>
    public class CSNetworkBootstrap : MonoBehaviour, INetworkRunnerCallbacks
    {
        public static CSNetworkBootstrap Instance { get; private set; }

        [Header("Prefabs & Config")]
        [SerializeField] private NetworkPrefabRef _playerPrefab;
        [SerializeField] private NetworkPrefabRef _matchManagerPrefab;
        [SerializeField] private NetworkPrefabRef _practiceBotPrefab;
        [SerializeField] private MatchConfigSO _matchConfig;

        [Header("Look Settings")]
        [SerializeField] private float _mouseSensitivity = 0.14f;
        [SerializeField] private float _minPitch = -85f;
        [SerializeField] private float _maxPitch = 85f;

        private NetworkRunner _runner;
        private readonly Dictionary<PlayerRef, NetworkObject> _spawnedPlayers = new Dictionary<PlayerRef, NetworkObject>(4);
        private readonly List<NetworkObject> _spawnedBots = new List<NetworkObject>(4);
        private TeamSide _lastAssignedTeam = TeamSide.None;
        private bool _isConnecting;
        private bool _isInMatch;

        // Smooth local look angles (updated every render frame, sent to network tick)
        private float _localYaw;
        private float _localPitch;
        private float _scopeSensMultiplier = 1f;
        private bool _cursorLocked;

        // Edge-triggered button latches so fast clicks between ticks are NEVER missed (input buffering)
        private bool _jumpLatch;
        private bool _reloadLatch;
        private bool _scopeLatch;
        private bool _w1Latch;
        private bool _w2Latch;
        private bool _w3Latch;
        private bool _w4Latch;
        private bool _w5Latch;
        private bool _nextWeaponLatch;
        private bool _prevWeaponLatch;

        public bool IsConnected => _isInMatch && _runner != null && _runner.IsRunning;
        public bool IsConnecting => _isConnecting;
        public bool IsHost => _runner != null && _runner.IsServer;
        public float LocalYaw => _localYaw;
        public float LocalPitch => _localPitch;
        public string LocalPlayerName { get; set; } = "Player";
        public NetworkRunner Runner => _runner;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetInitialLookAngles(float yaw, float pitch)
        {
            _localYaw = yaw;
            _localPitch = Mathf.Clamp(pitch, _minPitch, _maxPitch);
        }

        public void SetScopeSensitivityMultiplier(float mult)
        {
            _scopeSensMultiplier = Mathf.Clamp(mult, 0.1f, 1f);
        }

        public void AddRecoilKickToLook(float yawDelta, float pitchUpDelta)
        {
            _localYaw += yawDelta;
            _localPitch = Mathf.Clamp(_localPitch - pitchUpDelta, _minPitch, _maxPitch);
        }

        public void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void Update()
        {
            if (!_isInMatch) return;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            // Escape toggles cursor lock cleanly
            if (kb.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(!_cursorLocked);
            }
            else if (!_cursorLocked && mouse.leftButton.wasPressedThisFrame &&
                     (CSMatchManager.Instance == null || !CSMatchManager.Instance.IsMatchOver))
            {
                SetCursorLock(true);
            }

            // Host-only F5 shortcut: spawn up to 2 practice enemy bots for instant TDM / Headshot testing
            if (kb.f5Key.wasPressedThisFrame && IsHost)
            {
                SpawnPracticeBot();
            }

            if (!_cursorLocked) return;

            // Smooth native-rate mouse look
            Vector2 delta = mouse.delta.ReadValue();
            float sens = _mouseSensitivity * _scopeSensMultiplier;
            _localYaw += delta.x * sens;
            _localPitch = Mathf.Clamp(_localPitch - delta.y * sens, _minPitch, _maxPitch);

            // Latch edge-triggered inputs between Fusion ticks
            if (kb.spaceKey.wasPressedThisFrame) _jumpLatch = true;
            if (kb.rKey.wasPressedThisFrame) _reloadLatch = true;
            if (mouse.rightButton.wasPressedThisFrame) _scopeLatch = true;
            if (kb.digit1Key.wasPressedThisFrame) _w1Latch = true;
            if (kb.digit2Key.wasPressedThisFrame) _w2Latch = true;
            if (kb.digit3Key.wasPressedThisFrame) _w3Latch = true;
            if (kb.digit4Key.wasPressedThisFrame) _w4Latch = true;
            if (kb.digit5Key.wasPressedThisFrame) _w5Latch = true;

            float scrollY = mouse.scroll.ReadValue().y;
            if (scrollY > 0.1f) _prevWeaponLatch = true;
            else if (scrollY < -0.1f) _nextWeaponLatch = true;
        }

        public void StartHost(string roomName, string playerName)
        {
            _ = StartSessionAsync(GameMode.Host, roomName, playerName);
        }

        public void StartClient(string roomName, string playerName)
        {
            _ = StartSessionAsync(GameMode.Client, roomName, playerName);
        }

        public void Disconnect()
        {
            _ = ShutdownSessionAsync();
        }

        public void SpawnPracticeBot()
        {
            if (_runner == null || !_runner.IsServer || !_practiceBotPrefab.IsValid) return;

            // Cap at 2 practice bots; cycle/clear if already at 2
            if (_spawnedBots.Count >= 2)
            {
                for (int i = 0; i < _spawnedBots.Count; i++)
                {
                    if (_spawnedBots[i] != null) _runner.Despawn(_spawnedBots[i]);
                }
                _spawnedBots.Clear();
                CSGameEvents.RaiseConnectionStatus("Practice Bots cleared");
                return;
            }

            // Spawn opposing team bot in Mid lane so Host can test Headshot/Respawn/Score immediately
            TeamSide hostTeam = CSPlayerController.LocalPlayer != null ? CSPlayerController.LocalPlayer.Team : TeamSide.CT;
            TeamSide botTeam = hostTeam == TeamSide.CT ? TeamSide.T : TeamSide.CT;
            int idx = _spawnedBots.Count;
            float zPos = botTeam == TeamSide.T ? (idx == 0 ? 7.5f : 11.5f) : (idx == 0 ? -7.5f : -11.5f);
            float xPos = idx == 0 ? 0.0f : -2.2f;
            float yaw = botTeam == TeamSide.T ? 180f : 0f;
            Vector3 pos = new Vector3(xPos, 0.05f, zPos);

            NetworkObject botObj = _runner.Spawn(
                _practiceBotPrefab,
                pos,
                Quaternion.Euler(0f, yaw, 0f),
                PlayerRef.None,
                (r, obj) =>
                {
                    if (obj.TryGetComponent<CSPracticeBot>(out var bot))
                    {
                        bot.InitializeBotServer(botTeam, pos, yaw, $"BOT_{(botTeam == TeamSide.CT ? "CT" : "T")}{idx + 1}");
                    }
                });

            _spawnedBots.Add(botObj);
            CSGameEvents.RaiseConnectionStatus($"Spawned {botTeam} Practice Bot ({_spawnedBots.Count}/2)");
        }

        private async Task StartSessionAsync(GameMode mode, string roomName, string playerName)
        {
            if (_isConnecting || _isInMatch) return;

            _isConnecting = true;
            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? $"P_{UnityEngine.Random.Range(10, 99)}" : playerName.Trim();
            string cleanRoom = string.IsNullOrWhiteSpace(roomName) ? "CS16_Room" : roomName.Trim();

            CSGameEvents.RaiseConnectionStatus(mode == GameMode.Host ? $"Creating room '{cleanRoom}'..." : $"Joining room '{cleanRoom}'...");

            var runnerObj = new GameObject("CS_NetworkRunner");
            _runner = runnerObj.AddComponent<NetworkRunner>();
            _runner.ProvideInput = true;
            _runner.AddCallbacks(this);

            var sceneManager = runnerObj.AddComponent<NetworkSceneManagerDefault>();
            int maxPlayers = _matchConfig != null ? _matchConfig.MaxPlayers : 4;

            var scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex);
            var result = await _runner.StartGame(new StartGameArgs
            {
                GameMode = mode,
                SessionName = cleanRoom,
                PlayerCount = maxPlayers,
                Scene = scene,
                SceneManager = sceneManager
            });

            _isConnecting = false;

            if (!result.Ok)
            {
                CSGameEvents.RaiseConnectionStatus($"Connection failed: {result.ShutdownReason}");
                if (_runner != null)
                {
                    Destroy(_runner.gameObject);
                    _runner = null;
                }
                return;
            }

            _isInMatch = true;
            SetCursorLock(true);
            CSGameEvents.RaiseConnectionStatus($"Connected ({mode}) - Room: {cleanRoom}");

            // Server spawns MatchManager if not already in scene
            if (_runner.IsServer && CSMatchManager.Instance == null && _matchManagerPrefab.IsValid)
            {
                _runner.Spawn(_matchManagerPrefab, Vector3.zero, Quaternion.identity);
            }
        }

        private async Task ShutdownSessionAsync()
        {
            SetCursorLock(false);
            _isInMatch = false;
            _isConnecting = false;
            _spawnedPlayers.Clear();
            _lastAssignedTeam = TeamSide.None;

            if (_runner != null)
            {
                await _runner.Shutdown();
                if (_runner != null) Destroy(_runner.gameObject);
                _runner = null;
            }
            CSGameEvents.RaiseConnectionStatus("Disconnected");
        }

        // ---------------- INetworkRunnerCallbacks ----------------

        private TeamSide ChooseOppositeTeamForNextJoin()
        {
            int ctCount = 0;
            int tCount = 0;

            // Count directly from active server-spawned players so we never miss a player
            // even if Spawned()/RegisterPlayer() hasn't run yet.
            var staleKeys = new List<PlayerRef>();
            foreach (var kvp in _spawnedPlayers)
            {
                NetworkObject netObj = kvp.Value;
                if (netObj == null || !netObj.IsValid)
                {
                    staleKeys.Add(kvp.Key);
                    continue;
                }

                if (netObj.TryGetComponent<CSPlayerController>(out var existingPc))
                {
                    if (existingPc.Team == TeamSide.CT) ctCount++;
                    else if (existingPc.Team == TeamSide.T) tCount++;
                }
            }
            for (int i = 0; i < staleKeys.Count; i++)
            {
                _spawnedPlayers.Remove(staleKeys[i]);
            }

            TeamSide assigned;
            if (ctCount < tCount)
            {
                assigned = TeamSide.CT;
            }
            else if (tCount < ctCount)
            {
                assigned = TeamSide.T;
            }
            else
            {
                // Tied (0v0, 1v1, ...): always pick the opposite team of the last joined player
                assigned = _lastAssignedTeam == TeamSide.CT ? TeamSide.T : TeamSide.CT;
            }

            _lastAssignedTeam = assigned;
            if (CSMatchManager.Instance != null)
            {
                CSMatchManager.Instance.RecordAssignedTeam(assigned);
            }
            return assigned;
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer) return;

            if (CSMatchManager.Instance == null && _matchManagerPrefab.IsValid)
            {
                runner.Spawn(_matchManagerPrefab, Vector3.zero, Quaternion.identity);
            }

            TeamSide assignedTeam = ChooseOppositeTeamForNextJoin();

            Vector3 spawnPos = new Vector3(0f, 0.2f, assignedTeam == TeamSide.CT ? -18.5f : 18.5f);
            float spawnYaw = assignedTeam == TeamSide.CT ? 0f : 180f;
            if (CSMatchManager.Instance != null)
            {
                CSMatchManager.Instance.GetSpawnPose(assignedTeam, out spawnPos, out spawnYaw);
            }

            NetworkObject playerObj = runner.Spawn(
                _playerPrefab,
                spawnPos,
                Quaternion.Euler(0f, spawnYaw, 0f),
                player,
                (r, obj) =>
                {
                    if (obj.TryGetComponent<CSPlayerController>(out var pc))
                    {
                        pc.InitializeOnServer(assignedTeam, spawnPos, spawnYaw, $"Player {player.PlayerId}");
                    }
                });

            _spawnedPlayers[player] = playerObj;

            if (playerObj != null && CSMatchManager.Instance != null && playerObj.TryGetComponent<CSPlayerController>(out var spawnedPc))
            {
                CSMatchManager.Instance.RegisterPlayer(spawnedPc);
            }

            Debug.Log($"[CSNetworkBootstrap] Player {player.PlayerId} joined -> Assigned Team: {assignedTeam} (Total Players: {_spawnedPlayers.Count})");
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer) return;
            if (_spawnedPlayers.TryGetValue(player, out NetworkObject obj))
            {
                if (obj != null)
                {
                    if (CSMatchManager.Instance != null && obj.TryGetComponent<CSPlayerController>(out var pc))
                    {
                        CSMatchManager.Instance.UnregisterPlayer(pc);
                    }
                    runner.Despawn(obj);
                }
                _spawnedPlayers.Remove(player);
            }
        }

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            var data = new CSNetworkInput
            {
                Yaw = _localYaw,
                Pitch = _localPitch
            };

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (_cursorLocked && kb != null && mouse != null)
            {
                float h = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float v = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                data.MoveDirection = new Vector2(h, v);
                if (data.MoveDirection.sqrMagnitude > 1f)
                {
                    data.MoveDirection.Normalize();
                }

                data.Buttons.Set(CSInputButton.Jump, _jumpLatch || kb.spaceKey.isPressed);
                data.Buttons.Set(CSInputButton.Crouch, kb.leftCtrlKey.isPressed || kb.cKey.isPressed);
                data.Buttons.Set(CSInputButton.Walk, kb.leftShiftKey.isPressed);
                data.Buttons.Set(CSInputButton.Fire, mouse.leftButton.isPressed);
                data.Buttons.Set(CSInputButton.Reload, _reloadLatch);
                data.Buttons.Set(CSInputButton.Scope, _scopeLatch);
                data.Buttons.Set(CSInputButton.Weapon1, _w1Latch);
                data.Buttons.Set(CSInputButton.Weapon2, _w2Latch);
                data.Buttons.Set(CSInputButton.Weapon3, _w3Latch);
                data.Buttons.Set(CSInputButton.Weapon4, _w4Latch);
                data.Buttons.Set(CSInputButton.Weapon5, _w5Latch);
                data.Buttons.Set(CSInputButton.NextWeapon, _nextWeaponLatch);
                data.Buttons.Set(CSInputButton.PrevWeapon, _prevWeaponLatch);
            }

            // Clear one-shot latches
            _jumpLatch = false;
            _reloadLatch = false;
            _scopeLatch = false;
            _w1Latch = false;
            _w2Latch = false;
            _w3Latch = false;
            _w4Latch = false;
            _w5Latch = false;
            _nextWeaponLatch = false;
            _prevWeaponLatch = false;

            input.Set(data);
        }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            _isInMatch = false;
            _isConnecting = false;
            _spawnedPlayers.Clear();
            _lastAssignedTeam = TeamSide.None;
            SetCursorLock(false);
            CSGameEvents.RaiseConnectionStatus($"Session ended: {shutdownReason}");
        }

        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
#pragma warning disable CS0618
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
#pragma warning restore CS0618
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    }
}
