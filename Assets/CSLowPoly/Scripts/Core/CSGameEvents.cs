using System;
using UnityEngine;

namespace CSLowPoly
{
    public struct KillFeedEntry
    {
        public string KillerName;
        public TeamSide KillerTeam;
        public string VictimName;
        public TeamSide VictimTeam;
        public string WeaponName;
        public bool IsHeadshot;
        public float ExpireTime;
    }

    public struct HitConfirmData
    {
        public bool IsHeadshot;
        public bool IsKill;
        public int Damage;
    }

    /// <summary>
    /// Decoupled event hub for HUD, Audio, and VFX without tight coupling to NetworkBehaviours.
    /// </summary>
    public static class CSGameEvents
    {
        public static event Action<KillFeedEntry> OnKillFeedAdded;
        public static event Action<HitConfirmData> OnLocalHitConfirmed;
        public static event Action<float> OnLocalDamageTaken;
        public static event Action<string> OnConnectionStatusChanged;

        public static void RaiseKillFeed(KillFeedEntry entry) => OnKillFeedAdded?.Invoke(entry);
        public static void RaiseLocalHit(HitConfirmData data) => OnLocalHitConfirmed?.Invoke(data);
        public static void RaiseLocalDamageTaken(float normalizedAmount) => OnLocalDamageTaken?.Invoke(normalizedAmount);
        public static void RaiseConnectionStatus(string status) => OnConnectionStatusChanged?.Invoke(status);
    }
}
