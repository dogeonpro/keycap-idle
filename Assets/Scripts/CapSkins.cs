using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 키캡 종류마다 다른 강화 모습.
    /// - 기본 키캡: 원래 16단계 (플라스틱 → ... → 전설의 아티산).
    /// - 트리 키캡: 8가지 모습 (2단계마다 바뀜). 예) 말랑: 우유 → 딸기 우유 → 마시멜로 → 젤리곰 → ...
    /// - 히든 키캡: 4가지 모습 (4단계마다 바뀜).
    /// 누르는 느낌(PressStyle)과 소리(SoundSynth.KindTap)도 종류마다 달라요.
    /// </summary>
    public struct CapSkin
    {
        public string Name;
        public Color Top, Text;
        public float Metallic, Smooth, Alpha, Glow;
        public int Surf;  // 빌려 쓸 재질 사진 (KeycapData 단계 번호: 2 PBT, 6 나무, 7 알루미늄, 8 황동), -1 = 매끈
        public int Anim;  // 0 없음, 1 오로라, 2 홀로그램, 3 RGB, 4 글리치, 5 파스텔, 6 노을, 7 금빛 반짝, 8 글리치 무지개

        public CapSkin(string name, string top, string text, float metallic, float smooth, float alpha, float glow, int surf = -1, int anim = 0)
        {
            Name = name; Top = KeycapTier.Hex(top); Text = KeycapTier.Hex(text);
            Metallic = metallic; Smooth = smooth; Alpha = alpha; Glow = glow; Surf = surf; Anim = anim;
        }
    }

    /// <summary>누르는 느낌: 눌리는 깊이, 시간, 찌그러짐, 출렁임(빠르기·멈춤), 떨림, 빛 번쩍.</summary>
    public struct PressStyle
    {
        public float Depth, Time, Squash, WobFreq, WobDecay, Jitter, Flash, Tilt;
        public PressStyle(float depth, float time, float squash = 0, float wobFreq = 0, float wobDecay = 0, float jitter = 0, float flash = 0, float tilt = 0)
        { Depth = depth; Time = time; Squash = squash; WobFreq = wobFreq; WobDecay = wobDecay; Jitter = jitter; Flash = flash; Tilt = tilt; }
    }

    public static class CapSkins
    {
        static readonly CapSkin[][] Sets =
        {
            null, // 기본: KeycapData.Tiers 그대로
            new[] // 말랑: 말랑말랑 간식
            {
                new CapSkin("말랑 우유",   "#F3EEE6", "#7A5C4A", 0f, 0.45f, 1f,   0f),
                new CapSkin("딸기 우유",   "#FFC2D6", "#8A2E50", 0f, 0.55f, 1f,   0f),
                new CapSkin("민트 마시멜로", "#CFF5E4", "#2E7A5C", 0f, 0.25f, 1f,   0.03f),
                new CapSkin("젤리곰",      "#FF5F72", "#5A0F1A", 0f, 0.95f, 0.72f, 0.1f),
                new CapSkin("포도 젤리",   "#9C6BFF", "#FFFFFF", 0f, 0.95f, 0.7f, 0.12f),
                new CapSkin("푸딩",        "#FFC94D", "#6A3A00", 0f, 0.85f, 0.85f, 0.08f),
                new CapSkin("솜사탕",      "#FFD1EC", "#6A3A8A", 0f, 0.6f,  0.85f, 0.22f, -1, 5),
                new CapSkin("무지개 젤리", "#FFFFFF", "#3A1F5C", 0f, 0.95f, 0.7f, 0.35f, -1, 2),
            },
            new[] // 타자기: 옛날 타자기 재료
            {
                new CapSkin("크림",       "#EDE3CC", "#3A2E1E", 0f,   0.3f,  1f, 0f),
                new CapSkin("상아",       "#F7F0DC", "#5A4630", 0f,   0.7f,  1f, 0f),
                new CapSkin("체리나무",   "#A0502E", "#FFE9C8", 0f,   0.25f, 1f, 0f, 6),
                new CapSkin("호두나무",   "#5C3A22", "#F3D7A8", 0f,   0.3f,  1f, 0f, 6),
                new CapSkin("검은 에나멜", "#17171B", "#E8D29A", 0.1f, 0.95f, 1f, 0f),
                new CapSkin("은빛 크롬",  "#D9DDE3", "#20232B", 0.95f, 0.85f, 1f, 0f, 7),
                new CapSkin("황동 타자기", "#D9A846", "#3D2A05", 0.9f, 0.75f, 1f, 0.05f, 8),
                new CapSkin("황금 잉크",  "#FFCF4A", "#3A1A00", 0.9f, 0.9f,  1f, 0.3f, -1, 7),
            },
            new[] // 게이밍: 빛나는 LED
            {
                new CapSkin("블랙 PBT",   "#2A2C33", "#E6E8EE", 0f,   0.15f, 1f,   0f, 2),
                new CapSkin("화이트",     "#EEF0F4", "#20232B", 0f,   0.75f, 1f,   0f),
                new CapSkin("레드 LED",   "#FF2E3F", "#2A0005", 0f,   0.75f, 1f,   0.35f),
                new CapSkin("블루 LED",   "#2E7BFF", "#001033", 0f,   0.75f, 1f,   0.4f),
                new CapSkin("매트릭스",   "#2BFF7A", "#00331A", 0f,   0.8f,  1f,   0.45f),
                new CapSkin("카본",       "#1A1B20", "#55F0FF", 0.4f, 0.8f,  1f,   0.02f),
                new CapSkin("RGB",        "#FF00FF", "#FFFFFF", 0f,   0.85f, 1f,   0.5f, -1, 3),
                new CapSkin("사이버",     "#00F0FF", "#00202A", 0.2f, 0.95f, 0.8f, 0.7f, -1, 3),
            },
            new[] // 레트로: 옛날 컴퓨터 색
            {
                new CapSkin("베이지",     "#D9CFB4", "#4A3F2A", 0f, 0.35f, 1f, 0f),
                new CapSkin("회색",       "#9A9A94", "#F2F2EC", 0f, 0.3f,  1f, 0f),
                new CapSkin("오렌지",     "#F28C28", "#3D1A00", 0f, 0.6f,  1f, 0f),
                new CapSkin("민트",       "#7FD6B8", "#123D30", 0f, 0.6f,  1f, 0f),
                new CapSkin("버건디",     "#7A1F2E", "#F5D7A0", 0f, 0.7f,  1f, 0f),
                new CapSkin("네이비 골드", "#1F2A55", "#E8C060", 0f, 0.85f, 1f, 0.02f),
                new CapSkin("아케이드",   "#FF4FA8", "#2A0018", 0f, 0.8f,  1f, 0.35f),
                new CapSkin("레트로 웨이브", "#FF7A3C", "#2A0A30", 0f, 0.85f, 1f, 0.4f, -1, 6),
            },
            new[] // 황금 스페이스바: 금
            {
                new CapSkin("금박",       "#E8C76A", "#3D2A05", 0.7f,  0.5f,  1f,   0f, 8),
                new CapSkin("백금",       "#E6E8EE", "#2B2E36", 0.95f, 0.8f,  1f,   0f, 7),
                new CapSkin("장미금",     "#E8A28C", "#3A1510", 0.9f,  0.8f,  1f,   0.02f),
                new CapSkin("순금",       "#FFC93C", "#3A2000", 0.95f, 0.9f,  1f,   0.06f),
                new CapSkin("흑금",       "#2A2218", "#FFD866", 0.6f,  0.95f, 1f,   0.05f),
                new CapSkin("보석 금",    "#FFE08A", "#5A3A00", 0.2f,  0.97f, 0.8f, 0.2f),
                new CapSkin("태양",       "#FFB020", "#3A1A00", 0.3f,  0.9f,  1f,   0.55f),
                new CapSkin("황금 전설",  "#FFD54A", "#5A2500", 0.85f, 0.9f,  1f,   0.45f, -1, 7),
            },
            new[] // 고양이 발
            {
                new CapSkin("흰 고양이",   "#F6F3F0", "#E68AA6", 0f, 0.4f, 1f,    0f),
                new CapSkin("치즈 고양이", "#F2B25C", "#5A2A00", 0f, 0.45f, 1f,   0f),
                new CapSkin("까만 고양이", "#2A2A30", "#FFD84A", 0f, 0.9f, 1f,    0.03f),
                new CapSkin("별빛 고양이", "#C7B8FF", "#2A1F5C", 0f, 0.9f, 0.85f, 0.35f, -1, 5),
            },
            new[] // 글리치
            {
                new CapSkin("노이즈",     "#20222C", "#3BFF6A", 0f, 0.5f,  1f, 0.1f, -1, 4),
                new CapSkin("픽셀",       "#5BFF8A", "#002A10", 0f, 0.6f,  1f, 0.3f, -1, 4),
                new CapSkin("블루스크린", "#1E4FD8", "#FFFFFF", 0f, 0.7f,  1f, 0.3f, -1, 4),
                new CapSkin("오류 무지개", "#FF00FF", "#000000", 0f, 0.85f, 1f, 0.45f, -1, 8),
            },
            new[] // 깨진 유리
            {
                new CapSkin("맑은 유리",     "#DFF4FF", "#1A3A4A", 0f,   0.98f, 0.55f, 0.05f),
                new CapSkin("금 간 유리",    "#BFE9FF", "#0D3B40", 0f,   0.95f, 0.6f,  0.1f),
                new CapSkin("스테인드글라스", "#7FD0FF", "#2A0A40", 0f,   0.95f, 0.65f, 0.25f, -1, 5),
                new CapSkin("다이아몬드",    "#FFFFFF", "#3A4A6A", 0.2f, 0.99f, 0.5f,  0.4f, -1, 2),
            },
            new[] // 공룡
            {
                new CapSkin("아기 공룡",   "#8FD46A", "#1E3A10", 0f,   0.5f, 1f, 0f),
                new CapSkin("화석",        "#C9B58A", "#4A3A1A", 0f,   0.1f, 1f, 0f, 2),
                new CapSkin("용암 공룡",   "#FF5A1F", "#2A0800", 0f,   0.7f, 1f, 0.45f),
                new CapSkin("황금 티라노", "#E2B65A", "#3D2A05", 0.85f, 0.8f, 1f, 0.2f, 8),
            },
            new[] // 무지개 ESC
            {
                new CapSkin("파스텔 ESC",  "#C7B8FF", "#2A1F5C", 0f, 0.6f,  1f,   0.05f, -1, 5),
                new CapSkin("무지개 ESC",  "#9C7CF0", "#FFFFFF", 0f, 0.85f, 0.9f, 0.3f,  -1, 1),
                new CapSkin("네온 ESC",    "#FFFFFF", "#1E1E2A", 0f, 0.85f, 1f,   0.45f, -1, 3),
                new CapSkin("빛나는 ESC",  "#FFFFFF", "#2A1F5C", 0.2f, 0.95f, 0.8f, 0.6f, -1, 2),
            },
            new[] // 우주
            {
                new CapSkin("밤하늘",  "#2A2D6E", "#FFE9A8", 0f,   0.8f,  1f,    0.1f),
                new CapSkin("성운",    "#7A3CC8", "#FFE0FF", 0f,   0.9f,  0.85f, 0.3f),
                new CapSkin("블랙홀",  "#08070C", "#B98CFF", 0.3f, 0.98f, 1f,    0.05f),
                new CapSkin("초신성",  "#FFF2B0", "#5A2A00", 0.2f, 0.9f,  1f,    0.7f, -1, 7),
            },
        };

        /// <summary>이 키캡의 이 단계 모습.</summary>
        public static CapSkin Get(int kind, int level)
        {
            int tier = KeycapData.TierIndex(level);
            var set = kind > 0 && kind < Sets.Length ? Sets[kind] : null;
            if (set == null)
            {
                var t = KeycapData.Tiers[tier];
                var l = KeycapData.Looks[tier];
                int anim = tier == 10 ? 1 : tier == 12 ? 2 : 0;
                return new CapSkin { Name = t.Name, Top = t.Top, Text = t.Text, Metallic = l.Metallic, Smooth = l.Smooth, Alpha = l.Alpha, Glow = l.Glow, Surf = tier, Anim = anim };
            }
            int i = Mathf.Clamp(tier * set.Length / KeycapData.Tiers.Length, 0, set.Length - 1);
            return set[i];
        }

        public static string Name(int kind, int level) => Get(kind, level).Name;

        /// <summary>누르는 느낌 (키캡 종류마다).</summary>
        public static readonly PressStyle[] Press =
        {
            new PressStyle(0.1f,  0.12f),                                  // 기본
            new PressStyle(0.05f, 0.18f, 0.3f,  6.5f, 5.5f),               // 말랑: 푹 눌렸다 출렁출렁
            new PressStyle(0.17f, 0.15f, 0f,    0f,   0f,  0f, 0f, 7f),    // 타자기: 깊게 '탁' 하고 앞으로 기울어짐
            new PressStyle(0.06f, 0.06f, 0f,    0f,   0f,  0f, 0.8f),      // 게이밍: 짧고 빠르게, 빛이 번쩍
            new PressStyle(0.14f, 0.14f, 0.05f, 5f,   9f),                 // 레트로: 묵직하게 '도각'
            new PressStyle(0.09f, 0.16f, 0.05f, 4f,   7f,  0f, 0.3f, -3f), // 스페이스바: 넓적하게 덜컹
            new PressStyle(0.05f, 0.18f, 0.32f, 8f,   6f),                 // 고양이 발: 젤리처럼 꾹꾹
            new PressStyle(0.08f, 0.1f,  0f,    0f,   0f,  0.07f, 0.6f),   // 글리치: 지지직 떨림
            new PressStyle(0.04f, 0.08f, 0f,    0f,   0f,  0f, 0.5f),      // 깨진 유리: 살짝 '팅'
            new PressStyle(0.13f, 0.16f, 0.14f, 4.5f, 6f),                 // 공룡: 쿵 하고 출렁
            new PressStyle(0.08f, 0.12f, 0.06f, 6f,   8f,  0f, 0.6f),      // 무지개 ESC
            new PressStyle(0.07f, 0.14f, 0.05f, 3f,   5f,  0f, 0.7f),      // 우주: 둥실
        };
    }
}
