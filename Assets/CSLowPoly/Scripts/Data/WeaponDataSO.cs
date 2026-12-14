using UnityEngine;

namespace CSLowPoly
{
    [CreateAssetMenu(fileName = "WeaponData", menuName = "CSLowPoly/Weapon Data")]
    public class WeaponDataSO : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string _weaponId = "ak47";
        [SerializeField] private string _displayName = "AK-47";
        [SerializeField] private int _slotIndex = 2; // 0=USP, 1=MP5, 2=AK47, 3=AWP
        [SerializeField] private WeaponFireMode _fireMode = WeaponFireMode.FullAuto;
        [SerializeField] private GameObject _weaponModelPrefab;
        [SerializeField] private GameObject _fpArmsPrefab;
        [SerializeField] private Vector3 _fpArmsLocalOffset = Vector3.zero;
        [SerializeField] private int _secondaryMeleeDamage = 85;
        [SerializeField] private float _secondaryMeleeInterval = 0.85f;

        [Header("Damage & Ballistics")]
        [SerializeField] private int _baseDamage = 36;
        [SerializeField] private float _headshotMultiplier = 4.0f;
        [SerializeField] private float _limbMultiplier = 0.75f;
        [SerializeField] private float _maxRange = 120f;

        [Header("Rate & Magazine")]
        [SerializeField] private float _roundsPerMinute = 600f;
        [SerializeField] private int _magazineSize = 30;
        [SerializeField] private int _maxReserveAmmo = 90;
        [SerializeField] private float _reloadDuration = 2.4f;
        [SerializeField] private float _equipDuration = 0.45f;

        [Header("CS 1.6 Movement & Accuracy")]
        [SerializeField] private float _moveSpeedMultiplier = 0.88f;
        [SerializeField] private float _baseSpreadDeg = 0.25f;
        [SerializeField] private float _maxSpreadDeg = 5.5f;
        [SerializeField] private float _spreadPerShotDeg = 0.65f;
        [SerializeField] private float _spreadRecoveryPerSec = 6.0f;
        [SerializeField] private float _moveSpreadPenaltyDeg = 2.6f;
        [SerializeField] private float _jumpSpreadPenaltyDeg = 6.5f;
        [SerializeField] private float _crouchSpreadMultiplier = 0.55f;

        [Header("Recoil Pattern (X = Yaw Deg, Y = Pitch Up Deg)")]
        [SerializeField] private Vector2[] _recoilPattern = new Vector2[]
        {
            new Vector2(0.0f, 0.9f),
            new Vector2(-0.15f, 1.3f),
            new Vector2(0.20f, 1.7f),
            new Vector2(-0.35f, 2.0f),
            new Vector2(0.55f, 1.8f),
            new Vector2(0.85f, 1.2f),
            new Vector2(0.90f, 0.6f),
            new Vector2(-0.85f, 0.4f),
            new Vector2(-1.10f, 0.3f),
            new Vector2(0.65f, 0.3f),
        };
        [SerializeField] private float _cameraPunchPitch = 1.4f;
        [SerializeField] private float _visualKickBack = 0.045f;
        [SerializeField] private float _visualKickUpDeg = 4.5f;

        [Header("Sniper Scope")]
        [SerializeField] private bool _supportsScope;
        [SerializeField] private float _scopeFov1 = 30f;
        [SerializeField] private float _scopeFov2 = 13f;
        [SerializeField] private float _scopeSensitivityMultiplier = 0.42f;
        [SerializeField] private float _unscopedSpreadPenaltyDeg = 5.0f;
        [SerializeField] private bool _unscopeAfterShot = true;

        [Header("Viewmodel & World Transform")]
        [SerializeField] private Vector3 _viewmodelOffset = new Vector3(0.22f, -0.20f, 0.42f);
        [SerializeField] private Vector3 _viewmodelEuler = new Vector3(0f, 180f, 0f);
        [SerializeField] private Vector3 _worldModelOffset = new Vector3(0.04f, -0.04f, 0.16f);
        [SerializeField] private Vector3 _muzzleLocalOffset = new Vector3(0f, 0.03f, -0.58f);

        [Header("Audio Synthesis Profile")]
        [SerializeField] private float _audioBaseFreq = 135f;
        [SerializeField] private float _audioDecay = 0.16f;
        [SerializeField] private float _audioVolume = 0.65f;

        public string WeaponId => _weaponId;
        public string DisplayName => _displayName;
        public int SlotIndex => _slotIndex;
        public WeaponFireMode FireMode => _fireMode;
        public bool IsMelee => _fireMode == WeaponFireMode.Melee;
        public GameObject WeaponModelPrefab => _weaponModelPrefab;
        public GameObject FpArmsPrefab => _fpArmsPrefab;
        public Vector3 FpArmsLocalOffset => _fpArmsLocalOffset;
        public int SecondaryMeleeDamage => _secondaryMeleeDamage;
        public float SecondaryMeleeInterval => _secondaryMeleeInterval;
        public int BaseDamage => _baseDamage;
        public float HeadshotMultiplier => _headshotMultiplier;
        public float LimbMultiplier => _limbMultiplier;
        public float MaxRange => _maxRange;
        public float FireInterval => _roundsPerMinute > 0f ? 60f / _roundsPerMinute : 0.15f;
        public int MagazineSize => _magazineSize;
        public int MaxReserveAmmo => _maxReserveAmmo;
        public float ReloadDuration => _reloadDuration;
        public float EquipDuration => _equipDuration;
        public float MoveSpeedMultiplier => _moveSpeedMultiplier;
        public float BaseSpreadDeg => _baseSpreadDeg;
        public float MaxSpreadDeg => _maxSpreadDeg;
        public float SpreadPerShotDeg => _spreadPerShotDeg;
        public float SpreadRecoveryPerSec => _spreadRecoveryPerSec;
        public float MoveSpreadPenaltyDeg => _moveSpreadPenaltyDeg;
        public float JumpSpreadPenaltyDeg => _jumpSpreadPenaltyDeg;
        public float CrouchSpreadMultiplier => _crouchSpreadMultiplier;
        public float CameraPunchPitch => _cameraPunchPitch;
        public float VisualKickBack => _visualKickBack;
        public float VisualKickUpDeg => _visualKickUpDeg;
        public bool SupportsScope => _supportsScope;
        public float ScopeFov1 => _scopeFov1;
        public float ScopeFov2 => _scopeFov2;
        public float ScopeSensitivityMultiplier => _scopeSensitivityMultiplier;
        public float UnscopedSpreadPenaltyDeg => _unscopedSpreadPenaltyDeg;
        public bool UnscopeAfterShot => _unscopeAfterShot;
        public Vector3 ViewmodelOffset => _viewmodelOffset;
        public Vector3 ViewmodelEuler => _viewmodelEuler;
        public Vector3 WorldModelOffset => _worldModelOffset;
        public Vector3 MuzzleLocalOffset => _muzzleLocalOffset;
        public float AudioBaseFreq => _audioBaseFreq;
        public float AudioDecay => _audioDecay;
        public float AudioVolume => _audioVolume;

        public Vector2 GetRecoilKick(int shotIndex)
        {
            if (_recoilPattern == null || _recoilPattern.Length == 0)
            {
                return Vector2.zero;
            }
            int idx = shotIndex < 0 ? 0 : shotIndex % _recoilPattern.Length;
            return _recoilPattern[idx];
        }

        public int ComputeDamage(HitZone zone)
        {
            switch (zone)
            {
                case HitZone.Head:
                    return Mathf.RoundToInt(_baseDamage * _headshotMultiplier);
                case HitZone.Limb:
                    return Mathf.RoundToInt(_baseDamage * _limbMultiplier);
                default:
                    return _baseDamage;
            }
        }
    }
}
