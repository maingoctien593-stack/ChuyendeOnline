namespace CSLowPoly
{
    public enum TeamSide : byte
    {
        None = 0,
        CT = 1,
        T = 2
    }

    public enum HitZone : byte
    {
        Body = 0,
        Head = 1,
        Limb = 2
    }

    public enum WeaponFireMode : byte
    {
        SemiAuto = 0,
        FullAuto = 1,
        BoltAction = 2,
        Melee = 3
    }

    public enum WeaponState : byte
    {
        Idle = 0,
        Firing = 1,
        Reloading = 2,
        Equipping = 3
    }
}
