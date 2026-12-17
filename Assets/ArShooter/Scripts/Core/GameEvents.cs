using System;
using UnityEngine;

namespace ArShooter.Core
{
    public struct ShotResult
    {
        public bool hit;
        public bool headshot;
        public int trackId;       // which detected person was hit (local id on this phone)
        public int damage;
        public Vector2 screenPoint;
    }

    /// <summary>
    /// One place for gameplay events so UI, FX, audio and (later) networking can listen
    /// without knowing about each other. Clear() is called when a scene unloads.
    /// </summary>
    public static class GameEvents
    {
        public static event Action<ShotResult> ShotFired;
        public static event Action<ShotResult> TargetHit;
        public static event Action<string> TargetEliminated;     // display name
        public static event Action<int, int> AmmoChanged;         // inMag, magSize
        public static event Action<bool> ReloadStateChanged;      // reloading?
        public static event Action DryFire;
        public static event Action<string> WeaponChanged;
        public static event Action<float, float> LocalHealthChanged; // hp, max
        public static event Action<string> Banner;                // big centre text

        public static void RaiseShotFired(ShotResult r) => ShotFired?.Invoke(r);
        public static void RaiseTargetHit(ShotResult r) => TargetHit?.Invoke(r);
        public static void RaiseTargetEliminated(string name) => TargetEliminated?.Invoke(name);
        public static void RaiseAmmoChanged(int inMag, int size) => AmmoChanged?.Invoke(inMag, size);
        public static void RaiseReloadStateChanged(bool r) => ReloadStateChanged?.Invoke(r);
        public static void RaiseDryFire() => DryFire?.Invoke();
        public static void RaiseWeaponChanged(string n) => WeaponChanged?.Invoke(n);
        public static void RaiseLocalHealthChanged(float hp, float max) => LocalHealthChanged?.Invoke(hp, max);
        public static void RaiseBanner(string text) => Banner?.Invoke(text);

        public static void Clear()
        {
            ShotFired = null; TargetHit = null; TargetEliminated = null; AmmoChanged = null;
            ReloadStateChanged = null; DryFire = null; WeaponChanged = null;
            LocalHealthChanged = null; Banner = null;
        }
    }
}
