using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 카메라 심도(아웃포커스). 제품 사진처럼 가운데 키캡만 또렷하고 주변 키보드는 흐려져요.
    /// 화면을 1/4로 줄여 흐리게 만든 뒤, 깊이(카메라와의 거리)에 따라 원본과 섞어요. 가벼워서 폰에서도 괜찮아요.
    /// 블룸보다 먼저 붙여야 해요 (흐림 → 빛 번짐 순서).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class KeycapDof : MonoBehaviour
    {
        public float focus = 3.8f;   // 초점 거리 (카메라 → 가운데 키캡)
        public float sharp = 0.55f;  // 이만큼은 또렷하게
        public float range = 1.1f;   // 그 뒤로 이만큼 가면 완전히 흐림
        public float radial = 0.6f;  // 가장자리 흐림 세기
        Material mat;

        public static KeycapDof Attach(Camera cam)
        {
            var shader = Resources.Load<Shader>("KeycapDof");
            if (shader == null || !shader.isSupported || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth)) return null;
            cam.depthTextureMode |= DepthTextureMode.Depth;
            var d = cam.gameObject.AddComponent<KeycapDof>();
            d.mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return d;
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (mat == null) { Graphics.Blit(src, dst); return; }
            int w = Mathf.Max(8, src.width / 4), h = Mathf.Max(8, src.height / 4);
            var a = RenderTexture.GetTemporary(w, h, 0, src.format);
            var b = RenderTexture.GetTemporary(w, h, 0, src.format);
            a.filterMode = b.filterMode = FilterMode.Bilinear;
            Graphics.Blit(src, a);
            for (int k = 0; k < 2; k++) // 두 번 흐리게 (부드러운 보케 느낌)
            {
                mat.SetVector("_Step", new Vector4(1.4f / w, 0, 0, 0));
                Graphics.Blit(a, b, mat, 0);
                mat.SetVector("_Step", new Vector4(0, 1.4f / h, 0, 0));
                Graphics.Blit(b, a, mat, 0);
            }
            mat.SetTexture("_BlurTex", a);
            mat.SetFloat("_Focus", focus);
            mat.SetFloat("_Sharp", sharp);
            mat.SetFloat("_Range", range);
            mat.SetFloat("_Radial", radial);
            Graphics.Blit(src, dst, mat, 1);
            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(b);
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }
    }
}
