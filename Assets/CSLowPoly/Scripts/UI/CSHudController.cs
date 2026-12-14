using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CSLowPoly
{
    /// <summary>
    /// Production-grade CS 1.6 Low-Poly HUD & Telemetry:
    /// - Quick 4-Player Host/Join Lobby
    /// - Two-Column Tab Scoreboard (CT vs T, sorted by Kills, K/D, Ping ms, Alive dot)
    /// - Dual-Team Colored Killfeed with fade-out & [HS] badge
    /// - HP Bar, 2s Spawn Protection Countdown Bar, Low-Ammo / Reload Prompt, 4 Weapon Slots
    /// - 3s Respawn Banner with Killer Name, Weapon & Progress Bar
    /// - Live FPS / Frame-Time / Ping / VFX Pool NetGraph (F3 toggle)
    /// - Teammate 3D Overhead Marker (friendly only)
    /// All hot-path strings are dirty-checked or updated at 4 Hz to prevent GC spikes.
    /// </summary>
    public class CSHudController : MonoBehaviour
    {
        private struct CachedKillFeedItem
        {
            public string KillerText;
            public Color KillerColor;
            public string MiddleText;
            public bool IsHeadshot;
            public string VictimText;
            public Color VictimColor;
            public float ExpireTime;
        }

        private struct ScoreboardRow
        {
            public string Name;
            public string KillsStr;
            public string DeathsStr;
            public string KdStr;
            public string PingStr;
            public int Kills;
            public bool IsAlive;
            public bool IsLocal;
        }

        private string _roomName = "CS16_Room";
        private string _playerName = "Player";
        private string _statusMessage = "Ready — Enter a room name and click HOST or JOIN (Max 4 Players)";

        private readonly List<CachedKillFeedItem> _killFeed = new List<CachedKillFeedItem>(6);
        private readonly List<ScoreboardRow> _ctRows = new List<ScoreboardRow>(4);
        private readonly List<ScoreboardRow> _tRows = new List<ScoreboardRow>(4);

        private float _hitMarkerTimer;
        private bool _hitMarkerHeadshot;
        private float _damageFlashAlpha;

        // Live FPS & NetGraph telemetry (refreshed 4x/sec -> zero per-frame allocations)
        private bool _showNetGraph = true;
        private float _fpsAccum;
        private int _fpsFrames;
        private float _telemetryRefreshTimer;
        private string _netGraphLine1 = "FPS: -- (-- ms)";
        private string _netGraphLine2 = "PING: -- ms  |  VFX: 0  |  0/4P";
        private Color _fpsColor = Color.green;

        // Cached textures & styles
        private Texture2D _whiteTex;
        private Texture2D _scopeTex;
        private bool _stylesReady;

        private GUIStyle _titleStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _hudBigStyle;
        private GUIStyle _hudSmallStyle;
        private GUIStyle _hudRightStyle;
        private GUIStyle _centerBoldStyle;
        private GUIStyle _netGraphStyle;
        private GUIStyle _btnStyle;
        private GUIStyle _fieldStyle;

        // Dirty-checked HUD strings
        private int _cachedHealth = -1;
        private string _healthStr = "100";
        private int _cachedMag = -1;
        private int _cachedReserve = -1;
        private string _ammoStr = "30 / 90";
        private int _cachedCtScore = -1;
        private int _cachedTScore = -1;
        private int _cachedTimerSec = -1;
        private string _ctScoreStr = "0";
        private string _tScoreStr = "0";
        private string _timerStr = "05:00";
        private int _cachedRespawnSec = -1;
        private string _respawnStr = "Respawning in 3s...";
        private int _cachedShieldTenths = -1;
        private string _shieldStr = "SHIELD 2.0s";
        private string _scoreboardHeaderStr = "FIRST TO 20  |  CT 0 - 0 T";
        private float _scoreboardRefreshTimer;

        private static readonly string[] SlotLabels = { "[1] USP", "[2] MP5", "[3] AK", "[4] AWP", "[5] KNIFE" };
        private static readonly Color CtColor    = new Color(0.24f, 0.62f, 1.00f, 1f);
        private static readonly Color TColor     = new Color(1.00f, 0.46f, 0.18f, 1f);
        private static readonly Color PanelBg    = new Color(0.06f, 0.08f, 0.11f, 0.82f);
        private static readonly Color CrossColor = new Color(0.25f, 1.00f, 0.35f, 0.92f);

        private void Awake()
        {
            _playerName = $"Player{Random.Range(10, 99)}";

            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();

            _scopeTex = GenerateScopeMaskTexture(512);
        }

        private void OnEnable()
        {
            CSGameEvents.OnKillFeedAdded += HandleKillFeed;
            CSGameEvents.OnLocalHitConfirmed += HandleLocalHit;
            CSGameEvents.OnLocalDamageTaken += HandleDamageTaken;
            CSGameEvents.OnConnectionStatusChanged += HandleStatusChanged;
        }

        private void OnDisable()
        {
            CSGameEvents.OnKillFeedAdded -= HandleKillFeed;
            CSGameEvents.OnLocalHitConfirmed -= HandleLocalHit;
            CSGameEvents.OnLocalDamageTaken -= HandleDamageTaken;
            CSGameEvents.OnConnectionStatusChanged -= HandleStatusChanged;
        }

        private void OnDestroy()
        {
            if (_whiteTex != null) Destroy(_whiteTex);
            if (_scopeTex != null) Destroy(_scopeTex);
        }

        private void HandleKillFeed(KillFeedEntry entry)
        {
            var cached = new CachedKillFeedItem
            {
                KillerText  = entry.KillerName,
                KillerColor = entry.KillerTeam == TeamSide.CT ? CtColor : TColor,
                MiddleText  = entry.IsHeadshot ? $" [{entry.WeaponName} HS] " : $" [{entry.WeaponName}] ",
                IsHeadshot  = entry.IsHeadshot,
                VictimText  = entry.VictimName,
                VictimColor = entry.VictimTeam == TeamSide.CT ? CtColor : TColor,
                ExpireTime  = entry.ExpireTime
            };
            _killFeed.Add(cached);
            while (_killFeed.Count > 5)
            {
                _killFeed.RemoveAt(0);
            }
        }

        private void HandleLocalHit(HitConfirmData data)
        {
            _hitMarkerTimer = data.IsHeadshot ? 0.28f : 0.15f;
            _hitMarkerHeadshot = data.IsHeadshot;
        }

        private void HandleDamageTaken(float normalizedAmount)
        {
            _damageFlashAlpha = Mathf.Clamp01(_damageFlashAlpha + 0.32f + normalizedAmount * 0.45f);
        }

        private void HandleStatusChanged(string msg)
        {
            _statusMessage = msg;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
            {
                _showNetGraph = !_showNetGraph;
            }

            if (_hitMarkerTimer > 0f) _hitMarkerTimer = Mathf.Max(0f, _hitMarkerTimer - Time.deltaTime);
            if (_damageFlashAlpha > 0f) _damageFlashAlpha = Mathf.MoveTowards(_damageFlashAlpha, 0f, Time.deltaTime * 1.4f);

            float now = Time.time;
            for (int i = _killFeed.Count - 1; i >= 0; i--)
            {
                if (now >= _killFeed[i].ExpireTime)
                {
                    _killFeed.RemoveAt(i);
                }
            }

            // Smooth 4Hz FPS & Network Telemetry sampling
            _fpsAccum += dt;
            _fpsFrames++;
            _telemetryRefreshTimer -= dt;
            if (_telemetryRefreshTimer <= 0f)
            {
                _telemetryRefreshTimer = 0.25f;
                float avgDt = _fpsFrames > 0 ? (_fpsAccum / _fpsFrames) : 0.016f;
                int fps = avgDt > 0.0001f ? Mathf.RoundToInt(1f / avgDt) : 0;
                float ms = avgDt * 1000f;
                _fpsAccum = 0f;
                _fpsFrames = 0;

                _fpsColor = fps >= 60 ? new Color(0.32f, 0.96f, 0.42f) : (fps >= 35 ? new Color(1f, 0.80f, 0.24f) : new Color(1f, 0.30f, 0.25f));
                _netGraphLine1 = $"FPS: {fps}  ({ms:0.0} ms)";

                int pingMs = 0;
                int players = 0;
                int maxP = 4;
                var boot = CSNetworkBootstrap.Instance;
                if (boot != null && boot.Runner != null && boot.Runner.IsRunning)
                {
                    pingMs = Mathf.RoundToInt((float)(boot.Runner.GetPlayerRtt(boot.Runner.LocalPlayer) * 1000.0));
                }
                if (CSMatchManager.Instance != null)
                {
                    players = CSMatchManager.Instance.Players.Count;
                    maxP = CSMatchManager.Instance.Config != null ? CSMatchManager.Instance.Config.MaxPlayers : 4;
                }
                int activeVfx = VfxPoolManager.Instance != null ? VfxPoolManager.Instance.ActiveVfxCount : 0;
                _netGraphLine2 = $"PING: {pingMs}ms  |  VFX: {activeVfx}  |  {players}/{maxP}P";
            }

            // Refresh scoreboard rows at 4Hz when Tab held or Match Over
            if (CSMatchManager.Instance != null)
            {
                bool needsBoard = CSMatchManager.Instance.IsMatchOver ||
                                  (Keyboard.current != null && Keyboard.current.tabKey.isPressed);
                if (needsBoard)
                {
                    _scoreboardRefreshTimer -= dt;
                    if (_scoreboardRefreshTimer <= 0f)
                    {
                        _scoreboardRefreshTimer = 0.25f;
                        RefreshScoreboardCache(CSMatchManager.Instance);
                    }
                }
            }
        }

        private void RefreshScoreboardCache(CSMatchManager match)
        {
            _ctRows.Clear();
            _tRows.Clear();
            _scoreboardHeaderStr = $"2v2 TEAM DEATHMATCH  •  FIRST TO {match.ScoreLimit}  •  CT {match.CTScore} - {match.TScore} T";

            var players = match.Players;
            NetworkRunner runner = match.Runner;

            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null || p.Object == null || !p.Object.IsValid) continue;

                float kd = p.Deaths > 0 ? (float)p.Kills / p.Deaths : p.Kills;
                int ping = runner != null ? Mathf.RoundToInt((float)(runner.GetPlayerRtt(p.Object.InputAuthority) * 1000.0)) : 0;

                var row = new ScoreboardRow
                {
                    Name      = p.PlayerName.ToString(),
                    Kills     = p.Kills,
                    KillsStr  = p.Kills.ToString(),
                    DeathsStr = p.Deaths.ToString(),
                    KdStr     = kd.ToString("0.0"),
                    PingStr   = ping.ToString(),
                    IsAlive   = p.IsAlive,
                    IsLocal   = p.Object.HasInputAuthority
                };

                if (p.Team == TeamSide.CT) _ctRows.Add(row);
                else _tRows.Add(row);
            }

            SortRowsByKills(_ctRows);
            SortRowsByKills(_tRows);
        }

        private static void SortRowsByKills(List<ScoreboardRow> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                var key = list[i];
                int j = i - 1;
                while (j >= 0 && list[j].Kills < key.Kills)
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = key;
            }
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 26,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _titleStyle.normal.textColor = new Color(0.95f, 0.85f, 0.45f);

            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _headerStyle.normal.textColor = Color.white;

            _hudBigStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _hudBigStyle.normal.textColor = new Color(0.96f, 0.84f, 0.32f);

            _hudSmallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _hudSmallStyle.normal.textColor = new Color(0.88f, 0.90f, 0.94f);

            _hudRightStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            _hudRightStyle.normal.textColor = Color.white;

            _centerBoldStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _centerBoldStyle.normal.textColor = Color.white;

            _netGraphStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _netGraphStyle.normal.textColor = Color.white;

            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold
            };

            _fieldStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleLeft
            };
        }

        private void OnGUI()
        {
            EnsureStyles();

            var boot = CSNetworkBootstrap.Instance;
            if (boot == null || !boot.IsConnected)
            {
                DrawLobbyOverlay(boot);
                if (_showNetGraph) DrawNetGraph(boot);
                return;
            }

            CSPlayerController local = CSPlayerController.LocalPlayer;
            CSMatchManager match = CSMatchManager.Instance;

            // 1. Friendly Teammate 3D Overhead Marker
            if (local != null && local.IsAlive && match != null)
            {
                DrawTeammateMarkers(local, match);
            }

            // 2. AWP Scope Overlay (drawn under HUD text)
            if (local != null && local.IsAlive && local.WeaponController != null && local.WeaponController.IsScoped)
            {
                DrawAWPScope();
            }

            // 3. Red Damage Flash Vignette
            if (_damageFlashAlpha > 0.01f)
            {
                DrawRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0.85f, 0.05f, 0.05f, _damageFlashAlpha * 0.35f));
            }

            // 4. Live FPS / Ping / VFX Pool NetGraph (Top-Left, toggle F3)
            if (_showNetGraph)
            {
                DrawNetGraph(boot);
            }

            // 5. Top Match Scoreboard Header (CT | TIME | T)
            if (match != null)
            {
                DrawMatchHeader(match);
            }

            // 6. Dual-Team Colored Killfeed (Top-Right)
            DrawKillFeed();

            // 7. Local Player Gameplay HUD or 3s Respawn Overlay
            if (local != null)
            {
                if (local.IsAlive)
                {
                    DrawDynamicCrosshair(local);
                    DrawBottomHud(local);
                }
                else
                {
                    DrawRespawnOverlay(local, match);
                }
            }

            // 8. Hitmarker X
            if (_hitMarkerTimer > 0f)
            {
                DrawHitMarker();
            }

            // 9. Two-Column Tab Scoreboard or Match Over Panel
            bool tabHeld = Keyboard.current != null && Keyboard.current.tabKey.isPressed;
            if (match != null && match.IsMatchOver)
            {
                DrawMatchOverOverlay(match, boot);
            }
            else if (tabHeld && match != null)
            {
                DrawScoreboard(match);
            }

            // 10. Cursor Unlocked Helper Bar
            if (Cursor.lockState != CursorLockMode.Locked && (match == null || !match.IsMatchOver))
            {
                DrawRect(new Rect(Screen.width * 0.5f - 210f, 66f, 420f, 34f), PanelBg);
                GUI.Label(new Rect(Screen.width * 0.5f - 210f, 66f, 420f, 34f), "Click screen to resume aiming  |  [ESC] Unlock  |  [F3] FPS", _centerBoldStyle);
                if (GUI.Button(new Rect(Screen.width - 130f, 12f, 118f, 32f), "Leave Room", _btnStyle))
                {
                    boot.Disconnect();
                }
            }
        }

        private void DrawNetGraph(CSNetworkBootstrap boot)
        {
            float h = (boot != null && boot.IsConnected && boot.IsHost) ? 56f : 40f;
            DrawRect(new Rect(12f, 10f, 250f, h), new Color(0.04f, 0.06f, 0.09f, 0.72f));
            GUI.color = _fpsColor;
            GUI.Label(new Rect(20f, 12f, 236f, 18f), _netGraphLine1, _netGraphStyle);
            GUI.color = new Color(0.82f, 0.88f, 0.95f);
            GUI.Label(new Rect(20f, 29f, 236f, 18f), _netGraphLine2, _netGraphStyle);
            if (boot != null && boot.IsConnected && boot.IsHost)
            {
                GUI.color = new Color(0.95f, 0.80f, 0.35f);
                GUI.Label(new Rect(20f, 46f, 236f, 16f), "[F5] Spawn/Clear Target Bot (Host)", _netGraphStyle);
            }
            GUI.color = Color.white;
        }

        private void DrawTeammateMarkers(CSPlayerController local, CSMatchManager match)
        {
            Camera cam = local.PlayerCamera;
            if (cam == null) return;

            var players = match.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var other = players[i];
                if (other == null || other == local || other.Object == null || !other.Object.IsValid) continue;
                if (!other.IsAlive || other.Team != local.Team) continue;

                Vector3 worldPos = other.transform.position + Vector3.up * 2.05f;
                Vector3 screen = cam.WorldToScreenPoint(worldPos);
                if (screen.z <= 0.5f) continue;

                float sx = screen.x;
                float sy = Screen.height - screen.y;
                if (sx < 0 || sx > Screen.width || sy < 0 || sy > Screen.height) continue;

                Color col = other.Team == TeamSide.CT ? CtColor : TColor;
                DrawRect(new Rect(sx - 44f, sy - 12f, 88f, 18f), new Color(0.05f, 0.07f, 0.10f, 0.65f));
                GUI.color = col;
                GUI.Label(new Rect(sx - 44f, sy - 13f, 88f, 20f), other.PlayerName.ToString(), _centerBoldStyle);
            }
            GUI.color = Color.white;
        }

        private void DrawLobbyOverlay(CSNetworkBootstrap boot)
        {
            float w = 460f;
            float h = 400f;
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            DrawRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0.04f, 0.05f, 0.07f, 0.55f));
            DrawRect(new Rect(x, y, w, h), new Color(0.08f, 0.10f, 0.14f, 0.94f));
            DrawRect(new Rect(x, y, w, 4f), new Color(0.95f, 0.72f, 0.18f, 1f));

            GUI.Label(new Rect(x, y + 14f, w, 36f), "CS 1.6 LOW-POLY  //  2v2 TDM", _titleStyle);
            GUI.Label(new Rect(x, y + 50f, w, 24f), "Max 4 Players  •  Auto Team Balance (CT vs T)", _centerBoldStyle);

            float ix = x + 28f;
            float iw = w - 56f;

            GUI.Label(new Rect(ix, y + 86f, iw, 20f), "Player Name:", _hudSmallStyle);
            _playerName = GUI.TextField(new Rect(ix, y + 108f, iw, 30f), _playerName, 15, _fieldStyle);

            GUI.Label(new Rect(ix, y + 146f, iw, 20f), "Room Name:", _hudSmallStyle);
            _roomName = GUI.TextField(new Rect(ix, y + 168f, iw, 30f), _roomName, 20, _fieldStyle);

            bool busy = boot != null && boot.IsConnecting;
            GUI.enabled = !busy && boot != null;
            float halfW = (iw - 12f) * 0.5f;

            if (GUI.Button(new Rect(ix, y + 214f, halfW, 44f), busy ? "CONNECTING..." : "HOST ROOM", _btnStyle))
            {
                boot.StartHost(_roomName, _playerName);
            }
            if (GUI.Button(new Rect(ix + halfW + 12f, y + 214f, halfW, 44f), busy ? "CONNECTING..." : "JOIN ROOM", _btnStyle))
            {
                boot.StartClient(_roomName, _playerName);
            }
            GUI.enabled = true;

            GUI.Label(new Rect(ix, y + 266f, iw, 24f), _statusMessage, _centerBoldStyle);

            DrawRect(new Rect(ix, y + 298f, iw, 84f), new Color(0.05f, 0.06f, 0.09f, 0.86f));
            GUI.Label(new Rect(ix + 10f, y + 304f, iw - 20f, 74f),
                "MOVE:    WASD  |  Space Jump  |  Ctrl Crouch  |  Shift Walk\n" +
                "WEAPONS: [1] USP  [2] MP5  [3] AK-47  [4] AWP  [5] KNIFE\n" +
                "COMBAT:  LMB Fire/Slash  |  RMB Scope/Stab  |  R Reload  |  TAB Board\n" +
                "TOOLS:   [F3] FPS/NetGraph  |  [F5] Host Practice Bot  |  ESC Cursor",
                _hudSmallStyle);
        }

        private void DrawMatchHeader(CSMatchManager match)
        {
            if (_cachedCtScore != match.CTScore) { _cachedCtScore = match.CTScore; _ctScoreStr = _cachedCtScore.ToString(); }
            if (_cachedTScore != match.TScore)   { _cachedTScore = match.TScore;   _tScoreStr = _cachedTScore.ToString(); }

            int remSec = match.Runner != null ? Mathf.CeilToInt(match.MatchTimer.RemainingTime(match.Runner) ?? 0f) : 0;
            remSec = Mathf.Max(0, remSec);
            if (_cachedTimerSec != remSec)
            {
                _cachedTimerSec = remSec;
                int m = remSec / 60;
                int s = remSec % 60;
                _timerStr = $"{m:00}:{s:00}";
            }

            float cx = Screen.width * 0.5f;
            DrawRect(new Rect(cx - 155f, 10f, 310f, 46f), PanelBg);
            DrawRect(new Rect(cx - 155f, 10f, 94f, 4f), CtColor);
            DrawRect(new Rect(cx + 61f, 10f, 94f, 4f), TColor);

            GUI.color = CtColor;
            GUI.Label(new Rect(cx - 150f, 16f, 88f, 34f), "CT  " + _ctScoreStr, _headerStyle);
            GUI.color = remSec <= 30 ? new Color(1f, 0.35f, 0.25f) : Color.white;
            GUI.Label(new Rect(cx - 52f, 16f, 104f, 34f), _timerStr, _headerStyle);
            GUI.color = TColor;
            GUI.Label(new Rect(cx + 62f, 16f, 88f, 34f), _tScoreStr + "  T", _headerStyle);
            GUI.color = Color.white;
        }

        private void DrawBottomHud(CSPlayerController local)
        {
            float h = Screen.height;
            float w = Screen.width;
            Color teamCol = local.Team == TeamSide.CT ? CtColor : TColor;

            // Bottom-Left: Team + HP + Health Bar + Spawn Protection Bar
            DrawRect(new Rect(18f, h - 90f, 236f, 72f), PanelBg);
            DrawRect(new Rect(18f, h - 90f, 6f, 72f), teamCol);

            if (_cachedHealth != local.Health)
            {
                _cachedHealth = local.Health;
                _healthStr = _cachedHealth.ToString();
            }

            GUI.color = teamCol;
            GUI.Label(new Rect(34f, h - 86f, 160f, 18f), local.Team == TeamSide.CT ? "COUNTER-TERRORIST" : "TERRORIST", _hudSmallStyle);

            float hpNorm = Mathf.Clamp01(local.Health / 100f);
            Color hpCol = local.Health <= 25
                ? Color.Lerp(new Color(1f, 0.18f, 0.16f), new Color(1f, 0.65f, 0.60f), Mathf.PingPong(Time.time * 5f, 1f))
                : (local.Health <= 50 ? new Color(1f, 0.68f, 0.20f) : new Color(0.96f, 0.86f, 0.32f));

            GUI.color = hpCol;
            GUI.Label(new Rect(34f, h - 68f, 120f, 34f), "HP " + _healthStr, _hudBigStyle);
            GUI.color = Color.white;

            // HP progress bar
            DrawRect(new Rect(34f, h - 30f, 206f, 6f), new Color(0.16f, 0.18f, 0.22f, 0.9f));
            DrawRect(new Rect(34f, h - 30f, 206f * hpNorm, 6f), hpCol);

            // Spawn Protection live countdown badge & bar above HP panel
            if (local.HasSpawnProtection)
            {
                float rem = local.SpawnProtectionRemaining;
                int tenths = Mathf.CeilToInt(rem * 10f);
                if (_cachedShieldTenths != tenths)
                {
                    _cachedShieldTenths = tenths;
                    _shieldStr = $"SPAWN SHIELD  {tenths * 0.1f:0.0}s";
                }
                float frac = Mathf.Clamp01(rem / Mathf.Max(0.1f, local.SpawnProtectionDuration));
                DrawRect(new Rect(18f, h - 118f, 236f, 24f), new Color(0.05f, 0.14f, 0.22f, 0.88f));
                DrawRect(new Rect(18f, h - 98f, 236f * frac, 4f), new Color(0.32f, 0.90f, 1f, 1f));
                GUI.color = new Color(0.45f, 0.95f, 1f);
                GUI.Label(new Rect(26f, h - 117f, 220f, 20f), _shieldStr, _hudSmallStyle);
                GUI.color = Color.white;
            }

            // Bottom-Right: Weapon + Ammo (or Melee) + Reload Bar + 5 Slots
            CSWeaponController wc = local.WeaponController;
            if (wc == null || wc.CurrentWeapon == null) return;

            DrawRect(new Rect(w - 384f, h - 106f, 366f, 88f), PanelBg);

            GUI.Label(new Rect(w - 370f, h - 102f, 160f, 20f), wc.CurrentWeapon.DisplayName, _hudSmallStyle);

            if (wc.CurrentWeapon.IsMelee)
            {
                GUI.color = new Color(0.85f, 0.92f, 1.0f);
                GUI.Label(new Rect(w - 370f, h - 82f, 340f, 36f), "MELEE", _hudBigStyle);
                GUI.color = new Color(0.75f, 0.80f, 0.86f);
                GUI.Label(new Rect(w - 220f, h - 74f, 190f, 22f), "LMB Slash  |  RMB Stab", _hudRightStyle);
                GUI.color = Color.white;
            }
            else
            {
                int mag = wc.CurrentMagAmmo;
                int res = wc.CurrentReserveAmmo;
                if (_cachedMag != mag || _cachedReserve != res)
                {
                    _cachedMag = mag;
                    _cachedReserve = res;
                    _ammoStr = $"{mag} / {res}";
                }

                if (wc.CurrentState == WeaponState.Reloading)
                {
                    float p = wc.ReloadProgress;
                    DrawRect(new Rect(w - 165f, h - 96f, 136f, 10f), new Color(0.2f, 0.2f, 0.22f, 0.9f));
                    DrawRect(new Rect(w - 165f, h - 96f, 136f * p, 10f), new Color(0.95f, 0.75f, 0.2f, 1f));
                }
                else if (mag == 0 && res > 0)
                {
                    GUI.color = new Color(1f, 0.30f, 0.25f);
                    GUI.Label(new Rect(w - 175f, h - 102f, 146f, 20f), "PRESS [R] RELOAD", _hudRightStyle);
                    GUI.color = Color.white;
                }

                bool lowAmmo = mag <= Mathf.Max(2, wc.CurrentWeapon.MagazineSize / 4);
                GUI.color = lowAmmo ? new Color(1f, 0.32f, 0.25f) : new Color(0.96f, 0.84f, 0.32f);
                GUI.Label(new Rect(w - 370f, h - 82f, 270f, 38f), _ammoStr, _hudBigStyle);
                GUI.color = Color.white;
            }

            for (int i = 0; i < 5; i++)
            {
                bool active = wc.CurrentSlot == i;
                Rect sr = new Rect(w - 372f + i * 70f, h - 40f, 66f, 18f);
                DrawRect(sr, active ? new Color(0.95f, 0.72f, 0.16f, 0.90f) : new Color(0.15f, 0.17f, 0.21f, 0.72f));
                GUI.color = active ? Color.black : new Color(0.75f, 0.78f, 0.82f);
                GUI.Label(sr, SlotLabels[i], _centerBoldStyle);
            }
            GUI.color = Color.white;
        }

        private void DrawDynamicCrosshair(CSPlayerController local)
        {
            CSWeaponController wc = local.WeaponController;
            if (wc == null || wc.IsScoped) return;

            float spreadDeg = wc.ComputeEffectiveSpreadDeg(wc.CurrentWeapon);
            float gap = Mathf.Clamp(5f + spreadDeg * 5.2f, 5f, 44f);
            float lineLen = 9f;
            float thick = 2f;

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            DrawRect(new Rect(cx - gap - lineLen, cy - thick * 0.5f, lineLen, thick), CrossColor);
            DrawRect(new Rect(cx + gap,           cy - thick * 0.5f, lineLen, thick), CrossColor);
            DrawRect(new Rect(cx - thick * 0.5f,  cy - gap - lineLen, thick, lineLen), CrossColor);
            DrawRect(new Rect(cx - thick * 0.5f,  cy + gap,           thick, lineLen), CrossColor);
        }

        private void DrawAWPScope()
        {
            float sw = Screen.width;
            float sh = Screen.height;
            float size = Mathf.Min(sw, sh);
            float ox = (sw - size) * 0.5f;
            float oy = (sh - size) * 0.5f;

            if (ox > 0f)
            {
                DrawRect(new Rect(0f, 0f, ox + 1f, sh), Color.black);
                DrawRect(new Rect(ox + size - 1f, 0f, ox + 2f, sh), Color.black);
            }
            if (oy > 0f)
            {
                DrawRect(new Rect(0f, 0f, sw, oy + 1f), Color.black);
                DrawRect(new Rect(0f, oy + size - 1f, sw, oy + 2f), Color.black);
            }

            GUI.DrawTexture(new Rect(ox, oy, size, size), _scopeTex, ScaleMode.StretchToFill);

            float cx = sw * 0.5f;
            float cy = sh * 0.5f;
            DrawRect(new Rect(ox, cy - 0.75f, size, 1.5f), Color.black);
            DrawRect(new Rect(cx - 0.75f, oy, 1.5f, size), Color.black);
            DrawRect(new Rect(cx - 2f, cy - 2f, 4f, 4f), new Color(0.95f, 0.15f, 0.12f, 0.9f));
        }

        private void DrawHitMarker()
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            Color c = _hitMarkerHeadshot ? new Color(1f, 0.22f, 0.18f, 0.95f) : new Color(1f, 1f, 1f, 0.9f);
            float d = 7f;
            DrawRect(new Rect(cx - d - 4f, cy - d - 4f, 6f, 2f), c);
            DrawRect(new Rect(cx + d - 2f, cy - d - 4f, 6f, 2f), c);
            DrawRect(new Rect(cx - d - 4f, cy + d + 2f, 6f, 2f), c);
            DrawRect(new Rect(cx + d - 2f, cy + d + 2f, 6f, 2f), c);

            if (_hitMarkerHeadshot)
            {
                GUI.color = new Color(1f, 0.25f, 0.20f);
                GUI.Label(new Rect(cx - 60f, cy + 26f, 120f, 22f), "HEADSHOT!", _centerBoldStyle);
                GUI.color = Color.white;
            }
        }

        private void DrawKillFeed()
        {
            float rightX = Screen.width - 14f;
            float y = 14f;
            float now = Time.time;

            for (int i = 0; i < _killFeed.Count; i++)
            {
                CachedKillFeedItem item = _killFeed[i];
                float alpha = Mathf.Clamp01(item.ExpireTime - now);

                float boxW = 350f;
                float x = rightX - boxW;
                DrawRect(new Rect(x, y, boxW, 24f), new Color(0.05f, 0.06f, 0.08f, 0.76f * alpha));

                // 3-segment colored row: [Killer (team color)] [Weapon/HS] [Victim (team color)]
                Color kCol = item.KillerColor; kCol.a = alpha;
                Color mCol = item.IsHeadshot ? new Color(1f, 0.30f, 0.24f, alpha) : new Color(0.92f, 0.88f, 0.72f, alpha);
                Color vCol = item.VictimColor; vCol.a = alpha;

                GUI.color = kCol;
                GUI.Label(new Rect(x + 6f, y + 1f, 112f, 22f), item.KillerText, _hudRightStyle);
                GUI.color = mCol;
                GUI.Label(new Rect(x + 120f, y + 1f, 112f, 22f), item.MiddleText, _centerBoldStyle);
                GUI.color = vCol;
                GUI.Label(new Rect(x + 234f, y + 1f, 110f, 22f), item.VictimText, _hudSmallStyle);

                y += 28f;
            }
            GUI.color = Color.white;
        }

        private void DrawRespawnOverlay(CSPlayerController local, CSMatchManager match)
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            float rem = local.Runner != null ? (local.RespawnTimer.RemainingTime(local.Runner) ?? 0f) : 0f;
            float dur = Mathf.Max(0.1f, local.RespawnDuration);
            float frac = Mathf.Clamp01(1f - rem / dur);

            int sec = Mathf.Max(0, Mathf.CeilToInt(rem));
            if (_cachedRespawnSec != sec)
            {
                _cachedRespawnSec = sec;
                _respawnStr = $"RESPAWNING IN {sec}s...";
            }

            string weaponName = "WEAPON";
            if (match != null && match.Weapons != null)
            {
                var w = match.Weapons.GetBySlot(local.LastKillerWeaponSlot);
                if (w != null) weaponName = w.DisplayName;
            }

            DrawRect(new Rect(cx - 210f, cy - 52f, 420f, 108f), new Color(0.10f, 0.04f, 0.04f, 0.88f));
            DrawRect(new Rect(cx - 210f, cy - 52f, 420f, 4f), new Color(0.95f, 0.25f, 0.20f, 1f));

            GUI.color = new Color(1f, 0.34f, 0.26f);
            GUI.Label(new Rect(cx - 210f, cy - 44f, 420f, 32f), local.LastDeathWasHeadshot ? "ELIMINATED  (HEADSHOT)" : "ELIMINATED", _titleStyle);
            GUI.color = new Color(0.90f, 0.90f, 0.92f);
            GUI.Label(new Rect(cx - 210f, cy - 12f, 420f, 22f), $"Killed by {local.LastKillerName}  [{weaponName}]", _centerBoldStyle);
            GUI.color = Color.white;
            GUI.Label(new Rect(cx - 210f, cy + 12f, 420f, 24f), _respawnStr, _centerBoldStyle);

            DrawRect(new Rect(cx - 170f, cy + 40f, 340f, 7f), new Color(0.22f, 0.14f, 0.14f, 0.9f));
            DrawRect(new Rect(cx - 170f, cy + 40f, 340f * frac, 7f), new Color(0.95f, 0.72f, 0.20f, 1f));
        }

        private void DrawScoreboard(CSMatchManager match)
        {
            float w = 740f;
            float h = 290f;
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            DrawRect(new Rect(x, y, w, h), new Color(0.05f, 0.07f, 0.10f, 0.94f));
            DrawRect(new Rect(x, y, w, 3f), new Color(0.95f, 0.72f, 0.18f, 1f));
            GUI.Label(new Rect(x, y + 10f, w, 28f), _scoreboardHeaderStr, _headerStyle);

            float colW = (w - 36f) * 0.5f;
            DrawTeamColumn(x + 12f, y + 48f, colW, "COUNTER-TERRORISTS", CtColor, _ctRows);
            DrawTeamColumn(x + 24f + colW, y + 48f, colW, "TERRORISTS", TColor, _tRows);
        }

        private void DrawTeamColumn(float x, float y, float w, string title, Color teamColor, List<ScoreboardRow> rows)
        {
            DrawRect(new Rect(x, y, w, 26f), new Color(teamColor.r * 0.35f, teamColor.g * 0.35f, teamColor.b * 0.35f, 0.9f));
            GUI.color = teamColor;
            GUI.Label(new Rect(x + 8f, y + 2f, w - 16f, 22f), title, _hudSmallStyle);

            // Column headers
            float hy = y + 28f;
            GUI.color = new Color(0.68f, 0.72f, 0.78f);
            GUI.Label(new Rect(x + 22f, hy, 145f, 20f), "PLAYER", _hudSmallStyle);
            GUI.Label(new Rect(x + w - 165f, hy, 35f, 20f), "K", _centerBoldStyle);
            GUI.Label(new Rect(x + w - 128f, hy, 35f, 20f), "D", _centerBoldStyle);
            GUI.Label(new Rect(x + w - 90f,  hy, 42f, 20f), "K/D", _centerBoldStyle);
            GUI.Label(new Rect(x + w - 45f,  hy, 40f, 20f), "MS", _centerBoldStyle);

            float ry = hy + 24f;
            for (int i = 0; i < rows.Count; i++)
            {
                ScoreboardRow r = rows[i];
                Color rowBg = r.IsLocal
                    ? new Color(0.24f, 0.22f, 0.12f, 0.88f)
                    : new Color(0.10f, 0.12f, 0.16f, 0.80f);
                DrawRect(new Rect(x, ry, w, 30f), rowBg);

                // Alive/Dead indicator dot
                DrawRect(new Rect(x + 7f, ry + 10f, 8f, 10f), r.IsAlive ? new Color(0.30f, 0.95f, 0.42f) : new Color(0.75f, 0.20f, 0.18f));

                GUI.color = r.IsLocal ? new Color(1f, 0.90f, 0.42f) : Color.white;
                GUI.Label(new Rect(x + 22f, ry + 4f, 145f, 22f), r.Name, _hudSmallStyle);
                GUI.Label(new Rect(x + w - 165f, ry + 4f, 35f, 22f), r.KillsStr, _centerBoldStyle);
                GUI.Label(new Rect(x + w - 128f, ry + 4f, 35f, 22f), r.DeathsStr, _centerBoldStyle);
                GUI.Label(new Rect(x + w - 90f,  ry + 4f, 42f, 22f), r.KdStr, _centerBoldStyle);
                GUI.Label(new Rect(x + w - 45f,  ry + 4f, 40f, 22f), r.PingStr, _centerBoldStyle);
                ry += 34f;
            }
            GUI.color = Color.white;
        }

        private void DrawMatchOverOverlay(CSMatchManager match, CSNetworkBootstrap boot)
        {
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                boot.SetCursorLock(false);
            }

            DrawScoreboard(match);

            float cx = Screen.width * 0.5f;
            float y = Screen.height * 0.5f - 208f;
            string winnerText = match.WinningTeam == TeamSide.CT
                ? "COUNTER-TERRORISTS WIN!"
                : (match.WinningTeam == TeamSide.T ? "TERRORISTS WIN!" : "MATCH DRAW!");

            DrawRect(new Rect(cx - 220f, y, 440f, 52f), PanelBg);
            GUI.color = match.WinningTeam == TeamSide.CT ? CtColor : (match.WinningTeam == TeamSide.T ? TColor : Color.white);
            GUI.Label(new Rect(cx - 220f, y + 6f, 440f, 40f), winnerText, _titleStyle);
            GUI.color = Color.white;

            if (GUI.Button(new Rect(cx - 95f, Screen.height * 0.5f + 160f, 190f, 42f), "PLAY AGAIN", _btnStyle))
            {
                match.RPC_RequestRematch();
                boot.SetCursorLock(true);
            }
        }

        private void DrawRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _whiteTex);
            GUI.color = prev;
        }

        private static Texture2D GenerateScopeMaskTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = size * 0.5f;
            float innerR = half * 0.88f;
            float outerR = half * 0.92f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.InverseLerp(innerR, outerR, dist);
                    pixels[y * size + x] = new Color(0f, 0f, 0f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }
    }
}
