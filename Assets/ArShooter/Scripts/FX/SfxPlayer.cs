using ArShooter.Core;
using UnityEngine;

namespace ArShooter.FX
{
    /// <summary>
    /// Plays game sounds from GameEvents. Any clip left empty is synthesised at startup, so the
    /// prototype has sound with zero assets. Drop real clips into the fields to replace them.
    /// </summary>
    public class SfxPlayer : MonoBehaviour
    {
        public AudioClip rifleShot, pistolShot, hitMarker, headshot, eliminated, reloadStart, reloadEnd, dryFire, countdownBeep, fightHorn;
        [Range(0f, 1f)] public float volume = 0.9f;
        public int voices = 8;

        AudioSource[] pool;
        int next;
        string currentWeapon = "Rifle";

        void Awake()
        {
            pool = new AudioSource[voices];
            for (int i = 0; i < voices; i++)
            {
                pool[i] = gameObject.AddComponent<AudioSource>();
                pool[i].playOnAwake = false;
                pool[i].spatialBlend = 0f;
            }

            if (rifleShot == null) rifleShot = ProceduralAudio.Gunshot("rifle", 0.22f, 55f, 0.9f);
            if (pistolShot == null) pistolShot = ProceduralAudio.Gunshot("pistol", 0.16f, 80f, 0.7f);
            if (hitMarker == null) hitMarker = ProceduralAudio.Tick("hit", 2600f, 0.05f);
            if (headshot == null) headshot = ProceduralAudio.Ding("headshot", 1760f, 0.25f);
            if (eliminated == null) eliminated = ProceduralAudio.Sweep("elim", 900f, 220f, 0.45f);
            if (reloadStart == null) reloadStart = ProceduralAudio.Clicks("reload_out", 2, 0.09f);
            if (reloadEnd == null) reloadEnd = ProceduralAudio.Clicks("reload_in", 1, 0.06f);
            if (dryFire == null) dryFire = ProceduralAudio.Clicks("dry", 1, 0.03f);
            if (countdownBeep == null) countdownBeep = ProceduralAudio.Tone("beep", 880f, 0.12f);
            if (fightHorn == null) fightHorn = ProceduralAudio.Sweep("fight", 300f, 600f, 0.35f);
        }

        void OnEnable()
        {
            GameEvents.ShotFired += OnShot;
            GameEvents.TargetHit += OnHit;
            GameEvents.TargetEliminated += OnEliminated;
            GameEvents.ReloadStateChanged += OnReload;
            GameEvents.DryFire += OnDry;
            GameEvents.WeaponChanged += OnWeapon;
            GameEvents.Banner += OnBanner;
        }

        void OnDisable()
        {
            GameEvents.ShotFired -= OnShot;
            GameEvents.TargetHit -= OnHit;
            GameEvents.TargetEliminated -= OnEliminated;
            GameEvents.ReloadStateChanged -= OnReload;
            GameEvents.DryFire -= OnDry;
            GameEvents.WeaponChanged -= OnWeapon;
            GameEvents.Banner -= OnBanner;
        }

        void Play(AudioClip clip, float vol = 1f, float pitchJitter = 0f)
        {
            if (clip == null) return;
            var src = pool[next];
            next = (next + 1) % pool.Length;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.PlayOneShot(clip, vol * volume);
        }

        void OnShot(ShotResult r) => Play(currentWeapon == "Pistol" ? pistolShot : rifleShot, 1f, 0.06f);
        void OnHit(ShotResult r) => Play(r.headshot ? headshot : hitMarker, r.headshot ? 0.8f : 0.7f);
        void OnEliminated(string _) => Play(eliminated);
        void OnReload(bool started) => Play(started ? reloadStart : reloadEnd, 0.8f);
        void OnDry() => Play(dryFire, 0.8f);
        void OnWeapon(string n) { currentWeapon = n; Play(reloadEnd, 0.6f); }

        void OnBanner(string text)
        {
            if (text == "FIGHT!") Play(fightHorn, 0.8f);
            else if (text.Length > 0 && char.IsDigit(text[text.Length - 1])) Play(countdownBeep, 0.7f);
        }
    }

    /// <summary>Tiny synthesiser for placeholder sounds.</summary>
    public static class ProceduralAudio
    {
        const int Rate = 44100;

        static AudioClip Make(string name, float seconds, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip Gunshot(string name, float len, float thumpHz, float gain)
        {
            var rng = new System.Random(name.GetHashCode());
            float lp = 0f;
            return Make(name, len, t =>
            {
                float noise = (float)(rng.NextDouble() * 2 - 1);
                lp += (noise - lp) * 0.35f;                              // darker crack
                float crack = lp * Mathf.Exp(-t * 28f);
                float thump = Mathf.Sin(2 * Mathf.PI * thumpHz * t) * Mathf.Exp(-t * 18f);
                float attack = Mathf.Clamp01(t * 2000f);
                return gain * attack * (crack * 1.2f + thump * 0.8f);
            });
        }

        public static AudioClip Tick(string name, float hz, float len) =>
            Make(name, len, t => Mathf.Sin(2 * Mathf.PI * hz * t) * Mathf.Exp(-t * 70f) * 0.6f);

        public static AudioClip Ding(string name, float hz, float len) =>
            Make(name, len, t => (Mathf.Sin(2 * Mathf.PI * hz * t) + 0.4f * Mathf.Sin(2 * Mathf.PI * hz * 2.01f * t)) * Mathf.Exp(-t * 12f) * 0.45f);

        public static AudioClip Tone(string name, float hz, float len) =>
            Make(name, len, t => Mathf.Sin(2 * Mathf.PI * hz * t) * Mathf.Clamp01((len - t) * 40f) * 0.4f);

        public static AudioClip Sweep(string name, float fromHz, float toHz, float len)
        {
            float phase = 0f;
            return Make(name, len, t =>
            {
                float hz = Mathf.Lerp(fromHz, toHz, t / len);
                phase += 2 * Mathf.PI * hz / Rate;
                float sq = Mathf.Sign(Mathf.Sin(phase)) * 0.3f + Mathf.Sin(phase) * 0.4f;
                return sq * Mathf.Clamp01((len - t) * 8f) * 0.5f;
            });
        }

        public static AudioClip Clicks(string name, int count, float len)
        {
            var rng = new System.Random(name.GetHashCode());
            float gap = len / count;
            return Make(name, len, t =>
            {
                float local = t % gap;
                return (float)(rng.NextDouble() * 2 - 1) * Mathf.Exp(-local * 300f) * 0.7f;
            });
        }
    }
}
