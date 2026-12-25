using System;
using UnityEngine;
using UnityEngine.UI;

namespace KeycapIdle
{
    /// <summary>
    /// 타건 챌린지: 30초 동안 3x3 미니 키보드에서 불이 들어온 키캡만 빨리 누르기.
    /// - 맞추면 +1점, 콤보 10 이상 +2점, 20 이상 +3점
    /// - 틀리면 콤보가 끊기고 잠깐(0.35초) 못 누름 → 마구 문지르기/매크로가 통하지 않음
    /// - 불 들어온 키를 제때 못 누르면 다른 키로 넘어가고 콤보가 끊김
    /// PC에서는 숫자 키(1~9, 숫자패드 배치)나 Q W E / A S D / Z X C 로도 누를 수 있어요.
    /// </summary>
    public class TapChallenge : MonoBehaviour
    {
        const float LockTime = 0.35f;
        static readonly string[] KeyLabels = { "7", "8", "9", "4", "5", "6", "1", "2", "3" };
        static readonly Color KeyOff = KeycapTier.Hex("#3A3F6E");
        static readonly Color KeyOffFace = KeycapTier.Hex("#4A5088");
        static readonly Color KeyOnFace = KeycapTier.Hex("#FFF3B0");
        static readonly Color KeyWrong = KeycapTier.Hex("#F0629A");

        public bool Running { get; private set; }

        Action<float> onHitSound;   // 맞췄을 때 (피치)
        Action onMissSound, onTickSound;
        Action<int> onFinished;

        Image[] caps = new Image[9];
        Image[] faces = new Image[9];
        Text[] capTexts = new Text[9];
        float[] pressAnim = new float[9];
        float[] wrongAnim = new float[9];
        Text scoreText, comboText, timeText, centerText;
        RectTransform timeFill;

        int lit = -1, score, combo, bestCombo;
        float timeLeft, litLeft, lockLeft, countdown;
        bool started, finished;

        public static TapChallenge Create(RectTransform parent, Action<float> hitSound, Action missSound, Action tickSound, Action<int> finished)
        {
            var root = UI.Rect("TapChallenge", parent);
            UI.Stretch(root);
            var c = root.gameObject.AddComponent<TapChallenge>();
            c.onHitSound = hitSound;
            c.onMissSound = missSound;
            c.onTickSound = tickSound;
            c.onFinished = finished;
            c.Build(root);
            return c;
        }

        void Build(RectTransform root)
        {
            var bg = UI.Img(root, new Color(0.08f, 0.09f, 0.18f, 1f), false);
            UI.Stretch(bg.rectTransform); // 뒤쪽 화면 누르기 막기

            var title = UI.Label(root, "타건 챌린지", 64, Palette.Yellow);
            UI.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(1000, 90));
            UI.AddOutline(title, 4);

            // 남은 시간 막대
            var bar = UI.Img(root, Palette.Socket, true, 1f).rectTransform;
            UI.Place(bar, new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(900, 44));
            timeFill = UI.Img(bar, Palette.Green, true, 1f).rectTransform;
            timeFill.anchorMin = new Vector2(0, 0);
            timeFill.anchorMax = new Vector2(1, 1);
            timeFill.pivot = new Vector2(0, 0.5f);
            timeFill.offsetMin = new Vector2(4, 4);
            timeFill.offsetMax = new Vector2(-4, -4);
            timeText = UI.Label(bar, "30.0초", 32, Color.white);
            UI.Stretch(timeText.rectTransform);
            UI.AddOutline(timeText, 2);

            scoreText = UI.Label(root, "0", 150, Color.white);
            UI.Place(scoreText.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -250), new Vector2(1000, 190));
            UI.AddOutline(scoreText, 5);
            comboText = UI.Label(root, "", 46, Palette.Orange);
            UI.Place(comboText.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -440), new Vector2(1000, 70));
            UI.AddOutline(comboText, 3);

            // 3x3 미니 키보드
            var plate = UI.Img(root, Palette.TopBar, true, 2.5f).rectTransform;
            UI.Place(plate, new Vector2(0.5f, 0.5f), new Vector2(0, -170), new Vector2(940, 900));
            for (int i = 0; i < 9; i++)
            {
                int idx = i, r = i / 3, c = i % 3;
                var cap = UI.Img(plate, KeyOff, true, 2f);
                UI.Place(cap.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-295 + c * 295, 285 - r * 285), new Vector2(270, 260));
                cap.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                var face = UI.Img(cap.rectTransform, KeyOffFace, true, 1.6f);
                UI.Stretch(face.rectTransform);
                face.rectTransform.offsetMin = new Vector2(26, 40);
                face.rectTransform.offsetMax = new Vector2(-26, -14);
                face.raycastTarget = false;
                var label = UI.Label(face.rectTransform, KeyLabels[i], 58, new Color(1, 1, 1, 0.55f));
                UI.Stretch(label.rectTransform);
                cap.gameObject.AddComponent<TapArea>().OnTap = () => Press(idx);
                caps[i] = cap;
                faces[i] = face;
                capTexts[i] = label;
            }

            var hint = UI.Label(root, "불이 들어온 키캡만 빨리 눌러요!  틀리면 콤보가 끊겨요", 36, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(hint.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 170), new Vector2(1000, 60));
            UI.BestFit(hint, 20);
#if !UNITY_ANDROID && !UNITY_IOS // 휴대폰에는 키보드가 없으니 PC에서만 보여요
            var hint2 = UI.Label(root, "PC: 숫자 키 1~9 또는 Q W E / A S D / Z X C", 30, Palette.Disabled, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(hint2.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 110), new Vector2(1000, 50));
#endif

            centerText = UI.Label(root, "", 220, Palette.Yellow);
            UI.Place(centerText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -170), new Vector2(1000, 300));
            UI.AddOutline(centerText, 8);
            centerText.raycastTarget = false;

            timeLeft = KeycapData.ChallengeSeconds;
            countdown = 3.999f;
            Running = true;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;

            for (int i = 0; i < 9; i++)
            {
                pressAnim[i] = Mathf.Max(0, pressAnim[i] - dt);
                wrongAnim[i] = Mathf.Max(0, wrongAnim[i] - dt);
            }

            if (!started)
            {
                int before = Mathf.FloorToInt(countdown);
                countdown -= dt;
                int now = Mathf.FloorToInt(countdown);
                if (now != before && now >= 1) onTickSound?.Invoke();
                if (countdown > 1f)
                {
                    centerText.text = now.ToString();
                    centerText.rectTransform.localScale = Vector3.one * (1f + (countdown - now) * 0.4f);
                }
                else if (countdown > 0f)
                {
                    centerText.text = "시작!";
                    centerText.rectTransform.localScale = Vector3.one;
                }
                else
                {
                    centerText.text = "";
                    started = true;
                    NextLit();
                }
                Draw();
                return;
            }
            if (finished) { Draw(); return; }

            timeLeft -= dt;
            lockLeft = Mathf.Max(0, lockLeft - dt);
            litLeft -= dt;
            if (litLeft <= 0) { combo = 0; NextLit(); } // 너무 늦으면 다른 키로

            HandleKeyboard();

            if (timeLeft <= 0)
            {
                timeLeft = 0;
                finished = true;
                Running = false;
                lit = -1;
                centerText.text = "끝!";
                Draw();
                Invoke(nameof(Finish), 0.9f);
                return;
            }
            Draw();
        }

        void Finish() => onFinished?.Invoke(score);

        void HandleKeyboard()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < 9; i++)
            {
                int n = int.Parse(KeyLabels[i]);
                if (Input.GetKeyDown(KeyCode.Alpha0 + n) || Input.GetKeyDown(KeyCode.Keypad0 + n) || Input.GetKeyDown(Letters[i]))
                    Press(i);
            }
#endif
        }

        static readonly KeyCode[] Letters =
        {
            KeyCode.Q, KeyCode.W, KeyCode.E,
            KeyCode.A, KeyCode.S, KeyCode.D,
            KeyCode.Z, KeyCode.X, KeyCode.C,
        };

        void Press(int i)
        {
            if (!started || finished || lockLeft > 0) return;
            pressAnim[i] = 0.1f;
            if (i == lit)
            {
                combo++;
                bestCombo = Mathf.Max(bestCombo, combo);
                score += combo >= 20 ? 3 : combo >= 10 ? 2 : 1;
                onHitSound?.Invoke(1f + Mathf.Min(combo, 20) * 0.01f); // 콤보가 오를수록 살짝 높게
                NextLit();
            }
            else
            {
                combo = 0;
                lockLeft = LockTime;
                wrongAnim[i] = LockTime;
                onMissSound?.Invoke();
            }
        }

        void NextLit()
        {
            int next;
            do next = UnityEngine.Random.Range(0, 9); while (next == lit);
            lit = next;
            // 시간이 갈수록 빨리 넘어감 (1.5초 → 0.8초)
            float k = 1f - timeLeft / KeycapData.ChallengeSeconds;
            litLeft = Mathf.Lerp(1.5f, 0.8f, k);
        }

        void Draw()
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 18f);
            for (int i = 0; i < 9; i++)
            {
                bool on = i == lit;
                Color capC = on ? Palette.Orange : KeyOff;
                Color faceC = on ? Color.Lerp(Palette.Yellow, KeyOnFace, pulse) : KeyOffFace;
                if (wrongAnim[i] > 0) { capC = KeyWrong; faceC = Color.Lerp(KeyOffFace, KeyWrong, 0.6f); }
                else if (lockLeft > 0 && !on) faceC = Color.Lerp(faceC, Color.black, 0.25f);
                caps[i].color = capC;
                faces[i].color = faceC;
                capTexts[i].color = on ? new Color(0.35f, 0.2f, 0f, 0.9f) : new Color(1, 1, 1, 0.55f);
                float s = pressAnim[i] > 0 ? 0.9f : on ? 1.04f : 1f;
                caps[i].rectTransform.localScale = Vector3.one * s;
            }

            float t = timeLeft / KeycapData.ChallengeSeconds;
            timeFill.anchorMax = new Vector2(Mathf.Clamp01(t), 1);
            timeFill.GetComponent<Image>().color = timeLeft > 10 ? Palette.Green : timeLeft > 5 ? Palette.Orange : Palette.Pink;
            timeText.text = timeLeft.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "초";

            scoreText.text = score.ToString();
            int medal = KeycapData.Medal(score);
            scoreText.color = medal == 3 ? Palette.Yellow : medal == 2 ? KeycapTier.Hex("#DDE3F5") : medal == 1 ? KeycapTier.Hex("#E0A070") : Color.white;
            if (combo >= 3)
            {
                string bonus = combo >= 20 ? "  (한 번에 +3)" : combo >= 10 ? "  (한 번에 +2)" : "";
                comboText.text = $"{combo} 콤보!{bonus}";
            }
            else
            {
                int next = medal < 3 ? KeycapData.MedalScores[medal + 1] : 0;
                comboText.text = medal < 3 ? $"<color=#B8BEE8>{KeycapData.MedalNames[medal + 1]}까지 {next - score}점</color>" : "금메달 달성!";
            }
        }
    }
}
