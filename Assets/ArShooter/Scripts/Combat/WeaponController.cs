using System;
using ArShooter.Core;
using UnityEngine;

namespace ArShooter.Combat
{
    [Serializable]
    public class WeaponProfile
    {
        public string name = "Rifle";
        public bool automatic = true;
        public float roundsPerSecond = 10f;
        public int magazineSize = 30;
        public float reloadSeconds = 1.8f;
        public int damage = 14;
        public float headshotMultiplier = 2f;
        [Tooltip("Crosshair bloom added per shot, in reference pixels (1080p).")]
        public float bloomPerShot = 6f;
        public float maxBloom = 40f;
    }

    /// <summary>Anything that turns a confirmed hit into damage: local practice targets now, the server later.</summary>
    public interface IHitSink
    {
        bool CanShoot { get; }
        void ApplyHit(ShotResult shot);
    }

    /// <summary>
    /// Fire, reload and weapon switching. Fire is driven by the on-screen buttons
    /// (hold for automatic weapons) or Space / R / Q in the Editor.
    /// </summary>
    public class WeaponController : MonoBehaviour
    {
        public HitResolver hitResolver;
        public MonoBehaviour hitSinkBehaviour; // must implement IHitSink
        public WeaponProfile[] weapons =
        {
            new WeaponProfile(),
            new WeaponProfile { name = "Pistol", automatic = false, roundsPerSecond = 5f, magazineSize = 12, reloadSeconds = 1.2f, damage = 25, bloomPerShot = 12f, maxBloom = 30f },
        };
        public float bloomRecoveryPerSecond = 80f;

        public WeaponProfile Current => weapons[weaponIndex];
        public int AmmoInMag => ammo[weaponIndex];
        public bool IsReloading => reloadEndsAt > 0f;
        public float ReloadProgress => IsReloading ? 1f - Mathf.Clamp01((reloadEndsAt - Time.time) / Current.reloadSeconds) : 0f;
        /// <summary>Current spread radius in reference pixels; the HUD draws the crosshair this wide.</summary>
        public float Bloom { get; private set; }

        IHitSink hitSink;
        int weaponIndex;
        int[] ammo;
        float nextShotAt;
        float reloadEndsAt;
        bool triggerHeld;
        bool triggerConsumed; // semi-auto: one shot per press

        void Awake()
        {
            hitSink = hitSinkBehaviour as IHitSink;
            ammo = new int[weapons.Length];
            for (int i = 0; i < weapons.Length; i++) ammo[i] = weapons[i].magazineSize;
        }

        void Start()
        {
            GameEvents.RaiseWeaponChanged(Current.name);
            GameEvents.RaiseAmmoChanged(AmmoInMag, Current.magazineSize);
        }

        public void SetTrigger(bool held)
        {
            if (held && !triggerHeld) triggerConsumed = false;
            triggerHeld = held;
        }

        public void Reload()
        {
            if (IsReloading || AmmoInMag == Current.magazineSize) return;
            reloadEndsAt = Time.time + Current.reloadSeconds;
            GameEvents.RaiseReloadStateChanged(true);
        }

        public void NextWeapon()
        {
            CancelReload();
            weaponIndex = (weaponIndex + 1) % weapons.Length;
            nextShotAt = Time.time + 0.25f; // small swap delay
            GameEvents.RaiseWeaponChanged(Current.name);
            GameEvents.RaiseAmmoChanged(AmmoInMag, Current.magazineSize);
        }

        public void RefillAll()
        {
            CancelReload();
            for (int i = 0; i < weapons.Length; i++) ammo[i] = weapons[i].magazineSize;
            GameEvents.RaiseAmmoChanged(AmmoInMag, Current.magazineSize);
        }

        void CancelReload()
        {
            if (!IsReloading) return;
            reloadEndsAt = 0f;
            GameEvents.RaiseReloadStateChanged(false);
        }

        void Update()
        {
            ReadEditorKeys();

            if (IsReloading && Time.time >= reloadEndsAt)
            {
                reloadEndsAt = 0f;
                ammo[weaponIndex] = Current.magazineSize;
                GameEvents.RaiseReloadStateChanged(false);
                GameEvents.RaiseAmmoChanged(AmmoInMag, Current.magazineSize);
            }

            Bloom = Mathf.MoveTowards(Bloom, 0f, bloomRecoveryPerSecond * Time.deltaTime);

            bool wantsShot = triggerHeld && (Current.automatic || !triggerConsumed);
            if (wantsShot && Time.time >= nextShotAt && !IsReloading && (hitSink == null || hitSink.CanShoot))
            {
                triggerConsumed = true;
                if (AmmoInMag <= 0)
                {
                    GameEvents.RaiseDryFire();
                    nextShotAt = Time.time + 0.3f;
                    Reload();
                }
                else
                {
                    Fire();
                }
            }
        }

        void Fire()
        {
            nextShotAt = Time.time + 1f / Current.roundsPerSecond;
            ammo[weaponIndex]--;
            GameEvents.RaiseAmmoChanged(AmmoInMag, Current.magazineSize);

            // Spread: random point inside the current bloom circle around screen centre.
            float pxScale = Screen.height / 1080f;
            Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 point = centre + UnityEngine.Random.insideUnitCircle * Bloom * pxScale;
            Bloom = Mathf.Min(Current.maxBloom, Bloom + Current.bloomPerShot);

            var shot = new ShotResult { screenPoint = point, trackId = -1 };
            if (hitResolver != null && hitResolver.TryHit(point, out int id, out bool head))
            {
                shot.hit = true;
                shot.trackId = id;
                shot.headshot = head;
                shot.damage = Mathf.RoundToInt(Current.damage * (head ? Current.headshotMultiplier : 1f));
            }

            GameEvents.RaiseShotFired(shot);
            if (shot.hit)
            {
                hitSink?.ApplyHit(shot);
                GameEvents.RaiseTargetHit(shot);
            }

            if (AmmoInMag == 0) Reload();
        }

        void ReadEditorKeys()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.spaceKey.wasPressedThisFrame) SetTrigger(true);
            if (kb.spaceKey.wasReleasedThisFrame) SetTrigger(false);
            if (kb.rKey.wasPressedThisFrame) Reload();
            if (kb.qKey.wasPressedThisFrame) NextWeapon();
#else
            if (Input.GetKeyDown(KeyCode.Space)) SetTrigger(true);
            if (Input.GetKeyUp(KeyCode.Space)) SetTrigger(false);
            if (Input.GetKeyDown(KeyCode.R)) Reload();
            if (Input.GetKeyDown(KeyCode.Q)) NextWeapon();
#endif
#endif
        }
    }
}
