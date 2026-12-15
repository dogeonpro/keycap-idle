using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace KeycapIdle
{
    public struct UIButton
    {
        public Button Button;
        public Image Image;
        public Text Label;
    }

    /// <summary>
    /// 코드로 UI를 만드는 도우미. 씬/프리팹 없이 스크립트만으로 화면이 생성되므로
    /// AI 코딩 도구(안티그래비티 등)로 수정하기 쉽습니다.
    /// </summary>
    public static class UI
    {
        static Font _font;
        static Sprite _round;

        /// <summary>
        /// 게임 글꼴: 주아 (Resources/Fonts/Jua-Regular.ttf, SIL OFL 무료 글꼴, 허락서 Jua-OFL.txt).
        /// 주아에 없는 기호(· ₩ → ■)는 폰에 있는 글꼴로 자동으로 채워져요 (글꼴 설정의 Font Names).
        /// 주아를 못 불러오면 폰에 있는 한글 글꼴을 써요.
        /// </summary>
        public static Font Font
        {
            get
            {
                if (_font != null) return _font;
                _font = Resources.Load<Font>("Fonts/Jua-Regular");
                if (_font != null) return _font;
                string[] names = { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Arial" };
                try { _font = Font.CreateDynamicFontFromOSFont(names, 40); } catch { _font = null; }
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        /// <summary>둥근 사각형 스프라이트를 코드로 생성 (9-slice).</summary>
        public static Sprite Round
        {
            get
            {
                if (_round != null) return _round;
                const int s = 64;
                const float r = 22f;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                var px = new Color32[s * s];
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;
                    float cx = Mathf.Clamp(fx, r, s - r), cy = Mathf.Clamp(fy, r, s - r);
                    float d = Vector2.Distance(new Vector2(fx, fy), new Vector2(cx, cy));
                    byte a = (byte)(Mathf.Clamp01(r - d + 0.5f) * 255);
                    // 위는 밝고 아래로 갈수록 살짝 어두워져서 납작한 판 대신 도톰해 보여요
                    float shade = Mathf.Lerp(0.86f, 1f, fy / s);
                    byte c = (byte)(shade * 255);
                    px[y * s + x] = new Color32(c, c, c, a);
                }
                tex.SetPixels32(px);
                tex.Apply();
                _round = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0,
                    SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                return _round;
            }
        }

        static Sprite _key;

        /// <summary>
        /// 버튼용 '키캡' 스프라이트: 아래쪽에 두꺼운 그림자 턱 + 위쪽 반짝임.
        /// 눌리면 글자가 턱 쪽으로 내려가서 진짜 키를 누르는 느낌.
        /// </summary>
        public static Sprite KeySprite
        {
            get
            {
                if (_key != null) return _key;
                const int s = 64, lip = 9;
                const float r = 20f;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var px = new Color32[s * s];
                float Cov(float fx, float fy, float y0, float y1)
                {
                    float cx = Mathf.Clamp(fx, r, s - r), cy = Mathf.Clamp(fy, y0 + r, y1 - r);
                    return Mathf.Clamp01(r - Vector2.Distance(new Vector2(fx, fy), new Vector2(cx, cy)) + 0.5f);
                }
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;
                    float body = Cov(fx, fy, lip, s);      // 위 판
                    float under = Cov(fx, fy, 0, s - lip); // 아래 턱
                    float a = Mathf.Max(body, under);
                    float t = (fy - lip) / (s - lip);
                    float bodyShade = Mathf.Lerp(0.88f, 1f, t);
                    if (fy > s - 7 && body > 0.99f) bodyShade = 1f; // 위 테두리 반짝
                    float shade = Mathf.Lerp(0.58f, bodyShade, body);
                    byte c = (byte)(shade * 255);
                    px[y * s + x] = new Color32(c, c, c, (byte)(a * 255));
                }
                tex.SetPixels32(px);
                tex.Apply();
                _key = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0,
                    SpriteMeshType.FullRect, new Vector4(r, r + lip, r, r));
                return _key;
            }
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static void Stretch(RectTransform rt) => Anchors(rt, 0, 0, 1, 1);

        public static void Anchors(RectTransform rt, float minX, float minY, float maxX, float maxY)
        {
            rt.anchorMin = new Vector2(minX, minY);
            rt.anchorMax = new Vector2(maxX, maxY);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>anchor 기준점에 크기 size로 배치. pivot = anchor 이므로
        /// (0.5,1)이면 pos.y는 윗변, (0,0.5)면 pos.x는 왼쪽 변 위치입니다.</summary>
        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        public static Image Img(Transform parent, Color color, bool round = true, float cornerScale = 1f)
        {
            var rt = Rect("Image", parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (round)
            {
                img.sprite = Round;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.1f, cornerScale);
            }
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color,
            TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
        {
            var rt = Rect("Text", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = Font.name == "Jua-Regular" ? FontStyle.Normal : style; // 주아는 원래 굵어서 가짜 굵게는 안 씀
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            return t;
        }

        public static void BestFit(Text t, int min = 14)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = min;
            t.resizeTextMaxSize = t.fontSize;
            t.verticalOverflow = VerticalWrapMode.Truncate;
        }

        public static UIButton Btn(Transform parent, string label, Color color, int fontSize, UnityAction onClick)
        {
            var img = Img(parent, color, true, 1.2f);
            img.sprite = KeySprite;
            img.gameObject.name = "Button";
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var cb = b.colors;
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            cb.highlightedColor = new Color(1.05f, 1.05f, 1.05f, 1f);
            b.colors = cb;
            if (onClick != null) b.onClick.AddListener(onClick);
            // 클릭 후 선택 해제: 키보드 스페이스/엔터가 버튼을 다시 누르지 않게 (키보드 = 타건)
            b.onClick.AddListener(() =>
            {
                if (UnityEngine.EventSystems.EventSystem.current != null)
                    UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            });
            var t = Label(img.transform, label, fontSize, Color.white);
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(10, 12); // 아래 턱만큼 위로
            t.rectTransform.offsetMax = new Vector2(-10, -4);
            BestFit(t, 16);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.35f);
            sh.effectDistance = new Vector2(0, -3);
            img.gameObject.AddComponent<KeyPress>().Label = t.rectTransform;
            return new UIButton { Button = b, Image = img, Label = t };
        }

        /// <summary>
        /// 크기 바 (0~1). pos = 왼쪽 끝 (anchor 왼쪽 가운데), size = 누를 수 있는 영역.
        /// 굵은 줄 + 채워진 색 + 동그란 손잡이.
        /// </summary>
        public static Slider MakeSlider(Transform parent, float value, Color fill, Vector2 pos, Vector2 size, UnityAction<float> onChange)
        {
            var hit = Img(parent, Color.clear, false); // 누르는 영역
            hit.gameObject.name = "Slider";
            var root = hit.rectTransform;
            Place(root, new Vector2(0, 0.5f), pos, size);
            var track = Img(root, KeycapTier.Hex("#22264A"), true, 0.4f).rectTransform;
            Anchors(track, 0, 0.5f, 1, 0.5f);
            track.sizeDelta = new Vector2(0, 22);
            track.GetComponent<Image>().raycastTarget = false;
            var fillArea = Rect("Fill Area", root);
            Anchors(fillArea, 0, 0.5f, 1, 0.5f);
            fillArea.sizeDelta = new Vector2(0, 22);
            var fillImg = Img(fillArea, fill, true, 0.4f);
            fillImg.raycastTarget = false;
            fillImg.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = Rect("Handle Area", root);
            Anchors(handleArea, 0, 0.5f, 1, 0.5f);
            handleArea.sizeDelta = new Vector2(-50, 22); // 손잡이가 양 끝에서 삐져나가지 않게
            var handle = Img(handleArea, Color.white, true, 2f);
            handle.rectTransform.sizeDelta = new Vector2(54, 32); // 높이 22 + 32 = 54
            AddOutline(handle, 2f);
            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fillImg.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = Slider.Direction.LeftToRight;
            s.minValue = 0; s.maxValue = 1;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            s.SetValueWithoutNotify(Mathf.Clamp01(value));
            if (onChange != null) s.onValueChanged.AddListener(onChange);
            return s;
        }

        public static void AddOutline(Graphic g, float dist = 3f)
        {
            var o = g.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.75f);
            o.effectDistance = new Vector2(dist, -dist);
        }
    }

    /// <summary>버튼을 누르는 동안 글자가 살짝 내려가요 (키를 누르는 느낌).</summary>
    public class KeyPress : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public RectTransform Label;
        bool down;
        void Set(bool d)
        {
            if (Label == null || d == down) return;
            down = d;
            Label.anchoredPosition += new Vector2(0, d ? -6 : 6);
        }
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => Set(true);
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) => Set(false);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => Set(false);
        void OnDisable() => Set(false);
    }

    public static class Palette
    {
        public static readonly Color Bg = KeycapTier.Hex("#1C1F3A");
        public static readonly Color TopBar = KeycapTier.Hex("#14162B");
        public static readonly Color Plate = KeycapTier.Hex("#2A2E52");
        public static readonly Color Socket = KeycapTier.Hex("#1F2240");
        public static readonly Color Window = KeycapTier.Hex("#2F3360");
        public static readonly Color Row = KeycapTier.Hex("#3A3F75");
        public static readonly Color Green = KeycapTier.Hex("#3CC47C");
        public static readonly Color Blue = KeycapTier.Hex("#4C7DF0");
        public static readonly Color Purple = KeycapTier.Hex("#9B6BF2");
        public static readonly Color Orange = KeycapTier.Hex("#F2A23C");
        public static readonly Color Pink = KeycapTier.Hex("#F0629A");
        public static readonly Color Disabled = KeycapTier.Hex("#5A5F80");
        public static readonly Color Yellow = KeycapTier.Hex("#FFE066");
        public static readonly Color SubText = KeycapTier.Hex("#B8BEE8");
    }
}
