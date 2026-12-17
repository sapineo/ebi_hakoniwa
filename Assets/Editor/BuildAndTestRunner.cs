using System.IO;
using EbiHakoniwa.Presentation;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace EbiHakoniwa.Editor
{
    public static class BuildAndTestRunner
    {
        private const string MainScenePath = "Assets/Scenes/MainHakoniwa.unity";

        [MenuItem("EbiHakoniwa/Create Main Scene")]
        public static void CreateMainScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6.0f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.23f, 0.30f, 1f);
            camGo.AddComponent<AudioListener>();

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();

            var bootGo = new GameObject("GameBootstrap");
            bootGo.AddComponent<GameBootstrap>();

            EditorSceneManager.SaveScene(scene, MainScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainScenePath, true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log($"[BuildAndTestRunner] Saved {MainScenePath}");
        }

        [MenuItem("EbiHakoniwa/Build Windows x64")]
        public static void BuildWindows() => BuildWindowsPlayer("Builds/Windows", BuildOptions.Development);

        [MenuItem("EbiHakoniwa/Build Windows x64 Playtest")]
        public static void BuildWindowsPlaytest() => BuildWindowsPlayer("Builds/Playtest", BuildOptions.None, true);

        [MenuItem("EbiHakoniwa/Build Windows x64 Release")]
        public static void BuildWindowsRelease() => BuildWindowsPlayer("Builds/Release", BuildOptions.None);

        private static void BuildWindowsPlayer(string folder, BuildOptions options, bool capture = false)
        {
            CreateMainScene();
            Directory.CreateDirectory(folder);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = Path.Combine(folder, "EbiHakoniwa.exe"),
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = capture ? new[] { "EBI_CAPTURE" } : new string[0],
                options = options
            };
            bool timing = PlayerSettings.enableFrameTimingStats;
            BuildReport report;
            try
            {
                if (capture) PlayerSettings.enableFrameTimingStats = true;
                report = BuildPipeline.BuildPlayer(opts);
            }
            finally
            {
                if (capture) PlayerSettings.enableFrameTimingStats = timing;
            }
            if (report.summary.result == BuildResult.Succeeded)
                File.Copy("Assets/Resources/Fonts/OFL.txt", Path.Combine(folder, "DotGothic16-OFL.txt"), true);
            Debug.Log($"[BuildAndTestRunner] Windows build result: {report.summary.result}, errors: {report.summary.totalErrors}");
            if (report.summary.result != BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        [MenuItem("EbiHakoniwa/Build Android APK")]
        public static void BuildAndroidApk()
        {
            CreateMainScene();
            Directory.CreateDirectory("Builds/Android");

            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.ebihakoniwa.prototype");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel35;

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = "Builds/Android/EbiHakoniwa.apk",
                target = BuildTarget.Android,
                options = BuildOptions.Development
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"[BuildAndTestRunner] Android build result: {report.summary.result}, errors: {report.summary.totalErrors}");
            if (report.summary.result != BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }
    }
}
