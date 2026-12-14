using Fusion;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Quản lý máu độc lập cho từng nhân vật khi hoạt động online (Photon Fusion 2).
/// Tự động tạo thanh máu World Space nếu nhân vật chưa có Slider được gán sẵn.
/// </summary>
public class PlayerHealth : NetworkBehaviour
{
    [Header("Cấu hình Máu")]
    [SerializeField] private int maxHealth = 100;

    [Networked, OnChangedRender(nameof(OnHealthChanged))]
    public int CurrentHealth { get; set; }

    [Header("Thanh máu (Tùy chọn gán sẵn hoặc tự tạo)")]
    [SerializeField] private Slider healthSlider;
    [SerializeField] private Image fillImage;
    [SerializeField] private bool autoCreateWorldHealthBar = true;
    [SerializeField] private Vector3 healthBarOffset = new Vector3(0f, 2.2f, 0f);
    [SerializeField] private Vector2 healthBarSize = new Vector2(1.6f, 0.22f);

    [Header("Màu thanh máu")]
    [SerializeField] private Color localPlayerColor = new Color(0.2f, 0.85f, 0.3f, 1f);
    [SerializeField] private Color remotePlayerColor = new Color(0.9f, 0.25f, 0.25f, 1f);

    public int MaxHealth => maxHealth;
    public PlayerRef OwnerPlayer => Object != null ? Object.InputAuthority : PlayerRef.None;

    private bool _isSpawned;

    public override void Spawned()
    {
        _isSpawned = true;

        if (Object.HasStateAuthority)
        {
            CurrentHealth = maxHealth;
        }

        EnsureHealthBar();
        ApplyHealthBarColor();
        UpdateHealthUI();

        PlayerHealthManager manager = PlayerHealthManager.GetOrCreate();
        manager.RegisterPlayer(this);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;

        if (PlayerHealthManager.Instance != null)
        {
            PlayerHealthManager.Instance.UnregisterPlayer(this);
        }
    }

    public void TakeDamage(int amount)
    {
        if (!_isSpawned || Object == null || !Object.IsValid || amount <= 0) return;

        if (Object.HasStateAuthority)
        {
            ApplyHealthDelta(-amount);
        }
        else
        {
            RPC_ApplyHealthDelta(-amount);
        }
    }

    public void Heal(int amount)
    {
        if (!_isSpawned || Object == null || !Object.IsValid || amount <= 0) return;

        if (Object.HasStateAuthority)
        {
            ApplyHealthDelta(amount);
        }
        else
        {
            RPC_ApplyHealthDelta(amount);
        }
    }

    public void ResetHealth()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;

        if (Object.HasStateAuthority)
        {
            CurrentHealth = maxHealth;
        }
        else
        {
            RPC_ResetHealth();
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_ApplyHealthDelta(int delta)
    {
        ApplyHealthDelta(delta);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_ResetHealth()
    {
        CurrentHealth = maxHealth;
    }

    private void ApplyHealthDelta(int delta)
    {
        CurrentHealth = Mathf.Clamp(CurrentHealth + delta, 0, maxHealth);
    }

    private void OnHealthChanged()
    {
        UpdateHealthUI();

        if (PlayerHealthManager.Instance != null)
        {
            PlayerHealthManager.Instance.NotifyHealthChanged(this);
        }
    }

    private void UpdateHealthUI()
    {
        if (healthSlider == null) return;

        healthSlider.minValue = 0;
        healthSlider.maxValue = maxHealth;
        healthSlider.wholeNumbers = true;
        healthSlider.value = CurrentHealth;
    }

    private void EnsureHealthBar()
    {
        if (healthSlider != null || !autoCreateWorldHealthBar) return;

        CreateDefaultWorldHealthBar();
    }

    private void CreateDefaultWorldHealthBar()
    {
        GameObject canvasObj = new GameObject("WorldHealthBar_Canvas");
        canvasObj.transform.SetParent(transform, false);
        canvasObj.transform.localPosition = healthBarOffset;

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = canvas.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(160f, 22f);
        canvasRect.localScale = new Vector3(
            healthBarSize.x / 160f,
            healthBarSize.y / 22f,
            1f
        );

        canvasObj.AddComponent<CanvasScaler>();
        canvasObj.AddComponent<UIBillboarding>();

        // Slider root
        GameObject sliderObj = new GameObject("HealthSlider");
        sliderObj.transform.SetParent(canvasObj.transform, false);
        RectTransform sliderRect = sliderObj.AddComponent<RectTransform>();
        sliderRect.anchorMin = Vector2.zero;
        sliderRect.anchorMax = Vector2.one;
        sliderRect.offsetMin = Vector2.zero;
        sliderRect.offsetMax = Vector2.zero;

        Slider slider = sliderObj.AddComponent<Slider>();
        slider.interactable = false;
        slider.transition = Selectable.Transition.None;

        // Background
        GameObject bgObj = new GameObject("Background");
        bgObj.transform.SetParent(sliderObj.transform, false);
        RectTransform bgRect = bgObj.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        Image bgImage = bgObj.AddComponent<Image>();
        bgImage.color = new Color(0.1f, 0.1f, 0.1f, 0.8f);

        // Fill Area
        GameObject fillAreaObj = new GameObject("Fill Area");
        fillAreaObj.transform.SetParent(sliderObj.transform, false);
        RectTransform fillAreaRect = fillAreaObj.AddComponent<RectTransform>();
        fillAreaRect.anchorMin = Vector2.zero;
        fillAreaRect.anchorMax = Vector2.one;
        fillAreaRect.offsetMin = new Vector2(2f, 2f);
        fillAreaRect.offsetMax = new Vector2(-2f, -2f);

        // Fill
        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(fillAreaObj.transform, false);
        RectTransform fillRect = fillObj.AddComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        Image fill = fillObj.AddComponent<Image>();
        fill.color = localPlayerColor;

        slider.fillRect = fillRect;
        slider.targetGraphic = fill;

        healthSlider = slider;
        fillImage = fill;
    }

    private void ApplyHealthBarColor()
    {
        if (fillImage == null && healthSlider != null && healthSlider.fillRect != null)
        {
            fillImage = healthSlider.fillRect.GetComponent<Image>();
        }

        if (fillImage == null || Object == null) return;

        fillImage.color = Object.HasInputAuthority ? localPlayerColor : remotePlayerColor;
    }
}
