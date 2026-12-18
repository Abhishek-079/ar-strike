#if UNITY_EDITOR
using System;
using System.IO;
using ArShooter.Core;
using Unity.InferenceEngine;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;

namespace ArShooter.EditorTools
{
    /// <summary>
    /// Everything needed to turn a fresh checkout into a buildable AR project, without clicking
    /// around in the Editor. Used from the menu locally and from GitHub Actions (BuildAndroid).
    /// </summary>
    public static class ArShooterSetup
    {
        const string ModelsFolder = "Assets/ArShooter/Models";
        const string ScenePath = "Assets/ArShooter/Scenes/Main.unity";
        const string AppId = "com.arstrike.prototype";

        // ------------------------------------------------------------------ menu

        [MenuItem("AR Shooter/Set Up Everything", priority = 0)]
        public static void SetUpEverything()
        {
            ApplyPlayerSettings();
            ConfigureXrLoaders();
            CreateMainScene();
            Debug.Log("[AR Shooter] Ready. Open " + ScenePath + " and press Play (webcam) or build to a phone.");
        }

        [MenuItem("AR Shooter/Rebuild Main Scene", priority = 1)]
        public static void CreateMainSceneMenu() => CreateMainScene();

        // ------------------------------------------------------------------ CI entry point

        /// <summary>Called by game-ci/unity-builder (buildMethod). Reads -customBuildPath.</summary>
        public static void BuildAndroid()
        {
            try
            {
                SetUpEverything();
                AssetDatabase.SaveAssets();

                string path = GetArg("-customBuildPath") ?? "build/Android/ARStrike.apk";
                if (!path.EndsWith(".apk")) path = Path.Combine(path, "ARStrike.apk");
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                EditorUserBuildSettings.buildAppBundle = false;
                if (int.TryParse(GetArg("-androidVersionCode"), out int code) && code > 0)
                    PlayerSettings.Android.bundleVersionCode = code;

                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = path,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None
                });

                var s = report.summary;
                Debug.Log($"[AR Shooter] Build {s.result}: {s.outputPath} ({s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors)");
                EditorApplication.Exit(s.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static string GetArg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        // ------------------------------------------------------------------ steps

        public static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "AR Strike";
            PlayerSettings.productName = "AR Strike";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AppId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, AppId);

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            // Android: Unity 6.3 needs API 25+, and the stores need 64-bit IL2CPP builds.
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            // ARCore works with Vulkan and GLES3; GLES3 first is the most widely compatible.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[]
            {
                UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3,
                UnityEngine.Rendering.GraphicsDeviceType.Vulkan
            });

            // iOS: camera permission text is required or the app crashes / is rejected.
            PlayerSettings.iOS.cameraUsageDescription = "The camera is used to see and tag other players in the game.";
            PlayerSettings.iOS.targetOSVersionString = "15.0";
        }

        public static void ConfigureXrLoaders()
        {
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (perTarget == null)
            {
                Directory.CreateDirectory("Assets/XR");
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }

            AssignLoader(perTarget, BuildTargetGroup.Android, "UnityEngine.XR.ARCore.ARCoreLoader");
            AssignLoader(perTarget, BuildTargetGroup.iOS, "UnityEngine.XR.ARKit.ARKitLoader");
            EditorUtility.SetDirty(perTarget);
            AssetDatabase.SaveAssets();
        }

        static void AssignLoader(XRGeneralSettingsPerBuildTarget perTarget, BuildTargetGroup group, string loaderType)
        {
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

            var settings = perTarget.SettingsForBuildTarget(group);
            settings.InitManagerOnStart = true;
            if (!XRPackageMetadataStore.AssignLoader(perTarget.ManagerSettingsForBuildTarget(group), loaderType, group))
                Debug.LogWarning($"[AR Shooter] Could not assign {loaderType} for {group}. Tick it in Project Settings > XR Plug-in Management.");
        }

        public static void CreateMainScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // AR Session
            new GameObject("AR Session", typeof(ARSession));

            // XR Origin with an AR camera (no world tracking needed: the game works in screen space)
            var originGo = new GameObject("XR Origin", typeof(XROrigin));
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);
            var camGo = new GameObject("AR Camera", typeof(Camera), typeof(AudioListener), typeof(ARCameraManager), typeof(ARCameraBackground));
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(offset.transform, false);
            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            var origin = originGo.GetComponent<XROrigin>();
            origin.Camera = cam;
            origin.CameraFloorOffsetObject = offset;

            // Game
            var boot = new GameObject("AR Shooter").AddComponent<GameBootstrap>();
            var guids = AssetDatabase.FindAssets("t:ModelAsset", new[] { ModelsFolder });
            if (guids.Length > 0)
                boot.personModel = AssetDatabase.LoadAssetAtPath<ModelAsset>(AssetDatabase.GUIDToAssetPath(guids[0]));
            else
                Debug.LogWarning($"[AR Shooter] No model in {ModelsFolder}. Add yolo11n.onnx there and run this again.");

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
#endif
