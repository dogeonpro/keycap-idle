using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 안드로이드 빌드 (GitHub Actions 자동 빌드 + 메뉴에서 직접 빌드 둘 다 사용).
/// - 테스트용 APK: IL2CPP, ARM64 전용 (요즘 폰)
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
        // ARM64만: 요즘 폰은 거의 전부 64비트이고, 구글 플레이도 64비트가 필수라서 충분해요.
        // (ARMv7을 같이 넣으면 IL2CPP 변환을 두 번 해서 빌드 시간이 거의 두 배가 됨)
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

        ApplyIcons();

        // 버전 이름: game-ci가 마지막 git 태그로 계산한 값 (예: 0.2.0). 아래에서 태그 빌드면 태그 이름으로 덮어씀
        string ver = Environment.GetEnvironmentVariable("VERSION");
        if (!string.IsNullOrEmpty(ver) && ver != "none") PlayerSettings.bundleVersion = ver;
        // 버전 코드(폰/구글 플레이가 '새 버전인지' 판단하는 숫자): 빌드할 때마다 반드시 커져야 함
        //   워크플로가 -buildNumber 로 GitHub 실행 번호를 넘겨줌 → 2000 + 실행 번호 (예: 11번째 실행 = 2011)
        //   (GITHUB_RUN_NUMBER 환경 변수는 game-ci의 도커 안으로 전달되지 않아서 인자로 받음)
        if (int.TryParse(Arg("-buildNumber"), out int run) && run > 0)
            PlayerSettings.Android.bundleVersionCode = 2000 + run;
        else if (int.TryParse(Environment.GetEnvironmentVariable("ANDROID_VERSION_CODE"), out int code) && code > 0)
            PlayerSettings.Android.bundleVersionCode = code;
        // 태그(v0.2.0 등)로 빌드하면 앱 버전 이름을 태그에 맞춤
        string gitRef = Environment.GetEnvironmentVariable("GITHUB_REF") ?? "";
        if (gitRef.StartsWith("refs/tags/v"))
            PlayerSettings.bundleVersion = gitRef.Substring("refs/tags/v".Length);

        ApplySigning();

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
        Debug.Log($"CIBUILD RESULT: {sum.result} errors={sum.totalErrors} size={sum.totalSize} version={PlayerSettings.bundleVersion} code={PlayerSettings.Android.bundleVersionCode} path={path}");
        if (exitAfter) EditorApplication.Exit(sum.result == BuildResult.Succeeded ? 0 : 1);
    }

    /// <summary>
    /// 앱 아이콘 적용. Assets/Icons/AppIcon.png (게임 속 3D 키캡을 찍은 그림) 하나로
    /// 기본 아이콘과 안드로이드 적응형 아이콘(배경=그림, 앞=투명, 단색=AppIconMono.png)을 채웁니다.
    /// 아이콘을 바꾸려면 AppIcon.png만 같은 이름으로 교체하면 돼요. (키캡은 가운데 2/3 안에 두기: 가장자리는 잘려요)
    /// </summary>
    public static void ApplyIcons()
    {
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/AppIcon.png");
        var front = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/AppIconForeground.png");
        if (icon == null) { Debug.LogWarning("CIBuild: Assets/Icons/AppIcon.png 없음 - 기본 아이콘 사용"); return; }

        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);

        // Unity 6.7부터 안드로이드는 적응형 아이콘만 씀 (예전 Legacy/Round 방식은 없어짐)
        if (front != null)
        {
            var android = NamedBuildTarget.Android;
            var kind = UnityEditor.Android.AndroidPlatformIconKind.Adaptive;
            var icons = PlayerSettings.GetPlatformIcons(android, kind);
            // 층: 배경(그림) / 앞(투명) / 단색(안드로이드 13+ 테마 아이콘용 흰 실루엣)
            var mono = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/AppIconMono.png");
            var layers = new[] { icon, front, mono ?? front };
            foreach (var i in icons) i.SetTextures(layers.Take(i.maxLayerCount).ToArray());
            PlayerSettings.SetPlatformIcons(android, kind, icons);
        }
    }

    /// <summary>
    /// 서명 키: 늘 같은 키로 서명해야 새 버전을 덮어서 설치할 수 있어요 (기록 유지).
    /// GitHub Secrets에 키가 있으면 game-ci가 키 파일을 프로젝트 폴더에 풀고
    /// -androidKeystoreName / -androidKeystorePass / -androidKeyaliasName / -androidKeyaliasPass 인자로 넘겨줘요.
    /// 키가 없으면(Secrets 비어 있음) 예전처럼 임시 디버그 키로 서명해요.
    /// </summary>
    static void ApplySigning()
    {
        string ks = Arg("-androidKeystoreName"), ksPass = Arg("-androidKeystorePass");
        string alias = Arg("-androidKeyaliasName"), aliasPass = Arg("-androidKeyaliasPass");
        bool ok = !string.IsNullOrEmpty(ks) && !ks.StartsWith("-") && File.Exists(ks)
                  && !string.IsNullOrEmpty(ksPass) && !ksPass.StartsWith("-")
                  && !string.IsNullOrEmpty(alias) && !alias.StartsWith("-");
        if (!ok)
        {
            PlayerSettings.Android.useCustomKeystore = false;
            Debug.LogWarning("CIBuild: 서명 키 없음 - 임시 디버그 키로 서명 (새 버전을 덮어서 설치할 수 없어요)");
            return;
        }
        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = Path.GetFullPath(ks);
        PlayerSettings.Android.keystorePass = ksPass;
        PlayerSettings.Android.keyaliasName = alias;
        PlayerSettings.Android.keyaliasPass = string.IsNullOrEmpty(aliasPass) || aliasPass.StartsWith("-") ? ksPass : aliasPass;
        Debug.Log($"CIBuild: 서명 키 사용 ({alias})");
    }

    static string Arg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
