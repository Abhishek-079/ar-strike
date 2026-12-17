using ArShooter.Combat;
using ArShooter.Detection;
using ArShooter.FX;
using ArShooter.Game;
using ArShooter.UI;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace ArShooter.Core
{
    /// <summary>
    /// Put this on one GameObject in a scene that has an AR Session and an XR Origin (Mobile AR).
    /// It creates and wires every game system at startup. The menu
    /// "AR Shooter > Set Up Everything" does the whole scene setup for you.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        [Tooltip("YOLOv8/YOLO11 ONNX exported at 640x640 (e.g. yolo11n.onnx).")]
        public ModelAsset personModel;
        public BackendType backend = BackendType.GPUCompute;
        public PerformanceGovernor.Mode frameRateMode = PerformanceGovernor.Mode.Auto;

        void Awake()
        {
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;

            // Build everything inactive, wire references, then activate, so each component's
            // Awake/OnEnable already sees its dependencies.
            var systems = new GameObject("GameSystems");
            systems.SetActive(false);
            systems.transform.SetParent(transform, false);

            var detector = systems.AddComponent<PersonDetector>();
            detector.modelAsset = personModel;
            detector.backend = backend;
            detector.cameraManager = FindFirstObjectByType<ARCameraManager>();
            if (detector.cameraManager == null && !Application.isEditor)
                Debug.LogError("[AR Shooter] No ARCameraManager in the scene. Run AR Shooter > Set Up Everything.");

            var perf = systems.AddComponent<PerformanceGovernor>();
            perf.detector = detector;
            perf.mode = frameRateMode;

            var resolver = systems.AddComponent<HitResolver>();
            resolver.detector = detector;

            var match = systems.AddComponent<MatchManager>();
            var targets = systems.AddComponent<LocalPracticeTargets>();
            targets.match = match;

            var weapon = systems.AddComponent<WeaponController>();
            weapon.hitResolver = resolver;
            weapon.hitSinkBehaviour = targets;

            match.weapon = weapon;
            match.targets = targets;

            systems.AddComponent<SfxPlayer>();

            var hud = systems.AddComponent<HudController>();
            hud.detector = detector;
            hud.hitResolver = resolver;
            hud.weapon = weapon;
            hud.match = match;
            hud.targets = targets;
            hud.performance = perf;

            systems.SetActive(true);
        }

        void OnDestroy() => GameEvents.Clear();
    }
}
