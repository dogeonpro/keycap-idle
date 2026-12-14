using System;
using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 키캡 종류 (키캡 트리 + 히든 키캡).
    /// - 트리 키캡 6개: 위 키캡을 마스터(목표 단계 처음 도착)해야 아래 키캡이 열려요.
    /// - 히든 키캡 6개: 트리 밖. 조건을 깨면 열려요 (도감에는 ??? 로 숨어 있음).
    /// - 모양은 키캡 종류가, 색·재질은 강화 단계가 정해요 ("말랑 모양 알루미늄 키캡").
    /// - 키캡마다 강화 단계를 따로 가지고, 끼고 있는 키캡의 특징만 적용돼요.
    /// - 마스터한 트리 키캡 1개마다 모든 TP +5% (영구).
    /// </summary>
    public enum CapKind { Basic, Soft, Type, Gaming, Retro, Space, Cat, Glitch, Glass, Dino, Esc, Galaxy }

    public static class CapKinds
    {
        public const int Count = 12;
        public const int TreeCount = 6;
        public const float MasterBonus = 0.05f; // 마스터 1개당 모든 TP +5%

        public static readonly string[] Names =
            { "기본", "말랑", "타자기", "게이밍", "레트로", "황금 스페이스바", "고양이 발", "글리치", "깨진 유리", "공룡", "무지개 ESC", "우주" };

        /// <summary>히든 키캡 윗면 글자 (트리 키캡은 단계 이름이 찍혀요).</summary>
        public static readonly string[] Legends = { null, null, null, null, null, null, "냥", "ERR", "!", "공룡", "ESC", "우주" };

        /// <summary>히든 키캡 고유 색 (단계 색과 섞어요).</summary>
        public static readonly string[] Tints = { null, null, null, null, null, null, "#FFC7D9", "#20222C", "#BFE9FF", "#6DB54A", "#C7B8FF", "#2A2D6E" };

        /// <summary>마스터 단계 (트리 키캡만).</summary>
        public static readonly int[] MasterLevel = { 20, 20, 20, 22, 25, 30, 0, 0, 0, 0, 0, 0 };

        /// <summary>열리는 조건: 이 키캡들을 모두 마스터.</summary>
        public static readonly int[][] Parents =
        {
            new int[0], new[] { 0 }, new[] { 0 }, new[] { 0 }, new[] { 1, 2 }, new[] { 0, 1, 2, 3, 4 },
            new int[0], new int[0], new int[0], new int[0], new int[0], new int[0],
        };

        /// <summary>
        /// 3D 모양: 아래 너비, 아래 깊이, 아래 둥글기, 위 너비, 위 깊이, 위 둥글기, 높이, 오목함, 윗면 앞뒤, 모서리, 크기.
        /// </summary>
        public static readonly float[][] Shapes =
        {
            new[] { 1f, 1f, 0.12f, 0.72f, 0.68f, 0.16f, 0.56f, 0.035f, 0.04f, 0.07f, 1f },          // 기본 (지금 모양)
            new[] { 0.98f, 0.98f, 0.3f, 0.84f, 0.82f, 0.32f, 0.52f, 0.02f, 0f, 0.14f, 1f },          // 말랑 (둥글둥글)
            new[] { 0.92f, 0.92f, 0.459f, 0.8f, 0.8f, 0.399f, 0.34f, 0.03f, 0f, 0.05f, 1f },          // 타자기 (동그란 키)
            new[] { 1.02f, 1f, 0.1f, 0.94f, 0.92f, 0.1f, 0.26f, 0.005f, 0f, 0.035f, 1f },            // 게이밍 (납작)
            new[] { 1f, 1f, 0.14f, 0.64f, 0.64f, 0.2f, 0.84f, 0.06f, 0f, 0.13f, 1f },                // 레트로 SA (높고 둥근 윗면)
            new[] { 2.1f, 1f, 0.12f, 1.82f, 0.68f, 0.16f, 0.56f, 0.035f, 0.04f, 0.07f, 0.62f },      // 스페이스바 (넓음)
            new[] { 0.98f, 0.98f, 0.3f, 0.84f, 0.82f, 0.32f, 0.52f, 0.02f, 0f, 0.14f, 1f },          // 고양이 발 (말랑 모양)
            new[] { 1f, 1f, 0.12f, 0.72f, 0.68f, 0.16f, 0.56f, 0.035f, 0.04f, 0.07f, 1f },          // 글리치
            new[] { 1f, 1f, 0.12f, 0.72f, 0.68f, 0.16f, 0.56f, 0.035f, 0.04f, 0.07f, 1f },          // 깨진 유리
            new[] { 1f, 1f, 0.14f, 0.64f, 0.64f, 0.2f, 0.84f, 0.06f, 0f, 0.13f, 1f },                // 공룡 (SA 모양)
            new[] { 1f, 1f, 0.12f, 0.72f, 0.68f, 0.16f, 0.56f, 0.035f, 0.04f, 0.07f, 1f },          // 무지개 ESC
            new[] { 0.92f, 0.92f, 0.459f, 0.8f, 0.8f, 0.399f, 0.34f, 0.03f, 0f, 0.05f, 1f },          // 우주 (동그란 모양)
        };

        /// <summary>끼고 있을 때 특징.</summary>
        public static readonly string[] Traits =
        {
            "특징 없음 · 모든 키캡의 시작",
            "실패하면 장인 게이지 +30% 더",
            "누를 때 TP +25%",
            "자동 타건기 TP +25%",
            "판매가 +30%",
            "누르기·자동·판매·게이지 모두 +20%",
            "누를 때 TP +20%",
            "실패하면 강화 비용 10% 돌려받기",
            "부서질 확률 20% 줄이기",
            "챌린지 보상 +30%",
            "미접속 보상 시간 +30분",
            "모든 TP +10%",
        };

        public static string IconName(int k) => "cap" + k;
        public static bool IsHidden(int k) => k >= TreeCount;
        public static string FullName(int k) => Names[k] + " 키캡";

        // ── 조건 ──

        public static bool Mastered(SaveData d, int k) => !IsHidden(k) && d.capBest[k] >= MasterLevel[k];

        public static int MasteredCount(SaveData d)
        {
            int n = 0;
            for (int k = 0; k < TreeCount; k++) if (Mastered(d, k)) n++;
            return n;
        }

        /// <summary>지금 열 수 있는지 (조건만 봄. 알림은 capOpen으로 따로).</summary>
        public static bool Earned(SaveData d, int k)
        {
            if (!IsHidden(k))
            {
                foreach (int p in Parents[k]) if (!Mastered(d, p)) return false;
                return true;
            }
            var (now, goal) = Progress(d, k);
            return now >= goal;
        }

        /// <summary>히든 키캡 조건 진행도.</summary>
        public static (double now, double goal) Progress(SaveData d, int k)
        {
            switch ((CapKind)k)
            {
                case CapKind.Cat: return (d.totalTaps, 50000);
                case CapKind.Glitch: return (d.maxFailStreak, 7);
                case CapKind.Glass: return (d.breakCount, 30);
                case CapKind.Dino: return (d.challengeBest, 230);
                case CapKind.Esc: return (d.attendCount, 28);
                case CapKind.Galaxy:
                    int owned = 0; foreach (int l in d.auraLevel) if (l > 0) owned++;
                    return (owned, Auras.Count);
            }
            return (0, 1);
        }

        /// <summary>열리는 조건 설명.</summary>
        public static string Condition(int k)
        {
            switch ((CapKind)k)
            {
                case CapKind.Cat: return "키캡 5만 번 누르기";
                case CapKind.Glitch: return "강화 7번 연속 실패";
                case CapKind.Glass: return "키캡 30번 부서지기";
                case CapKind.Dino: return "타건 챌린지 230점";
                case CapKind.Esc: return "출석 선물 28번 받기";
                case CapKind.Galaxy: return "오라 11개 모두 모으기";
            }
            if (Parents[k].Length == 0) return "처음부터 있어요";
            var s = "";
            foreach (int p in Parents[k]) s += (s == "" ? "" : ", ") + Names[p];
            return s + " 마스터";
        }

        // ── 효과 (끼고 있는 키캡 특징 + 마스터 보너스) ──

        static int K(SaveData d) => d.capKind;
        public static float TapMult(SaveData d) => K(d) == (int)CapKind.Type ? 1.25f : K(d) == (int)CapKind.Cat || K(d) == (int)CapKind.Space ? 1.2f : 1f;
        public static float AutoMult(SaveData d) => K(d) == (int)CapKind.Gaming ? 1.25f : K(d) == (int)CapKind.Space ? 1.2f : 1f;
        public static float SellMult(SaveData d) => K(d) == (int)CapKind.Retro ? 1.3f : K(d) == (int)CapKind.Space ? 1.2f : 1f;
        public static float GaugeMult(SaveData d) => K(d) == (int)CapKind.Soft ? 1.3f : K(d) == (int)CapKind.Space ? 1.2f : 1f;
        public static float BreakMult(SaveData d) => K(d) == (int)CapKind.Glass ? 0.8f : 1f;
        public static float RefundAdd(SaveData d) => K(d) == (int)CapKind.Glitch ? 0.1f : 0f;
        public static float ChallengeMult(SaveData d) => K(d) == (int)CapKind.Dino ? 1.3f : 1f;
        public static float OfflineBonusSeconds(SaveData d) => K(d) == (int)CapKind.Esc ? 30 * 60 : 0;

        /// <summary>모든 TP 배수: 마스터 1개당 +5%, 우주 키캡을 끼면 +10% 더.</summary>
        public static float AllMult(SaveData d) =>
            1f + MasterBonus * MasteredCount(d) + (K(d) == (int)CapKind.Galaxy ? 0.1f : 0f);

        /// <summary>히든 키캡 색을 단계 색과 섞어요 (트리 키캡은 단계 색 그대로).</summary>
        public static Color Tinted(int k, Color tierColor)
        {
            if (Tints[k] == null) return tierColor;
            var t = KeycapTier.Hex(Tints[k]);
            var c = Color.Lerp(tierColor, t, 0.65f);
            c.a = tierColor.a;
            return c;
        }
    }
}
