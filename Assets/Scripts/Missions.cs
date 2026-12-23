using System;
using UnityEngine;
using UnityEngine.UI;

namespace KeycapIdle
{
    /// <summary>오늘의 미션 종류.</summary>
    public enum MissionKind { Tap, Enhance, Success, Reach, Silver, Gold, HammerGood, HammerPerfect, Danger, AutoUp, Sell, Lube }

    /// <summary>
    /// 오늘의 미션: 하루 3개 (쉬움·보통·조금 어려움), 밤 12시에 바뀌어요. 광고나 돈이 필요한 미션은 없어요.
    /// 3개 다 깨면 보너스로 수리 키트 (이미 있으면 장인의 망치).
    /// </summary>
    public static class Missions
    {
        public const int Count = 3;
        // 종류별 난이도 (0 쉬움, 1 보통, 2 조금 어려움)와 기본 목표
        static readonly int[] Difficulty = { 0, 0, 1, 1, 1, 2, 1, 2, 2, 0, 1, 0 };
        static readonly int[] BaseGoal = { 300, 10, 5, 0, 1, 1, 1, 1, 2, 1, 1, 1 };

        public static int DifficultyOf(MissionKind k) => Difficulty[(int)k];

        /// <summary>지금 단계에서 나올 수 있는 미션인지.</summary>
        public static bool Available(MissionKind k, SaveData d)
        {
            switch (k)
            {
                case MissionKind.Gold: return KeycapData.Medal(d.challengeBest) >= 2; // 은메달을 받아 본 뒤
                case MissionKind.HammerGood:
                case MissionKind.HammerPerfect:
                case MissionKind.Danger: return d.level >= KeycapData.BreakFromLevel && d.level < KeycapData.MaxLevel;
                case MissionKind.Reach: return d.level < KeycapData.MaxLevel;
                case MissionKind.AutoUp: // 쉬움 미션이니까, 자동 수입 30분 안에 살 수 있을 때만
                    return d.autoLevel >= 1 && d.autoLevel < KeycapData.MaxAutoLevel
                        && KeycapData.AutoCost(d.autoLevel) <= KeycapData.AutoIncome(d.autoLevel) * 1800;
                case MissionKind.Sell: return d.bestLevel >= 10;
                default: return true;
            }
        }

        /// <summary>목표: "오늘 +N 도착"은 그날 처음 정할 때의 단계를 기준으로 (이미 깬 미션이 나오지 않게).</summary>
        public static int GoalFor(MissionKind k, SaveData d)
        {
            if (k != MissionKind.Reach) return BaseGoal[(int)k];
            int g = Math.Max(Math.Max(d.level + 2, d.bestLevel - 3), Math.Min(12, d.bestLevel + 1));
            return Mathf.Clamp(g, Math.Min(d.level + 1, KeycapData.MaxLevel), KeycapData.MaxLevel);
        }

        public static string Text(MissionKind k, int goal)
        {
            switch (k)
            {
                case MissionKind.Tap: return $"키캡 {goal}번 누르기";
                case MissionKind.Enhance: return $"강화 {goal}번 하기";
                case MissionKind.Success: return $"강화 {goal}번 성공하기";
                case MissionKind.Reach: return $"오늘 +{goal} 도착하기";
                case MissionKind.Silver: return "타건 챌린지 은메달 받기";
                case MissionKind.Gold: return "타건 챌린지 금메달 받기";
                case MissionKind.HammerGood: return "불 온도 맞추기 \"좋아요\" 이상";
                case MissionKind.HammerPerfect: return "불 온도 맞추기 \"완벽해요!\"";
                case MissionKind.Danger: return $"+15 이상에서 강화 성공 {goal}번";
                case MissionKind.AutoUp: return "자동 타건기 레벨 1번 올리기";
                case MissionKind.Sell: return "+10 이상 키캡 1번 팔기";
                case MissionKind.Lube: return "윤활유 쓰고 강화하기";
            }
            return "";
        }

        /// <summary>새 미션 3개 (쉬움 1 + 보통 1 + 조금 어려움 1). 어려운 게 없으면 보통을 하나 더.</summary>
        public static void Generate(SaveData d, int today)
        {
            d.missionDay = today;
            d.missionSwapUsed = false;
            d.missionBonus = false;
            for (int i = 0; i < Count; i++) { d.missionKind[i] = -1; d.missionProg[i] = 0; d.missionState[i] = 0; }
            for (int i = 0; i < Count; i++)
            {
                int k = Pick(d, i) ;
                if (k < 0 && i == 2) k = Pick(d, 1);
                if (k < 0) k = (int)MissionKind.Enhance;
                d.missionKind[i] = k;
                d.missionGoal[i] = GoalFor((MissionKind)k, d);
                if (k == (int)MissionKind.Reach) d.missionProg[i] = Math.Min(d.level, d.missionGoal[i]);
            }
        }

        /// <summary>그 난이도에서 아직 안 고른 미션 하나 (없으면 -1).</summary>
        public static int Pick(SaveData d, int difficulty, int except = -1)
        {
            var pool = new System.Collections.Generic.List<int>();
            for (int k = 0; k < Difficulty.Length; k++)
            {
                if (Difficulty[k] != difficulty || k == except || !Available((MissionKind)k, d)) continue;
                if (Array.IndexOf(d.missionKind, k) >= 0) continue;
                pool.Add(k);
            }
            return pool.Count == 0 ? -1 : pool[UnityEngine.Random.Range(0, pool.Count)];
        }
    }

    public partial class KeycapGame
    {
        UIButton missionBtn;

        void EnsureMissions()
        {
            if (data == null) return;
            if (Today == data.missionDay && data.missionKind[0] >= 0) return;
            // 어제 깨 놓고 안 받은 보상은 사라지지 않게 대신 받아 줘요
            string got = "";
            if (data.missionKind[0] >= 0)
            {
                bool all = MissionAllDone;
                for (int i = 0; i < Missions.Count; i++)
                    if (data.missionState[i] == 1) { got += (got == "" ? "" : " · ") + GiveMissionReward(i); data.missionState[i] = 2; }
                if (all && !data.missionBonus) got += (got == "" ? "" : " · ") + GiveMissionBonus();
            }
            Missions.Generate(data, Today);
            if (got != "") Toast($"지난 미션 보상을 받았어요!\n{got}", 3.5f);
            Save();
        }

        bool MissionClaimable
        {
            get
            {
                for (int i = 0; i < Missions.Count; i++) if (data.missionState[i] == 1) return true;
                return MissionAllDone && !data.missionBonus;
            }
        }

        bool MissionAllDone
        {
            get
            {
                for (int i = 0; i < Missions.Count; i++) if (data.missionState[i] == 0) return false;
                return true;
            }
        }

        int MissionDoneCount
        {
            get { int n = 0; for (int i = 0; i < Missions.Count; i++) if (data.missionState[i] > 0) n++; return n; }
        }

        /// <summary>미션 진행 (게임 곳곳에서 불러요).</summary>
        void MissionAdd(MissionKind k, int n = 1)
        {
            if (data == null || Today != data.missionDay) return;
            for (int i = 0; i < Missions.Count; i++)
            {
                if (data.missionKind[i] != (int)k || data.missionState[i] != 0) continue;
                data.missionProg[i] = Math.Min(data.missionGoal[i], data.missionProg[i] + n);
                if (data.missionProg[i] >= data.missionGoal[i]) MissionComplete(i);
            }
        }

        /// <summary>"오늘 +N 도착" 확인. 강화에 성공했을 때만 불러요 (높은 키캡으로 바꿔 끼기만 해서 깨지 않게).</summary>
        void MissionCheckLevel()
        {
            if (data == null || Today != data.missionDay) return;
            for (int i = 0; i < Missions.Count; i++)
            {
                if (data.missionKind[i] != (int)MissionKind.Reach || data.missionState[i] != 0) continue;
                data.missionProg[i] = Math.Max(data.missionProg[i], Math.Min(data.level, data.missionGoal[i]));
                if (data.level >= data.missionGoal[i]) MissionComplete(i);
            }
        }

        void MissionComplete(int i)
        {
            data.missionState[i] = 1;
            Play(discoverClip);
            Toast($"<color=#FFE066>미션 완료!</color>\n{Missions.Text((MissionKind)data.missionKind[i], data.missionGoal[i])}", 2.5f);
            Save();
        }

        // ── 보상 ──
        double MissionTP(float mult, double min) => Math.Max(min, Math.Ceiling(KeycapData.EnhanceCost(data.level) * mult));

        /// <summary>칸마다 보상: 쉬움 = TP(강화 값 50%), 보통 = 윤활유(있으면 TP), 조금 어려움 = 장인의 망치(+15 전엔 TP).</summary>
        (string icon, string label) MissionRewardInfo(int slot)
        {
            if (slot == 0) return ("pack1", NumberFormat.Fmt(MissionTP(0.5f, 50)) + " TP");
            if (slot == 1) return data.lube ? ("pack2", NumberFormat.Fmt(MissionTP(1f, 100)) + " TP") : ("lube", "윤활유");
            return data.level >= KeycapData.HammerFromLevel ? ("hammer", "장인의 망치") : ("pack3", NumberFormat.Fmt(MissionTP(1.5f, 150)) + " TP");
        }

        (string icon, string label) MissionBonusInfo() => !data.repairKit ? ("repair", "수리 키트") : ("hammer", "장인의 망치");

        void ClaimMission(int i)
        {
            if (data.missionState[i] != 1) return;
            data.missionState[i] = 2;
            string got = GiveMissionReward(i);
            Play(coinClip);
            Toast($"미션 보상: {got}");
            Save(); RefreshHud();
            OpenMissions();
        }

        string GiveMissionReward(int i)
        {
            string got;
            if (i == 0) { double tp = MissionTP(0.5f, 50); data.points += tp; got = "+" + NumberFormat.Fmt(tp) + " TP"; }
            else if (i == 1)
            {
                if (data.lube) { double tp = MissionTP(1f, 100); data.points += tp; got = "+" + NumberFormat.Fmt(tp) + " TP"; }
                else { data.lube = true; got = "윤활유"; }
            }
            else
            {
                if (data.level >= KeycapData.HammerFromLevel) { data.hammerTickets++; got = "장인의 망치"; }
                else { double tp = MissionTP(1.5f, 150); data.points += tp; got = "+" + NumberFormat.Fmt(tp) + " TP"; }
            }
            return got;
        }

        string GiveMissionBonus()
        {
            if (!data.repairKit) { data.repairKit = true; return "수리 키트"; }
            data.hammerTickets++;
            return "장인의 망치";
        }

        void ClaimMissionBonus()
        {
            if (!MissionAllDone || data.missionBonus) return;
            data.missionBonus = true;
            string got = GiveMissionBonus();
            Play(discoverClip);
            Toast($"<color=#FFE066>오늘의 미션 다 깼어요!</color>\n보너스: {got}", 3f);
            Save(); RefreshHud();
            OpenMissions();
        }

        void SwapMission(int i)
        {
            if (data.missionSwapUsed || data.missionState[i] != 0) return;
            int old = data.missionKind[i];
            int diff = Missions.DifficultyOf((MissionKind)old);
            int k = Missions.Pick(data, diff, old);
            if (k < 0) { Play(errorClip); Toast("지금은 바꿀 미션이 없어요"); return; }
            data.missionKind[i] = k;
            data.missionGoal[i] = Missions.GoalFor((MissionKind)k, data);
            data.missionProg[i] = k == (int)MissionKind.Reach ? Math.Min(data.level, data.missionGoal[i]) : 0;
            data.missionSwapUsed = true;
            Play(coinClip);
            Save();
            OpenMissions();
        }

        // ── 화면 ──
        void BuildMissionBtn(RectTransform bar, Vector2 pos)
        {
            missionBtn = UI.Btn(bar, "", Palette.Plate, 28, OpenMissions);
            UI.Place(missionBtn.Image.rectTransform, new Vector2(0, 1), pos, new Vector2(124, 88));
        }

        void RefreshMissionBtn()
        {
            if (missionBtn.Image == null || data == null) return;
            bool claim = MissionClaimable;
            missionBtn.Label.text = claim ? "미션\n<size=22><color=#FFE066>받기!</color></size>" : $"미션\n<size=22>{MissionDoneCount}/{Missions.Count}</size>";
            missionBtn.Image.color = claim ? KeycapTier.Hex("#D8404E") : Palette.Plate;
            missionBtn.Image.rectTransform.localScale = claim ? Vector3.one * (1f + 0.05f * Mathf.Sin(Time.unscaledTime * 5f)) : Vector3.one;
        }

        void OpenMissions()
        {
            if (challenge != null) return;
            EnsureMissions();
            var win = OpenPanel("오늘의 미션", 1260);
            var sub = UI.Label(win, "밤 12시에 새 미션으로 바뀌어요  ·  하기 싫은 미션은 하루 1번 바꿀 수 있어요", 28, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -118), new Vector2(880, 46));
            UI.BestFit(sub, 16);

            for (int i = 0; i < Missions.Count; i++)
            {
                int slot = i;
                var kind = (MissionKind)data.missionKind[i];
                int goal = data.missionGoal[i], prog = data.missionProg[i], state = data.missionState[i];
                var row = UI.Img(win, state == 2 ? Palette.Socket : Palette.Row).rectTransform;
                UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, -180 - i * 225), new Vector2(880, 205));

                var (icon, rewardLabel) = MissionRewardInfo(i);
                var ic = IconImage(row, icon);
                UI.Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(20, 0), new Vector2(120, 120));
                if (state == 2) ic.color = new Color(1, 1, 1, 0.35f);

                string[] diffName = { "쉬움", "보통", "조금 어려움" };
                string[] diffCol = { "#7FE0A0", "#FFE066", "#FF9A5A" };
                int diff = Math.Min(i, 2);
                var title = UI.Label(row, $"<size=24><color={diffCol[diff]}>{diffName[diff]}</color></size>\n{Missions.Text(kind, goal)}", 34, Color.white, TextAnchor.UpperLeft);
                UI.Place(title.rectTransform, new Vector2(0, 1), new Vector2(160, -18), new Vector2(480, 96));
                title.rectTransform.pivot = new Vector2(0, 1); title.rectTransform.anchoredPosition = new Vector2(160, -18);
                UI.BestFit(title, 20);

                // 진행 바
                float k = goal <= 0 ? 1f : Mathf.Clamp01((float)prog / goal);
                var barBg = UI.Img(row, KeycapTier.Hex("#14162E"), true, 0.6f).rectTransform;
                UI.Place(barBg, new Vector2(0, 0), new Vector2(160, 52), new Vector2(380, 26));
                barBg.pivot = new Vector2(0, 0); barBg.anchoredPosition = new Vector2(160, 52);
                var fill = UI.Img(barBg, state > 0 ? Palette.Green : Palette.Yellow, true, 0.6f).rectTransform;
                UI.Anchors(fill, 0, 0, Mathf.Max(0.04f, state > 0 ? 1f : k), 1);
                fill.offsetMin = fill.offsetMax = Vector2.zero;
                string progText = kind == MissionKind.Reach ? $"+{Math.Min(prog, goal)} / +{goal}" : $"{Math.Min(prog, goal)} / {goal}";
                var pt = UI.Label(row, state > 0 ? "완료!" : progText, 26, state > 0 ? Palette.Green : Color.white, TextAnchor.MiddleLeft);
                UI.Place(pt.rectTransform, new Vector2(0, 0), new Vector2(552, 48), new Vector2(120, 34));
                pt.rectTransform.pivot = new Vector2(0, 0); pt.rectTransform.anchoredPosition = new Vector2(552, 48);
                var rw = UI.Label(row, $"보상: <color=#FFE066>{rewardLabel}</color>", 24, Palette.SubText, TextAnchor.MiddleLeft, FontStyle.Normal);
                UI.Place(rw.rectTransform, new Vector2(0, 0), new Vector2(160, 12), new Vector2(480, 34));
                rw.rectTransform.pivot = new Vector2(0, 0); rw.rectTransform.anchoredPosition = new Vector2(160, 12);

                UIButton b;
                if (state == 1) b = UI.Btn(row, "받기", Palette.Green, 38, () => ClaimMission(slot));
                else if (state == 2) b = UI.Btn(row, "받음", Palette.Disabled, 34, () => { });
                else if (!data.missionSwapUsed) b = UI.Btn(row, "바꾸기\n<size=22>하루 1번</size>", KeycapTier.Hex("#3A3F66"), 30, () => SwapMission(slot));
                else b = UI.Btn(row, "하는 중", Palette.Disabled, 30, () => Toast("미션을 깨면 받을 수 있어요"));
                UI.Place(b.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(170, 110));
            }

            // 3개 다 깨면 보너스
            var box = UI.Img(win, Palette.Plate).rectTransform;
            UI.Place(box, new Vector2(0.5f, 1), new Vector2(0, -860), new Vector2(880, 170));
            var (bIcon, bLabel) = MissionBonusInfo();
            var bic = IconImage(box, bIcon);
            UI.Place(bic.rectTransform, new Vector2(0, 0.5f), new Vector2(24, 0), new Vector2(120, 120));
            string dots = "";
            for (int i = 0; i < Missions.Count; i++) dots += data.missionState[i] > 0 ? "<color=#5FE0A0>●</color>" : "<color=#5A5F9A>●</color>";
            var bt = UI.Label(box, data.missionBonus ? $"오늘 보너스 받았어요!\n<size=28>내일 또 만나요</size>"
                : $"3개 다 깨면 <color=#FFE066>{bLabel}</color>!\n<size=34>{dots}</size>", 34, Color.white, TextAnchor.MiddleLeft);
            UI.Place(bt.rectTransform, new Vector2(0, 0.5f), new Vector2(165, 0), new Vector2(480, 140));
            bt.rectTransform.pivot = new Vector2(0, 0.5f); bt.rectTransform.anchoredPosition = new Vector2(165, 0);
            bool bonusReady = MissionAllDone && !data.missionBonus;
            var bb = UI.Btn(box, data.missionBonus ? "받음" : "받기", bonusReady ? KeycapTier.Hex("#D8404E") : Palette.Disabled, 38, () =>
            {
                if (bonusReady) ClaimMissionBonus();
                else if (!data.missionBonus) Toast($"미션을 {Missions.Count - MissionDoneCount}개 더 깨면 받아요!");
            });
            UI.Place(bb.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(170, 110));
        }
    }
}
