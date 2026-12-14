using UnityEngine;

namespace CSLowPoly
{
    /// <summary>
    /// Dedicated Hurtbox collider (Head or Body) attached to player or practice bot model parts.
    /// Caches owner references in Awake so hitscan raycasts allocate zero garbage.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class CSHitbox : MonoBehaviour
    {
        [SerializeField] private HitZone _hitZone = HitZone.Body;
        [SerializeField] private CSPlayerController _owner;
        [SerializeField] private CSPracticeBot _botOwner;

        private Collider _cachedCollider;

        public HitZone Zone => _hitZone;
        public CSPlayerController Owner => _owner;
        public CSPracticeBot BotOwner => _botOwner;

        private void Awake()
        {
            _cachedCollider = GetComponent<Collider>();
            if (_owner == null)
            {
                _owner = GetComponentInParent<CSPlayerController>();
            }
            if (_botOwner == null)
            {
                _botOwner = GetComponentInParent<CSPracticeBot>();
            }
        }

        public void Configure(CSPlayerController owner, HitZone zone)
        {
            _owner = owner;
            _hitZone = zone;
        }

        public void ConfigureBot(CSPracticeBot bot, HitZone zone)
        {
            _botOwner = bot;
            _hitZone = zone;
        }

        public bool TryGetComponentInParentBot(out CSPracticeBot bot)
        {
            bot = _botOwner;
            return bot != null;
        }

        public void SetHitboxActive(bool active)
        {
            if (_cachedCollider == null) _cachedCollider = GetComponent<Collider>();
            if (_cachedCollider != null)
            {
                _cachedCollider.enabled = active;
            }
        }
    }
}
