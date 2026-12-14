using UnityEditor;

namespace KeycapIdle.EditorTools
{
    /// <summary>
    /// Assets/Resources/Icons 아래 아이템 그림(PNG)을 UI용으로 가져와요.
    /// 투명한 가장자리가 깔끔하게 보이도록 알파 처리, 밉맵 끄기, 최대 256px.
    /// </summary>
    public class IconImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Icons/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            ti.maxTextureSize = 256;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
