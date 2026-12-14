using UnityEngine;

/// <summary>
/// Quản lý va chạm của vũ khí (cây kiếm) và gửi RPC gây sát thương cho đối thủ khi chém trúng.
/// </summary>
public class WeaponManager : MonoBehaviour
{
    [SerializeField] private int damage = 10;

    private PlayerProperties owner;

    private void Awake()
    {
        owner = GetComponentInParent<PlayerProperties>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (owner == null)
        {
            owner = GetComponentInParent<PlayerProperties>();
        }

        // Chỉ máy sở hữu nhân vật đang chém mới gửi RPC sát thương để tránh trừ máu 2 lần
        if (owner == null || owner.Object == null || !owner.HasInputAuthority) return;

        if (other.CompareTag("Player"))
        {
            PlayerProperties opponentCombat = other.GetComponentInParent<PlayerProperties>();
            if (opponentCombat != null && opponentCombat != owner)
            {
                opponentCombat.RpcTakeDamage(damage);
                Debug.Log($"Sword hit opponent! Damage dealt: {damage}");
            }
        }
    }
}
