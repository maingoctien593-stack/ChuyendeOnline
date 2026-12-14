using UnityEngine;

namespace CSLowPoly
{
    [CreateAssetMenu(fileName = "MatchConfig", menuName = "CSLowPoly/Match Config")]
    public class MatchConfigSO : ScriptableObject
    {
        [Header("Room & Match Rules (2v2 TDM)")]
        [SerializeField] private int _maxPlayers = 4;
        [SerializeField] private int _scoreLimit = 20;
        [SerializeField] private float _matchDurationSeconds = 300f;
        [SerializeField] private float _respawnDelaySeconds = 3.0f;
        [SerializeField] private float _spawnProtectionSeconds = 2.0f;
        [SerializeField] private int _maxHealth = 100;

        [Header("CS 1.6 FPS Movement")]
        [SerializeField] private float _baseMoveSpeed = 6.4f;
        [SerializeField] private float _walkSpeedMultiplier = 0.56f;
        [SerializeField] private float _crouchSpeedMultiplier = 0.48f;
        [SerializeField] private float _groundAcceleration = 42f;
        [SerializeField] private float _groundFriction = 14f;
        [SerializeField] private float _airAcceleration = 12f;
        [SerializeField] private float _jumpVelocity = 5.6f;
        [SerializeField] private float _gravity = -17.5f;
        [SerializeField] private float _coyoteTimeSeconds = 0.10f;
        [SerializeField] private float _jumpBufferSeconds = 0.12f;

        [Header("Standing / Crouching Heights")]
        [SerializeField] private float _standHeight = 1.80f;
        [SerializeField] private float _crouchHeight = 1.18f;
        [SerializeField] private float _standEyeHeight = 1.62f;
        [SerializeField] private float _crouchEyeHeight = 1.02f;
        [SerializeField] private float _crouchLerpSpeed = 14f;

        public int MaxPlayers => _maxPlayers;
        public int ScoreLimit => _scoreLimit;
        public float MatchDurationSeconds => _matchDurationSeconds;
        public float RespawnDelaySeconds => _respawnDelaySeconds;
        public float SpawnProtectionSeconds => _spawnProtectionSeconds;
        public int MaxHealth => _maxHealth;
        public float BaseMoveSpeed => _baseMoveSpeed;
        public float WalkSpeedMultiplier => _walkSpeedMultiplier;
        public float CrouchSpeedMultiplier => _crouchSpeedMultiplier;
        public float GroundAcceleration => _groundAcceleration;
        public float GroundFriction => _groundFriction;
        public float AirAcceleration => _airAcceleration;
        public float JumpVelocity => _jumpVelocity;
        public float Gravity => _gravity;
        public float CoyoteTimeSeconds => _coyoteTimeSeconds;
        public float JumpBufferSeconds => _jumpBufferSeconds;
        public float StandHeight => _standHeight;
        public float CrouchHeight => _crouchHeight;
        public float StandEyeHeight => _standEyeHeight;
        public float CrouchEyeHeight => _crouchEyeHeight;
        public float CrouchLerpSpeed => _crouchLerpSpeed;
    }
}
