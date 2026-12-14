using System;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GameObject riêng để lưu trữ và theo dõi máu của 2 nhân vật được khởi tạo riêng biệt khi chơi online.
/// </summary>
public class PlayerHealthManager : MonoBehaviour
{
    public static PlayerHealthManager Instance { get; private set; }

    [Header("UI HUD tùy chọn cho 2 nhân vật (có thể để trống)")]
    [SerializeField] private Slider player1HealthSlider;
    [SerializeField] private TextMeshProUGUI player1HealthText;
    [SerializeField] private Slider player2HealthSlider;
    [SerializeField] private TextMeshProUGUI player2HealthText;

    private readonly Dictionary<int, PlayerHealth> _healthByKey = new Dictionary<int, PlayerHealth>();
    private readonly List<PlayerHealth> _orderedPlayers = new List<PlayerHealth>();

    public IReadOnlyList<PlayerHealth> OrderedPlayers => _orderedPlayers;
    public PlayerHealth Player1Health => _orderedPlayers.Count > 0 ? _orderedPlayers[0] : null;
    public PlayerHealth Player2Health => _orderedPlayers.Count > 1 ? _orderedPlayers[1] : null;

    public event Action<PlayerHealth> OnPlayerRegistered;
    public event Action<PlayerHealth> OnPlayerUnregistered;
    public event Action<PlayerHealth> OnAnyPlayerHealthChanged;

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
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// Lấy instance hiện có trong Scene hoặc tự động tạo GameObject PlayerHealthManager nếu chưa có.
    /// </summary>
    public static PlayerHealthManager GetOrCreate()
    {
        if (Instance != null) return Instance;

        PlayerHealthManager existing = FindAnyObjectByType<PlayerHealthManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("PlayerHealthManager");
        return go.AddComponent<PlayerHealthManager>();
    }

    public void RegisterPlayer(PlayerHealth playerHealth)
    {
        if (playerHealth == null) return;

        int key = GetPlayerKey(playerHealth);
        _healthByKey[key] = playerHealth;

        RebuildOrderedList();
        RefreshHudUI();
        OnPlayerRegistered?.Invoke(playerHealth);
    }

    public void UnregisterPlayer(PlayerHealth playerHealth)
    {
        if (playerHealth == null) return;

        int key = GetPlayerKey(playerHealth);
        if (_healthByKey.Remove(key))
        {
            RebuildOrderedList();
            RefreshHudUI();
            OnPlayerUnregistered?.Invoke(playerHealth);
        }
    }

    public void NotifyHealthChanged(PlayerHealth playerHealth)
    {
        RefreshHudUI();
        OnAnyPlayerHealthChanged?.Invoke(playerHealth);
    }

    public PlayerHealth GetHealthByPlayer(PlayerRef player)
    {
        if (player == PlayerRef.None) return null;
        return _healthByKey.TryGetValue(player.PlayerId, out PlayerHealth health) ? health : null;
    }

    public int GetHealthValueBySlot(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _orderedPlayers.Count || _orderedPlayers[slotIndex] == null)
        {
            return 0;
        }

        return _orderedPlayers[slotIndex].CurrentHealth;
    }

    private void RebuildOrderedList()
    {
        _orderedPlayers.Clear();
        _orderedPlayers.AddRange(
            _healthByKey
                .OrderBy(kvp => kvp.Key)
                .Select(kvp => kvp.Value)
                .Where(p => p != null)
        );
    }

    private int GetPlayerKey(PlayerHealth playerHealth)
    {
        if (playerHealth.OwnerPlayer != PlayerRef.None)
        {
            return playerHealth.OwnerPlayer.PlayerId;
        }

        if (playerHealth.Object != null)
        {
            return (int)playerHealth.Object.Id.Raw;
        }

        return playerHealth.GetInstanceID();
    }

    private void RefreshHudUI()
    {
        UpdateSlotUI(Player1Health, player1HealthSlider, player1HealthText, "P1");
        UpdateSlotUI(Player2Health, player2HealthSlider, player2HealthText, "P2");
    }

    private static void UpdateSlotUI(PlayerHealth player, Slider slider, TextMeshProUGUI label, string prefix)
    {
        if (player == null)
        {
            if (slider != null) slider.value = 0;
            if (label != null) label.text = $"{prefix}: --";
            return;
        }

        if (slider != null)
        {
            slider.minValue = 0;
            slider.maxValue = player.MaxHealth;
            slider.wholeNumbers = true;
            slider.value = player.CurrentHealth;
        }

        if (label != null)
        {
            string idText = player.OwnerPlayer != PlayerRef.None
                ? $"Player {player.OwnerPlayer.PlayerId}"
                : prefix;
            label.text = $"{idText}: {player.CurrentHealth}/{player.MaxHealth}";
        }
    }
}
