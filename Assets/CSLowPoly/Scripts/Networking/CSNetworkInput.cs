using Fusion;
using UnityEngine;

namespace CSLowPoly
{
    public enum CSInputButton
    {
        Jump = 0,
        Crouch = 1,
        Walk = 2,
        Fire = 3,
        Reload = 4,
        Scope = 5,
        Weapon1 = 6,
        Weapon2 = 7,
        Weapon3 = 8,
        Weapon4 = 9,
        Weapon5 = 10,
        NextWeapon = 11,
        PrevWeapon = 12
    }

    public struct CSNetworkInput : INetworkInput
    {
        public Vector2 MoveDirection;
        public float Yaw;
        public float Pitch;
        public NetworkButtons Buttons;
    }
}
