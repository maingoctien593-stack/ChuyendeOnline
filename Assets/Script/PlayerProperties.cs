using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerProperties : NetworkBehaviour
{
    [Networked, OnChangedRender(nameof(OnInfoChanged))]
    public int health { get; set; } = 100;

    [Networked, OnChangedRender(nameof(OnInfoChanged))]
    public int mana { get; set; } = 100;

    [Networked, OnChangedRender(nameof(OnInfoChanged))]
    public int score { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnAnimationChanged))]
    public bool Slash { get; set; } = false;

    [Header("Vũ khí")]
    public GameObject weapon;
    private BoxCollider weaponCollider;

    [Header("Giao diện UI")]
    public Slider sliderHealth;
    public Slider sliderMana;
    public TextMeshProUGUI scoreText;

    private Animator anim;
    private PlayerHealth _playerHealth;

    public override void Spawned()
    {
        anim = GetComponentInChildren<Animator>();
        _playerHealth = GetComponentInChildren<PlayerHealth>();

        if (weapon == null)
        {
            WeaponManager wm = GetComponentInChildren<WeaponManager>();
            if (wm != null)
            {
                weapon = wm.gameObject;
            }
        }

        if (weapon != null)
        {
            weaponCollider = weapon.GetComponent<BoxCollider>();
            if (weaponCollider != null)
            {
                weaponCollider.enabled = false; // Mặc định tắt khi chưa chém
            }
        }

        // Ẩn CanvasScene (Score) của các Player không thuộc máy mình để không bị đè chữ
        if (scoreText != null && scoreText.canvas != null && !HasInputAuthority)
        {
            scoreText.canvas.gameObject.SetActive(false);
        }

        if (sliderHealth != null)
        {
            sliderHealth.minValue = 0;
            sliderHealth.maxValue = 100;
            sliderHealth.wholeNumbers = true;
        }

        if (sliderMana != null)
        {
            sliderMana.minValue = 0;
            sliderMana.maxValue = 100;
            sliderMana.wholeNumbers = true;
        }

        OnInfoChanged();
    }

    private void OnAnimationChanged()
    {
        if (anim != null && anim.isActiveAndEnabled)
        {
            anim.SetTrigger("Slash");
        }
    }

    private void OnInfoChanged()
    {
        if (sliderHealth != null) sliderHealth.value = health;
        if (sliderMana != null) sliderMana.value = mana;

        if (scoreText != null && Object != null && HasInputAuthority)
        {
            scoreText.text = score.ToString();
        }
    }

    private void Update()
    {
        if (Object == null || !Object.IsValid || !HasInputAuthority) return;

        if (Input.GetMouseButtonDown(0))
        {
            /* health -= 10;
            mana -= 10;
            score += 10; */

            if (Object.HasStateAuthority)
            {
                Slash = !Slash;
            }
            else
            {
                RPC_ToggleSlash();
            }

            SetWeaponCollider(true);
        }
        else if (Input.GetMouseButtonUp(0))
        {
            SetWeaponCollider(false);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_ToggleSlash()
    {
        Slash = !Slash;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RpcTakeDamage(int damage)
    {
        // Tránh nhận sát thương âm và kẹp máu tối thiểu ở mức 0
        if (damage <= 0) return;

        health = Mathf.Max(0, health - damage);
        if (_playerHealth != null)
        {
            _playerHealth.TakeDamage(damage);
        }

        Debug.Log("Player received damage. Health: " + health);

        if (health <= 0)
        {
            // Die(); // Xử lý khi máu về 0 (sẽ thêm sau nếu cần)
        }
    }

    private void SetWeaponCollider(bool active)
    {
        if (weapon == null) return;

        if (weaponCollider == null)
        {
            weaponCollider = weapon.GetComponent<BoxCollider>();
        }

        if (weaponCollider != null)
        {
            weaponCollider.enabled = active;
        }
    }
}
