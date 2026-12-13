using UnityEngine;
using UnityEngine.UI;

namespace KeycapIdle
{
    /// <summary>키캡 한 개의 그림 (옆면 + 윗면 + 광택 + 글자).</summary>
    public class KeycapView : MonoBehaviour
    {
        public Image Side, Top, Shine;
        public Text NameText, LvText;

        public RectTransform Rect => (RectTransform)transform;

        public static KeycapView Create(Transform parent, int nameSize, int lvSize, float cornerScale = 1f)
        {
            var rt = UI.Rect("Keycap", parent);
            var v = rt.gameObject.AddComponent<KeycapView>();

            v.Side = UI.Img(rt, Color.gray, true, cornerScale);
            UI.Stretch(v.Side.rectTransform);

            v.Top = UI.Img(rt, Color.white, true, 0.9f * cornerScale);
            UI.Anchors(v.Top.rectTransform, 0.09f, 0.2f, 0.91f, 0.95f);

            v.Shine = UI.Img(v.Top.transform, new Color(1, 1, 1, 0.3f), true, 0.4f * cornerScale);
            UI.Anchors(v.Shine.rectTransform, 0.12f, 0.8f, 0.88f, 0.9f);

            v.NameText = UI.Label(v.Top.transform, "", nameSize, Color.black);
            UI.Anchors(v.NameText.rectTransform, 0.04f, 0.1f, 0.96f, 0.78f);
            UI.BestFit(v.NameText, 12);

            v.LvText = UI.Label(rt, "", lvSize, Color.white);
            UI.Anchors(v.LvText.rectTransform, 0f, 0f, 1f, 0.2f);
            UI.BestFit(v.LvText, 10);

            foreach (var g in rt.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            return v;
        }

        /// <summary>강화 단계(+0~+20)로 표시.</summary>
        public void Set(int level)
        {
            Apply(KeycapData.Tier(level));
            LvText.text = "+" + level;
        }

        /// <summary>도감용: 외형 단계로 표시.</summary>
        public void SetTier(int tierIndex)
        {
            Apply(KeycapData.Tiers[tierIndex]);
            LvText.text = "";
        }

        void Apply(KeycapTier tier)
        {
            gameObject.SetActive(true);
            Side.color = tier.Side;
            Top.color = tier.Top;
            Shine.color = new Color(1, 1, 1, 0.3f);
            NameText.text = tier.Name;
            NameText.color = tier.Text;
            LvText.color = Color.white;
        }

        public void SetUnknown()
        {
            gameObject.SetActive(true);
            Side.color = KeycapTier.Hex("#24273F");
            Top.color = KeycapTier.Hex("#363A5A");
            Shine.color = new Color(1, 1, 1, 0.05f);
            NameText.text = "???";
            NameText.color = Palette.SubText;
            LvText.text = "";
        }
    }
}
