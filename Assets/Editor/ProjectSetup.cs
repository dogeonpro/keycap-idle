using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KeycapIdle.EditorTools
{
    /// <summary>에디터 전용: 프로젝트 기본 설정, 메인 씬 자동 열기, 세이브 초기화 메뉴.</summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        static ProjectSetup()
        {
            EditorApplication.delayCall += AutoOpenMainScene;
        }

        static void AutoOpenMainScene()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (SessionState.GetBool("KeycapIdle.SceneOpened", false)) return;
            SessionState.SetBool("KeycapIdle.SceneOpened", true);

            var active = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) && !active.isDirty && File.Exists(ScenePath))
                EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Keycap/프로젝트 설정 적용")]
        public static void Apply()
        {
            PlayerSettings.companyName = "dogeonpro";
            PlayerSettings.productName = "키캡키우기";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.dogeonpro.keycapidle");

            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory("Assets/Scenes");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                camGo.transform.position = new Vector3(0, 0, -10);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color32(28, 31, 58, 255);
                cam.orthographic = true;
                camGo.AddComponent<AudioListener>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[KeycapIdle] 프로젝트 설정 완료");
        }

        [MenuItem("Keycap/세이브 데이터 초기화")]
        public static void ResetSave()
        {
            PlayerPrefs.DeleteKey(KeycapIdle.KeycapGame.SaveKey);
            PlayerPrefs.Save();
            Debug.Log("[KeycapIdle] 세이브 데이터를 지웠어요. 다시 Play 하면 처음부터 시작합니다.");
        }
    }
}
