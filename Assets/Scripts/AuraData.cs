using System;
using UnityEngine;

namespace KeycapIdle
{
    public enum AuraId { Halo = 0, Ember = 1, Bolt = 2, Ring = 3, Orb = 4, Shadow = 5, Snow = 6, Stardust = 7, Wave = 8, Crown = 9, Rainbow = 10 }

    /// <summary>
    /// 오라: 키캡과 따로 모으는 아이템.
    /// - 목표를 깨면 받아요 (뽑기 없음). 받으면 Lv.1, TP로 Lv.10까지 키워요.
    /// - 효과는 **가지고만 있어도 전부** 들어와요 (겹쳐서). 장착은 키캡 주위에 보이는 모양만 골라요.
    /// - 무지개 금빛은 다른 오라 효과를 모두 더 세게 해 줘요.
    /// 숫자는 Lv.1 / Lv.5 / Lv.10 값이고, 그 사이는 고르게 올라가요.
    /// </summary>
    public static class Auras
    {
        public const int Count = 11;
        public const int MaxLevel = 10;

        public static readonly string[] Names =
        {
            "은은한 후광", "반짝이 불티", "플라즈마 번개", "에너지 링", "빛 구슬", "그림자 오라",
            "눈꽃 오라", "별가루 오라", "물결 오라", "황금 왕관", "무지개 금빛",
        };

        static readonly string[] Hex =
        {
            "#5FD8FF", "#FFA040", "#7B86FF", "#4FA8FF", "#C07CFF", "#8A4FE0",
            "#BFEAFF", "#FFE066", "#3DD6D0", "#FFC94A", "#FF7BD5",
        };

        public static Color ColorOf(int aura) => KeycapTier.Hex(Hex[Mathf.Clamp(aura, 0, Count - 1)]);
        public static string IconName(int aura) => "aura" + aura;

        // 효과 크기 (Lv.1, Lv.5, Lv.10)
        static readonly float[,] Values =
        {
            { 15, 40, 60 },  // 후광: 꺼 둔 동안 모으는 시간 +분
            { 2, 3, 5 },     // 불티: 크리티컬 확률 %
            { 5, 12, 25 },   // 번개: 누를 때 TP +%
            { 5, 12, 25 },   // 링: 자동 타건기 +%
            { 3, 6, 10 },    // 구슬: 장인 게이지 차는 양 +%
            { 5, 10, 15 },   // 그림자: 강화 실패 때 돌려받기 %
            { 5, 10, 20 },   // 눈꽃: 2배 이벤트 +초
            { 5, 10, 20 },   // 별가루: TP 꾸러미 대기 시간 -%
            { 10, 20, 30 },  // 물결: 챌린지 보상 +%
            { 3, 6, 10 },    // 왕관: 모든 TP +%
            { 5, 10, 20 },   // 무지개: 다른 오라 효과 +%
        };

        public const float CritMult = 5f; // 불티 크리티컬 = TP 5배

        /// <summary>그 레벨의 효과 크기 (무지개 보너스 빼고).</summary>
        public static float Raw(int aura, int level)
        {
            if (level <= 0) return 0f;
            level = Mathf.Min(level, MaxLevel);
            return level <= 5
                ? Mathf.Lerp(Values[aura, 0], Values[aura, 1], (level - 1) / 4f)
                : Mathf.Lerp(Values[aura, 1], Values[aura, 2], (level - 5) / 5f);
        }

        static int Lv(SaveData d, AuraId a) => d.auraLevel != null ? d.auraLevel[(int)a] : 0;

        /// <summary>무지개 금빛까지 더한 실제 효과 크기.</summary>
        public static float Value(SaveData d, AuraId a)
        {
            float v = Raw((int)a, Lv(d, a));
            if (a != AuraId.Rainbow) v *= 1f + Raw((int)AuraId.Rainbow, Lv(d, AuraId.Rainbow)) / 100f;
            return v;
        }

        // ── 게임에서 쓰는 값 ──
        public static double OfflineBonusSeconds(SaveData d) => Math.Round(Value(d, AuraId.Halo)) * 60;
        public static float CritChance(SaveData d) => Value(d, AuraId.Ember) / 100f;
        public static double TapMult(SaveData d) => 1 + Value(d, AuraId.Bolt) / 100.0;
        public static double AutoMult(SaveData d) => 1 + Value(d, AuraId.Ring) / 100.0;
        public static float GaugeMult(SaveData d) => 1f + Value(d, AuraId.Orb) / 100f;
        public static double RefundRate(SaveData d) => Value(d, AuraId.Shadow) / 100.0;
        public static float EventBonusSeconds(SaveData d) => Mathf.Round(Value(d, AuraId.Snow));
        public static double PackCooldownMult(SaveData d) => 1 - Value(d, AuraId.Stardust) / 100.0;
        public static double ChallengeMult(SaveData d) => 1 + Value(d, AuraId.Wave) / 100.0;
        public static double AllMult(SaveData d) => 1 + Value(d, AuraId.Crown) / 100.0;

        /// <summary>지금 레벨 → 다음 레벨 비용. 2,000에서 시작해 레벨마다 2배 (Lv.10까지 모두 약 100만).</summary>
        public static double LevelUpCost(int level) => 2000 * Math.Pow(2, Mathf.Max(0, level - 1));

        static string N(float v) => v.ToString(v < 10 && Mathf.Abs(v - Mathf.Round(v)) > 0.05f ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>효과 설명 (v = 효과 크기).</summary>
        public static string EffectText(int aura, float v)
        {
            switch ((AuraId)aura)
            {
                case AuraId.Halo: return $"꺼 둔 동안 모으는 시간 +{Mathf.Round(v)}분";
                case AuraId.Ember: return $"누를 때 {N(v)}% 확률로 크리티컬! (TP 5배)";
                case AuraId.Bolt: return $"누를 때 TP +{N(v)}%";
                case AuraId.Ring: return $"자동 타건기 TP +{N(v)}%";
                case AuraId.Orb: return $"장인 게이지가 {N(v)}% 더 빨리 차요";
                case AuraId.Shadow: return $"강화 실패 때 쓴 TP의 {N(v)}% 돌려받기";
                case AuraId.Snow: return $"2배 이벤트 시간 +{Mathf.Round(v)}초";
                case AuraId.Stardust: return $"TP 꾸러미 기다리는 시간 -{N(v)}%";
                case AuraId.Wave: return $"타건 챌린지 보상 +{N(v)}%";
                case AuraId.Crown: return $"모든 TP +{N(v)}% (누르기·자동·챌린지)";
                default: return $"다른 오라 효과 모두 +{N(v)}%";
            }
        }

        // ── 받는 조건 ──
        public const int WaveScore = 170;  // 물결 오라: 챌린지 170점 (금메달 150점보다 조금 더)
        public const int CrownScore = 200; // 황금 왕관: 챌린지 200점 (아주 잘해야 나와요)

        public static readonly string[] Conditions =
        {
            "처음부터 가지고 있어요",
            "키캡 1,000번 누르기",
            "처음으로 +15 달성",
            "자동 타건기 Lv.10",
            "키캡 10개 부서지기",
            "강화 실패 100번",
            "2배 이벤트 풍선 10번 쓰기",
            "TP 꾸러미 20번 받기",
            $"타건 챌린지 {WaveScore}점",
            $"타건 챌린지 {CrownScore}점",
            "+30 달성",
        };

        /// <summary>받는 조건 진행도 (지금, 목표).</summary>
        public static (double now, double goal) Progress(int aura, SaveData d)
        {
            switch ((AuraId)aura)
            {
                case AuraId.Halo: return (1, 1);
                case AuraId.Ember: return (d.totalTaps, 1000);
                case AuraId.Bolt: return (d.bestLevel, 15);
                case AuraId.Ring: return (d.autoLevel, 10);
                case AuraId.Orb: return (d.breakCount, 10);
                case AuraId.Shadow: return (d.failCount, 100);
                case AuraId.Snow: return (d.eventUses, 10);
                case AuraId.Stardust: return (d.packClaims, 20);
                case AuraId.Wave: return (d.challengeBest, WaveScore);
                case AuraId.Crown: return (d.challengeBest, CrownScore);
                default: return (d.bestLevel, 30);
            }
        }

        public static bool Earned(int aura, SaveData d)
        {
            var (now, goal) = Progress(aura, d);
            return now >= goal;
        }
    }
}
