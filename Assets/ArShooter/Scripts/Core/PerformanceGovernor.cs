using ArShooter.Detection;
using UnityEngine;

namespace ArShooter
{
    /// <summary>
    /// Holds 60 fps where the phone can, and steps down to a steady 30 fps where it can't
    /// (a locked 30 feels better than a jittery 45). Detection rate follows the frame rate
    /// so the model never starves the renderer.
    /// </summary>
    public class PerformanceGovernor : MonoBehaviour
    {
        public enum Mode { Auto, Fps60, Fps30 }

        public PersonDetector detector;
        public Mode mode = Mode.Auto;
        [Tooltip("In Auto, drop to 30 if the average stays under this for the window below.")]
        public float dropBelowFps = 52f;
        public float windowSeconds = 3f;

        public float SmoothedFps { get; private set; } = 60f;
        public int TargetFps { get; private set; } = 60;
        public string ModeLabel => mode == Mode.Auto ? $"AUTO ({TargetFps})" : mode == Mode.Fps60 ? "60" : "30";

        float lowSince = -1f;

        void Start()
        {
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Apply(mode == Mode.Fps30 ? 30 : 60);
        }

        public void CycleMode()
        {
            mode = (Mode)(((int)mode + 1) % 3);
            lowSince = -1f;
            Apply(mode == Mode.Fps30 ? 30 : 60);
        }

        void Apply(int fps)
        {
            TargetFps = fps;
            Application.targetFrameRate = fps;
            if (detector != null) detector.maxInferencesPerSecond = fps >= 60 ? 20f : 12f;
        }

        void Update()
        {
            float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            SmoothedFps = Mathf.Lerp(SmoothedFps, 1f / dt, 0.05f);

            if (mode != Mode.Auto || TargetFps != 60) return;
            if (SmoothedFps < dropBelowFps)
            {
                if (lowSince < 0f) lowSince = Time.unscaledTime;
                else if (Time.unscaledTime - lowSince > windowSeconds) Apply(30);
            }
            else lowSince = -1f;
        }
    }
}
