using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 짧은 진동 (안드로이드). 누를 때 '톡', 강화 성공 '톡톡', 부서지면 '쿵'.
    /// Handheld.Vibrate()는 너무 길게(약 0.4초) 울려서, 안드로이드 진동기를 직접 불러 몇 밀리초만 울려요.
    /// 설정에서 끌 수 있어요 (Off).
    /// </summary>
    public static class Haptics
    {
        public static bool Off;

        public static void Tap() => Pulse(8, 60);
        public static void Success() => Pulse(28, 170);
        public static void Fail() => Pulse(14, 90);
        public static void Break() => Pulse(70, 255);

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static int sdk;
        static bool failed;

        static void Pulse(long ms, int amplitude)
        {
            if (Off || failed) return;
            try
            {
                if (vibrator == null)
                {
                    using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = up.GetStatic<AndroidJavaObject>("currentActivity"))
                        vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    using (var ver = new AndroidJavaClass("android.os.Build$VERSION"))
                        sdk = ver.GetStatic<int>("SDK_INT");
                    if (vibrator == null) { failed = true; return; }
                }
                if (sdk >= 26)
                {
                    using (var effect = new AndroidJavaClass("android.os.VibrationEffect"))
                    using (var oneShot = effect.CallStatic<AndroidJavaObject>("createOneShot", ms, amplitude))
                        vibrator.Call("vibrate", oneShot);
                }
                else vibrator.Call("vibrate", ms);
            }
            catch (System.Exception e)
            {
                failed = true; // 진동이 안 되는 기기: 다시 시도하지 않음
                Debug.LogWarning("[Haptics] " + e.Message);
            }
        }

        // 부르지는 않지만, 이 코드가 있어야 Unity가 앱에 '진동' 권한(VIBRATE)을 넣어 줘요.
        static void PermissionMarker() => Handheld.Vibrate();
#else
        static void Pulse(long ms, int amplitude) { }
#endif
    }
}
