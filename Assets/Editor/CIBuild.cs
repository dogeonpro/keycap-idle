using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 안드로이드 빌드 (GitHub Actions 자동 빌드 + 메뉴에서 직접 빌드 둘 다 사용).
/// - 테스트용 APK: IL2CPP, ARM64 + ARMv7 (요즘 폰 + 예전 폰)
/// - 버전 코드는 GitHub Actions의 실행 번호(GITHUB_RUN_NUMBER)를 써서 빌드마다 1씩 올라감
/// GitHub Actions(game-ci)에서는 -customBuildPath 인자로 저장 위치를 넘겨줍니다.
/// </summary>
public static class CIBuild
{
    [MenuItem("Keycap/안드로이드 APK 빌드")]
    public static void BuildAndroidFromMenu()
    {
        string path = EditorUtility.SaveFilePanel("APK 저장 위치", "Builds", "KeycapIdle", "apk");
        if (!string.IsNullOrEmpty(path)) Build(path, false);
    }

    /// <summary>GitHub Actions에서 호출 (buildMethod: CIBuild.BuildAndroid).</summary>
    public static void BuildAndroid()
    {
        string path = Arg("-customBuildPath") ?? "build/Android/KeycapIdle.apk";
        if (!path.EndsWith(".apk") && !path.EndsWith(".aab")) path = Path.Combine(path, "KeycapIdle.apk");
        Build(path, true);
    }

    static void Build(string path, bool exitAfter)
    {
        bool aab = path.EndsWith(".aab");
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        EditorUserBuildSettings.buildAppBundle = aab;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;

        string run = Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER");
        if (int.TryParse(run, out int n))
        {
            PlayerSettings.Android.bundleVersionCode = n;
            PlayerSettings.bundleVersion = $"0.1.{n}";
        }

        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = path,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        var sum = report.summary;
        Debug.Log($"CIBUILD RESULT: {sum.result} errors={sum.totalErrors} size={sum.totalSize} path={path}");
        if (exitAfter) EditorApplication.Exit(sum.result == BuildResult.Succeeded ? 0 : 1);
    }

    static string Arg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
