using UnityEngine;

namespace CSLowPoly
{
    [CreateAssetMenu(fileName = "WeaponDatabase", menuName = "CSLowPoly/Weapon Database")]
    public class WeaponDatabaseSO : ScriptableObject
    {
        [SerializeField] private WeaponDataSO[] _weapons;

        public int Count => _weapons != null ? _weapons.Length : 0;

        public WeaponDataSO GetBySlot(int slot)
        {
            if (_weapons == null || _weapons.Length == 0) return null;
            int clamped = Mathf.Clamp(slot, 0, _weapons.Length - 1);
            return _weapons[clamped];
        }
    }
}
