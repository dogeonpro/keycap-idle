using System;
using System.Linq;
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
        public const int MaxLevel = 30;

        public static readonly KeycapTier[] Tiers =
        {
            new KeycapTier("플라스틱",     "#7D828D", "#555963", "#F0F2F5"), // 진한 회색 (흰 ABS와 구분)
            new KeycapTier("ABS",          "#F4F4F0", "#B9B9B2", "#2B2E36"),
            new KeycapTier("PBT",          "#E9D9B8", "#B39F7A", "#4A3B22"),
            new KeycapTier("더블샷",       "#6EC3F4", "#3A86B8", "#0E2A40"),
            new KeycapTier("젤리",         "#FF9BC8", "#D2669A", "#5A1235"),
            new KeycapTier("레진",         "#A98BF0", "#7257C0", "#FFFFFF"),
            new KeycapTier("우드",         "#B98552", "#82562E", "#FFF3E0"),
            new KeycapTier("알루미늄",     "#D8DEE6", "#8C96A3", "#2B2E36"),
            new KeycapTier("황동",         "#E2B65A", "#A57C2A", "#3D2A05"),
            new KeycapTier("크리스탈",     "#9FF3F0", "#4FB7C2", "#0D3B40"),
            new KeycapTier("오로라",       "#9C7CF0", "#5A3FC8", "#FFFFFF"), // 청록→보라→분홍으로 계속 변함
            new KeycapTier("네온",         "#C6FF2E", "#6FB81A", "#1E3300"), // 형광 연두
            new KeycapTier("홀로그램",     "#D9E2FF", "#9FA8E8", "#2A1F5C"), // 은빛 무지개
            new KeycapTier("은하수",       "#3A2C8A", "#1C1450", "#FFE9A8"),
            new KeycapTier("흑요석",       "#2E2838", "#120F18", "#D8B8FF"),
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
            new Look(0f,   0.85f, 1f,    0.45f), // 네온 (강하게 빛남)
            new Look(0.3f, 0.95f, 0.75f, 0.3f),  // 홀로그램 (색이 반짝반짝 바뀜)
            new Look(0.2f, 0.9f,  1f,    0.25f), // 은하수
            new Look(0.3f, 0.97f, 1f,    0.12f), // 흑요석 (검고 매끈)
            new Look(0.8f, 0.85f, 1f,    0.3f),  // 전설의 아티산
        };

        public static Look LookOf(int level) => Looks[TierIndex(level)];

        // 강화 단계(+0 ~ +30) → 외형 단계(Tiers 인덱스). 전설의 아티산은 +30 하나뿐
        static readonly int[] TierOfLevel = { 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 9, 10, 10, 11, 11, 12, 12, 13, 13, 13, 14, 14, 14, 15 };

        // +N → +N+1 기본 성공 확률(%)
        static readonly int[] SuccessRate = { 100, 100, 95, 95, 90, 85, 80, 75, 70, 65, 60, 55, 50, 45, 40, 40, 36, 32, 28, 25, 30, 28, 26, 24, 22, 22, 21, 20, 19, 18 };

        /// <summary>
        /// 실패했을 때: 단계는 그대로. +15부터는 낮은 확률로 부서짐.
        /// (실패하면 한 단계 내려가는 규칙도 시험해 봤지만, 계속 미끄러져서 +20까지 수백 번이 걸려 뺐어요)
        /// </summary>
        public const int BreakFromLevel = 15;
        // +15~+19는 실패하면 잘 부서지고, +20부터는 덜 부서지는 대신 성공이 어려워요 (실패했을 때 중에서 %)
        static readonly int[] BreakOnFailRate = { 15, 18, 22, 26, 30, 12, 12, 14, 14, 16, 16, 16, 17, 17, 18 };

        public static int TierIndex(int level) => TierOfLevel[Mathf.Clamp(level, 0, MaxLevel)];
        public static KeycapTier Tier(int level) => Tiers[TierIndex(level)];
        public static string FullName(int level) => $"+{level} {Tier(level).Name} 키캡";

        /// <summary>기본 성공 확률 (게이지·윤활유 보너스 제외).</summary>
        public static float SuccessChance(int level) => level >= MaxLevel ? 0 : SuccessRate[level] / 100f;

        /// <summary>강화 실패 시 부서질 확률 (실패했을 때 중에서).</summary>
        public static float BreakChanceOnFail(int level) =>
            level < BreakFromLevel || level >= MaxLevel ? 0f : BreakOnFailRate[level - BreakFromLevel] / 100f;

        // ── 장인 게이지 (천장): 실패할수록 차오르고, 가득 차면(100) 다음 강화 1번은 무조건 성공 ──
        // 게이지가 차는 동안에는 성공 확률을 올려 주지 않아요. 가득 찼을 때만 성공을 보장해요.

        /// <summary>
        /// 실패 1번에 차는 게이지(%) = 성공 확률 x 40 (최소 6%). 쉬운 단계는 3번, +12는 5번, +20은 9번, +29는 15번 실패하면 가득.
        /// (2026-12-15: 성공 확률 x 80, 최소 15% 에서 절반으로 줄였어요. 너무 빨리 차서 게임이 짧아졌어요)
        /// </summary>
        public static float GaugeFillPerFail(int level) => Mathf.Max(6f, Mathf.Round(SuccessChance(level) * 40f));

        // ── 강화 도우미 아이템 (TP로 구매, 1개씩 보유) ──
        public const float LubeBonus = 0.10f; // 윤활유: 다음 강화 성공 확률 +10%p
        public static double LubeCost(int level) => Math.Ceiling(EnhanceCost(level) * 1.0);
        public static double TapeCost(int level) => Math.Ceiling(EnhanceCost(level) * 4);

        /// <summary>실제 성공 확률: 게이지가 가득이면 100%, 아니면 기본 확률 + 윤활유.</summary>
        public static float EffectiveChance(int level, float gauge, bool lube, float hammer = 0f)
        {
            if (level >= MaxLevel) return 0;
            if (gauge >= 100f) return 1f;
            return Mathf.Min(1f, SuccessChance(level) + (lube ? LubeBonus : 0f) + hammer);
        }

        /// <summary>자동 강화는 여기까지만 (그 뒤는 직접 강화).</summary>
        public const int AutoEnhanceMax = 12;

        /// <summary>전체 기준 파괴 확률 (화면 표시용).</summary>
        public static float BreakChanceTotal(int level, float gauge = 0, bool lube = false, float hammer = 0f) =>
            (1 - EffectiveChance(level, gauge, lube, hammer)) * BreakChanceOnFail(level);

        // 강화 비용·판매가: +20까지는 빠르게 오르고, +20부터는 조금 천천히 올라요 (너무 커지지 않게)
        public static double EnhanceCost(int level) => level <= 20
            ? Math.Ceiling(10 * Math.Pow(1.6, level))
            : Math.Ceiling(10 * Math.Pow(1.6, 20) * Math.Pow(1.4, level - 20));
        public static double SellPrice(int level) => level <= 0 ? 0 : level <= 20 // +0은 못 팔아요 (누르기보다 +0 팔기 연타가 이득이었어요)
            ? Math.Ceiling(20 * Math.Pow(1.75, level))
            : Math.Ceiling(20 * Math.Pow(1.75, 20) * Math.Pow(1.5, level - 20));
        public static double TapValue(int level) => Math.Floor(1 + level + 0.5 * level * level);

        // 자동 타건기: 1초마다 자동으로 n번 눌러 줌 (방치 요소)
        // ── 자동 타건기: 키캡 단계와 상관없이 타건기 레벨로만 수입이 정해져요 ──
        public const int MaxAutoLevel = 50;
        /// <summary>
        /// 지금 레벨 → 다음 레벨 가격. 300에서 시작해 레벨마다 1.24배, 거기에 (1 + 레벨/25)를 곱해요.
        /// 그래서 처음은 그대로(본전 약 8분)지만 뒤로 갈수록 본전이 오래 걸려요 (Lv.30 약 1시간 30분, Lv.50 약 10시간).
        /// </summary>
        public static double AutoCost(int autoLevel) => Math.Ceiling(300 * Math.Pow(1.24, autoLevel) * (1 + autoLevel / 25.0));
        /// <summary>1초에 버는 TP. 0.5 x 레벨 x 1.12^레벨 (Lv1 0.6, Lv10 15.5, Lv30 449, Lv50 7,225).</summary>
        public static double AutoIncome(int autoLevel) =>
            autoLevel <= 0 ? 0 : Math.Round(0.5 * autoLevel * Math.Pow(1.12, autoLevel), 1);

        // ── 광고 보상 ──

        // ── TP 꾸러미 (상점, 광고 1번씩). 큰 꾸러미일수록 다시 받기까지 오래 기다려요 ──
        // 강화 1번 값의 15% → 30% → 60% → 100%, 황금 금고는 하루 1번 강화 3번 값(300%).
        public static readonly string[] PackNames = { "동전 한 줌", "작은 주머니", "두둑한 주머니", "보물 상자", "황금 금고" };
        static readonly double[] PackPercent = { 0.15, 0.30, 0.60, 1.00, 3.00 };
        static readonly double[] PackMin = { 15, 30, 60, 100, 300 };
        public static readonly int[] PackCooldownSeconds = { 60, 5 * 60, 20 * 60, 60 * 60, 0 };
        public const int DailyPack = 4; // 황금 금고: 시간 대신 하루 1번 (자정에 다시 받기)
        public const int PackCount = 5;

        // ── 7일 출석 선물 (광고 없이 하루 1번, 빠진 날이 있어도 이어서) ──
        public const int AttendDays = 7;
        public static readonly string[] AttendIcons = { "pack1", "lube", "pack2", "hammer", "pack3", "lube", "pack5" };

        /// <summary>출석 TP 기준: 지금 키캡과 최고 기록의 2/3 중 높은 단계의 강화 비용 (부서진 직후에도 너무 작지 않게).</summary>
        public static double AttendBase(SaveData d) => EnhanceCost(Math.Max(d.level, d.bestLevel * 2 / 3));

        /// <summary>출석 선물 TP (0이면 TP 없음). 7일째가 가장 커요 (강화 1번 값).</summary>
        public static double AttendTP(int day, SaveData d)
        {
            double[] pct = { 0.3, 0, 0.5, 0, 0.7, 0.3, 1.0 };
            double[] min = { 50, 0, 100, 0, 150, 50, 300 };
            return pct[day] <= 0 ? 0 : Math.Max(min[day], Math.Ceiling(AttendBase(d) * pct[day]));
        }

        /// <summary>출석 선물 설명 (짧게).</summary>
        public static string AttendLabel(int day, SaveData d)
        {
            double tp = AttendTP(day, d);
            string t = tp > 0 ? NumberFormat.Fmt(tp) + " TP" : "";
            switch (day)
            {
                case 1: return "윤활유";
                case 3: return "장인의 망치";
                case 5: return "윤활유\n+ " + t;
                case 6: return t + "\n+ 보호 테이프";
                default: return t;
            }
        }

        public static double PackReward(int pack, int level) =>
            Math.Max(PackMin[pack], Math.Ceiling(EnhanceCost(level) * PackPercent[pack]));

        // ── 강화 도구 (상점) ──
        /// <summary>광고(또는 광고 패스)로 하루에 받을 수 있는 횟수: 윤활유, 보호 테이프, 장인의 망치, 수리 키트, 오버클럭 칩. TP로 사는 건 제한 없어요.</summary>
        public static readonly int[] ToolAdLimit = { 10, 3, 2, 3, 3 }; // 수리 키트는 하루 3번
        public static readonly string[] ToolNames = { "윤활유", "보호 테이프", "장인의 망치", "수리 키트", "오버클럭 칩" };
        // 장인의 망치 = 미니게임 "불 온도 맞추기" 교환권 (2026-12-16부터, 예전엔 장인 게이지 +50% → +25%)
        public const int HammerFromLevel = 15;      // +15부터 쓸 수 있어요
        public const float HammerPerfect = 0.05f;   // 금색 칸에서 떼면 다음 강화 +5%p
        public const float HammerGood = 0.02f;      // 노란 칸이면 +2%p
        public static double HammerCost(int level) => Math.Ceiling(EnhanceCost(level) * 2);
        /// <summary>수리 키트: 부서지면 +0 대신 몇 단계만 내려가는지. +15~19는 1단계, +20~24는 2단계, +25부터는 3단계 (최대 3단계).</summary>
        public static int RepairDrop(int level) => level >= 25 ? 3 : level >= 20 ? 2 : 1;
        public static double RepairCost(int level) => Math.Ceiling(EnhanceCost(level) * 2.5);
        public const int OverclockSeconds = 10 * 60; // 오버클럭 칩: 10분 동안 자동 타건기 2배
        /// <summary>값 = 지금 자동 수입(오라·키캡 보너스 포함) 5분어치.</summary>
        public static double OverclockCost(double autoPerSecond) => Math.Max(100, Math.Ceiling(autoPerSecond * 300));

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
        public bool shield;          // 보호 테이프: 다음 강화 1회 파괴 방지
        public bool lube;            // 윤활유: 다음 강화 성공 확률 +10%p
        public float gauge;          // 장인 게이지 0~100 (실패할수록 참, 성공/파괴하면 0)
        public int pendingResult;    // +20부터 결과를 보기 전에 게임이 꺼지면: 1 = 성공, 2 = 파괴 (다음에 켤 때 적용)
        public int pendingFrom;      // 그때 강화하던 단계
        public int reviveDay;        // 되살리기를 쓴 날
        public int revivesUsed;      // 그날 쓴 횟수
        public bool autoEnhanceReady; // 부서져서 +0부터 다시 하는 중 (이때만 자동 강화 버튼이 나와요)
        public bool repairKit;       // 수리 키트: 부서지면 +0 대신 몇 단계만 내려감 (RepairDrop, 부서질 때 1번 씀)
        public long overclockUntil;  // 오버클럭 칩이 끝나는 시각 (UTC Ticks)
        public long[] packReady;     // TP 꾸러미 5개, 각각 다시 받을 수 있는 시각 (UTC Ticks)

        // 오라 (AuraData.cs)
        public int[] auraLevel;      // 오라 11개의 레벨 (0 = 아직 없음)
        public int auraShown;        // 키캡 주위에 보여 줄 오라 (-1 = 안 보임). 효과와는 상관없음
        public int failCount;        // 강화 실패 횟수 (그림자 오라)
        public int eventUses;        // 2배 이벤트 풍선 쓴 횟수 (눈꽃 오라)
        public int packClaims;       // TP 꾸러미 받은 횟수 (별가루 오라)

        // 출석 선물 / 처음 안내
        public int attendDay;        // 마지막으로 출석 선물을 받은 날 (0001-01-01부터 며칠째, 0 = 아직)
        public int attendCount;      // 지금까지 받은 출석 선물 수 (7일마다 한 바퀴)
        public int attendAdDay;      // 광고 보고 출석 선물을 한 번 더 받은 날

        // 키캡 트리 (CapKinds.cs)
        public int capKind;          // 지금 끼고 있는 키캡 종류 (level 은 이 키캡의 단계)
        public int[] capLevel;       // 키캡별 단계 (끼고 있지 않은 키캡의 단계를 보관)
        public int[] capBest;        // 키캡별 최고 단계 (마스터 판단)
        public bool[] capOpen;       // 열렸다고 알려 준 키캡
        public bool[] capMasterShown;// 마스터했다고 알려 준 키캡
        public int failStreak;       // 지금 연속 실패 수
        public int maxFailStreak;    // 가장 많이 연속 실패한 수 (글리치 키캡)
        public bool adPass;          // 광고 패스 (앱 안 결제, 한 번 사면 계속)
        public int hammerTickets;    // 가지고 있는 장인의 망치 (쓰면 불 온도 맞추기)
        public float hammerBonus;    // 망치로 얻은 다음 강화 1번 보너스 (0, 0.02, 0.05)
        public int passOfferDay;     // 광고 패스를 권하는 창을 마지막으로 보여 준 날 (하루 한 번만)
        public int tutorialStep;     // 처음 안내 단계 (99 = 끝)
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
        public bool vibeOff;         // 진동 끄기
        public bool musicOff;        // 배경음악 끄기
        public int sfxVolume;        // 효과음 크기 0~100
        public int musicVolume;      // 배경음악 크기 0~100
        public bool volumeSet;       // 크기를 정한 적 있음 (예전 세이브는 100으로 시작)
        public int adToolDay;        // 광고로 도구를 받은 날
        public int[] adToolUses;     // 그날 광고(패스)로 받은 횟수: 윤활유, 보호 테이프, 장인의 망치, 수리 키트, 오버클럭 칩

        // 끼고 있지 않은 키캡에 붙어 있는 것들. 윤활유·테이프·장인 게이지는 그 키캡에 남아요
        // (예전엔 +2 키캡에서 26 TP로 산 윤활유를 +29 키캡에 쓸 수 있어서 TP가 끝없이 늘어났어요)
        public bool[] capLube;
        public bool[] capShield;
        public float[] capGauge;

        public int offerLevel;       // 수리 키트 없이 부서진 단계 (고칠지 아직 안 골랐으면 0보다 큼. 껐다 켜도 다시 물어봐요)
        public int offerKind;        // 그때 끼고 있던 키캡
        public double offlinePending; // 꺼 둔 동안 모았는데 아직 안 받은 TP
        public int lastDay;          // 게임이 아는 가장 최근 날짜 (시계를 뒤로 돌려 하루 선물을 또 받지 못하게)

        // 키캡 친구 (꾸미기만, TP로 사요)
        public int[] friendLv;       // 0 없음, 1 가짐, 2 색 바꾸기 열림
        public int[] friendColor;    // 고른 색 (0~2)
        public int friendOn = -1;    // 키캡 위에 올린 친구 (-1 = 없음)
        public bool friendsSeen;     // 친구 창을 열어 봤는지 (안 열어 봤으면 꾸미기 버튼에 알림)

        // 오늘의 미션 (3개, 밤 12시에 새로)
        public int missionDay;
        public int[] missionKind;    // MissionKind (-1 = 아직 안 정함)
        public int[] missionGoal;
        public int[] missionProg;
        public int[] missionState;   // 0 하는 중, 1 깼음(받기 전), 2 받음
        public bool missionSwapUsed; // 오늘 바꾸기를 썼는지
        public bool missionBonus;    // 3개 다 깬 보너스를 받았는지

        public static SaveData NewGame()
        {
            var d = new SaveData { points = 30 };
            d.Normalize();
            return d;
        }

        static T[] Resize<T>(T[] a, int n)
        {
            if (a != null && a.Length == n) return a;
            var b = new T[n];
            if (a != null) Array.Copy(a, b, Math.Min(a.Length, n));
            return b;
        }

        public void Normalize()
        {
            if (!volumeSet) { sfxVolume = 100; musicVolume = 100; volumeSet = true; }
            sfxVolume = Mathf.Clamp(sfxVolume, 0, 100);
            musicVolume = Mathf.Clamp(musicVolume, 0, 100);
            if (adToolUses == null || adToolUses.Length != KeycapData.ToolAdLimit.Length) adToolUses = new int[KeycapData.ToolAdLimit.Length];
            friendLv = Resize(friendLv, Friends.Count);
            friendColor = Resize(friendColor, Friends.Count);
            for (int f = 0; f < Friends.Count; f++) { friendLv[f] = Mathf.Clamp(friendLv[f], 0, 2); friendColor[f] = Mathf.Clamp(friendColor[f], 0, friendLv[f] >= 2 ? 2 : 0); }
            if (friendOn < -1 || friendOn >= Friends.Count || (friendOn >= 0 && friendLv[friendOn] == 0)) friendOn = -1;
            if (missionKind == null || missionKind.Length != Missions.Count)
            {
                missionKind = new int[Missions.Count]; missionGoal = new int[Missions.Count];
                missionProg = new int[Missions.Count]; missionState = new int[Missions.Count];
                for (int i = 0; i < Missions.Count; i++) missionKind[i] = -1;
                missionDay = 0;
            }
            missionGoal = Resize(missionGoal, Missions.Count);
            missionProg = Resize(missionProg, Missions.Count);
            missionState = Resize(missionState, Missions.Count);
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
            if (double.IsNaN(points) || double.IsInfinity(points) || points < 0) points = 0;
            if (double.IsNaN(offlinePending) || double.IsInfinity(offlinePending) || offlinePending < 0) offlinePending = 0;
            if (float.IsNaN(gauge)) gauge = 0;
            gauge = Mathf.Clamp(gauge, 0f, 100f);
            if (packReady == null || packReady.Length != KeycapData.PackCount)
            {
                var old = packReady;
                packReady = new long[KeycapData.PackCount];
                if (old != null) Array.Copy(old, packReady, Math.Min(old.Length, KeycapData.PackCount));
            }
            if (auraLevel == null || auraLevel.Length != Auras.Count)
            {
                var old = auraLevel;
                auraLevel = new int[Auras.Count];
                if (old != null) Array.Copy(old, auraLevel, Math.Min(old.Length, Auras.Count));
            }
            for (int i = 0; i < Auras.Count; i++) auraLevel[i] = Mathf.Clamp(auraLevel[i], 0, Auras.MaxLevel);
            auraLevel[(int)AuraId.Halo] = Math.Max(1, auraLevel[(int)AuraId.Halo]); // 후광은 처음부터 가지고 있음

            // 키캡 트리: 예전 저장은 지금 키캡 = 기본 키캡, 최고 기록 = 기본 키캡 최고 기록
            bool oldSave = capBest == null || capBest.Length == 0;
            capLevel = Resize(capLevel, CapKinds.Count);
            capBest = Resize(capBest, CapKinds.Count);
            capOpen = Resize(capOpen, CapKinds.Count);
            capMasterShown = Resize(capMasterShown, CapKinds.Count);
            capLube = Resize(capLube, CapKinds.Count);
            capShield = Resize(capShield, CapKinds.Count);
            capGauge = Resize(capGauge, CapKinds.Count);
            if (oldSave) capBest[0] = bestLevel;
            for (int k = 0; k < CapKinds.Count; k++)
            {
                capLevel[k] = Mathf.Clamp(capLevel[k], 0, KeycapData.MaxLevel);
                capBest[k] = Mathf.Clamp(capBest[k], 0, KeycapData.MaxLevel);
            }
            capOpen[0] = true;
            if (capKind < 0 || capKind >= CapKinds.Count || !capOpen[capKind]) capKind = 0;
            capBest[capKind] = Math.Max(capBest[capKind], level);
            bestLevel = Math.Max(bestLevel, capBest.Max());
            if (oldSave)
                for (int k = 0; k < CapKinds.Count; k++) capMasterShown[k] = CapKinds.Mastered(this, k); // 예전 기록은 조용히 마스터 처리
            failStreak = Math.Max(0, failStreak);
            maxFailStreak = Math.Max(maxFailStreak, failStreak);
            if (auraShown < -1 || auraShown >= Auras.Count || (auraShown >= 0 && auraLevel[auraShown] <= 0)) auraShown = 0;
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
            return (x >= 100 ? Math.Floor(x).ToString("N0", Inv) : x.ToString("0.#", Inv)) + Units[i]; // 2,479만처럼 쉼표
        }

        public static string Rate(double v) => v < 100 ? v.ToString("0.#", Inv) : Fmt(v);

        /// <summary>
        /// 화면 위 큰 TP 숫자용: 1조 전까지는 1,234,567처럼 끝자리까지 다 보여줘요 (TP가 오르는 게 눈에 보이게).
        /// 그보다 크면 1.2345조처럼 소수 넷째 자리까지.
        /// </summary>
        public static string Full(double v)
        {
            if (v < 1e12) return Math.Floor(v).ToString("N0", Inv);
            double unit = 1e12;
            int i = 2;
            while (i < Units.Length - 1 && v >= unit * 10000) { unit *= 10000; i++; }
            return (v / unit).ToString("0.####", Inv) + Units[i];
        }

        public static string Percent(float p) => (p * 100f).ToString(p * 100f < 10 && p > 0 ? "0.#" : "0", Inv) + "%";
    }
}
