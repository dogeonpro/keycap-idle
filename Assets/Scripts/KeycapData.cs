using System;
using UnityEngine;

namespace KeycapIdle
{
    /// <summary>키캡 외형 한 단계 (이름, 색상).</summary>
    public struct KeycapTier
    {
        public string Name;
        public Color Top;
        public Color Side;
        public Color Text;

        public KeycapTier(string name, string top, string side, string text)
        {
            Name = name;
            Top = Hex(top);
            Side = Hex(side);
            Text = Hex(text);
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }

    public enum SwitchType { Red = 0, Brown = 1, Blue = 2 }

    public enum EnhanceResult { Success, Keep, Break }

    /// <summary>
    /// 게임 밸런스. 숫자만 바꿔도 난이도가 바뀝니다.
    /// 핵심 루프: 키캡 누르기 → TP 모으기 → 강화(+1) 도전 → 높을수록 판매가↑ → 팔아서 다시 강화
    /// </summary>
    public static class KeycapData
    {
        public const int MaxLevel = 20;

        public static readonly KeycapTier[] Tiers =
        {
            new KeycapTier("플라스틱",     "#B8BCC6", "#7E838F", "#2B2E36"),
            new KeycapTier("ABS",          "#F4F4F0", "#B9B9B2", "#2B2E36"),
            new KeycapTier("PBT",          "#E9D9B8", "#B39F7A", "#4A3B22"),
            new KeycapTier("더블샷",       "#6EC3F4", "#3A86B8", "#0E2A40"),
            new KeycapTier("젤리",         "#FF9BC8", "#D2669A", "#5A1235"),
            new KeycapTier("레진",         "#A98BF0", "#7257C0", "#FFFFFF"),
            new KeycapTier("우드",         "#B98552", "#82562E", "#FFF3E0"),
            new KeycapTier("알루미늄",     "#D8DEE6", "#8C96A3", "#2B2E36"),
            new KeycapTier("황동",         "#E2B65A", "#A57C2A", "#3D2A05"),
            new KeycapTier("크리스탈",     "#9FF3F0", "#4FB7C2", "#0D3B40"),
            new KeycapTier("오로라",       "#7CF0A6", "#3FA6C8", "#0D2B30"),
            new KeycapTier("전설의 아티산", "#FFD54A", "#E0742A", "#5A2500"),
        };

        /// <summary>3D 재질: 금속 느낌, 매끈함, 불투명도(1=불투명), 빛남.</summary>
        public struct Look
        {
            public float Metallic, Smooth, Alpha, Glow;
            public Look(float m, float s, float a, float g) { Metallic = m; Smooth = s; Alpha = a; Glow = g; }
        }

        public static readonly Look[] Looks =
        {
            new Look(0f,   0.35f, 1f,    0f),    // 플라스틱
            new Look(0f,   0.75f, 1f,    0f),    // ABS (반짝)
            new Look(0f,   0.15f, 1f,    0f),    // PBT (보송한 무광)
            new Look(0f,   0.55f, 1f,    0f),    // 더블샷
            new Look(0f,   0.9f,  0.7f,  0.08f), // 젤리 (투명)
            new Look(0f,   0.9f,  0.8f,  0.08f), // 레진
            new Look(0f,   0.2f,  1f,    0f),    // 우드
            new Look(0.85f,0.65f, 1f,    0f),    // 알루미늄
            new Look(0.9f, 0.75f, 1f,    0.03f), // 황동
            new Look(0.1f, 0.97f, 0.72f, 0.2f),  // 크리스탈
            new Look(0f,   0.85f, 0.85f, 0.35f), // 오로라 (색이 변함)
            new Look(0.8f, 0.85f, 1f,    0.3f),  // 전설의 아티산
        };

        public static Look LookOf(int level) => Looks[TierIndex(level)];

        // 강화 단계(+0 ~ +20) → 외형 단계(Tiers 인덱스)
        static readonly int[] TierOfLevel = { 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 9, 10, 11, 11 };

        // +N → +N+1 성공 확률(%)
        static readonly int[] SuccessRate = { 100, 95, 90, 85, 80, 70, 65, 60, 55, 50, 45, 40, 35, 30, 25, 20, 15, 12, 10, 7 };

        /// <summary>이 단계부터 실패하면 부서질 수 있음.</summary>
        public const int BreakFromLevel = 10;

        public static int TierIndex(int level) => TierOfLevel[Mathf.Clamp(level, 0, MaxLevel)];
        public static KeycapTier Tier(int level) => Tiers[TierIndex(level)];
        public static string FullName(int level) => $"+{level} {Tier(level).Name} 키캡";

        public static float SuccessChance(int level) => level >= MaxLevel ? 0 : SuccessRate[level] / 100f;

        /// <summary>강화 실패 시 부서질 확률 (실패했을 때 중에서).</summary>
        public static float BreakChanceOnFail(int level) =>
            level < BreakFromLevel ? 0f : Mathf.Min(0.7f, 0.35f + 0.03f * (level - BreakFromLevel));

        /// <summary>전체 기준 파괴 확률 (화면 표시용).</summary>
        public static float BreakChanceTotal(int level) => (1 - SuccessChance(level)) * BreakChanceOnFail(level);

        public static double EnhanceCost(int level) => Math.Ceiling(10 * Math.Pow(1.6, level));
        public static double SellPrice(int level) => level <= 0 ? 5 : Math.Ceiling(20 * Math.Pow(1.75, level));
        public static double TapValue(int level) => Math.Floor(1 + level + 0.5 * level * level);

        // 자동 타건기: 1초마다 자동으로 n번 눌러 줌 (방치 요소)
        public const int MaxAutoLevel = 10;
        public static double AutoCost(int autoLevel) => Math.Ceiling(80 * Math.Pow(2.2, autoLevel));
        public const double AutoTapEfficiency = 0.5; // 자동 타건은 손으로 누를 때의 절반

        public static readonly string[] SwitchNames = { "적축", "갈축", "청축" };
        public static readonly string[] SwitchDescs =
        {
            "조용하고 부드러운 '도각' 소리",
            "살짝 걸리는 '톡' 느낌",
            "경쾌한 '찰칵!' 소리",
        };
        public static readonly double[] SwitchCosts = { 0, 300, 2500 };

        // ── 타건 챌린지 ──
        public const float ChallengeSeconds = 30f;
        public const int ChallengeFreePerDay = 3;
        public static readonly string[] MedalNames = { "", "동메달", "은메달", "금메달" };
        public static readonly int[] MedalScores = { 0, 50, 100, 150 }; // 콤보 보너스 포함 점수
        static readonly float[] MedalMult = { 1f, 1.2f, 1.5f, 2f };

        public static int Medal(int score)
        {
            for (int m = 3; m >= 1; m--) if (score >= MedalScores[m]) return m;
            return 0;
        }

        /// <summary>보상 = 점수 x 최고 기록 키캡의 한 번 누르기 값 x 메달 배율. 키캡이 부서져도 보상이 줄지 않아요.</summary>
        public static double ChallengeReward(int score, int bestLevel) =>
            Math.Ceiling(score * TapValue(bestLevel) * MedalMult[Medal(score)]);
    }

    /// <summary>저장 데이터. JsonUtility로 PlayerPrefs에 저장합니다 (회원가입/서버 없음).</summary>
    [Serializable]
    public class SaveData
    {
        public double points;
        public int level;
        public int bestLevel;
        public int autoLevel;
        public bool shield;          // 다음 강화 1회 파괴 방지
        public int switchType;
        public bool[] ownedSwitch;
        public long lastSaveTicks;
        public double totalTaps;
        public int enhanceCount;
        public int breakCount;

        // 타건 챌린지
        public int challengeDay;     // 마지막으로 도전한 날 (0001-01-01부터 며칠째)
        public int challengePlays;   // 그날 한 횟수
        public bool challengeAdUsed; // 그날 광고로 1번 더 받았는지
        public int challengeBest;    // 최고 점수

        // 설정
        public bool soundOff;        // 소리 끄기

        public static SaveData NewGame()
        {
            var d = new SaveData { points = 30 };
            d.Normalize();
            return d;
        }

        public void Normalize()
        {
            if (ownedSwitch == null || ownedSwitch.Length != 3)
            {
                var old = ownedSwitch;
                ownedSwitch = new bool[3];
                if (old != null) Array.Copy(old, ownedSwitch, Math.Min(old.Length, 3));
            }
            ownedSwitch[0] = true;
            level = Mathf.Clamp(level, 0, KeycapData.MaxLevel);
            bestLevel = Mathf.Clamp(Math.Max(bestLevel, level), 0, KeycapData.MaxLevel);
            autoLevel = Mathf.Clamp(autoLevel, 0, KeycapData.MaxAutoLevel);
            switchType = Mathf.Clamp(switchType, 0, 2);
            if (!ownedSwitch[switchType]) switchType = 0;
            if (double.IsNaN(points) || points < 0) points = 0;
        }
    }

    public static class NumberFormat
    {
        static readonly string[] Units = { "만", "억", "조", "경", "해", "자", "양" };
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>12345 → 1.2만, 123456789 → 1.2억 처럼 한국식 단위로 표시.</summary>
        public static string Fmt(double v)
        {
            if (v < 10000) return Math.Floor(v).ToString("N0", Inv);
            double unit = 10000;
            int i = 0;
            while (i < Units.Length - 1 && v >= unit * 10000) { unit *= 10000; i++; }
            double x = v / unit;
            return (x >= 100 ? Math.Floor(x).ToString("0", Inv) : x.ToString("0.#", Inv)) + Units[i];
        }

        public static string Rate(double v) => v < 100 ? v.ToString("0.#", Inv) : Fmt(v);

        public static string Percent(float p) => (p * 100f).ToString(p * 100f < 10 && p > 0 ? "0.#" : "0", Inv) + "%";
    }
}
