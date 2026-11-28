using System;
using System.IO;
using Bvn.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Bvn.Editor
{
    public static class BvnBuildSettings
    {
        [MenuItem("BVN/Configure Build Settings")]
        public static void ApplyDefaults() => ApplyDefaults(null);

        public static void ApplyDefaults(BuildTarget? target)
        {
            PlayerSettings.companyName = "BVN-Unity";
            PlayerSettings.productName = "Bleach vs Naruto";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true)
            };

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.bvn.unityport");
            PlayerSettings.fullScreenMode = UnityEngine.FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;

            if (target == BuildTarget.Android || target == null)
            {
                try
                {
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.bvn.unityport");
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                    PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.X86_64;
                    PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
                }
                catch (Exception ex)
                {
                    if (target == BuildTarget.Android)
                        throw;
                    UnityEngine.Debug.LogWarning($"[BVN] Skipped Android PlayerSettings configuration: {ex.Message}");
                }
            }
        }

        public static void BuildLinux()
        {
            ApplyDefaults(BuildTarget.StandaloneLinux64);
            RunBuild(BuildTarget.StandaloneLinux64, "Builds/Linux/BleachVsNaruto.x86_64");
        }

        public static void BuildWindows()
        {
            ApplyDefaults(BuildTarget.StandaloneWindows64);
            RunBuild(BuildTarget.StandaloneWindows64, "Builds/Windows/BleachVsNaruto.exe");
        }

        public static void BuildAndroid()
        {
            ApplyDefaults(BuildTarget.Android);
            RunBuild(BuildTarget.Android, "Builds/Android/BleachVsNaruto.apk");
        }

        private static void RunBuild(BuildTarget target, string outPath)
        {
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = outPath,
                target = target,
                options = BuildOptions.None
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            if (rep.summary.result != BuildResult.Succeeded)
                throw new Exception($"Build failed for {target}: {rep.summary.result}");
        }
    }

    public sealed class BvnBuildPreprocessor : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            BvnBuildSettings.ApplyDefaults(report.summary.platform);
            var failures = BvnSelfTests.RunAll();
            if (failures.Count > 0)
                throw new BuildFailedException("BVN Core Self-Tests failed:\n" + string.Join("\n", failures));
            UnityEngine.Debug.Log("[BVN] Core Self-Tests PASSED (all assertions passed).");
        }
    }
}
