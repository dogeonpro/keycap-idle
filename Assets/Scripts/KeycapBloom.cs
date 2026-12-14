using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 키캡 카메라에 붙는 빛 번짐(블룸) + 톤매핑.
    /// 화면을 점점 작게 줄이며 흐리게 만든 다음 다시 키워서 더하는 방식이라 가볍습니다.
    /// 성능이 낮은 폰에서는 꺼지고, 그때도 게임은 그대로 보입니다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class KeycapBloom : MonoBehaviour
    {
        public float threshold = 1.8f;   // 이 밝기보다 밝은 부분만 번짐
        public float knee = 0.4f;
        public float intensity = 0.55f;
        public float exposure = 1.0f;
        const int Levels = 6;

        Material mat;
        readonly RenderTexture[] chain = new RenderTexture[Levels];

        public static KeycapBloom Attach(Camera cam)
        {
            var shader = Resources.Load<Shader>("KeycapBloom");
            if (shader == null || !shader.isSupported) return null;
            var b = cam.gameObject.AddComponent<KeycapBloom>();
            b.mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return b;
        }

        /// <summary>HDR(밝기 1 넘는 빛) 화면을 쓸 수 있는 폰인지.</summary>
        public static bool DeviceCanBloom() =>
            SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR) && SystemInfo.systemMemorySize >= 2500;

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (mat == null) { Graphics.Blit(src, dst); return; }
            mat.SetFloat("_Threshold", threshold);
            mat.SetFloat("_Knee", knee);
            mat.SetFloat("_Intensity", intensity);
            mat.SetFloat("_Exposure", exposure);

            var fmt = src.format;
            int w = src.width / 2, h = src.height / 2;
            int n = 0;
            for (; n < Levels && w >= 8 && h >= 8; n++, w /= 2, h /= 2)
            {
                chain[n] = RenderTexture.GetTemporary(w, h, 0, fmt);
                chain[n].filterMode = FilterMode.Bilinear;
                Graphics.Blit(n == 0 ? src : chain[n - 1], chain[n], mat, n == 0 ? 0 : 1);
            }
            for (int i = n - 1; i > 0; i--) Graphics.Blit(chain[i], chain[i - 1], mat, 2); // 작은 것부터 위로 더함
            mat.SetTexture("_BloomTex", chain[0]);
            Graphics.Blit(src, dst, mat, 3);
            for (int i = 0; i < n; i++) { RenderTexture.ReleaseTemporary(chain[i]); chain[i] = null; }
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }
    }
}
