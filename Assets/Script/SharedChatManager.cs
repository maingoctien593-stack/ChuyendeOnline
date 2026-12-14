using System;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class SharedChatManager : SimulationBehaviour
{
    public static SharedChatManager Instance { get; private set; }

    /// <summary>
    /// True khi người chơi đang nhập chữ vào ô chat (có thể dùng để chặn di chuyển nhân vật).
    /// </summary>
    public static bool IsTyping => Instance != null && Instance.messageInput != null && Instance.messageInput.isFocused;

    [Header("Tham chiếu UI")]
    [SerializeField] private GameObject chatRoot;
    [SerializeField] private GameObject bodyContainer;
    [SerializeField] private UnityEngine.UI.ScrollRect scrollRect;
    [SerializeField] private Transform messageContent;
    [SerializeField] private TMP_InputField messageInput;
    [SerializeField] private UnityEngine.UI.Button sendButton;
    [SerializeField] private UnityEngine.UI.Button toggleButton;
    [SerializeField] private TextMeshProUGUI toggleButtonText;
    [SerializeField] private TextMeshProUGUI statusText;

    [Header("Cài đặt Chat")]
    [SerializeField] private TMP_FontAsset customFont;
    [SerializeField] private int maxMessages = 60;
    [SerializeField] private int maxCharacterCount = 200;
    [SerializeField] private float messageFontSize = 15f;
    [SerializeField] private KeyCode focusChatKey = KeyCode.Return;

    [Header("Màu sắc hiển thị")]
    [SerializeField] private string localSenderHex = "#38BDF8";
    [SerializeField] private string remoteSenderHex = "#FBBF24";
    [SerializeField] private string systemMessageHex = "#94A3B8";
    [SerializeField] private string timestampHex = "#64748B";

    private NetworkRunner _activeRunner;
    private readonly List<GameObject> _messageItems = new List<GameObject>();
    private readonly HashSet<PlayerRef> _knownPlayers = new HashSet<PlayerRef>();
    private bool _isConnected;
    private bool _isCollapsed;
    private float _nextRunnerScanTime;
    private bool _scrollToBottomNextFrame;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (sendButton != null)
        {
            sendButton.onClick.AddListener(SendCurrentMessage);
        }

        if (toggleButton != null)
        {
            toggleButton.onClick.AddListener(ToggleCollapse);
        }

        if (messageInput != null)
        {
            messageInput.characterLimit = maxCharacterCount;
            messageInput.onSubmit.AddListener(OnInputSubmit);
        }

        SetChatVisible(false);
    }

    private void OnDestroy()
    {
        if (sendButton != null)
        {
            sendButton.onClick.RemoveListener(SendCurrentMessage);
        }

        if (toggleButton != null)
        {
            toggleButton.onClick.RemoveListener(ToggleCollapse);
        }

        if (messageInput != null)
        {
            messageInput.onSubmit.RemoveListener(OnInputSubmit);
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        TrackNetworkSession();

        if (!_isConnected) return;

        if (_scrollToBottomNextFrame)
        {
            _scrollToBottomNextFrame = false;
            ForceScrollToBottom();
        }

        HandleKeyboardShortcuts();
    }

    private void TrackNetworkSession()
    {
        if (_activeRunner == null || !_activeRunner.IsRunning || _activeRunner.LocalPlayer == PlayerRef.None)
        {
            if (_isConnected)
            {
                OnSessionDisconnected();
            }

            if (Time.unscaledTime >= _nextRunnerScanTime)
            {
                _nextRunnerScanTime = Time.unscaledTime + 0.25f;
                _activeRunner = FindActiveRunner();

                if (_activeRunner != null)
                {
                    OnSessionConnected(_activeRunner);
                }
            }

            return;
        }

        SyncActivePlayers();
    }

    private NetworkRunner FindActiveRunner()
    {
        NetworkRunner[] runners = FindObjectsByType<NetworkRunner>(FindObjectsSortMode.None);
        for (int i = 0; i < runners.Length; i++)
        {
            NetworkRunner candidate = runners[i];
            if (candidate != null && candidate.IsRunning && candidate.LocalPlayer != PlayerRef.None)
            {
                return candidate;
            }
        }

        return null;
    }

    private void OnSessionConnected(NetworkRunner runner)
    {
        _isConnected = true;
        _knownPlayers.Clear();
        ClearMessages();

        foreach (PlayerRef player in runner.ActivePlayers)
        {
            _knownPlayers.Add(player);
        }

        SetChatVisible(true);
        UpdateStatusText();

        string localName = GetPlayerDisplayName(runner.LocalPlayer);
        AppendSystemMessage($"Đã kết nối Shared Room ({localName}).");
    }

    private void OnSessionDisconnected()
    {
        _isConnected = false;
        _activeRunner = null;
        _knownPlayers.Clear();
        SetChatVisible(false);
    }

    private void SyncActivePlayers()
    {
        if (_activeRunner == null) return;

        bool changed = false;
        HashSet<PlayerRef> currentPlayers = new HashSet<PlayerRef>();

        foreach (PlayerRef player in _activeRunner.ActivePlayers)
        {
            currentPlayers.Add(player);
            if (_knownPlayers.Add(player))
            {
                changed = true;
                if (player != _activeRunner.LocalPlayer)
                {
                    AppendSystemMessage($"{GetPlayerDisplayName(player)} đã vào phòng.");
                }
            }
        }

        List<PlayerRef> leftPlayers = null;
        foreach (PlayerRef known in _knownPlayers)
        {
            if (!currentPlayers.Contains(known))
            {
                if (leftPlayers == null) leftPlayers = new List<PlayerRef>();
                leftPlayers.Add(known);
            }
        }

        if (leftPlayers != null)
        {
            changed = true;
            for (int i = 0; i < leftPlayers.Count; i++)
            {
                PlayerRef left = leftPlayers[i];
                _knownPlayers.Remove(left);
                AppendSystemMessage($"{GetPlayerDisplayName(left)} đã rời phòng.");
            }
        }

        if (changed)
        {
            UpdateStatusText();
        }
    }

    private void HandleKeyboardShortcuts()
    {
        if (messageInput == null) return;

        if (messageInput.isFocused)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                messageInput.DeactivateInputField();
                if (EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
            }
            return;
        }

        if (Input.GetKeyDown(focusChatKey))
        {
            if (_isCollapsed)
            {
                ToggleCollapse();
            }

            messageInput.ActivateInputField();
            messageInput.Select();
        }
    }

    private void OnInputSubmit(string _)
    {
        SendCurrentMessage();
    }

    public void SendCurrentMessage()
    {
        if (!_isConnected || _activeRunner == null || !_activeRunner.IsRunning) return;
        if (messageInput == null) return;

        string rawText = messageInput.text;
        if (string.IsNullOrWhiteSpace(rawText))
        {
            messageInput.text = string.Empty;
            return;
        }

        string cleanText = rawText.Trim();
        if (cleanText.Length > maxCharacterCount)
        {
            cleanText = cleanText.Substring(0, maxCharacterCount);
        }

        PlayerRef localPlayer = _activeRunner.LocalPlayer;
        string senderName = GetPlayerDisplayName(localPlayer);

        RPC_SendChatMessage(_activeRunner, localPlayer, senderName, cleanText);

        messageInput.text = string.Empty;
        messageInput.ActivateInputField();
    }

    [Rpc(Channel = RpcChannel.Reliable)]
    public static void RPC_SendChatMessage(NetworkRunner runner, PlayerRef sender, string senderName, string message, RpcInfo info = default)
    {
        if (Instance == null) return;

        // Tránh lặp tin nhắn nếu chạy Multi-Peer trong cùng 1 Editor
        if (Instance._activeRunner != null && Instance._activeRunner != runner) return;

        Instance.ReceiveChatMessage(sender, senderName, message);
    }

    private void ReceiveChatMessage(PlayerRef sender, string senderName, string message)
    {
        bool isLocal = _activeRunner != null && sender == _activeRunner.LocalPlayer;
        string safeName = EscapeRichText(string.IsNullOrWhiteSpace(senderName) ? GetPlayerDisplayName(sender) : senderName);
        string safeMsg = EscapeRichText(message);
        string time = DateTime.Now.ToString("HH:mm");
        string nameColor = isLocal ? localSenderHex : remoteSenderHex;
        string displayLabel = isLocal ? $"Bạn ({safeName})" : safeName;

        string formatted = $"<color={timestampHex}>[{time}]</color> <color={nameColor}><b>{displayLabel}:</b></color> {safeMsg}";
        AppendMessageLine(formatted, Color.white);
    }

    private void AppendSystemMessage(string text)
    {
        string time = DateTime.Now.ToString("HH:mm");
        string formatted = $"<color={timestampHex}>[{time}]</color> <color={systemMessageHex}><i>{EscapeRichText(text)}</i></color>";
        AppendMessageLine(formatted, Color.white);
    }

    private void AppendMessageLine(string richText, Color baseColor)
    {
        if (messageContent == null) return;

        GameObject itemObj = new GameObject("ChatMessage", typeof(RectTransform));
        itemObj.transform.SetParent(messageContent, false);

        TextMeshProUGUI tmp = itemObj.AddComponent<TextMeshProUGUI>();
        tmp.text = richText;
        tmp.fontSize = messageFontSize;
        tmp.color = baseColor;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        tmp.richText = true;
        tmp.margin = new Vector4(4f, 2f, 4f, 2f);

        if (customFont != null)
        {
            tmp.font = customFont;
        }
        else if (TMP_Settings.defaultFontAsset != null)
        {
            tmp.font = TMP_Settings.defaultFontAsset;
        }

        _messageItems.Add(itemObj);

        while (_messageItems.Count > maxMessages)
        {
            GameObject oldest = _messageItems[0];
            _messageItems.RemoveAt(0);
            if (oldest != null)
            {
                Destroy(oldest);
            }
        }

        _scrollToBottomNextFrame = true;
    }

    private void ClearMessages()
    {
        for (int i = 0; i < _messageItems.Count; i++)
        {
            if (_messageItems[i] != null)
            {
                Destroy(_messageItems[i]);
            }
        }
        _messageItems.Clear();

        if (messageContent != null)
        {
            for (int i = messageContent.childCount - 1; i >= 0; i--)
            {
                Destroy(messageContent.GetChild(i).gameObject);
            }
        }
    }

    private void ForceScrollToBottom()
    {
        if (scrollRect == null) return;
        Canvas.ForceUpdateCanvases();
        scrollRect.verticalNormalizedPosition = 0f;
    }

    private void ToggleCollapse()
    {
        _isCollapsed = !_isCollapsed;

        if (bodyContainer != null)
        {
            bodyContainer.SetActive(!_isCollapsed);
        }

        if (toggleButtonText != null)
        {
            toggleButtonText.text = _isCollapsed ? "+" : "-";
        }
    }

    private void SetChatVisible(bool visible)
    {
        if (chatRoot != null)
        {
            chatRoot.SetActive(visible);
        }
    }

    private void UpdateStatusText()
    {
        if (statusText == null || _activeRunner == null) return;
        statusText.text = $"Online: {_knownPlayers.Count}";
    }

    private static string GetPlayerDisplayName(PlayerRef player)
    {
        return player == PlayerRef.None ? "Unknown" : $"Player {player.PlayerId}";
    }

    private static string EscapeRichText(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        return input.Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
