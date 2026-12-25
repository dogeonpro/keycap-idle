using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KeycapIdle
{
    /// <summary>
    /// 키캡키우기 - 게임 본체. 아무 씬에서나 Play를 누르면 자동으로 생성됩니다 (Boot 참고).
    ///
    /// 핵심 루프:
    ///   키캡 누르기(타건) → TP 모으기 → 강화 도전(성공 +1 / 실패 유지 / +10부터는 파괴 위험)
    ///   → 높은 단계일수록 누를 때 TP↑, 판매가↑ → 팔아서 TP 벌고 다시 강화
    /// </summary>
    public partial class KeycapGame : MonoBehaviour
    {
        public const string SaveKey = "keycap_enhance_save_v2";
        double OfflineCapSeconds => 60 * 60 + Auras.OfflineBonusSeconds(data) + CapKinds.OfflineBonusSeconds(data); // 오프라인 보상 최대 1시간 (+후광 오라)
        const float BoostSeconds = 60f;
        const int SellConfirmFromLevel = 5;

        /// <summary>
        /// [테스트용] 왼쪽 위 "초기화"·"+1억 TP" 버튼. PC에서만 보여요.
        /// 안드로이드 앱에는 절대 안 나와요 (깜빡하고 출시하는 일이 없게 저절로 꺼져요).
        /// </summary>
#if UNITY_ANDROID || UNITY_IOS
        static readonly bool ShowTestResetButton = false;
#else
        static readonly bool ShowTestResetButton = true;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<KeycapGame>() == null)
                new GameObject("KeycapGame").AddComponent<KeycapGame>();
        }

        SaveData data;
        bool isNewGame, enhancing;
        float boostLeft, saveTimer, hudTimer, toastTimer;
        double shownPoints = -1; // 화면에 보이는 TP (진짜 값을 향해 촤라락 올라가요)
        long shownWhole = -1;
        float pointsPop;         // 누를 때 TP 숫자가 살짝 커졌다 돌아옴

        AudioSource sfx, music;
        AudioClip heartbeatClip;
        AudioClip[][] switchClips; // [축 종류][여러 키 녹음]
        AudioClip successClip, discoverClip, coinClip, errorClip, tickClip, crashClip;

        RectTransform effectsLayer, panelLayer, keycapHolder;
        KeycapView keycap;      // 2D 대체용
        Keycap3D cap3d;         // 3D 키캡
        RectTransform capVisual; // 화면에 보이는 키캡 (흔들기/튕기기 대상)
        Image glow;
        Image boostFire;        // 광고 2배 중 키캡 화면 테두리 불꽃
        Material boostFireMat;
        float boostFireAmt;
        Text pointsText, subText, nameText, hintText, successText, breakText, sellText;
        UIButton enhanceBtn, sellBtn, shieldBtn, lubeBtn;
        GameObject gaugeRoot;
        RectTransform gaugeFill;
        Text gaugeText;
        Text toastText;
        CanvasGroup toastGroup;
        GameObject openPanel;
        Action panelDismiss;
        Coroutine punchCo;
        TapChallenge challenge;
        UIButton challengeBtn;
        UIButton soundBtn;

        // ───────────────────────── 생명주기 ─────────────────────────

        void Awake()
        {
            Application.targetFrameRate = 60;
            EnsureEventSystemAndListener();

            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            sfx.volume = 0.8f;
            switchClips = new[]
            {
                SoundSynth.SwitchSet(SwitchType.Red),
                SoundSynth.SwitchSet(SwitchType.Brown),
                SoundSynth.SwitchSet(SwitchType.Blue),
            };
            successClip = SoundSynth.Notes("success", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.07f, 0.2f);
            discoverClip = SoundSynth.Notes("discover", new[] { 783.99f, 1046.5f, 1318.5f, 1568f }, 0.09f, 0.3f);
            coinClip = SoundSynth.Pop();
            errorClip = SoundSynth.Error();
            tickClip = SoundSynth.Tick();
            crashClip = SoundSynth.Crash();
            heartbeatClip = SoundSynth.Heartbeat();

            Load();
            ResolvePending();
            InitPurchases();
            StartMusic();
            ApplyVolume();
            Haptics.Off = data.vibeOff;
            BuildUI();
            RefreshKeycap();
            RefreshHud();
        }

        void Start()
        {
            CheckOffline();
            if (isNewGame && data.tutorialStep >= TutorialDone) Toast("키캡을 눌러서 TP를 모으고,\n강화해서 최고의 키캡을 만들어 보세요!", 4f);
            if (data.offlinePending >= 1) offlineShow = true;
            if (pendingMsg != null) Toast(pendingMsg, 4f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (boostLeft > 0) boostLeft = Mathf.Max(0, boostLeft - dt);
            ApplySafeArea();
            UpdateEventBubble(dt);
            UpdatePassBadge(dt);
            UpdateNameFlair();
            UpdateBoostFire(dt);
            data.points += AutoRate() * dt;

            HandleKeyboard();

            // 높은 단계 키캡은 은은하게 빛남
            if (glow != null)
            {
                float strength = Mathf.InverseLerp(5, KeycapData.MaxLevel, data.level);
                var c = KeycapData.Tier(data.level).Top;
                glow.color = new Color(c.r, c.g, c.b, strength * (0.35f + 0.15f * Mathf.Sin(Time.time * 3f)));
            }

            saveTimer += dt;
            if (saveTimer >= 5f) { saveTimer = 0; ClampTimers(); Save(); }

            hudTimer += dt;
            if (hudTimer >= 0.1f) { hudTimer = 0; RefreshHud(); CheckAuraUnlocks(); CheckKeycapUnlocks(); EnsureMissions(); }
            UpdatePendingPanels(dt);
            UpdatePointsText(dt);
            UpdateTutorial(dt);
            UpdateAutoEnhance(dt);
            RefreshAttendBtn();
            RefreshMissionBtn();
            if (!attendAutoShown && !offlineShow && data.offerLevel <= 0 && AttendReady && openPanel == null && !enhancing && challenge == null
                && data.tutorialStep >= 2 && Time.timeSinceLevelLoad > 1.5f)
            {
                attendAutoShown = true; // 하루 처음 들어오면 한 번 저절로 열어 줘요
                OpenAttendance();
            }

            if (toastTimer > 0)
            {
                toastTimer -= Time.unscaledDeltaTime;
                toastGroup.alpha = Mathf.Clamp01(toastTimer / 0.3f);
            }
        }

        /// <summary>PC에서는 진짜 키보드 아무 키나 눌러도 타건! (Esc는 창 닫기)</summary>
        void HandleKeyboard()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (suspense) // 결과 기다리는 중: 아무 키나 누르면 결과 보기
            {
                if (Input.anyKeyDown && !Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1) && !Input.GetMouseButtonDown(2)) suspenseTap = true;
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape)) { if (openPanel != null) DismissPanel(); else AskQuit(); return; } // 안드로이드 뒤로 가기
            if (!Input.anyKeyDown || openPanel != null) return;
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) return;
            if (Input.touchCount > 0) return;
            TapKeycap();
#endif
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Save();
            else if (data != null && pointsText != null && !AdService.IsShowing) CheckOffline(); // 광고를 보고 돌아온 건 빼고
        }

        void OnApplicationQuit() => Save();

        [ContextMenu("세이브 초기화")]
        void ResetSave()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            data = SaveData.NewGame();
            RefreshKeycap();
            RefreshHud();
        }

        // ───────────────────────── 저장 / 오프라인 보상 ─────────────────────────

        void Load()
        {
            string json = PlayerPrefs.GetString(SaveKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try { data = JsonUtility.FromJson<SaveData>(json); }
                catch { data = null; }
            }
            if (data == null)
            {
                data = SaveData.NewGame();
                isNewGame = true;
            }
            data.Normalize();
            ClampTimers();
            if (!isNewGame && data.tutorialStep == 0 && data.totalTaps > 50) data.tutorialStep = TutorialDone; // 예전부터 하던 친구는 안내 건너뜀
        }

        void Save()
        {
            if (data == null) return;
            data.lastSaveTicks = DateTime.UtcNow.Ticks;
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        void CheckOffline()
        {
            long now = DateTime.UtcNow.Ticks;
            long last = data.lastSaveTicks;
            data.lastSaveTicks = now;
            if (last <= 0 || now <= last) return;

            double elapsed = (now - last) / (double)TimeSpan.TicksPerSecond;
            if (elapsed < 60) return;
            data.offlinePending += AutoRate(false) * Math.Min(elapsed, OfflineCapSeconds); // 받기 전에 꺼도 안 사라져요
            offlineShow = true;
            Save();
        }

        bool offlineShow;        // "다녀오셨군요!" 창을 띄워야 함 (강화·챌린지·다른 창이 끝나면)
        GameObject offlinePanel, offerPanel;
        float offerWait;

        /// <summary>미뤄 둔 창 띄우기: 부서진 키캡 고치기 → 다녀오셨군요. 다른 일을 하는 중이면 기다려요.</summary>
        void UpdatePendingPanels(float dt)
        {
            if (enhancing || challenge != null || AdService.IsShowing) return;
            if (data.offerLevel > 0)
            {
                if (openPanel != null && (openPanel == offerPanel || openPanel == offlinePanel)) return;
                offerWait -= dt;
                if (offerWait <= 0) OfferRepair(data.offerLevel);
                return;
            }
            if (!offlineShow || openPanel != null) return;
            offlineShow = false;
            ShowOfflinePopup(data.offlinePending);
        }

        // ───────────────────────── 경제 ─────────────────────────

        double BoostMult => boostLeft > 0 ? 2 : 1;
        double TapGain => KeycapData.TapValue(data.level) * BoostMult * Auras.TapMult(data) * Auras.AllMult(data) * CapKinds.TapMult(data) * CapKinds.AllMult(data);

        double AutoRate(bool withBoost = true)
        {
            double r = KeycapData.AutoIncome(data.autoLevel) * Auras.AutoMult(data) * Auras.AllMult(data) * CapKinds.AutoMult(data) * CapKinds.AllMult(data); // 오라·키캡 보너스
            if (withBoost && IsActive(data.overclockUntil)) r *= 2; // 오버클럭 칩
            return withBoost ? r * BoostMult : r;
        }

        bool Spend(double cost)
        {
            if (data.points < cost)
            {
                Fail("TP가 부족해요! 키캡을 눌러서 모아 보세요");
                return false;
            }
            data.points -= cost;
            return true;
        }

        // ───────────────────────── 플레이어 행동 ─────────────────────────

        void TapKeycap()
        {
            double gain = TapGain;
            bool crit = UnityEngine.Random.value < Auras.CritChance(data); // 반짝이 불티 오라
            if (crit) gain *= Auras.CritMult;
            data.points += gain;
            data.totalTaps++;
            MissionAdd(MissionKind.Tap);
            PlayTap();
            if (cap3d != null) cap3d.Press();
            Punch(crit ? 0.1f : 0.04f);
            if (crit) FloatText(keycapHolder.position, "크리티컬! +" + NumberFormat.Fmt(gain), Auras.ColorOf((int)AuraId.Ember), 70);
            else FloatText(keycapHolder.position, "+" + NumberFormat.Fmt(gain), Color.white, 56);
            pointsPop = 1f;
            RefreshHud();
        }

        // ── 자동 강화: +15 이상에서 부서져 본 친구가 다시 올라갈 때 편하게 ──
        // 부서짐은 +15부터만 생기니까 "부서진 적 있음" = "+15 이상에서 부서져 봄".
        // 한 번에 +15로 가지 않고, TP가 모이는 대로 1단계씩 평소처럼 강화해요 (연출도 그대로).
        UIButton autoEnhBtn;
        bool autoEnhanceOn;
        float autoEnhanceWait;

        /// <summary>부서져서 +0부터 다시 할 때만 (키캡을 바꿔 끼거나 수리하면 안 나와요).</summary>
        bool AutoEnhanceUnlocked => data.breakCount > 0 && data.autoEnhanceReady;

        void ToggleAutoEnhance()
        {
            if (!AutoEnhanceUnlocked || data.level >= KeycapData.AutoEnhanceMax) return;
            autoEnhanceOn = !autoEnhanceOn;
            autoEnhanceWait = 0.2f;
            Toast(autoEnhanceOn ? $"자동 강화 시작!\nTP가 모이면 알아서 강화해요 (+{KeycapData.AutoEnhanceMax}에서 멈춰요)" : "자동 강화를 껐어요", 2f);
            RefreshHud();
        }

        void UpdateAutoEnhance(float dt)
        {
            if (!autoEnhanceOn) return;
            if (!AutoEnhanceUnlocked) { autoEnhanceOn = false; return; } // 초기화 등
            if (data.level >= KeycapData.AutoEnhanceMax)
            {
                autoEnhanceOn = false;
                data.autoEnhanceReady = false;
                Toast($"+{KeycapData.AutoEnhanceMax} 도착! 자동 강화 끝\n여기부터는 직접 강화해요", 3f);
                RefreshHud();
                return;
            }
            if (enhancing || openPanel != null || challenge != null) { autoEnhanceWait = 0.35f; return; }
            autoEnhanceWait -= dt;
            if (autoEnhanceWait > 0) return;
            if (data.points < KeycapData.EnhanceCost(data.level)) return; // TP 모일 때까지 기다림 (키캡을 누르면 빨라져요)
            autoEnhanceWait = 0.35f; // 결과를 볼 틈
            OnEnhance();
        }

        void OnEnhance()
        {
            if (enhancing || data.offerLevel > 0) return; // 부서진 키캡을 고칠지 먼저 골라요
            if (data.level >= KeycapData.MaxLevel) { Fail("이미 최고 단계예요! 대단해요!"); return; }
            // 장인의 망치가 있으면: 강화하기 전에 불 온도 맞추기 먼저 (끝나면 바로 강화)
            if (!skipHammer && HammerUsable && data.points >= KeycapData.EnhanceCost(data.level)) { OpenForge(); return; }
            skipHammer = false;
            if (!Spend(KeycapData.EnhanceCost(data.level))) return;
            StartCoroutine(EnhanceCo());
        }

        bool skipHammer; // 망치 게임이 끝났거나 "망치 없이 강화"를 눌렀을 때 1번

        /// <summary>지금 강화하기를 누르면 망치 게임이 나올지.</summary>
        bool HammerUsable => data.hammerTickets > 0 && data.hammerBonus <= 0 && data.level >= KeycapData.HammerFromLevel
            && data.level < KeycapData.MaxLevel && KeycapData.EffectiveChance(data.level, data.gauge, data.lube) < 1f;

        void EnhanceAfterForge()
        {
            ClosePanel();
            skipHammer = true;
            OnEnhance();
        }

        IEnumerator EnhanceCo()
        {
            enhancing = true;
            data.enhanceCount++;
            MissionAdd(MissionKind.Enhance);
            if (data.lube && data.gauge < 100f) MissionAdd(MissionKind.Lube);
            RefreshHud();

            // 두근두근 연출
            for (int i = 0; i < 6; i++)
            {
                sfx.pitch = 1f + i * 0.08f;
                sfx.PlayOneShot(tickClip);
                if (cap3d != null) cap3d.SetShake(0.008f + i * 0.006f); // 3D 키캡만 덜덜
                for (float t = 0; t < 0.12f; t += Time.deltaTime)
                {
                    if (cap3d == null)
                    {
                        float amp = 4 + i * 3;
                        capVisual.anchoredPosition = new Vector2(UnityEngine.Random.Range(-amp, amp), UnityEngine.Random.Range(-amp, amp));
                    }
                    yield return null;
                }
            }
            if (cap3d != null) cap3d.SetShake(0);
            capVisual.anchoredPosition = Vector2.zero;

            int from = data.level;
            bool guaranteed = data.gauge >= 100f;
            var result = Roll(from, data.gauge, data.lube, data.hammerBonus, CapKinds.BreakMult(data));
            if (testForce != 0) { result = (EnhanceResult)(testForce - 1); testForce = 0; } // 테스트용
            bool shieldUsed = false;
            if (result == EnhanceResult.Break && data.shield)
            {
                result = EnhanceResult.Keep;
                shieldUsed = true;
            }

            // +20부터: 성공이나 파괴가 나오면 바로 안 보여 주고, 화면을 한 번 더 눌러야 결과가 나와요
            if (from >= SuspenseFrom && !guaranteed && (result == EnhanceResult.Success || result == EnhanceResult.Break))
            {
                data.pendingResult = result == EnhanceResult.Success ? 1 : 2; // 기다리다 게임을 꺼도 결과는 그대로
                data.pendingFrom = from;
                Save();
                yield return SuspenseCo();
                data.pendingResult = 0;
            }
            if (result != EnhanceResult.Success)
            {
                data.failCount++;
                data.failStreak++;
                data.maxFailStreak = Math.Max(data.maxFailStreak, data.failStreak);
                double refund = Math.Floor(KeycapData.EnhanceCost(from) * (Auras.RefundRate(data) + CapKinds.RefundAdd(data))); // 그림자 오라 + 글리치 키캡
                if (refund >= 1)
                {
                    data.points += refund;
                    FloatText(keycapHolder.position, $"돌려받기 +{NumberFormat.Fmt(refund)} TP", Auras.ColorOf((int)AuraId.Shadow), 44);
                }
            }
            if (!guaranteed) data.lube = false; // 윤활유는 결과와 상관없이 1번 쓰면 끝 (게이지로 무조건 성공할 땐 아껴 둬요)
            data.hammerBonus = 0; // 망치 보너스도 1번
            if (data.shield && !guaranteed && from >= KeycapData.BreakFromLevel)
                data.shield = false; // 위험 구간에서 강화하면 결과와 상관없이 보호 테이프 1회 소모

            switch (result)
            {
                case EnhanceResult.Success:
                    data.level++;
                    MissionAdd(MissionKind.Success);
                    MissionCheckLevel();
                    if (from >= KeycapData.BreakFromLevel) MissionAdd(MissionKind.Danger);
                    if (data.level >= KeycapData.AutoEnhanceMax) data.autoEnhanceReady = false;
                    data.failStreak = 0;
                    data.capBest[data.capKind] = Math.Max(data.capBest[data.capKind], data.level);
                    if (KeycapData.SuccessChance(from) < 1f) data.gauge = 0; // 원래 100%인 단계에선 게이지를 아껴 둠
                    Play(successClip);
                    Haptics.Success();
                    Punch(-0.18f);
                    if (cap3d != null) { cap3d.Spin(); cap3d.FriendCheer(); }
                    BigResult(guaranteed ? "장인의 손길!" : "강화 성공!", guaranteed ? Palette.Yellow : Palette.Green);
                    if (guaranteed) Toast("장인 게이지가 가득 차서 무조건 성공!");
                    Sparkles();
                    CheckRecord(from);
                    break;
                case EnhanceResult.Keep:
                    data.gauge = Mathf.Min(100f, data.gauge + KeycapData.GaugeFillPerFail(from) * Auras.GaugeMult(data) * CapKinds.GaugeMult(data));
                    Play(errorClip);
                    Haptics.Fail();
                    if (cap3d != null) cap3d.FriendSad();
                    if (shieldUsed)
                    {
                        BigResult("보호 테이프 발동!", Palette.Purple);
                        Toast("보호 테이프가 키캡을 지켜줬어요!");
                    }
                    else BigResult("강화 실패", Palette.SubText);
                    if (data.gauge >= 100f) Toast("장인 게이지 가득! 다음 강화는 무조건 성공해요", 2.5f);
                    break;
                case EnhanceResult.Break:
                    Play(crashClip);
                    if (cap3d != null) cap3d.FriendSad();
                    Haptics.Break();
                    data.breakCount++;
                    data.gauge = 0;
                    Shards(from);
                    if (data.repairKit)
                    {
                        // 수리 키트: +0까지 떨어지지 않고 몇 단계만 내려감 (높을수록 많이)
                        data.repairKit = false;
                        data.level = Mathf.Max(0, from - KeycapData.RepairDrop(from));
                        BigResult("수리 키트 발동!", KeycapTier.Hex("#FF8A8A"));
                        Toast($"부서졌지만 수리 키트로 고쳤어요!\n+{from} → +{data.level}", 3f);
                    }
                    else
                    {
                        data.level = 0;
                        data.autoEnhanceReady = true;
                        BigResult("파괴...", Palette.Pink);
                        data.offerLevel = from; // 바로 수리 키트로 고칠 수 있게 (고를 때까지 저장해 둬요)
                        data.offerKind = data.capKind;
                        offerWait = 0.6f;
                    }
                    break;
            }

            RefreshKeycap();
            RefreshHud();
            Save();
            yield return new WaitForSeconds(0.25f);
            enhancing = false;
            RefreshHud();
        }

        /// <summary>수리 키트 없이 부서졌을 때: 그 자리에서 수리 키트를 사서(TP 또는 광고) 바로 고쳐요.</summary>
        void OfferRepair(int lostLevel)
        {
            if (lostLevel < KeycapData.BreakFromLevel || data.level != 0 || data.offerKind != data.capKind) { data.offerLevel = 0; return; }
            int kindAtBreak = data.capKind;
            int fixedLevel = Mathf.Max(0, lostLevel - KeycapData.RepairDrop(lostLevel));
            var win = OpenPanel("키캡이 부서졌어요...", 900, false);
            offerPanel = openPanel;
            panelLocked = true; // 창 밖이나 뒤로 가기를 잘못 눌러서 기회가 사라지지 않게

            var ic = IconImage(win, "repair");
            UI.Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -115), new Vector2(170, 170));
            var msg = UI.Label(win, $"수리 키트로 고치면\n<color=#FF8A8A>+{lostLevel}</color> → <color=#FFE066>+{fixedLevel}</color>으로 돌아와요!\n<size=30><color=#B8BEE8>안 고치면 +0부터 다시 시작해요</color></size>", 42, Color.white);
            UI.Place(msg.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -300), new Vector2(880, 220));

            void Fix(string how)
            {
                ClosePanel();
                data.offerLevel = 0;
                if (data.level != 0 || data.capKind != kindAtBreak) { Save(); return; } // 그 사이 바뀌었으면 취소
                data.level = fixedLevel;
                data.autoEnhanceReady = false;
                Play(successClip);
                Haptics.Success();
                if (cap3d != null) cap3d.Spin();
                BigResult("수리 완료!", KeycapTier.Hex("#FF8A8A"));
                Toast($"{how} 수리 키트로 고쳤어요!\n+{lostLevel} → +{fixedLevel}", 3f);
                RefreshKeycap(); RefreshHud(); Save();
            }

            // 수리 키트는 광고(또는 광고 패스)로만, 하루 3번까지 (상점과 같이 세요)
            int left = AdToolLeft(3);
            UIButton ad;
            if (left > 0)
                ad = UI.Btn(win, AdText($"광고 보고 고치기\n<size=30>오늘 남은 {left}번</size>"), Palette.Orange, 46, () =>
                    AdService.ShowRewarded(this, panelLayer, () => { AdToolLeft(3); data.adToolUses[3]++; Fix(AdService.Pass ? "패스로 받은" : "광고로 받은"); }));
            else
                ad = UI.Btn(win, "오늘은 3번 다 고쳤어요\n<size=30>내일 또 고칠 수 있어요</size>", Palette.Disabled, 40, () => { Play(errorClip); Toast("수리 키트는 하루 3번까지만 받을 수 있어요!\n오늘의 미션을 다 깨도 받아요", 3f); });
            UI.Place(ad.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 220), new Vector2(620, 150));

            var no = UI.Btn(win, "그냥 +0부터 다시", KeycapTier.Hex("#3A3F66"), 34, () =>
            {
                data.offerLevel = 0;
                ClosePanel();
                Save();
                Toast($"+{lostLevel} 키캡이 부서졌어요...\n새 플라스틱 키캡으로 다시 도전!", 3f);
            });
            UI.Place(no.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(460, 110));
        }

        /// <summary>+20부터 이름이 반짝반짝, +30은 무지개색.</summary>
        void UpdateNameFlair()
        {
            if (nameText == null) return;
            int lv = data.level;
            float t = Time.unscaledTime;
            if (lv >= KeycapData.MaxLevel) nameText.color = Color.HSVToRGB(Mathf.Repeat(t * 0.15f, 1f), 0.45f, 1f);
            else if (lv >= 20) nameText.color = Color.Lerp(Palette.Yellow, Color.white, 0.5f * Mathf.Max(0, Mathf.Sin(t * 2.4f)));
            else nameText.color = Palette.Yellow;
        }

        // ───────────────────────── +20부터 두근두근 결과 보기 ─────────────────────────
        public const int SuspenseFrom = 20;
        bool suspense, suspenseTap;
        static int testForce; // 테스트용: 다음 강화 결과를 정해요 (결과 값 + 1, 0 = 안 정함)
        string pendingMsg;

        IEnumerator SuspenseCo()
        {
            suspense = true;
            suspenseTap = false;
            var root = UI.Rect("Suspense", panelLayer);
            UI.Stretch(root);
            root.SetAsLastSibling();
            var hit = UI.Img(root, Color.clear, false); // 화면 어디를 눌러도 결과 보기
            UI.Stretch(hit.rectTransform);
            // 키캡만 밝게 남기고 둘레를 어둡게 (가운데가 뚫린 그림)
            var dim = UI.Img(root, new Color(0, 0, 0, 0f), false);
            dim.sprite = VignetteSprite();
            dim.raycastTarget = false;
            dim.rectTransform.sizeDelta = new Vector2(3000, 3000);
            dim.rectTransform.position = keycapHolder.position;
            var btn = hit.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => suspenseTap = true);

            var title = UI.Label(root, "두근두근...", 110, Palette.Yellow);
            UI.AddOutline(title, 6);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            title.rectTransform.sizeDelta = new Vector2(1000, 160);
            title.rectTransform.position = keycapHolder.position;
            title.rectTransform.localPosition += new Vector3(0, 360, 0); // 키캡 위 (이름 자리)
            var sub = UI.Label(root, "화면을 눌러서 결과 보기!", 50, Color.white);
            UI.AddOutline(sub, 4);
            sub.horizontalOverflow = HorizontalWrapMode.Overflow;
            sub.rectTransform.sizeDelta = new Vector2(1000, 80);
            sub.rectTransform.position = keycapHolder.position;
            sub.rectTransform.localPosition += new Vector3(0, -330, 0);

            nameText.enabled = hintText.enabled = false; // 두근두근 글자와 겹치지 않게
            float t = 0, beat = 0, period = 1f;
            while (true)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                if (t <= 0.6f) suspenseTap = false; // 0.6초 전에 누른 건 무시 (강화 버튼 연타 방지)
                else if (suspenseTap) break;
                beat -= dt;
                if (beat <= 0)
                {
                    beat = period = Mathf.Lerp(0.8f, 0.55f, Mathf.Clamp01(t / 4f)); // 점점 빨리 두근두근
                    sfx.PlayOneShot(heartbeatClip, 0.9f);
                    Haptics.Tap();
                }
                float thump = Mathf.Exp(-(period - beat) * 9f); // 쿵 직후 1 → 0
                float charge = Mathf.Lerp(0.25f, 0.8f, Mathf.Clamp01(t / 3f)) * (0.75f + 0.25f * thump);
                if (cap3d != null) { cap3d.SetCharge(charge); cap3d.SetShake(0.004f + 0.02f * thump); }
                dim.color = new Color(0, 0, 0, Mathf.Min(0.8f, t * 2f));
                float s = 1f + 0.12f * thump;
                title.rectTransform.localScale = new Vector3(s, s, 1);
                sub.color = new Color(1, 1, 1, t < 0.6f ? 0f : 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 3f)));
                yield return null;
            }
            if (cap3d != null) { cap3d.SetCharge(0); cap3d.SetShake(0); }
            nameText.enabled = hintText.enabled = true;
            Destroy(root.gameObject);
            StartCoroutine(WhiteFlashCo());
            suspense = false;
        }

        static Sprite vignette;
        /// <summary>가운데는 투명, 바깥으로 갈수록 진해지는 동그란 그림 (두근두근 때 키캡에 집중).</summary>
        static Sprite VignetteSprite()
        {
            if (vignette != null) return vignette;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                // 그림 = 3000 x 3000. 키캡 카드(780 x 580)만 뚫리고 바깥은 진하게
                float px0 = u * 1500f / 440f, py0 = v * 1500f / 340f;
                float d = Mathf.Sqrt(px0 * px0 + py0 * py0);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 1.55f, d));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return vignette = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        /// <summary>결과가 나오는 순간 화면이 하얗게 번쩍.</summary>
        IEnumerator WhiteFlashCo()
        {
            var img = UI.Img(panelLayer, Color.white, false);
            img.raycastTarget = false;
            UI.Stretch(img.rectTransform);
            for (float x = 0; x < 0.45f; x += Time.unscaledDeltaTime)
            {
                img.color = new Color(1, 1, 1, 0.85f * (1f - x / 0.45f));
                yield return null;
            }
            Destroy(img.gameObject);
        }

        /// <summary>결과를 보기 전에 게임이 꺼졌으면, 켤 때 그 결과를 적용해요 (껐다 켜서 피할 수 없게).</summary>
        void ResolvePending()
        {
            if (data.pendingResult == 0) return;
            int from = data.pendingFrom;
            bool ok = data.pendingResult == 1;
            data.pendingResult = 0;
            if (data.level != from) { Save(); return; }
            data.lube = false;
            data.shield = false;
            data.hammerBonus = 0;
            data.gauge = 0;
            if (ok)
            {
                data.level = from + 1;
                data.failStreak = 0;
                data.capBest[data.capKind] = Math.Max(data.capBest[data.capKind], data.level);
                pendingMsg = $"지난번 강화 결과는... 성공!\n+{from} → +{data.level}";
                double bonus = RecordBonus(out _);
                if (bonus > 0) pendingMsg += $"\n도감 보너스 +{NumberFormat.Fmt(bonus)} TP";
            }
            else
            {
                data.failCount++;
                data.failStreak++;
                data.maxFailStreak = Math.Max(data.maxFailStreak, data.failStreak);
                data.breakCount++;
                if (data.repairKit) { data.repairKit = false; data.level = Mathf.Max(0, from - KeycapData.RepairDrop(from)); }
                else { data.level = 0; data.autoEnhanceReady = true; data.offerLevel = from; data.offerKind = data.capKind; offerWait = 1.5f; }
                pendingMsg = $"지난번 강화 결과는... 파괴\n+{from} → +{data.level}";
            }
            Save();
        }

        static EnhanceResult Roll(int level, float gauge, bool lube, float hammer, float breakMult)
        {
            if (UnityEngine.Random.value < KeycapData.EffectiveChance(level, gauge, lube, hammer)) return EnhanceResult.Success;
            if (UnityEngine.Random.value < KeycapData.BreakChanceOnFail(level) * breakMult) return EnhanceResult.Break;
            return EnhanceResult.Keep;
        }

        /// <summary>최고 기록을 고치고, 새 외형이면 도감 보너스 TP를 줘요 (준 만큼 돌려줌).</summary>
        double RecordBonus(out bool record)
        {
            record = data.level > data.bestLevel;
            if (!record) return 0;
            int oldTier = KeycapData.TierIndex(data.bestLevel);
            data.bestLevel = data.level;
            if (KeycapData.TierIndex(data.level) <= oldTier) return 0;
            double bonus = Math.Ceiling(SellValue(data.level) * 0.3);
            data.points += bonus;
            return bonus;
        }

        void CheckRecord(int from)
        {
            double bonus = RecordBonus(out bool record);
            if (!record) return;
            if (bonus > 0)
            {
                Play(discoverClip);
                Toast($"도감 등록! {KeycapData.Tier(data.level).Name} 키캡\n보너스 +{NumberFormat.Fmt(bonus)} TP", 3f);
            }
            else Toast($"최고 기록 경신! +{data.level}");
        }

        void OnSell()
        {
            if (enhancing) return;
            if (data.level <= 0) { Fail("+1부터 팔 수 있어요!\n먼저 강화해 보세요"); return; }
            if (data.level >= SellConfirmFromLevel) ShowSellConfirm();
            else DoSell();
        }

        void DoSell()
        {
            if (data.level <= 0 || enhancing) return;
            double price = SellValue(data.level);
            int sold = data.level;
            data.points += price;
            data.level = 0;
            if (sold >= 10) MissionAdd(MissionKind.Sell);
            Play(coinClip);
            FloatText(keycapHolder.position, "+" + NumberFormat.Fmt(price) + " TP", Palette.Yellow, 70);
            Toast($"+{sold} 키캡을 {NumberFormat.Fmt(price)} TP에 팔았어요!\n새 플라스틱 키캡이 왔어요");
            RefreshKeycap();
            RefreshHud();
            Save();
        }

        // ───────────────────────── 상점 ─────────────────────────
        // 탭 2개: [강화 도구] 윤활유·보호 테이프·장인의 망치·수리 키트·오버클럭 칩 (TP 또는 광고)
        //         [TP 꾸러미] 5단계, 광고 1번씩. 큰 꾸러미일수록 다시 받기까지 오래 걸려요.

        int storeTab;
        GameObject passPanel; // 광고 패스 화면이 열려 있으면 그 창
        readonly System.Collections.Generic.Dictionary<string, Sprite> icons = new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <summary>Resources/Icons/{name}.png 그림을 불러와요 (한 번 불러오면 기억해 둠).</summary>
        Sprite Icon(string name)
        {
            if (icons.TryGetValue(name, out var s)) return s;
            var tex = Resources.Load<Texture2D>("Icons/" + name);
            s = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            icons[name] = s;
            return s;
        }

        /// <summary>진짜 3D 키캡 사진 (둥근 액자). 3D를 못 쓰는 폰이면 null.</summary>
        RawImage CapPhoto(Transform parent, int kind, int level, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            if (cap3d == null) return null;
            var frame = UI.Img(parent, KeycapTier.Hex("#0E0F15"), true, 1.6f);
            frame.raycastTarget = false;
            UI.Place(frame.rectTransform, anchor, pos, size);
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var raw = UI.Rect("Photo", frame.rectTransform).gameObject.AddComponent<RawImage>();
            raw.texture = cap3d.Snapshot(kind, level, 256);
            raw.raycastTarget = false;
            UI.Stretch(raw.rectTransform);
            return raw;
        }

        static int TierFirstLevel(int tier)
        {
            for (int lv = 0; lv <= KeycapData.MaxLevel; lv++) if (KeycapData.TierIndex(lv) == tier) return lv;
            return 0;
        }

        Image IconImage(Transform parent, string name)
        {
            var img = UI.Img(parent, Color.white, false);
            img.sprite = Icon(name);
            img.preserveAspect = true;
            img.raycastTarget = false;
            if (img.sprite == null) img.color = Color.clear;
            return img;
        }

        static bool IsActive(long untilTicks) => DateTime.UtcNow.Ticks < untilTicks;
        static string Remain(long untilTicks)
        {
            var t = TimeSpan.FromTicks(Math.Max(0, untilTicks - DateTime.UtcNow.Ticks));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}시간 {t.Minutes}분" : t.TotalMinutes >= 1 ? $"{t.Minutes}분 {t.Seconds}초" : $"{Math.Max(1, t.Seconds)}초";
        }

        void OpenStore() => ShowStoreTab(storeTab);

        void ShowStoreTab(int tab)
        {
            if (enhancing) return;
            storeTab = tab;
            var win = OpenPanel("상점", 1430);

            string[] tabNames = { "강화 도구", "TP 꾸러미", "광고 패스" };
            for (int i = 0; i < 3; i++)
            {
                int t = i;
                var tb = UI.Btn(win, tabNames[i], i == tab ? Palette.Orange : Palette.Row, 34, () => { if (storeTab != t) ShowStoreTab(t); });
                UI.Place(tb.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(-290 + i * 290, -140), new Vector2(280, 90));
                if (i == 2 && !data.adPass) TabTag(tb.Image.rectTransform, "추천");
            }

            if (tab == 0) BuildToolsTab(win);
            else if (tab == 1) BuildPacksTab(win);
            else BuildAdPassTab(win);
        }

        // ───────────────────────── 광고 패스 (앱 안 결제) ─────────────────────────
        // 한 번 사면 계속: 광고 대신 보상을 바로 받아요. [사기]를 누르면 구글 플레이 결제 창이 떠요.

        /// <summary>광고 패스가 있으면 버튼 글자의 "광고 보고"를 "패스로 바로"로 바꿔요.</summary>
        static string AdText(string s) => !AdService.Pass ? s
            : s.Replace("광고 보고", "패스로 바로").Replace("광고를 보면", "광고 패스로").Replace("또는 광고", "또는 패스");

        void InitPurchases()
        {
            AdService.Pass = data.adPass;
            IAPService.OnOwned += OnProductOwned;
            IAPService.OnFailed += OnPurchaseFailed;
            IAPService.OnChanged += OnPurchaseChanged;
            IAPService.Init();
            AdService.OnFailed += OnPurchaseFailed; // 광고를 못 봤을 때도 같은 말풍선으로
            AdService.Init();
        }

        void OnDestroy()
        {
            IAPService.OnOwned -= OnProductOwned;
            IAPService.OnFailed -= OnPurchaseFailed;
            IAPService.OnChanged -= OnPurchaseChanged;
            AdService.OnFailed -= OnPurchaseFailed;
        }

        void OnProductOwned(string id)
        {
            if (id != IAPService.AdPassId || data.adPass) return;
            data.adPass = true;
            AdService.Pass = true;
            Save();
            Play(discoverClip);
            Toast("광고 패스를 받았어요! 고마워요!\n이제 광고 없이 보상을 바로 받아요", 4f);
            OnPurchaseChanged();
            RefreshHud();
        }

        void OnPurchaseFailed(string msg)
        {
            if (msg != null) Toast(msg, 3.5f);
        }

        void OnPurchaseChanged()
        {
            if (openPanel != null && openPanel == passPanel) ShowStoreTab(2);
        }

        void BuildAdPassTab(RectTransform win)
        {
            passPanel = openPanel;
            bool owned = data.adPass;

            var card = UI.Img(win, Palette.Row).rectTransform;
            UI.Place(card, new Vector2(0.5f, 1), new Vector2(0, -250), new Vector2(860, 610));

            var ic = IconImage(card, "adpass");
            UI.Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(210, 210));

            var title = UI.Label(card, "광고 패스", 64, Palette.Yellow);
            UI.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -230), new Vector2(800, 80));
            UI.AddOutline(title, 3);

            var body = UI.Label(card,
                "광고 없이 보상을 <color=#FFE066>바로</color> 받아요\n" +
                "<size=30><color=#B8BEE8>2배 타임 · 꾸러미 · 출석 · 도구</color></size>\n\n" +
                "<color=#5FE0A0>한 번만 사면 계속!</color>\n<size=30><color=#B8BEE8>매달 나가는 돈이 없어요 · 앱을 다시 깔아도 돌아와요</color></size>",
                40, Color.white, TextAnchor.UpperCenter, FontStyle.Normal);
            UI.Place(body.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -320), new Vector2(820, 300));

            if (owned)
            {
                var done = UI.Img(win, Palette.Green).rectTransform;
                UI.Place(done, new Vector2(0.5f, 1), new Vector2(0, -925), new Vector2(640, 160));
                var t = UI.Label(done, "사용 중이에요!\n<size=32>사 줘서 고마워요</size>", 46, Color.white);
                UI.Stretch(t.rectTransform);
                return;
            }

            string price = IAPService.AdPassPrice ?? "가격 확인 중...";
            bool can = IAPService.Ready && !IAPService.Busy;
            var buy = UI.Btn(win, IAPService.Busy ? "결제 중..." : $"사기\n<size=34>{price}</size>", can ? Palette.Green : Palette.Disabled, 50,
                () => { if (!IAPService.Busy) IAPService.BuyAdPass(this, panelLayer); }); // 구글 플레이 결제 창으로
            UI.Place(buy.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -875), new Vector2(600, 140));

            // 미성년자에게 꼭 알려야 하는 말 (전자상거래법 제13조 제3항). 지우지 마세요!
            var note = UI.Label(win,
                "<color=#FFE066>TP가 아니라 진짜 돈을 내요</color> (구글 플레이 결제)\n" +
                "미성년자는 부모님(법정대리인)께 먼저 허락받아요.\n허락 없이 사면 본인이나 부모님이 결제를 취소할 수 있어요.",
                28, Color.white, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(note.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -1025), new Vector2(860, 125));
            UI.BestFit(note, 22);

            var restore = UI.Btn(win, "예전에 샀어요 (다시 받기)", Palette.Row, 30, () =>
                IAPService.Restore(ok => Toast(ok ? (data.adPass ? "광고 패스가 이미 있어요!" : "산 기록을 찾고 있어요.\n있으면 곧 들어와요!") : "다시 받기를 하지 못했어요.\n잠시 뒤 다시 해 보세요")));
            UI.Place(restore.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -1165), new Vector2(520, 85));
        }

        /// <summary>탭 버튼 오른쪽 위 작은 빨간 딱지.</summary>
        static void TabTag(RectTransform tab, string text)
        {
            var tag = UI.Img(tab, KeycapTier.Hex("#E8404E"), true, 0.8f).rectTransform;
            UI.Place(tag, new Vector2(1, 1), new Vector2(10, 22), new Vector2(96, 46));
            tag.GetComponent<Image>().raycastTarget = false;
            var t = UI.Label(tag, text, 26, Color.white);
            UI.Stretch(t.rectTransform);
        }

        RectTransform StoreRow(RectTransform win, int index, string icon, string title, string desc)
        {
            var row = UI.Img(win, Palette.Row).rectTransform;
            UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, -250 - index * 205), new Vector2(860, 185));
            var ic = IconImage(row, icon);
            UI.Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(15, 0), new Vector2(150, 150));
            var t = UI.Label(row, title, 38, Color.white, TextAnchor.MiddleLeft);
            UI.Place(t.rectTransform, new Vector2(0, 0.5f), new Vector2(175, 40), new Vector2(330, 56));
            UI.BestFit(t, 24);
            var d = UI.Label(row, desc, 26, Palette.SubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            UI.Place(d.rectTransform, new Vector2(0, 0.5f), new Vector2(175, -30), new Vector2(330, 90));
            UI.BestFit(d, 16);
            return row;
        }

        void BuildToolsTab(RectTransform win)
        {
            int lv = data.level;
            bool max = lv >= KeycapData.MaxLevel;
            bool already100 = !max && KeycapData.EffectiveChance(lv, data.gauge, false) >= 1f;
            string from = $"+{KeycapData.BreakFromLevel}";
            bool lowLevel = lv < KeycapData.BreakFromLevel;

            // 1. 윤활유
            var r = StoreRow(win, 0, "lube", "윤활유", data.lube ? "<color=#7FD0FF>발라 둠!</color>\n다음 강화 성공 +10%"
                : already100 ? "지금은 성공 확률이\n이미 <color=#7FD0FF>100%</color>예요" : "다음 강화 1번\n성공 확률 +10%");
            StoreButtons(r, data.lube || max, KeycapData.LubeCost(lv), Palette.Blue, GetLube, GetLube,
                already100 ? "이미 100%" : null, "지금은 성공 확률이 이미 100%라\n윤활유가 필요 없어요!", tool: 0);

            // 2. 보호 테이프 (+15부터)
            r = StoreRow(win, 1, "tape", "보호 테이프", data.shield ? "<color=#C9A8FF>붙여 둠!</color>\n다음 강화 파괴 방지"
                : lowLevel ? $"<color=#C9A8FF>{from}</color>부터 살 수 있어요\n(그 전엔 안 부서져요)" : "다음 강화 1번\n부서지지 않아요");
            StoreButtons(r, data.shield || max, KeycapData.TapeCost(lv), Palette.Purple,
                () => GetTape("보호 테이프를 붙였어요!\n다음 강화 1번은 부서지지 않아요"),
                () => GetTape("보호 테이프 획득!\n다음 강화 1번은 부서지지 않아요"),
                lowLevel ? from + "부터" : null, $"보호 테이프는 {from}부터 살 수 있어요!\n그 전에는 실패해도 부서지지 않아요", tool: 1);

            // 3. 장인의 망치: 미니게임 "불 온도 맞추기" (+15부터). 잘하면 다음 강화 1번 최대 +5%
            bool hammerLow = lv < KeycapData.HammerFromLevel;
            bool hammerReady = data.hammerBonus > 0;
            r = StoreRow(win, 2, "hammer", "장인의 망치",
                hammerReady ? $"<color=#FFB347>+{NumberFormat.Percent(data.hammerBonus)}</color> 준비됨!\n다음 강화에 써요"
                : hammerLow ? $"<color=#FFB347>+{KeycapData.HammerFromLevel}</color>부터 쓸 수 있어요\n불 온도 맞추기 게임"
                : already100 ? "지금은 성공 확률이\n이미 <color=#FFB347>100%</color>예요"
                : data.hammerTickets > 0 ? $"강화할 때 불 온도 맞추기\n최대 <color=#FFB347>+5%</color>  <color=#FFE066>({data.hammerTickets}개 있음)</color>"
                : "강화할 때 불 온도 맞추기\n최대 <color=#FFB347>+5%</color>");
            // 싼 키캡에서 잔뜩 사 두었다가 높은 키캡에 쓰지 못하게: 값은 가장 높은 키캡 기준, TP로는 다 쓰고 나서 1개씩
            StoreButtons(r, max || hammerReady, KeycapData.HammerCost(HighestCapLevel), KeycapTier.Hex("#C8822E"), GetHammer, GetHammer,
                hammerLow ? $"+{KeycapData.HammerFromLevel}부터" : already100 ? "이미 100%" : null,
                hammerLow ? $"장인의 망치는 +{KeycapData.HammerFromLevel}부터 쓸 수 있어요!" : "지금은 성공 확률이 이미 100%라\n망치가 필요 없어요!",
                hammerReady ? "준비됨" : null, tool: 2, buyBlocked: data.hammerTickets > 0 ? "가지고 있는 망치를 먼저 써요!\nTP로는 한 번에 1개만 살 수 있어요" : null);

            // 4. 수리 키트 (+15부터): 부서지면 +0 대신 몇 단계만 내려감 (+15~19는 1, +20~24는 2, +25부터 3)
            r = StoreRow(win, 3, "repair", "수리 키트", data.repairKit ? "<color=#FF8A8A>챙겨 둠!</color>\n부서지면 고쳐 줘요"
                : lowLevel ? $"<color=#FF8A8A>{from}</color>부터 살 수 있어요" : $"부서져도 +0 대신 <color=#FF8A8A>{KeycapData.RepairDrop(lv)}단계</color>만\n<size=26>높을수록 더 내려가요 (최대 3단계)</size>");
            StoreButtons(r, data.repairKit || max, KeycapData.RepairCost(lv), KeycapTier.Hex("#D8404E"),
                () => GetRepair($"수리 키트를 챙겼어요!\n지금 부서지면 {KeycapData.RepairDrop(data.level)}단계만 내려가요"), () => GetRepair($"수리 키트 획득!\n지금 부서지면 {KeycapData.RepairDrop(data.level)}단계만 내려가요"),
                lowLevel ? from + "부터" : null, $"수리 키트는 {from}부터 살 수 있어요!\n그 전에는 실패해도 부서지지 않아요", tool: 3, adOnly: true);

            // 5. 오버클럭 칩: 10분 동안 자동 타건기 2배
            bool oc = IsActive(data.overclockUntil);
            bool noAuto = data.autoLevel <= 0;
            r = StoreRow(win, 4, "overclock", "오버클럭 칩", oc ? $"<color=#5FE0A0>작동 중!</color>\n{Remain(data.overclockUntil)} 남음"
                : noAuto ? "자동 타건기를\n먼저 사 주세요" : $"10분 동안\n자동 타건기 <color=#5FE0A0>2배</color>");
            StoreButtons(r, oc, KeycapData.OverclockCost(AutoRate(false)), KeycapTier.Hex("#2E9A6A"), UseOverclock, UseOverclock,
                noAuto ? "타건기 필요" : null, "자동 타건기가 있어야 쓸 수 있어요!", oc ? "작동 중" : null, tool: 4);
        }

        /// <summary>TP 꾸러미 다시 받기까지 초 (별가루 오라로 줄어듦).</summary>
        int PackCooldown(int p) => (int)Math.Round(KeycapData.PackCooldownSeconds[p] * Auras.PackCooldownMult(data));

        void BuildPacksTab(RectTransform win)
        {
            for (int i = 0; i < KeycapData.PackCount; i++)
            {
                int p = i;
                double reward = KeycapData.PackReward(p, data.level);
                int cd = PackCooldown(p);
                string again = p == KeycapData.DailyPack ? "하루 1번" : cd >= 3600 ? (cd % 3600 == 0 ? $"{cd / 3600}시간" : $"{cd / 3600}시간 {cd % 3600 / 60}분") : cd >= 60 ? (cd % 60 == 0 ? $"{cd / 60}분" : $"{cd / 60}분 {cd % 60}초") : $"{cd}초";
                var r = StoreRow(win, i, "pack" + (i + 1), KeycapData.PackNames[i],
                    p == KeycapData.DailyPack ? $"<color=#FFE066>{NumberFormat.Fmt(reward)} TP</color>\n<color=#FF9A5A>하루 1번!</color> 가장 큰 선물" : $"<color=#FFE066>{NumberFormat.Fmt(reward)} TP</color>\n(다시 받기: {again})");
                bool waiting = IsActive(data.packReady[p]);
                var b = UI.Btn(r, waiting ? (p == KeycapData.DailyPack ? "내일 또\n<size=28>받을 수 있어요</size>" : $"{Remain(data.packReady[p])} 뒤") : AdText("광고 보고\n<size=28>받기</size>"),
                    waiting ? Palette.Disabled : Palette.Orange, 32, () =>
                    {
                        if (IsActive(data.packReady[p])) { Toast($"{Remain(data.packReady[p])} 뒤에 또 받을 수 있어요"); return; }
                        AdService.ShowRewarded(this, panelLayer, () =>
                        {
                            data.packReady[p] = p == KeycapData.DailyPack
                                ? DateTime.Today.AddDays(1).ToUniversalTime().Ticks // 내일 0시
                                : DateTime.UtcNow.Ticks + TimeSpan.TicksPerSecond * PackCooldown(p);
                            data.packClaims++;
                            data.points += reward;
                            Play(discoverClip);
                            Toast($"{KeycapData.PackNames[p]}!\n+{NumberFormat.Fmt(reward)} TP 받았어요!");
                            Save();
                            RefreshHud();
                            ShowStoreTab(1);
                        });
                    });
                UI.Place(b.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(335, 125));
            }
        }

        /// <summary>상점 한 줄의 [TP로 사기] [광고 보고] 두 버튼.</summary>
        void StoreButtons(RectTransform row, bool owned, double cost, Color color, Action onBuy, Action onAd,
            string lockedLabel = null, string lockedMsg = null, string ownedLabel = null, int tool = -1, bool adOnly = false, string buyBlocked = null)
        {
            if (!owned && lockedLabel != null)
            {
                var locked = UI.Btn(row, lockedLabel, Palette.Disabled, 30, () => { Play(errorClip); Toast(lockedMsg); });
                UI.Place(locked.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(335, 125));
                return;
            }
            if (owned)
            {
                string label = ownedLabel ?? (data.level >= KeycapData.MaxLevel ? "필요 없음" : "가지고 있어요");
                var done = UI.Btn(row, label, Palette.Disabled, 30, () => { });
                UI.Place(done.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(335, 125));
                return;
            }
            if (adOnly) // 광고로만, 하루 정해진 횟수까지
            {
                int leftA = tool >= 0 ? AdToolLeft(tool) : 1;
                if (leftA <= 0)
                {
                    var noneA = UI.Btn(row, "오늘은 다 받았어요\n<size=26>내일 또 받을 수 있어요</size>", Palette.Disabled, 28, () =>
                    {
                        Play(errorClip);
                        Toast($"{KeycapData.ToolNames[tool]}는 하루 {KeycapData.ToolAdLimit[tool]}번까지만 받을 수 있어요!\n내일 또 받아요 (오늘의 미션을 다 깨도 받아요)", 3f);
                    });
                    UI.Place(noneA.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(335, 125));
                    return;
                }
                var adOnlyBtn = UI.Btn(row, AdText($"광고 보고 받기\n<size=26>오늘 남은 {leftA}번</size>"), Palette.Orange, 30, () =>
                    AdService.ShowRewarded(this, panelLayer, () => { if (tool >= 0) { AdToolLeft(tool); data.adToolUses[tool]++; } onAd(); }));
                UI.Place(adOnlyBtn.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(335, 125));
                return;
            }
            var buy = UI.Btn(row, $"TP로 사기\n<size=26>{NumberFormat.Fmt(cost)}</size>", data.points >= cost && buyBlocked == null ? color : Palette.Disabled, 28, () =>
            {
                if (buyBlocked != null) { Fail(buyBlocked); return; }
                if (!Spend(cost)) return;
                onBuy();
            });
            UI.Place(buy.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-195, 0), new Vector2(160, 125));
            // 광고(또는 광고 패스)로는 하루 정해진 횟수까지만 (TP로 사는 건 제한 없음)
            int left = tool >= 0 ? AdToolLeft(tool) : 1;
            if (left <= 0)
            {
                var none = UI.Btn(row, "광고\n<size=24>내일 또!</size>", Palette.Disabled, 28, () =>
                {
                    Play(errorClip);
                    Toast($"오늘 광고로 받을 수 있는 {KeycapData.ToolNames[tool]} 횟수를 다 썼어요!\n내일 또 받을 수 있어요 (TP로는 살 수 있어요)", 3f);
                });
                UI.Place(none.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(160, 125));
                return;
            }
            string adLabel = tool >= 0 ? $"광고 보고\n<size=24>남은 {left}번</size>" : "광고 보고\n<size=26>무료</size>";
            var ad = UI.Btn(row, AdText(adLabel), Palette.Orange, 28, () =>
                AdService.ShowRewarded(this, panelLayer, () => { if (tool >= 0) { AdToolLeft(tool); data.adToolUses[tool]++; } onAd(); }));
            UI.Place(ad.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(160, 125));
        }

        /// <summary>오늘 광고(패스)로 더 받을 수 있는 횟수 (날이 바뀌면 다시 채워져요).</summary>
        int AdToolLeft(int tool)
        {
            if (Today != data.adToolDay) { data.adToolDay = Today; Array.Clear(data.adToolUses, 0, data.adToolUses.Length); }
            return KeycapData.ToolAdLimit[tool] - data.adToolUses[tool];
        }

        /// <summary>가진 키캡 중 지금 가장 높은 단계 (끼고 있는 것 포함, +29까지).</summary>
        int HighestCapLevel
        {
            get
            {
                int best = data.level;
                for (int k = 0; k < CapKinds.Count; k++) if (k != data.capKind) best = Math.Max(best, data.capLevel[k]);
                return Math.Min(best, KeycapData.MaxLevel - 1);
            }
        }

        /// <summary>망치는 가지고 있다가, 강화하기를 누를 때 불 온도 맞추기로 써요.</summary>
        void GetHammer()
        {
            data.hammerTickets++;
            Play(discoverClip);
            Toast($"장인의 망치 {data.hammerTickets}개!\n강화하기를 누르면 불 온도 맞추기를 해요", 2.5f);
            Save();
            RefreshHud();
            ShowStoreTab(0);
        }

        // ───────────────────────── 장인의 망치: 불 온도 맞추기 ─────────────────────────
        // 화면을 꾹 누르면 불이 뜨거워져요. 금색 칸에서 손을 떼면 +5%, 노란 칸이면 +2%.
        // 너무 오래 누르면 "앗, 뜨거워!" 하고 +0%. 단계가 높을수록 빨리 뜨거워지고 금색 칸이 좁아요.
        bool forging;

        void OpenForge()
        {
            if (data.hammerTickets <= 0 || enhancing || forging) return;
            var win = OpenPanel("장인의 망치", 1340, false);
            StartCoroutine(ForgeCo(win));
        }

        IEnumerator ForgeCo(RectTransform win)
        {
            int lv = data.level;
            float hard = Mathf.InverseLerp(KeycapData.HammerFromLevel, KeycapData.MaxLevel - 1, lv); // 0~1
            float goldW = Mathf.Lerp(13f, 8f, hard), goodW = 7f;
            float goldLo = UnityEngine.Random.Range(55f, 86f - goldW);
            float goldHi = goldLo + goldW;
            float rate = Mathf.Lerp(34f, 44f, hard);
            float chance0 = KeycapData.EffectiveChance(lv, data.gauge, data.lube, 0f);
            var tier = KeycapData.Tier(lv);

            // 위: 무엇을 강화하는지 + 확률이 얼마나 오르는지
            var head = UI.Label(win, $"<color=#FFFFFF>+{lv}</color>  →  <color=#FFE066>+{lv + 1}</color>  강화 준비", 48, Palette.Yellow);
            UI.AddOutline(head, 3);
            UI.Place(head.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -125), new Vector2(880, 70));
            var chanceTxt = UI.Label(win, $"성공 확률 {NumberFormat.Percent(chance0)}  →  최대 <color=#FFB347>{NumberFormat.Percent(Mathf.Min(1f, chance0 + KeycapData.HammerPerfect))}</color>", 34, KeycapTier.Hex("#B8BEE8"));
            UI.Place(chanceTxt.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -192), new Vector2(880, 50));

            // 가운데: 대장간 무대 (온도 막대 + 모루 위 키캡 + 망치)
            const float stageH = 640f;
            var stage = UI.Img(win, KeycapTier.Hex("#14162E"), true, 1.4f).rectTransform;
            UI.Place(stage, new Vector2(0.5f, 1), new Vector2(0, -260), new Vector2(860, stageH));
            stage.GetComponent<Image>().raycastTarget = false;
            var glow = UI.Img(stage, new Color(1f, 0.55f, 0.15f, 0f), true, 6f); // 뜨거워지면 키캡 뒤가 붉게 빛나요
            glow.raycastTarget = false;
            UI.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(110, -20), new Vector2(300, 300));

            // 온도 막대 (왼쪽)
            const float barH = 500f, barW = 84f;
            var bar = UI.Img(stage, KeycapTier.Hex("#0B0C1E"), true, 2f).rectTransform;
            bar.GetComponent<Image>().raycastTarget = false;
            UI.Place(bar, new Vector2(0.5f, 0.5f), new Vector2(-300, 0), new Vector2(barW, barH));
            var good = UI.Img(bar, new Color(1f, 0.93f, 0.45f, 0.3f), false).rectTransform;
            UI.Anchors(good, 0, (goldLo - goodW) / 100f, 1, (goldHi + goodW) / 100f);
            good.offsetMin = good.offsetMax = Vector2.zero;
            var gold = UI.Img(bar, new Color(1f, 0.8f, 0.22f, 0.9f), false).rectTransform;
            UI.Anchors(gold, 0, goldLo / 100f, 1, goldHi / 100f);
            gold.offsetMin = gold.offsetMax = Vector2.zero;
            var fill = UI.Img(bar, Color.white, true, 2f);
            fill.raycastTarget = false;
            fill.rectTransform.anchorMin = new Vector2(0.2f, 0);
            fill.rectTransform.anchorMax = new Vector2(0.8f, 0);
            fill.rectTransform.offsetMin = new Vector2(0, 8); fill.rectTransform.offsetMax = Vector2.zero;
            var mark = UI.Img(bar, Color.white, false).rectTransform; // 지금 온도 줄
            mark.anchorMin = new Vector2(-0.15f, 0); mark.anchorMax = new Vector2(1.15f, 0);
            mark.sizeDelta = new Vector2(0, 8);
            float barBottom = -barH / 2f;
            var tagGold = UI.Label(stage, "+5%", 32, Palette.Yellow);
            UI.AddOutline(tagGold, 3);
            UI.Place(tagGold.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-212, barBottom + barH * (goldLo + goldHi) / 200f), new Vector2(84, 44));
            var tagGood = UI.Label(stage, "+2%", 26, KeycapTier.Hex("#E8D98A"));
            UI.Place(tagGood.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-212, barBottom + barH * (goldHi + goodW / 2f) / 100f), new Vector2(84, 36));
            var fireTxt = UI.Label(stage, "불 세기", 26, KeycapTier.Hex("#8C92C8"));
            UI.Place(fireTxt.rectTransform, new Vector2(0.5f, 0), new Vector2(-300, 14), new Vector2(160, 40));

            // 모루와 키캡 (오른쪽)
            var anvilTop = UI.Img(stage, KeycapTier.Hex("#5A5F7A"), true, 0.8f);
            anvilTop.raycastTarget = false;
            UI.Place(anvilTop.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(110, -150), new Vector2(380, 64));
            var anvilFoot = UI.Img(stage, KeycapTier.Hex("#3D4157"), true, 0.8f);
            anvilFoot.raycastTarget = false;
            UI.Place(anvilFoot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(110, -225), new Vector2(200, 90));
            var capRt = UI.Rect("ForgeCap", stage);
            capRt.pivot = new Vector2(0.5f, 0f);
            capRt.anchorMin = capRt.anchorMax = new Vector2(0.5f, 0.5f);
            capRt.anchoredPosition = new Vector2(110, -118); capRt.sizeDelta = new Vector2(220, 190);
            var capSide = UI.Img(capRt, tier.Side, true, 1.2f);
            capSide.raycastTarget = false;
            UI.Stretch(capSide.rectTransform);
            var capTop = UI.Img(capRt, tier.Top, true, 1.2f);
            capTop.raycastTarget = false;
            UI.Anchors(capTop.rectTransform, 0.1f, 0.22f, 0.9f, 0.95f);
            capTop.rectTransform.offsetMin = capTop.rectTransform.offsetMax = Vector2.zero;
            var capTxt = UI.Label(capTop.transform, "+" + lv, 54, tier.Text);
            UI.Stretch(capTxt.rectTransform);

            // 3D 키캡이 있으면 지금 강화하는 진짜 키캡을 그대로 보여 줘요 (달굴수록 하얗게 달아오르고, 내리치면 눌려요)
            bool live = cap3d != null;
            if (live)
            {
                anvilTop.gameObject.SetActive(false); anvilFoot.gameObject.SetActive(false);
                capRt.gameObject.SetActive(false); glow.gameObject.SetActive(false);
                var liveFrame = UI.Img(stage, KeycapTier.Hex("#0E0F15"), true, 2f);
                liveFrame.raycastTarget = false;
                UI.Place(liveFrame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(135, 10), new Vector2(560, 416));
                liveFrame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                var liveImg = UI.Rect("LiveCap", liveFrame.rectTransform).gameObject.AddComponent<RawImage>();
                liveImg.texture = cap3d.Texture;
                liveImg.raycastTarget = false;
                UI.Stretch(liveImg.rectTransform);
                var capName = UI.Label(stage, data.capKind == 0 ? KeycapData.FullName(lv) : $"+{lv} {CapKinds.Names[data.capKind]}", 28, Color.white);
                UI.AddOutline(capName, 2);
                UI.Place(capName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(135, -235), new Vector2(560, 40));
            }

            // 망치: 손잡이 끝을 축으로 들었다가 내리쳐요
            var hammerRt = UI.Rect("ForgeHammer", stage);
            hammerRt.anchorMin = hammerRt.anchorMax = new Vector2(0.5f, 0.5f);
            hammerRt.pivot = new Vector2(0.5f, 0.5f);
            hammerRt.anchoredPosition = new Vector2(340, -80); hammerRt.sizeDelta = Vector2.zero;
            var hammer = IconImage(hammerRt, "hammer");
            hammer.rectTransform.pivot = new Vector2(0.78f, 0.22f); // 손잡이 끝
            hammer.rectTransform.anchorMin = hammer.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            hammer.rectTransform.anchoredPosition = Vector2.zero;
            hammer.rectTransform.sizeDelta = new Vector2(270, 270);
            const float restAngle = -18f, raisedAngle = -45f, hitAngle = 14f;
            hammerRt.localRotation = Quaternion.Euler(0, 0, restAngle);

            var flash = UI.Img(stage, new Color(1f, 0.95f, 0.8f, 0f), true, 1.4f);
            flash.raycastTarget = false;
            UI.Stretch(flash.rectTransform);
            var bang = UI.Label(stage, "", 96, Palette.Yellow);
            UI.AddOutline(bang, 5);
            UI.Place(bang.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(135, 165), new Vector2(500, 130));

            // 아래: 결과 / 꾹 누르기 버튼 / 망치 없이 강화
            var result = UI.Label(win, "", 50, Color.white);
            UI.AddOutline(result, 4);
            UI.Place(result.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -920), new Vector2(900, 150));

            var holdImg = UI.Img(win, Color.clear, false); // 창 어디를 눌러도 돼요
            UI.Stretch(holdImg.rectTransform);
            var hold = holdImg.gameObject.AddComponent<HoldArea>();
            var btn = UI.Img(win, KeycapTier.Hex("#E8892E"), true, 2f);
            btn.raycastTarget = false;
            UI.AddOutline(btn, 4f);
            UI.Place(btn.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -935), new Vector2(760, 160));
            var btnTxt = UI.Label(btn.transform, "꾹 눌러서 달구기\n<size=30>금색 칸에서 손을 떼면 쾅!</size>", 46, Color.white);
            UI.Stretch(btnTxt.rectTransform);
            UI.AddOutline(btnTxt, 3);
            var later = UI.Btn(win, "망치 없이 강화하기", KeycapTier.Hex("#3A3F66"), 32, EnhanceAfterForge);
            UI.Place(later.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 50), new Vector2(420, 96));

            var panel = openPanel;
            float temp = 0f, tickT = 0f;
            bool started = false;
            while (openPanel == panel && panel != null)
            {
                float dt = Time.unscaledDeltaTime;
                bool held = hold.Held;
#if ENABLE_LEGACY_INPUT_MANAGER
                held |= Input.GetKey(KeyCode.Space);
#endif
                if (testForgeRelease >= 0) { held = temp < (testForgeRelease == 0 ? (goldLo + goldHi) / 2f : testForgeRelease); if (!started) held = true; }
                if (held && !started)
                {
                    started = true; forging = true;
                    data.hammerTickets--; // 누르는 순간 망치를 써요
                    Save();
                    later.Image.gameObject.SetActive(false);
                }
                if (started)
                {
                    if (held) temp += dt * rate * (0.55f + 1.1f * temp / 100f); // 뜨거울수록 더 빨리 올라가요
                    if (held && temp >= 100f) { temp = 100f; break; }
                    if (!held) break;
                    tickT -= dt;
                    if (tickT <= 0) { tickT = 0.07f; sfx.pitch = 0.7f + temp / 100f * 1.3f; sfx.PlayOneShot(tickClip, 0.6f); sfx.pitch = 1f; }
                }
                float k = temp / 100f;
                fill.rectTransform.anchorMax = new Vector2(0.8f, Mathf.Max(0.03f, k));
                var c = k < 0.5f ? Color.Lerp(KeycapTier.Hex("#FFD25A"), KeycapTier.Hex("#FF9A3C"), k * 2f) : Color.Lerp(KeycapTier.Hex("#FF9A3C"), KeycapTier.Hex("#FF3B30"), (k - 0.5f) * 2f);
                fill.color = c;
                mark.anchorMin = new Vector2(-0.15f, k); mark.anchorMax = new Vector2(1.15f, k);
                glow.color = new Color(c.r, c.g, c.b, 0.28f * k);
                glow.rectTransform.localScale = Vector3.one * (0.8f + 0.3f * k + (started ? 0.04f * Mathf.Sin(Time.unscaledTime * (6f + 18f * k)) : 0f));
                capTop.color = Color.Lerp(tier.Top, c, 0.35f * k);
                hammerRt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(restAngle, raisedAngle, started ? Mathf.Min(1f, k * 1.6f + 0.25f) : 0f));
                float shake = k > 0.85f ? (k - 0.85f) * 50f : 0f;
                capRt.anchoredPosition = new Vector2(110 + UnityEngine.Random.Range(-shake, shake), -118);
                if (live) { cap3d.SetCharge(0.85f * k); cap3d.SetShake(started ? 0.002f + 0.02f * Mathf.Max(0f, k - 0.6f) : 0f); }
                btn.rectTransform.localScale = Vector3.one * (held ? 0.95f : 1f);
                btnTxt.text = !started ? "꾹 눌러서 달구기\n<size=30>금색 칸에서 손을 떼면 쾅!</size>"
                    : temp >= goldLo - goodW && temp <= goldHi + goodW ? "<color=#FFF3A0>지금이에요! 손을 떼요!</color>"
                    : temp > goldHi + goodW ? "<color=#FFD0C0>너무 뜨거워져요!</color>" : "달구는 중...";
                yield return null;
            }
            if (live) { cap3d.SetCharge(0); cap3d.SetShake(0); }
            if (!started || openPanel != panel) { forging = false; yield break; } // "망치 없이 강화"

            float bonus = temp >= 100f ? 0f : temp >= goldLo && temp <= goldHi ? KeycapData.HammerPerfect
                : temp >= goldLo - goodW && temp <= goldHi + goodW ? KeycapData.HammerGood : 0f;
            data.hammerBonus = bonus;
            if (bonus > 0) MissionAdd(MissionKind.HammerGood);
            if (bonus >= KeycapData.HammerPerfect) MissionAdd(MissionKind.HammerPerfect);
            Save();
            RefreshHud();
            btn.gameObject.SetActive(false);
            capRt.anchoredPosition = new Vector2(110, -118);

            // 쾅! 망치를 내리쳐요
            float t0 = 0f;
            float from = hammerRt.localEulerAngles.z > 180f ? hammerRt.localEulerAngles.z - 360f : hammerRt.localEulerAngles.z;
            while (t0 < 0.12f) { t0 += Time.unscaledDeltaTime; hammerRt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(from, hitAngle, t0 / 0.12f)); yield return null; }
            bool hit = bonus > 0;
            Color sparkC = bonus >= KeycapData.HammerPerfect ? Palette.Yellow : bonus > 0 ? KeycapTier.Hex("#FFB347") : KeycapTier.Hex("#9AA0C8");
            sfx.PlayOneShot(crashClip, hit ? 0.5f : 0.25f);
            if (live) { cap3d.Press(); if (bonus >= KeycapData.HammerPerfect) cap3d.Spin(); }
            if (hit) { Haptics.Success(); StartCoroutine(ForgeSparksCo(stage, new Vector2(140, -20), sparkC, bonus >= KeycapData.HammerPerfect ? 22 : 12)); }
            else Haptics.Fail();
            bang.text = bonus >= KeycapData.HammerPerfect ? "쾅!!" : bonus > 0 ? "쾅!" : temp >= 100f ? "치익..." : "틱...";
            bang.color = sparkC;
            var cap0 = capRt.localScale;
            float t1 = 0f;
            while (t1 < 0.45f)
            {
                t1 += Time.unscaledDeltaTime;
                float u = t1 / 0.45f;
                if (hit) flash.color = new Color(1f, 0.95f, 0.8f, 0.6f * (1f - u));
                float sq = (1f - u) * (hit ? 0.22f : 0.08f) * Mathf.Cos(u * 18f);
                capRt.localScale = new Vector3(1f + sq, 1f - sq, 1f);
                stage.anchoredPosition = new Vector2(hit ? UnityEngine.Random.Range(-14f, 14f) * (1f - u) : 0f, -260);
                bang.rectTransform.localScale = Vector3.one * (0.6f + 0.6f * Mathf.Min(1f, u * 4f));
                hammerRt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(hitAngle, hitAngle - 14f, Mathf.Sin(Mathf.Min(1f, u * 2f) * Mathf.PI)));
                if (hit) capTop.color = Color.Lerp(Color.white, tier.Top, u);
                yield return null;
            }
            capRt.localScale = cap0; stage.anchoredPosition = new Vector2(0, -260); flash.color = Color.clear;

            float chance1 = Mathf.Min(1f, chance0 + bonus);
            if (bonus >= KeycapData.HammerPerfect) { result.text = "<color=#FFE066>완벽해요!</color>  <size=40>성공 확률 +5%</size>"; Play(discoverClip); }
            else if (bonus > 0) { result.text = "<color=#7FE0A0>좋아요!</color>  <size=40>성공 확률 +2%</size>"; Play(successClip); }
            else if (temp >= 100f) { result.text = "<color=#FF7B7B>앗, 너무 뜨거워요!</color>\n<size=36>이번엔 효과가 없어요</size>"; Play(errorClip); }
            else { result.text = "<color=#B8BEE8>조금 미지근해요...</color>\n<size=36>이번엔 효과가 없어요</size>"; Play(errorClip); }
            // 성공 확률 숫자가 올라가요
            float t2 = 0f;
            while (t2 < 0.6f)
            {
                t2 += Time.unscaledDeltaTime;
                float v = Mathf.Lerp(chance0, chance1, Mathf.SmoothStep(0, 1, t2 / 0.6f));
                chanceTxt.text = bonus > 0 ? $"성공 확률 {NumberFormat.Percent(chance0)}  →  <color=#FFE066>{NumberFormat.Percent(v)}</color>" : $"성공 확률 {NumberFormat.Percent(chance0)} 그대로";
                yield return null;
            }
            yield return new WaitForSecondsRealtime(1.2f);
            forging = false;
            if (openPanel == panel) EnhanceAfterForge(); // 바로 강화!
        }

        /// <summary>망치로 내리쳤을 때 튀는 불꽃.</summary>
        IEnumerator ForgeSparksCo(RectTransform parent, Vector2 at, Color color, int count)
        {
            var parts = new RectTransform[count];
            var vel = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                var img = UI.Img(parent, i % 3 == 0 ? Color.white : color, true, 3f);
                img.raycastTarget = false;
                parts[i] = img.rectTransform;
                float s = UnityEngine.Random.Range(12f, 26f);
                UI.Place(parts[i], new Vector2(0.5f, 0.5f), at, new Vector2(s, s));
                float a = UnityEngine.Random.Range(15f, 165f) * Mathf.Deg2Rad;
                vel[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * UnityEngine.Random.Range(500f, 1100f);
            }
            float t = 0f;
            while (t < 0.7f && parent != null)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                for (int i = 0; i < count; i++)
                {
                    if (parts[i] == null) continue;
                    vel[i].y -= 2200f * dt;
                    parts[i].anchoredPosition += vel[i] * dt;
                    parts[i].localScale = Vector3.one * (1f - t / 0.7f);
                }
                yield return null;
            }
            for (int i = 0; i < count; i++) if (parts[i] != null) Destroy(parts[i].gameObject);
        }

        static float testForgeRelease = -1f; // 테스트용: 이 온도에서 손을 뗌 (0 = 금색 칸 가운데)

        void GetRepair(string msg)
        {
            data.repairKit = true;
            Play(discoverClip);
            Toast(msg);
            Save();
            RefreshHud();
            ShowStoreTab(0);
        }

        void UseOverclock()
        {
            data.overclockUntil = DateTime.UtcNow.Ticks + TimeSpan.TicksPerSecond * KeycapData.OverclockSeconds;
            Play(discoverClip);
            Toast("오버클럭 칩 작동!\n10분 동안 자동 타건기 2배");
            Save();
            RefreshHud();
            ShowStoreTab(0);
        }

        void GetLube()
        {
            data.lube = true;
            Play(coinClip);
            Toast("윤활유를 발랐어요!\n다음 강화 성공 확률 +10%");
            Save();
            RefreshHud();
            OpenStore();
        }

        void GetTape(string msg)
        {
            data.shield = true;
            Play(discoverClip);
            Toast(msg);
            Save();
            RefreshHud();
            OpenStore();
        }


        // ───────────────────────── 소리 ─────────────────────────

        readonly AudioClip[][] kindTapClips = new AudioClip[CapKinds.Count][];
        readonly AudioClip[] kindExtraClips = new AudioClip[CapKinds.Count];
        readonly bool[] kindClipsMade = new bool[CapKinds.Count];
        int kindTapCount;

        /// <summary>키캡을 누를 때: 축 소리 + 키캡 종류 소리 (말랑은 '뽀용', 타자기는 '탁'… 가끔 '띵', '냥', '크앙').</summary>
        void PlayTap()
        {
            Haptics.Tap();
            int k = data.capKind;
            if (!kindClipsMade[k])
            {
                kindClipsMade[k] = true;
                kindTapClips[k] = SoundSynth.KindTap(k);
                kindExtraClips[k] = SoundSynth.KindExtra(k);
            }
            sfx.pitch = UnityEngine.Random.Range(0.97f, 1.03f);
            sfx.PlayOneShot(RandomSwitchClip(data.switchType), SoundSynth.SwitchVolume[k]);
            var set = kindTapClips[k];
            if (set != null) sfx.PlayOneShot(set[UnityEngine.Random.Range(0, set.Length)], 0.9f);
            kindTapCount++;
            int every = k == (int)CapKind.Type ? 12 : k == (int)CapKind.Cat ? 10 : 15;
            if (kindExtraClips[k] != null && kindTapCount % every == 0) sfx.PlayOneShot(kindExtraClips[k], 0.8f);
        }

        void PlaySwitch(int type = -1)
        {
            sfx.pitch = UnityEngine.Random.Range(0.97f, 1.03f);
            sfx.PlayOneShot(RandomSwitchClip(type < 0 ? data.switchType : type));
        }

        /// <summary>같은 축이라도 키마다 소리가 조금씩 달라서, 여러 녹음 중 하나를 골라 틀어요.</summary>
        AudioClip RandomSwitchClip(int type)
        {
            var set = switchClips[Mathf.Clamp(type, 0, switchClips.Length - 1)];
            return set[UnityEngine.Random.Range(0, set.Length)];
        }

        void Play(AudioClip c)
        {
            sfx.pitch = 1f;
            sfx.PlayOneShot(c);
        }

        void Fail(string msg)
        {
            Play(errorClip);
            Toast(msg);
        }

        // ───────────────────────── 화면 만들기 ─────────────────────────

        void EnsureEventSystemAndListener()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var go = new GameObject("EventSystem", typeof(EventSystem));
                Type module = null;
#if ENABLE_INPUT_SYSTEM
                module = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
#endif
                if (module != null) go.AddComponent(module);
                else go.AddComponent<StandaloneInputModule>();
            }
            if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
        }

        void BuildUI()
        {
            var cgo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.layer = 5;
            var canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // 어떤 화면 비율에서도 전부 보이게
            var root = (RectTransform)cgo.transform;

            var bg = UI.Img(root, Color.white, false);
            bg.sprite = GradientSprite(KeycapTier.Hex("#2C3166"), KeycapTier.Hex("#0F1126")); // 위는 밝은 남색, 아래는 어두운 밤색
            UI.Stretch(bg.rectTransform);

            // 노치(카메라 구멍)·아래 제스처 줄을 피한 안전한 영역 안에 화면을 그려요.
            // 노치 부분은 윗줄과 같은 색으로 채워서 이어져 보이게.
            notchFill = UI.Img(root, KeycapTier.Hex("#191B38"), false).rectTransform;
            notchFill.GetComponent<Image>().raycastTarget = false;
            safeRoot = UI.Rect("Safe", root);
            UI.Stretch(safeRoot);
            ApplySafeArea();

            BuildTopBar(safeRoot);
            BuildKeycap(safeRoot);
            BuildInfo(safeRoot);
            BuildBottom(safeRoot);

            effectsLayer = UI.Rect("Effects", safeRoot);
            UI.Stretch(effectsLayer);
            BuildTutorial(safeRoot);
            BuildToast(safeRoot);
            panelLayer = UI.Rect("Panels", root); // 창의 어두운 배경은 화면 전체를 덮어요
            UI.Stretch(panelLayer);
        }

        RectTransform safeRoot, notchFill;
        Rect lastSafe;
        Vector2Int lastScreen;
        static Rect? testSafeArea; // 테스트용: 노치 있는 폰 흉내

        /// <summary>Screen.safeArea 에 맞춰 화면 영역을 줄여요 (바뀔 때만).</summary>
        void ApplySafeArea()
        {
            if (safeRoot == null) return;
            var sa = testSafeArea ?? Screen.safeArea;
            var scr = new Vector2Int(Screen.width, Screen.height);
            if (sa == lastSafe && scr == lastScreen) return;
            lastSafe = sa; lastScreen = scr;
            if (scr.x <= 0 || scr.y <= 0) return;
            var min = new Vector2(sa.xMin / scr.x, sa.yMin / scr.y);
            var max = new Vector2(sa.xMax / scr.x, sa.yMax / scr.y);
            safeRoot.anchorMin = min; safeRoot.anchorMax = max;
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
            notchFill.anchorMin = new Vector2(0, max.y); notchFill.anchorMax = Vector2.one;
            notchFill.offsetMin = notchFill.offsetMax = Vector2.zero;
        }

        /// <summary>위 → 아래 색이 부드럽게 바뀌는 그림.</summary>
        static Sprite GradientSprite(Color top, Color bottom)
        {
            var tex = new Texture2D(1, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 128; y++) tex.SetPixel(0, y, Color.Lerp(bottom, top, y / 127f));
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 1, 128), new Vector2(0.5f, 0.5f));
        }

        void BuildTopBar(RectTransform root)
        {
            var bar = UI.Img(root, Color.white, false).rectTransform;
            bar.GetComponent<Image>().sprite = GradientSprite(KeycapTier.Hex("#191B38"), KeycapTier.Hex("#0D0F22"));
            var line = UI.Img(bar, KeycapTier.Hex("#FFE066"), false).rectTransform; // 아래 금색 가는 줄
            line.anchorMin = new Vector2(0.15f, 0); line.anchorMax = new Vector2(0.85f, 0); line.pivot = new Vector2(0.5f, 0);
            line.sizeDelta = new Vector2(0, 3); line.anchoredPosition = Vector2.zero;
            line.GetComponent<Image>().color = new Color(1f, 0.88f, 0.4f, 0.35f);
            bar.anchorMin = new Vector2(0, 1);
            bar.anchorMax = new Vector2(1, 1);
            bar.pivot = new Vector2(0.5f, 1);
            bar.anchoredPosition = Vector2.zero;
            bar.sizeDelta = new Vector2(0, 230);

            pointsText = UI.Label(bar, "0 TP", 88, Color.white);
            UI.Place(pointsText.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(1040, 115));
            UI.BestFit(pointsText, 54);
            UI.AddOutline(pointsText);

            subText = UI.Label(bar, "", 36, Palette.SubText);
            UI.Place(subText.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(1040, 55));

            // 설정 (오른쪽 위 작은 버튼): 소리, 진동, 광고 패스, 버전
            soundBtn = UI.Btn(bar, "설정", Palette.Plate, 30, OpenSettings);
            UI.Place(soundBtn.Image.rectTransform, new Vector2(1, 1), new Vector2(-18, -18), new Vector2(124, 88));

            // [테스트용] 초기화 버튼 (왼쪽 위). 출시 전에 ShowTestResetButton = false
            if (ShowTestResetButton)
            {
                var reset = UI.Btn(bar, "초기화\n<size=22>테스트</size>", KeycapTier.Hex("#8A3A4A"), 28, AskTestReset);
                UI.Place(reset.Image.rectTransform, new Vector2(0, 1), new Vector2(18, -18), new Vector2(124, 88));

                // [테스트용] 1억 TP 충전 (초기화 버튼 바로 아래). 나중에 지울 기능
                var cheat = UI.Btn(bar, "+1억 TP\n<size=22>테스트</size>", KeycapTier.Hex("#2E7D5B"), 26, () =>
                {
                    data.points += 1e8;
                    Play(coinClip);
                    Toast("테스트: 1억 TP 충전!");
                    Save();
                    RefreshHud();
                });
                UI.Place(cheat.Image.rectTransform, new Vector2(0, 1), new Vector2(18, -114), new Vector2(124, 88));
            }

            // 출석 선물 (왼쪽 위). 받을 수 있으면 빨갛게 통통 튀어요
            attendBtn = UI.Btn(bar, "", Palette.Plate, 28, OpenAttendance);
            UI.Place(attendBtn.Image.rectTransform, new Vector2(0, 1), new Vector2(ShowTestResetButton ? 156 : 18, -18), new Vector2(124, 88));

            // 오늘의 미션 (출석 바로 아래). 받을 보상이 있으면 빨갛게 통통 튀어요
            BuildMissionBtn(bar, new Vector2(ShowTestResetButton ? 156 : 18, -114));
        }

        /// <summary>[테스트용] TP, 키캡, 자동 타건기, 스위치, 아이템, 게이지, 챌린지 기록을 모두 처음으로. 소리 설정만 유지.</summary>
        void AskTestReset()
        {
            if (enhancing || challenge != null) return;
            var win = OpenPanel("처음부터 다시 할까요?", 700, false);
            var msg = UI.Label(win, "TP, 키캡, 자동 타건기, 스위치, 아이템,\n장인 게이지, 챌린지 기록이 모두 지워져요.\n<size=30><color=#B8BEE8>(테스트용 버튼이에요)</color></size>", 38, Color.white);
            UI.Place(msg.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -200), new Vector2(860, 200));
            var no = UI.Btn(win, "취소", Palette.Disabled, 44, ClosePanel);
            UI.Place(no.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-215, 60), new Vector2(400, 150));
            var yes = UI.Btn(win, "초기화", Palette.Pink, 44, () =>
            {
                ClosePanel();
                bool soundOff = data.soundOff, vibeOff = data.vibeOff, musicOff = data.musicOff, pass = data.adPass;
                int sfxVol = data.sfxVolume, musicVol = data.musicVolume;
                PlayerPrefs.DeleteKey(SaveKey);
                data = SaveData.NewGame();
                data.soundOff = soundOff;
                data.vibeOff = vibeOff;
                data.musicOff = musicOff;
                data.sfxVolume = sfxVol;
                data.musicVolume = musicVol;
                data.adPass = pass; // 산 상품은 초기화해도 그대로
                boostLeft = 0;
                Save();
                RefreshKeycap();
                RefreshHud();
                Toast("처음부터 다시 시작해요!");
            });
            UI.Place(yes.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(215, 60), new Vector2(400, 150));
        }

        // ───────────────────────── 배경음악 ─────────────────────────
        // 곡은 MusicSynth 가 코드로 만들어요. 만드는 동안 화면이 멈추지 않게 다른 스레드에서.
        void StartMusic()
        {
            music = gameObject.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            music.volume = 0.32f;
            music.mute = data.musicOff;
            StartCoroutine(LoadMusic());
        }

        /// <summary>켜짐/꺼짐과 크기(0~100)를 소리에 적용해요.</summary>
        void ApplyVolume()
        {
            sfx.mute = data.soundOff;
            sfx.volume = 0.8f * data.sfxVolume / 100f;
            if (music == null) return;
            music.mute = data.musicOff;
            music.volume = 0.32f * data.musicVolume / 100f;
        }

        System.Collections.IEnumerator LoadMusic()
        {
            var job = System.Threading.Tasks.Task.Run(MusicSynth.Render);
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted || music == null) yield break;
            music.clip = MusicSynth.Clip(job.Result);
            music.Play();
        }

        // ───────────────────────── 설정 창 ─────────────────────────

        void OpenSettings()
        {
            if (challenge != null) return;
            var win = OpenPanel("설정", 1400);

            SoundRow(win, 0, "효과음", !data.soundOff, data.sfxVolume, v =>
            {
                data.sfxVolume = v;
                ApplyVolume();
                if (Time.unscaledTime - lastPreview > 0.12f) { lastPreview = Time.unscaledTime; sfx.PlayOneShot(tickClip); } // 들어 보기
            }, () =>
            {
                data.soundOff = !data.soundOff;
                ApplyVolume();
                if (!data.soundOff) Play(coinClip);
                Save();
                OpenSettings();
            });
            SoundRow(win, 1, "배경음악", !data.musicOff, data.musicVolume, v =>
            {
                data.musicVolume = v;
                ApplyVolume();
            }, () =>
            {
                data.musicOff = !data.musicOff;
                ApplyVolume();
                Save();
                OpenSettings();
            });
            SettingRow(win, 2, "진동", "누를 때 톡, 강화할 때 톡톡", !data.vibeOff, () =>
            {
                data.vibeOff = !data.vibeOff;
                Haptics.Off = data.vibeOff;
                Haptics.Success();
                Save();
                OpenSettings();
            });

            // 광고 패스
            var row = UI.Img(win, Palette.Row).rectTransform;
            UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, -150 - 3 * 205), new Vector2(860, 185));
            var ic = IconImage(row, "adpass");
            UI.Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(20, 0), new Vector2(140, 140));
            var t = UI.Label(row, "광고 패스", 40, Color.white, TextAnchor.MiddleLeft);
            UI.Place(t.rectTransform, new Vector2(0, 0.5f), new Vector2(175, 30), new Vector2(330, 60));
            var d = UI.Label(row, data.adPass ? "<color=#5FE0A0>사용 중이에요!</color>" : "광고 없이 보상 바로 받기", 28, Palette.SubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            UI.Place(d.rectTransform, new Vector2(0, 0.5f), new Vector2(175, -32), new Vector2(380, 50));
            UI.BestFit(d, 18);
            if (!data.adPass)
            {
                var see = UI.Btn(row, "보러 가기", Palette.Green, 32, () => ShowStoreTab(2));
                UI.Place(see.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(260, 120));
            }

            var restore = UI.Btn(win, "예전에 산 것 다시 받기", Palette.Row, 32, () =>
                IAPService.Restore(ok => Toast(ok ? (data.adPass ? "광고 패스가 이미 있어요!" : "산 기록을 찾고 있어요.\n있으면 곧 들어와요!") : "다시 받기를 하지 못했어요.\n잠시 뒤 다시 해 보세요")));
            UI.Place(restore.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -985), new Vector2(600, 100));

            var priv = UI.Btn(win, "개인정보 처리방침", Palette.Row, 30, OpenPrivacy);
            UI.Place(priv.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(-215, -1100), new Vector2(410, 90));
            var cred = UI.Btn(win, "소리·글꼴 출처", Palette.Row, 30, OpenCredits);
            UI.Place(cred.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(215, -1100), new Vector2(410, 90));

            var ver = UI.Label(win, $"키캡키우기 v{Application.version}", 28, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(ver.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -1200), new Vector2(800, 44));
        }

        /// <summary>글만 있는 창. 닫으면 설정으로 돌아가요.</summary>
        void OpenTextPanel(string title, string text)
        {
            var win = OpenPanel(title, 1560, true, OpenSettings);
            var t = UI.Label(win, text, 32, Color.white, TextAnchor.UpperLeft, FontStyle.Normal);
            UI.Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(840, 1230));
            UI.BestFit(t, 22);
        }

        /// <summary>개인정보 처리방침 요약. 전체 글은 docs/개인정보처리방침.md (둘을 늘 같이 고치기. 진짜 광고를 붙이면 꼭 고쳐야 해요).</summary>
        void OpenPrivacy() => OpenTextPanel("개인정보 처리방침",
            "<color=#FFE066>개발자는 모으지 않아요</color>\n" +
            "회원가입이 없어요. 이름, 나이, 전화번호, 이메일을 묻거나 모으지 않아요.\n\n" +
            "<color=#FFE066>게임 기록은 내 폰에만</color>\n" +
            "TP, 키캡, 설정은 이 폰에만 저장돼요. 개발자에게 보내지 않아요. 앱을 지우면 같이 지워져요. (폰의 백업을 켜 두었으면 내 구글 계정에 백업될 수 있어요)\n\n" +
            "<color=#FFE066>결제</color>\n" +
            "광고 패스 결제는 구글 플레이가 맡아요. 카드 번호 같은 결제 정보는 개발자가 받지 않아요. 샀는지 확인하는 구매 기록만 이 폰에서 써요.\n\n" +
            "<color=#FFE066>광고</color>\n" +
            "안드로이드 앱의 광고는 구글(AdMob)이 보여 줘요. 게임을 켤 때와 광고를 볼 때 구글이 인터넷 주소(IP, 대략의 지역을 알 수 있어요), 기기·앱을 구분하는 번호, 앱을 켜거나 광고를 누른 기록, 오류 기록을 받아요. 광고를 보여 주고 속임수를 막는 데 써요.\n모두 어린이로 보고 맞춤형 광고를 꺼 두었고, 광고 번호(광고 ID)는 쓰지 않아요. 광고는 [광고 보고] 버튼을 누를 때만 나와요.\n\n" +
            "<color=#FFE066>문의</color>\n" +
            "만든 사람: dogeonpro\n궁금한 점은 구글 플레이의 이 게임 페이지에 적힌 개발자 연락처로 보호자와 함께 물어봐 주세요.");

        /// <summary>쓴 재료의 출처와 허락 조건 (자세한 내용은 CREDITS.md).</summary>
        void OpenCredits() => OpenTextPanel("소리·글꼴 출처",
            "<color=#FFE066>타건음</color>\n" +
            "Keyboard sounds from Mechvibes (https://mechvibes.com)\n녹음: Hai Nguyen\n" +
            "허락 조건: CC BY 4.0\nhttps://creativecommons.org/licenses/by/4.0/\n" +
            "바꾼 점: 키 소리를 잘라 내고, 모노로 바꾸고, 크기를 맞췄어요.\n\n" +
            "<color=#FFE066>글꼴</color>\n" +
            "주아 (Jua)\nCopyright 2018 The Jua Project Authors\nSIL Open Font License 1.1\nhttps://openfontlicense.org\n\n" +
            "<color=#FFE066>조명과 재질 사진</color>\n" +
            "Poly Haven - Studio Small 03 (Greg Zaal), CC0\nambientCG - Wood051, Metal009, Plastic013A, CC0\n\n" +
            "<color=#FFE066>그 밖</color>\n" +
            "나머지 소리, 음악, 키캡, 효과는 직접 만들었어요.");

        float lastPreview;

        /// <summary>소리 설정 한 줄: 이름, 크기 바(0~100%), [켜짐/꺼짐] 버튼. 크기는 5초마다 저절로 저장돼요.</summary>
        void SoundRow(RectTransform win, int index, string title, bool on, int volume, Action<int> setVolume, UnityEngine.Events.UnityAction toggle)
        {
            var row = UI.Img(win, Palette.Row).rectTransform;
            UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, -150 - index * 205), new Vector2(860, 185));
            var t = UI.Label(row, title, 42, Color.white, TextAnchor.MiddleLeft);
            UI.Place(t.rectTransform, new Vector2(0, 0.5f), new Vector2(40, 38), new Vector2(420, 60));
            var pct = UI.Label(row, volume + "%", 30, on ? Palette.SubText : Palette.Disabled, TextAnchor.MiddleRight);
            UI.Place(pct.rectTransform, new Vector2(0, 0.5f), new Vector2(440, -38), new Vector2(110, 50));
            UI.MakeSlider(row, volume / 100f, on ? Palette.Green : Palette.Disabled, new Vector2(40, -38), new Vector2(400, 70), v =>
            {
                int p = Mathf.RoundToInt(v * 100f);
                pct.text = p + "%";
                setVolume(p);
            });
            var b = UI.Btn(row, on ? "켜짐" : "꺼짐", on ? Palette.Green : Palette.Disabled, 40, toggle);
            UI.Place(b.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(240, 120));
        }

        /// <summary>설정 한 줄: 이름, 설명, [켜짐/꺼짐] 버튼.</summary>
        void SettingRow(RectTransform win, int index, string title, string desc, bool on, UnityEngine.Events.UnityAction toggle)
        {
            var row = UI.Img(win, Palette.Row).rectTransform;
            UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, -150 - index * 205), new Vector2(860, 185));
            var t = UI.Label(row, title, 42, Color.white, TextAnchor.MiddleLeft);
            UI.Place(t.rectTransform, new Vector2(0, 0.5f), new Vector2(40, 30), new Vector2(420, 60));
            var d = UI.Label(row, desc, 28, Palette.SubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            UI.Place(d.rectTransform, new Vector2(0, 0.5f), new Vector2(40, -32), new Vector2(460, 50));
            UI.BestFit(d, 18);
            var b = UI.Btn(row, on ? "켜짐" : "꺼짐", on ? Palette.Green : Palette.Disabled, 40, toggle);
            UI.Place(b.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(260, 120));
        }

        /// <summary>안드로이드 뒤로 가기 (창이 없을 때): 그만할지 물어봐요.</summary>
        void AskQuit()
        {
            if (enhancing || challenge != null) return;
            var win = OpenPanel("게임을 그만할까요?", 620, false);
            var msg = UI.Label(win, "TP와 키캡은 저장돼요.\n<size=32><color=#B8BEE8>다음에 오면 이어서 할 수 있어요</color></size>", 40, Color.white);
            UI.Place(msg.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(860, 200));
            var no = UI.Btn(win, "계속하기", Palette.Green, 44, ClosePanel);
            UI.Place(no.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-215, 50), new Vector2(400, 140));
            var yes = UI.Btn(win, "그만하기", Palette.Disabled, 44, () => { Save(); Application.Quit(); });
            UI.Place(yes.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(215, 50), new Vector2(400, 140));
        }

        void BuildKeycap(RectTransform root)
        {
            nameText = UI.Label(root, "", 68, Palette.Yellow);
            UI.Place(nameText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 610), new Vector2(1040, 90));
            UI.AddOutline(nameText, 4);

            keycapHolder = UI.Rect("KeycapHolder", root);
            UI.Place(keycapHolder, new Vector2(0.5f, 0.5f), new Vector2(0, 260), new Vector2(560, 500));
            keycapHolder.pivot = new Vector2(0.5f, 0.5f);

            glow = UI.Img(keycapHolder, Color.clear, true, 3f);
            glow.raycastTarget = false;
            UI.Stretch(glow.rectTransform);
            glow.rectTransform.offsetMin = new Vector2(-50, -40);
            glow.rectTransform.offsetMax = new Vector2(50, 40);

            cap3d = Keycap3D.Create(keycapHolder, new Vector2(780, 580));
            if (cap3d != null)
            {
                capVisual = cap3d.Card;
                glow.enabled = false; // 3D 키캡은 재질 자체가 빛남
            }
            else
            {
                // 3D를 못 쓰는 기기에서는 2D 키캡
                keycap = KeycapView.Create(keycapHolder, 96, 64, 2.5f);
                UI.Stretch(keycap.Rect);
                capVisual = keycap.Rect;
            }

            BuildBoostFire(cap3d != null ? new Vector2(780, 580) : new Vector2(560, 500));
            nameText.transform.SetSiblingIndex(keycapHolder.GetSiblingIndex() + 1); // 이름은 불꽃 위에 또렷하게

            // 누르는 영역 (투명)
            var hit = UI.Img(keycapHolder, Color.clear, false);
            UI.Stretch(hit.rectTransform);
            hit.gameObject.AddComponent<TapArea>().OnTap = TapKeycap;

            hintText = UI.Label(root, "", 36, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(hintText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(1000, 50));

            // 2배 이벤트 풍선: 키캡 카드 오른쪽 위에 가끔 나타나요
            eventBtn = UI.Btn(root, "", Palette.Orange, 30, OnEventBubble);
            eventBubble = eventBtn.Image.rectTransform;
            UI.Place(eventBubble, new Vector2(0.5f, 0.5f), new Vector2(300, 500), new Vector2(210, 100));
            UI.AddOutline(eventBtn.Image, 4f);
            eventBubble.gameObject.SetActive(false);

            BuildPassBadge(root);
        }

        // ───────────────────────── 광고 패스 아이콘 (메인 화면) ─────────────────────────
        // 다른 게임들처럼 "광고 제거" 상품은 메인 화면에 늘 보이게: 키캡 화면 왼쪽 위 금색 티켓.
        // 누르면 상점의 광고 패스 탭이 열려요. 사면 사라져요.
        RectTransform passBadge;
        float passWiggle = 3f;

        void BuildPassBadge(RectTransform root)
        {
            var b = UI.Btn(root, "", KeycapTier.Hex("#E0A82E"), 26, () => ShowStoreTab(2));
            passBadge = b.Image.rectTransform;
            UI.Place(passBadge, new Vector2(0.5f, 0.5f), new Vector2(-318, 492), new Vector2(160, 150));
            UI.AddOutline(b.Image, 4f);
            var ic = IconImage(passBadge, "adpass");
            UI.Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0, 4), new Vector2(118, 104));
            b.Label.text = "광고 패스";
            b.Label.fontSize = 28;
            b.Label.alignment = TextAnchor.LowerCenter;
            b.Label.rectTransform.offsetMin = new Vector2(4, 16);
            UI.AddOutline(b.Label, 2f);
            passBadge.gameObject.SetActive(!data.adPass);
        }

        void UpdatePassBadge(float dt)
        {
            if (passBadge == null) return;
            bool show = !data.adPass && challenge == null;
            if (passBadge.gameObject.activeSelf != show) passBadge.gameObject.SetActive(show);
            if (!show) return;
            // 통통 숨 쉬고, 4초마다 살짝 흔들려요 (눈에 띄게, 너무 시끄럽지는 않게)
            float s = 1f + 0.04f * Mathf.Sin(Time.unscaledTime * 3f);
            passBadge.localScale = new Vector3(s, s, 1);
            passWiggle -= dt;
            if (passWiggle < 0) passWiggle = 4f;
            float w = passWiggle > 3.4f ? Mathf.Sin((4f - passWiggle) * 40f) * 9f * (passWiggle - 3.4f) / 0.6f : 0f;
            passBadge.localRotation = Quaternion.Euler(0, 0, -6f + w);
        }

        // ───────────────────────── 2배 중 불꽃 테두리 ─────────────────────────
        // 광고를 보고 TP 2배가 켜져 있으면 키캡 화면 테두리를 따라 불꽃이 타올라요.
        const float FirePad = 70f;

        void BuildBoostFire(Vector2 cardSize)
        {
            var shader = Resources.Load<Shader>("KeycapFire");
            if (shader == null || !shader.isSupported) return;
            boostFireMat = new Material(shader);
            var size = cardSize + new Vector2(FirePad * 2, FirePad * 3.4f);
            boostFireMat.SetVector("_Size", new Vector4(size.x, size.y, 0, 0));
            boostFireMat.SetVector("_Card", new Vector4(cardSize.x * 0.5f, cardSize.y * 0.5f, 50f, FirePad * 0.7f));
            boostFire = UI.Rect("BoostFire", keycapHolder).gameObject.AddComponent<Image>();
            boostFire.material = boostFireMat;
            boostFire.raycastTarget = false;
            // 불길이 위로 솟으니 위쪽 여유를 더 줘요
            UI.Place(boostFire.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, FirePad * 0.7f), size);
            boostFire.enabled = false;
        }

        void UpdateBoostFire(float dt)
        {
            if (boostFire == null) return;
            float target = boostLeft > 0 ? 1f : 0f;
            boostFireAmt = Mathf.MoveTowards(boostFireAmt, target, dt * (target > 0 ? 2.5f : 1.2f));
            float s = boostFireAmt;
            // 끝나기 5초 전부터 깜빡깜빡 (곧 끝나요!)
            if (boostLeft > 0 && boostLeft < 5f) s *= 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 6f));
            boostFire.enabled = s > 0.001f;
            if (boostFire.enabled) boostFireMat.SetFloat("_Strength", s);
        }

        // ───────────────────────── 2배 이벤트 풍선 ─────────────────────────
        // 처음엔 40초 뒤, 그 다음부터 2분 30초마다 25초 동안 나타나요. 눌러서 광고를 보면 60초 동안 TP 2배.
        const float EventFirstDelay = 40f, EventInterval = 150f, EventShowSeconds = 25f;
        RectTransform eventBubble;
        UIButton eventBtn;
        float eventTimer = EventFirstDelay, eventShowLeft;

        void UpdateEventBubble(float dt)
        {
            if (eventBubble == null) return;
            bool boosting = boostLeft > 0;
            if (!boosting && eventShowLeft <= 0)
            {
                eventTimer -= dt;
                if (eventTimer <= 0 && openPanel == null && challenge == null)
                {
                    eventShowLeft = EventShowSeconds;
                    eventTimer = EventInterval;
                }
            }
            if (eventShowLeft > 0 && !boosting) eventShowLeft -= dt;

            bool show = boosting || eventShowLeft > 0;
            if (eventBubble.gameObject.activeSelf != show) eventBubble.gameObject.SetActive(show);
            if (!show) return;

            if (boosting)
            {
                eventBtn.Label.text = $"TP 2배 중!\n<size=34>{Mathf.CeilToInt(boostLeft)}초</size>";
                eventBtn.Image.color = KeycapTier.Hex("#3CC47C");
                eventBubble.localScale = Vector3.one;
            }
            else
            {
                eventBtn.Label.text = AdText($"광고 보고\n<size=26>{EventSeconds:0}초 TP 2배!</size>");
                eventBtn.Image.color = Palette.Orange;
                float s = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f);
                eventBubble.localScale = new Vector3(s, s, 1);
            }
        }

        /// <summary>2배 이벤트 풍선 시간 (기본 60초 + 눈꽃 오라).</summary>
        float EventSeconds => BoostSeconds + Auras.EventBonusSeconds(data);

        void OnEventBubble()
        {
            if (boostLeft > 0) { Toast($"TP 2배 진행 중! 남은 시간 {Mathf.CeilToInt(boostLeft)}초"); return; }
            AdService.ShowRewarded(this, panelLayer, () =>
            {
                eventShowLeft = 0;
                boostLeft = EventSeconds;
                data.eventUses++;
                Play(discoverClip);
                Toast($"{EventSeconds:0}초 동안 TP 2배!\n키캡을 마구 눌러 보세요!");
                RefreshHud();
            });
        }

        void BuildInfo(RectTransform root)
        {
            var box = UI.Img(root, Palette.Plate, true, 1.5f).rectTransform;
            UI.Place(box, new Vector2(0.5f, 0.5f), new Vector2(0, -190), new Vector2(1000, 190));

            successText = UI.Label(box, "", 46, Palette.Green, TextAnchor.MiddleLeft);
            UI.Place(successText.rectTransform, new Vector2(0, 0.5f), new Vector2(40, 38), new Vector2(520, 64));
            breakText = UI.Label(box, "", 34, Palette.SubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            UI.Place(breakText.rectTransform, new Vector2(0, 0.5f), new Vector2(40, -38), new Vector2(560, 60));
            UI.BestFit(breakText, 18);
            sellText = UI.Label(box, "", 40, Palette.Yellow, TextAnchor.MiddleRight);
            UI.Place(sellText.rectTransform, new Vector2(1, 0.5f), new Vector2(-40, 0), new Vector2(380, 140));

            // 장인 게이지 (실패할수록 차오름, 가득 차면 무조건 성공)
            var gaugeBg = UI.Img(root, KeycapTier.Hex("#14162E"), true, 1f).rectTransform;
            UI.Place(gaugeBg, new Vector2(0.5f, 0.5f), new Vector2(0, -328), new Vector2(1000, 60));
            UI.AddOutline(gaugeBg.GetComponent<Image>(), 2f);
            gaugeRoot = gaugeBg.gameObject;
            gaugeFill = UI.Img(gaugeBg, Palette.Orange, true, 1f).rectTransform;
            UI.Anchors(gaugeFill, 0, 0, 0, 1);
            gaugeFill.offsetMin = gaugeFill.offsetMax = Vector2.zero;
            gaugeText = UI.Label(gaugeBg, "", 30, Color.white);
            UI.Stretch(gaugeText.rectTransform);
            UI.AddOutline(gaugeText, 2f);

            // 강화 도우미 아이템: 윤활유(성공 +10%), 보호 테이프(파괴 방지)
            lubeBtn = UI.Btn(root, "", Palette.Blue, 32, OpenStore);
            UI.Place(lubeBtn.Image.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-255, -440), new Vector2(490, 116));
            shieldBtn = UI.Btn(root, "", Palette.Purple, 32, OpenStore);
            UI.Place(shieldBtn.Image.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(255, -440), new Vector2(490, 116));
            // 자동 강화 (+15 이상에서 부서져 본 친구만): 보호 테이프 자리에 나와요 (테이프는 +15부터, 자동 강화는 +12 아래에서만)
            autoEnhBtn = UI.Btn(root, "", KeycapTier.Hex("#2F9A8A"), 32, ToggleAutoEnhance);
            UI.Place(autoEnhBtn.Image.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(255, -440), new Vector2(490, 116));
            foreach (var (btn, icon) in new[] { (lubeBtn, "lube"), (shieldBtn, "tape"), (autoEnhBtn, "hammer") })
            {
                var ic = IconImage(btn.Image.transform, icon);
                UI.Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(100, 100));
                btn.Label.rectTransform.offsetMin = new Vector2(100, btn.Label.rectTransform.offsetMin.y);
            }
        }

        /// <summary>도우미 버튼이 하나만 보이면 가운데에 넓게, 둘이면 왼쪽·오른쪽 반씩.</summary>
        void LayoutItemButtons()
        {
            bool hasL = lubeBtn.Image.gameObject.activeSelf;
            var r = shieldBtn.Image.gameObject.activeSelf ? shieldBtn : autoEnhBtn;
            bool hasR = r.Image.gameObject.activeSelf;
            void Put(UIButton b, float x, float w) { var rt = b.Image.rectTransform; rt.anchoredPosition = new Vector2(x, -440); rt.sizeDelta = new Vector2(w, 116); }
            if (hasL && hasR) { Put(lubeBtn, -255, 490); Put(r, 255, 490); }
            else if (hasL) Put(lubeBtn, 0, 700);
            else if (hasR) Put(r, 0, 700);
        }

        void BuildBottom(RectTransform root)
        {
            enhanceBtn = UI.Btn(root, "", Palette.Orange, 50, OnEnhance);
            UI.Place(enhanceBtn.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-200, 200), new Vector2(600, 170));
            enhanceBtn.Label.resizeTextForBestFit = false;
            enhanceBtn.Label.verticalOverflow = VerticalWrapMode.Overflow;

            sellBtn = UI.Btn(root, "", Palette.Green, 46, OnSell);
            UI.Place(sellBtn.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(310, 200), new Vector2(380, 170));
            sellBtn.Label.resizeTextForBestFit = false;
            sellBtn.Label.verticalOverflow = VerticalWrapMode.Overflow;

            // 아래 메뉴: 어두운 받침 위에 그림 + 이름. 알림은 오른쪽 위 작은 배지로.
            var dock = UI.Img(root, KeycapTier.Hex("#121430"), true, 2.5f).rectTransform;
            UI.Place(dock, new Vector2(0.5f, 0), new Vector2(0, -60), new Vector2(1100, 250));
            dock.GetComponent<Image>().raycastTarget = false;
            var rim = UI.Img(dock, KeycapTier.Hex("#3A3F75"), false).rectTransform;
            UI.Place(rim, new Vector2(0.5f, 1), new Vector2(0, 0), new Vector2(1040, 3));

            // 상점 · 장비(자동 타건기 + 스위치) · 꾸미기(오라 + 키캡 친구) · 키캡 · 챌린지
            string[] labels = { "상점", "장비", "꾸미기", "키캡", "챌린지" };
            string[] icons = { "nav_shop", "nav_auto", "nav_aura", "nav_keycap", "nav_challenge" };
            Color[] colors = { KeycapTier.Hex("#E0A526"), Palette.Blue, KeycapTier.Hex("#C04FD8"), Palette.Pink, Palette.Green };
            UnityEngine.Events.UnityAction[] actions = { OpenStore, OpenShop, OpenAuras, OpenKeycapTree, OpenChallenge };
            navBadge = new Image[labels.Length];
            navBadgeText = new Text[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                var b = UI.Btn(root, labels[i], Color.Lerp(colors[i], Palette.Plate, 0.45f), 28, actions[i]);
                UI.Place(b.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-416f + i * 208f, 22), new Vector2(194, 158));
                var lt = b.Label.rectTransform;
                lt.anchorMin = new Vector2(0, 0); lt.anchorMax = new Vector2(1, 0); lt.pivot = new Vector2(0.5f, 0);
                lt.sizeDelta = new Vector2(-12, 40); lt.anchoredPosition = new Vector2(0, 12);
                UI.BestFit(b.Label, 20);
                var ic = IconImage(b.Image.transform, icons[i]);
                ic.raycastTarget = false;
                UI.Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(96, 96));
                var badge = UI.Img(b.Image.transform, KeycapTier.Hex("#FF4D6A"), true, 3f);
                badge.raycastTarget = false;
                UI.Place(badge.rectTransform, new Vector2(1, 1), new Vector2(-4, 14), new Vector2(76, 40));
                UI.AddOutline(badge, 2f);
                navBadgeText[i] = UI.Label(badge.transform, "", 24, Color.white);
                UI.Stretch(navBadgeText[i].rectTransform);
                UI.BestFit(navBadgeText[i], 12);
                navBadge[i] = badge;
                badge.gameObject.SetActive(false);
                if (i == labels.Length - 1) challengeBtn = b;
                if (i == 2) auraBtn = b;
                if (i == 1) autoBtn = b;
                if (i == 3) keycapBtn = b;
            }
        }

        Image[] navBadge;
        Text[] navBadgeText;

        /// <summary>아래 메뉴 버튼 오른쪽 위 배지 (text가 null이면 숨김).</summary>
        void SetNavBadge(int i, string text, Color? color = null)
        {
            if (navBadge == null) return;
            bool on = !string.IsNullOrEmpty(text);
            if (navBadge[i].gameObject.activeSelf != on) navBadge[i].gameObject.SetActive(on);
            if (!on) return;
            navBadgeText[i].text = text;
            navBadge[i].color = color ?? KeycapTier.Hex("#FF4D6A");
        }

        void BuildToast(RectTransform root)
        {
            var box = UI.Img(root, new Color(0, 0, 0, 0.85f), true, 1.5f);
            box.raycastTarget = false;
            UI.Place(box.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 395), new Vector2(960, 150)); // 강화 버튼 바로 위 빈 공간
            toastGroup = box.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            toastGroup.alpha = 0;
            toastText = UI.Label(box.transform, "", 40, Color.white);
            UI.Stretch(toastText.rectTransform);
            toastText.rectTransform.offsetMin = new Vector2(20, 10);
            toastText.rectTransform.offsetMax = new Vector2(-20, -10);
            UI.BestFit(toastText, 20);
        }

        // ───────────────────────── 화면 갱신 ─────────────────────────

        void RefreshKeycap()
        {
            if (cap3d != null)
            {
                cap3d.SetKind(data.capKind);
                cap3d.Set(data.level);
                cap3d.SetSwitch((SwitchType)data.switchType);
                cap3d.SetAura(data.auraShown, data.auraShown >= 0 ? data.auraLevel[data.auraShown] : 0);
                cap3d.SetFriend(data.friendOn, data.friendOn >= 0 ? data.friendColor[data.friendOn] : 0);
            }
            else keycap.Set(data.level);
            nameText.text = data.capKind == 0 ? KeycapData.FullName(data.level)
                : $"+{data.level} {CapKinds.Names[data.capKind]} <size=46><color=#B8BEE8>({CapSkins.Name(data.capKind, data.level)})</color></size>";
        }


        /// <summary>
        /// 위쪽 큰 TP 숫자. 끝자리까지 다 보여주고, 늘어날 땐 숫자가 촤라락 올라가요.
        /// 쓸 때(줄어들 때)는 바로 바뀌어요.
        /// </summary>
        void UpdatePointsText(float dt)
        {
            if (pointsText == null) return;
            double target = data.points;
            if (shownPoints < 0 || target < shownPoints) shownPoints = target;
            else
            {
                double gap = target - shownPoints;
                shownPoints = gap < 1 ? target : shownPoints + gap * Math.Min(1.0, dt * 9.0);
            }
            long whole = (long)Math.Floor(shownPoints);
            if (whole != shownWhole)
            {
                shownWhole = whole;
                pointsText.text = NumberFormat.Full(shownPoints) + " TP";
            }
            pointsPop = Mathf.Max(0f, pointsPop - dt * 6f);
            pointsText.rectTransform.localScale = Vector3.one * (1f + 0.07f * pointsPop);
        }

        void RefreshHud()
        {
            if (pointsText == null) return;
            int lv = data.level;
            UpdatePointsText(0f);

            string sub = $"최고 기록 +{data.bestLevel}";
            if (data.autoLevel > 0) sub += $"  ·  자동 +{NumberFormat.Rate(AutoRate())}/초";
            if (IsActive(data.overclockUntil)) sub += $"  ·  <color=#5FE0A0>오버클럭 {Remain(data.overclockUntil)}</color>";
            if (boostLeft > 0) sub += $"  ·  <color=#FFE066>2배 {Mathf.CeilToInt(boostLeft)}초</color>";
            subText.text = sub;

            hintText.text = $"키캡을 눌러 TP 모으기!  (한 번에 +{NumberFormat.Fmt(TapGain)})";

            bool max = lv >= KeycapData.MaxLevel;
            float chance = KeycapData.EffectiveChance(lv, data.gauge, data.lube, data.hammerBonus);
            float baseChance = KeycapData.SuccessChance(lv);
            if (max) successText.text = "최고 단계 달성!";
            else if (data.gauge >= 100f) successText.text = "<color=#FFE066>성공 확률 100% (장인!)</color>";
            else if (chance > baseChance + 0.001f)
                successText.text = $"성공 확률 {NumberFormat.Percent(chance)} <size=30><color=#B8BEE8>(기본 {NumberFormat.Percent(baseChance)})</color></size>";
            else successText.text = $"성공 확률 {NumberFormat.Percent(chance)}";

            float brk = KeycapData.BreakChanceTotal(lv, data.gauge, data.lube, data.hammerBonus) * CapKinds.BreakMult(data);
            if (max) breakText.text = "더 이상 강화할 수 없어요";
            else if (chance >= 1f && lv >= KeycapData.BreakFromLevel) breakText.text = "<color=#FFE066>이번엔 무조건 성공해요!</color>";
            else if (brk <= 0) breakText.text = $"실패해도 안 부서져요 (+{KeycapData.BreakFromLevel}부터 위험!)";
            else if (data.shield) breakText.text = $"<color=#C9A8FF>파괴 확률 {NumberFormat.Percent(brk)} → 보호 테이프가 막아줘요</color>";
            else if (data.repairKit) breakText.text = $"<color=#FF8A8A>파괴 확률 {NumberFormat.Percent(brk)} → 수리 키트로 +{Mathf.Max(0, lv - KeycapData.RepairDrop(lv))}까지만</color>";
            else breakText.text = $"<color=#FF7BA8>파괴 확률 {NumberFormat.Percent(brk)}</color>";
            sellText.text = lv <= 0 ? "" : $"판매가\n{NumberFormat.Fmt(SellValue(lv))} TP";

            double cost = KeycapData.EnhanceCost(lv);
            enhanceBtn.Label.text = max ? "최고 단계!" : HammerUsable ? $"강화하기\n<size=36>{NumberFormat.Fmt(cost)} TP · 망치 {data.hammerTickets}</size>"
                : $"강화하기\n<size=40>{NumberFormat.Fmt(cost)} TP</size>";
            enhanceBtn.Image.color = (!max && !enhancing && data.points >= cost) ? Palette.Orange : Palette.Disabled;
            sellBtn.Label.text = lv <= 0 ? "판매하기\n<size=32>+1부터</size>" : $"판매하기\n<size=36>+{NumberFormat.Fmt(SellValue(lv))}</size>";
            sellBtn.Image.color = enhancing || lv <= 0 ? Palette.Disabled : Palette.Green;

            // 장인 게이지
            bool showGauge = !max && (baseChance < 1f || data.gauge > 0);
            gaugeRoot.SetActive(showGauge);
            if (showGauge)
            {
                gaugeFill.anchorMax = new Vector2(Mathf.Clamp01(data.gauge / 100f), 1);
                gaugeFill.GetComponent<Image>().color = data.gauge >= 100f ? Palette.Yellow : Palette.Orange;
                gaugeText.color = data.gauge >= 100f ? KeycapTier.Hex("#3D2A05") : Color.white;
                gaugeText.text = data.gauge >= 100f
                    ? "장인 게이지 가득! 다음 강화는 무조건 성공!"
                    : $"장인 게이지 {Mathf.FloorToInt(data.gauge)}%  <size=26><color=#FFD9A0>실패하면 차요 · 가득 차면 무조건 성공!</color></size>";
            }

            // 강화 도우미 아이템
            bool canLube = !max && chance < 1f;
            lubeBtn.Image.gameObject.SetActive(canLube || data.lube);
            double lubeCost = KeycapData.LubeCost(lv);
            lubeBtn.Label.text = data.lube ? "윤활유 바름\n<size=26>다음 강화 +10%</size>"
                : AdText($"윤활유 (+10%)\n<size=28>{NumberFormat.Fmt(lubeCost)} TP{(AdToolLeft(0) > 0 ? " 또는 광고" : "")}</size>");
            lubeBtn.Image.color = data.lube ? Palette.Disabled : Palette.Blue;

            bool danger = lv >= KeycapData.BreakFromLevel && !max;
            shieldBtn.Image.gameObject.SetActive(danger || data.shield);
            shieldBtn.Label.text = data.shield ? "보호 테이프 붙임\n<size=26>다음 강화 파괴 방지</size>"
                : AdText($"보호 테이프\n<size=28>{NumberFormat.Fmt(KeycapData.TapeCost(lv))} TP{(AdToolLeft(1) > 0 ? " 또는 광고" : "")}</size>");
            shieldBtn.Image.color = data.shield ? Palette.Disabled : Palette.Purple;

            bool showAuto = AutoEnhanceUnlocked && lv < KeycapData.AutoEnhanceMax && !data.shield;
            autoEnhBtn.Image.gameObject.SetActive(showAuto);
            if (showAuto)
            {
                bool waiting = autoEnhanceOn && !enhancing && data.points < cost;
                autoEnhBtn.Label.text = !autoEnhanceOn ? $"자동 강화 켜기\n<size=26>+{KeycapData.AutoEnhanceMax}까지 알아서 강화</size>"
                    : waiting ? "자동 강화 중 (끄기)\n<size=26><color=#FFE066>TP 모으는 중...</color></size>"
                    : $"자동 강화 중 (끄기)\n<size=26>+{KeycapData.AutoEnhanceMax}에서 멈춰요</size>";
                autoEnhBtn.Image.color = autoEnhanceOn ? KeycapTier.Hex("#3CC4A8") : KeycapTier.Hex("#2F9A8A");
            }

            LayoutItemButtons();

            ResetChallengeDay();
            int left = ChallengeLeft;
            SetNavBadge(4, left > 0 ? $"{left}번" : !data.challengeAdUsed ? "광고" : null, left > 0 ? Palette.Green : Palette.Orange);
            challengeBtn.Image.color = left > 0 || !data.challengeAdUsed ? Color.Lerp(Palette.Green, Palette.Plate, 0.45f) : Palette.Disabled;
            bool friendHint = !data.friendsSeen && data.points >= Friends.Price[0];
            SetNavBadge(2, auraNew ? "NEW" : friendHint ? "친구!" : null, friendHint && !auraNew ? KeycapTier.Hex("#E07A3C") : (Color?)null);
            SetNavBadge(3, keycapNew ? "NEW" : null);

        }

        void Toast(string msg, float seconds = 2f)
        {
            toastText.text = msg;
            toastGroup.alpha = 1;
            toastTimer = seconds;
        }

        void Punch(float amount)
        {
            if (cap3d != null) return; // 3D 키캡은 자체 눌림/회전 애니메이션 사용
            if (punchCo != null) StopCoroutine(punchCo);
            punchCo = StartCoroutine(PunchRoutine(amount));
        }

        IEnumerator PunchRoutine(float amount)
        {
            var t = capVisual;
            float dur = amount > 0 ? 0.1f : 0.3f;
            for (float x = 0; x < dur; x += Time.unscaledDeltaTime)
            {
                t.localScale = Vector3.one * (1f - amount * Mathf.Sin(x / dur * Mathf.PI));
                yield return null;
            }
            t.localScale = Vector3.one;
            punchCo = null;
        }

        void FloatText(Vector3 worldPos, string msg, Color color, int size) =>
            StartCoroutine(FloatCo(worldPos, msg, color, size, new Vector2(UnityEngine.Random.Range(-160f, 160f), 120f), 170f, 0.8f));

        IEnumerator FloatCo(Vector3 worldPos, string msg, Color color, int size, Vector2 offset, float rise, float dur)
        {
            var t = UI.Label(effectsLayer, msg, size, color);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UI.AddOutline(t);
            var rt = t.rectTransform;
            rt.sizeDelta = new Vector2(600, size * 1.5f);
            rt.position = worldPos;
            Vector3 start = rt.localPosition + (Vector3)offset;
            for (float x = 0; x < dur; x += Time.unscaledDeltaTime)
            {
                float k = x / dur;
                rt.localPosition = start + new Vector3(0, rise * k, 0);
                t.color = new Color(color.r, color.g, color.b, 1f - k * k);
                yield return null;
            }
            Destroy(t.gameObject);
        }

        void BigResult(string msg, Color color) => StartCoroutine(BigResultCo(msg, color));

        IEnumerator BigResultCo(string msg, Color color)
        {
            var t = UI.Label(effectsLayer, msg, 120, color);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UI.AddOutline(t, 6);
            var rt = t.rectTransform;
            rt.sizeDelta = new Vector2(1000, 180);
            rt.position = keycapHolder.position;
            const float dur = 1.2f;
            for (float x = 0; x < dur; x += Time.unscaledDeltaTime)
            {
                float k = x / dur;
                float s = k < 0.15f ? Mathf.Lerp(0.4f, 1.15f, k / 0.15f) : Mathf.Lerp(1.15f, 1f, (k - 0.15f) * 4f);
                rt.localScale = Vector3.one * s;
                t.color = new Color(color.r, color.g, color.b, k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f);
                yield return null;
            }
            Destroy(t.gameObject);
        }

        void Sparkles()
        {
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2;
                var off = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 300f;
                StartCoroutine(FloatCo(keycapHolder.position, "★", Palette.Yellow, 64, off, 80f, 0.9f));
            }
        }

        void Shards(int brokenLevel)
        {
            var c = KeycapData.Tier(brokenLevel).Side;
            for (int i = 0; i < 12; i++)
            {
                var off = new Vector2(UnityEngine.Random.Range(-260f, 260f), UnityEngine.Random.Range(-160f, 200f));
                StartCoroutine(FloatCo(keycapHolder.position, "■", c, UnityEngine.Random.Range(36, 70), off, -260f, 0.9f));
            }
        }

        // ───────────────────────── 팝업 창 ─────────────────────────

        RectTransform OpenPanel(string title, float height, bool closeButton = true, Action onDismiss = null)
        {
            ClosePanel();
            var root = UI.Rect("Panel", panelLayer);
            UI.Stretch(root);
            openPanel = root.gameObject;
            panelDismiss = onDismiss;

            var dim = UI.Img(root, new Color(0, 0, 0, 0.65f), false);
            UI.Stretch(dim.rectTransform);
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(DismissPanel);

            var shadow = UI.Img(root, new Color(0, 0, 0, 0.45f), true, 2f).rectTransform; // 창 그림자
            UI.Place(shadow, new Vector2(0.5f, 0.5f), new Vector2(0, -14), new Vector2(956, height + 16));
            shadow.GetComponent<Image>().raycastTarget = false;
            var frame = UI.Img(root, KeycapTier.Hex("#5A60A8"), true, 2f).rectTransform; // 밝은 테두리
            UI.Place(frame, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(948, height + 8));
            var win = UI.Img(root, Palette.Window, true, 2f).rectTransform;
            UI.Place(win, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(940, height));
            var head = UI.Img(win, KeycapTier.Hex("#252851"), true, 2f).rectTransform; // 제목 띠
            UI.Place(head, new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(920, 110));
            head.GetComponent<Image>().raycastTarget = false;

            var t = UI.Label(win, title, 56, Color.white);
            panelTitle = t;
            UI.Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -25), new Vector2(860, 80));
            UI.BestFit(t, 30);
            var ts = t.gameObject.AddComponent<Shadow>(); ts.effectColor = new Color(0, 0, 0, 0.5f); ts.effectDistance = new Vector2(0, -4);

            if (closeButton)
            {
                var close = UI.Btn(win, "닫기", Palette.Disabled, 44, DismissPanel);
                UI.Place(close.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(400, 110));
            }
            return win;
        }

        void ClosePanel()
        {
            if (openPanel != null) Destroy(openPanel);
            openPanel = null;
            panelDismiss = null;
            panelLocked = false;
        }

        bool panelLocked; // 창 안의 버튼으로만 닫을 수 있음

        void DismissPanel()
        {
            if (openPanel == null || AdService.IsShowing || panelLocked) return;
            if (challenge != null) return; // 챌린지 도중에는 Esc로 못 나감
            if (forging) return; // 망치 게임 도중에도
            var a = panelDismiss;
            ClosePanel();
            a?.Invoke();
        }

        RectTransform Row(RectTransform win, float top, string title, string desc, float textWidth = 540)
        {
            var row = UI.Img(win, Palette.Row).rectTransform;
            UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, top), new Vector2(860, 190));

            var t = UI.Label(row, title, 44, Color.white, TextAnchor.MiddleLeft);
            UI.Place(t.rectTransform, new Vector2(0, 0.5f), new Vector2(30, 32), new Vector2(textWidth, 60));
            var d = UI.Label(row, desc, 30, Palette.SubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            UI.Place(d.rectTransform, new Vector2(0, 0.5f), new Vector2(30, -38), new Vector2(textWidth, 80));
            UI.BestFit(d, 18);
            return row;
        }

        string OfflineCapText
        {
            get
            {
                int min = (int)Math.Round(OfflineCapSeconds / 60);
                return min % 60 == 0 ? $"{min / 60}시간" : $"{min / 60}시간 {min % 60}분";
            }
        }

        void OpenShop()
        {
            var win = OpenPanel("자동 타건기", 620);
            HeaderTabs(win, new[] { "자동 타건기", "스위치" }, 0, OpenShop, OpenSwitches);
            double auraAuto = Auras.AutoMult(data) * Auras.AllMult(data) * CapKinds.AutoMult(data) * CapKinds.AllMult(data); // 오라·키캡 보너스 포함해서 보여줘요
            bool max = data.autoLevel >= KeycapData.MaxAutoLevel;
            string desc = max ? "최고 레벨이에요!"
                : $"1초에 {NumberFormat.Rate(KeycapData.AutoIncome(data.autoLevel) * auraAuto)} TP → <color=#FFE066>{NumberFormat.Rate(KeycapData.AutoIncome(data.autoLevel + 1) * auraAuto)} TP</color>\n(꺼 둔 동안에도 최대 {OfflineCapText} 모아요)";
            var row = Row(win, -160, $"자동 타건기 Lv.{data.autoLevel} <size=32>/ {KeycapData.MaxAutoLevel}</size>", desc);
            double cost = KeycapData.AutoCost(data.autoLevel);
            string label = max ? "MAX" : NumberFormat.Fmt(cost) + " TP";
            Color color = max ? Palette.Disabled : (data.points >= cost ? Palette.Green : Palette.Disabled);
            var b = UI.Btn(row, label, color, 40, () =>
            {
                if (max || !Spend(cost)) return;
                data.autoLevel++;
                MissionAdd(MissionKind.AutoUp);
                Play(coinClip);
                OpenShop();
                RefreshHud();
            });
            UI.Place(b.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-25, 0), new Vector2(250, 130));
        }

        void OpenSwitches()
        {
            var win = OpenPanel("스위치 (타건 소리)", 1000);
            HeaderTabs(win, new[] { "자동 타건기", "스위치" }, 1, OpenShop, OpenSwitches);
            for (int i = 0; i < 3; i++)
            {
                int type = i;
                var row = Row(win, -160 - i * 220, KeycapData.SwitchNames[i], KeycapData.SwitchDescs[i], 390);

                var listen = UI.Btn(row, "듣기", Palette.Blue, 36, () => PlaySwitch(type));
                UI.Place(listen.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-290, 0), new Vector2(140, 120));

                bool owned = data.ownedSwitch[type];
                bool inUse = data.switchType == type;
                double cost = KeycapData.SwitchCosts[type];
                string label = inUse ? "사용 중" : owned ? "선택" : NumberFormat.Fmt(cost) + " TP";
                Color color = inUse ? Palette.Disabled : (owned || data.points >= cost) ? Palette.Green : Palette.Disabled;

                var act = UI.Btn(row, label, color, 38, () =>
                {
                    if (data.switchType == type) return;
                    if (!data.ownedSwitch[type])
                    {
                        if (!Spend(cost)) return;
                        data.ownedSwitch[type] = true;
                    }
                    data.switchType = type;
                    RefreshKeycap();
                    PlaySwitch(type);
                    OpenSwitches();
                    RefreshHud();
                });
                UI.Place(act.Image.rectTransform, new Vector2(1, 0.5f), new Vector2(-25, 0), new Vector2(250, 120));
            }

            // 녹음 출처 표기 (CC BY 4.0 조건)
            var credit = UI.Label(win, "타건음 녹음: Keyboard sounds from Mechvibes (https://mechvibes.com), CC BY 4.0", 24, Palette.SubText);
            UI.Place(credit.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 190), new Vector2(880, 44));
        }

        void OpenCollection()
        {
            var win = OpenPanel("키캡 도감", 1260);
            int bestTier = KeycapData.TierIndex(data.bestLevel);
            var count = UI.Label(win, $"모은 키캡 {bestTier + 1} / {KeycapData.Tiers.Length}  ·  최고 기록 +{data.bestLevel}", 36, Palette.Yellow);
            UI.Place(count.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -125), new Vector2(860, 55));

            for (int i = 0; i < KeycapData.Tiers.Length; i++)
            {
                int c = i % 4, r = i / 4;
                var cellPos = new Vector2(-330 + c * 220, -205 - r * 205);
                if (i <= bestTier && cap3d != null)
                {
                    // 진짜 키캡 사진 + 이름
                    CapPhoto(win, 0, TierFirstLevel(i), new Vector2(0.5f, 1), cellPos, new Vector2(150, 140));
                    var tn = UI.Label(win, KeycapData.Tiers[i].Name, 26, Color.white);
                    UI.Place(tn.rectTransform, new Vector2(0.5f, 1), cellPos + new Vector2(0, -142), new Vector2(205, 36));
                    UI.BestFit(tn, 14);
                    continue;
                }
                var cap = KeycapView.Create(win, 30, 22);
                UI.Place(cap.Rect, new Vector2(0.5f, 1), cellPos, new Vector2(195, 175));
                if (i <= bestTier) cap.SetTier(i);
                else cap.SetUnknown();
            }

            var stats = UI.Label(win,
                $"누른 횟수 {NumberFormat.Fmt(data.totalTaps)}번  ·  강화 {NumberFormat.Fmt(data.enhanceCount)}번  ·  부서진 키캡 {data.breakCount}개",
                30, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(stats.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 175), new Vector2(880, 50));
            UI.BestFit(stats, 18);
        }


        // ───────────────────────── 키캡 트리 ─────────────────────────
        // 위 키캡을 마스터해야 아래 키캡이 열려요. 키캡마다 단계를 따로 가지고, 바꿔 끼울 수 있어요.

        UIButton keycapBtn;
        bool keycapNew;
        int capSel = -1;

        /// <summary>판매가 (레트로·스페이스바 키캡 보너스 포함).</summary>
        double SellValue(int lv) => Math.Ceiling(KeycapData.SellPrice(lv) * CapKinds.SellMult(data));

        /// <summary>마스터·새 키캡 알림 (한 번에 하나씩).</summary>
        void CheckKeycapUnlocks()
        {
            if (data == null || data.capBest == null || toastTimer > 0.4f) return;
            for (int k = 0; k < CapKinds.TreeCount; k++)
            {
                if (data.capMasterShown[k] || !CapKinds.Mastered(data, k)) continue;
                data.capMasterShown[k] = true;
                keycapNew = true;
                Play(discoverClip);
                Toast($"<color=#FFE066>{CapKinds.FullName(k)} 마스터!</color>\n<size=30>모든 TP +{Mathf.RoundToInt(CapKinds.MasterBonus * 100)}% (영구)</size>", 3.5f);
                Save(); RefreshHud();
                return;
            }
            for (int k = 0; k < CapKinds.Count; k++)
            {
                if (data.capOpen[k] || !CapKinds.Earned(data, k)) continue;
                data.capOpen[k] = true;
                keycapNew = true;
                capSel = k;
                Play(discoverClip);
                Toast(CapKinds.IsHidden(k)
                    ? $"히든 키캡 발견! <color=#FFE066>{CapKinds.FullName(k)}</color>\n<size=30>키캡 버튼에서 끼워 보세요</size>"
                    : $"새 키캡이 열렸어요! <color=#FFE066>{CapKinds.FullName(k)}</color>\n<size=30>키캡 버튼에서 끼워 보세요</size>", 3.5f);
                Save(); RefreshHud();
                return;
            }
        }

        void SwitchKeycap(int k)
        {
            if (!data.capOpen[k] || k == data.capKind) return;
            if (enhancing || data.offerLevel > 0) { Toast("강화가 끝나면 바꿀 수 있어요"); return; }
            autoEnhanceOn = false;
            data.autoEnhanceReady = false; // 바꿔 낀 키캡은 부서진 게 아니니까 자동 강화 없음
            int old = data.capKind;
            data.capLevel[old] = data.level;
            // 윤활유·테이프·장인 게이지는 그 키캡에 붙어 있어요 (다시 끼면 그대로)
            bool left = data.lube || data.shield || data.gauge >= 1f;
            data.capLube[old] = data.lube; data.capShield[old] = data.shield; data.capGauge[old] = data.gauge;
            data.capKind = k;
            data.level = data.capLevel[k];
            data.lube = data.capLube[k]; data.shield = data.capShield[k]; data.gauge = Mathf.Clamp(data.capGauge[k], 0f, 100f);
            data.hammerBonus = 0;
            Play(coinClip);
            Toast($"{CapKinds.FullName(k)}로 바꿨어요!\n<size=30>{(left ? $"윤활유·테이프·게이지는 {CapKinds.Names[old]} 키캡에 남아 있어요" : CapKinds.Traits[k])}</size>", 2.5f);
            RefreshKeycap(); RefreshHud(); Save();
            OpenKeycapTree();
        }

        void OpenKeycapTree()
        {
            if (challenge != null) return;
            keycapNew = false;
            if (capSel < 0) capSel = data.capKind;
            var win = OpenPanel("키캡 트리", 1740);

            int mastered = CapKinds.MasteredCount(data);
            var info = UI.Label(win, $"마스터 {mastered} / {CapKinds.TreeCount}  ·  모든 TP +{Mathf.RoundToInt(CapKinds.MasterBonus * 100 * mastered)}%", 34, Palette.Yellow, TextAnchor.MiddleLeft);
            UI.Place(info.rectTransform, new Vector2(0, 1), new Vector2(45, -112), new Vector2(600, 60));
            UI.BestFit(info, 20);
            var book = UI.Btn(win, "단계 도감", Palette.Purple, 30, OpenCollection);
            UI.Place(book.Image.rectTransform, new Vector2(1, 1), new Vector2(-40, -112), new Vector2(220, 64));

            // 트리 (위 → 아래). 칸 크기 190 x 210
            Vector2[] pos =
            {
                new Vector2(0, -180),
                new Vector2(-300, -405), new Vector2(0, -405), new Vector2(300, -405),
                new Vector2(-150, -630),
                new Vector2(0, -855),
            };
            Color lineCol = KeycapTier.Hex("#5A5F9A");
            void Line(float x1, float y1, float x2, float y2)
            {
                var l = UI.Img(win, lineCol, false).rectTransform;
                UI.Place(l, new Vector2(0.5f, 1), new Vector2(Mathf.Min(x1, x2) - 3, Mathf.Max(y1, y2) + 3), new Vector2(Mathf.Abs(x2 - x1) + 6, Mathf.Abs(y2 - y1) + 6));
                l.pivot = new Vector2(0, 1);
                l.anchoredPosition = new Vector2(Mathf.Min(x1, x2) - 3, Mathf.Max(y1, y2) + 3);
                l.GetComponent<Image>().raycastTarget = false;
            }
            // 연결선: 칸 아래(-210) → 가운데 높이 → 다음 칸 위
            Line(0, -390, 0, -397); Line(-300, -397, 300, -397); Line(-300, -397, -300, -405); Line(0, -397, 0, -405); Line(300, -397, 300, -405);
            Line(-300, -615, -300, -622); Line(0, -615, 0, -622); Line(-300, -622, 0, -622); Line(-150, -622, -150, -630);
            Line(-150, -840, -150, -847); Line(300, -615, 300, -847); Line(-150, -847, 300, -847); Line(0, -847, 0, -855);
            for (int k = 0; k < CapKinds.TreeCount; k++) CapTile(win, k, pos[k], new Vector2(190, 210));

            // 히든 키캡
            var hid = UI.Label(win, "히든 키캡", 32, Palette.SubText, TextAnchor.MiddleLeft);
            UI.Place(hid.rectTransform, new Vector2(0.5f, 1), new Vector2(-440, -1080), new Vector2(300, 46));
            hid.rectTransform.pivot = new Vector2(0, 0.5f);
            hid.rectTransform.anchoredPosition = new Vector2(-440, -1080);
            for (int i = 0; i < CapKinds.Count - CapKinds.TreeCount; i++)
                CapTile(win, CapKinds.TreeCount + i, new Vector2(-370 + i * 148, -1105), new Vector2(136, 150));

            BuildCapDetail(win);
        }

        void CapTile(RectTransform win, int k, Vector2 pos, Vector2 size)
        {
            bool open = data.capOpen[k], hidden = CapKinds.IsHidden(k), small = size.x < 150;
            bool mastered = CapKinds.Mastered(data, k), on = k == data.capKind, sel = k == capSel;
            Color bg = sel ? KeycapTier.Hex("#6A4FB0") : open ? Palette.Row : Palette.Socket;
            var tile = UI.Btn(win, "", bg, 24, () => { capSel = k; OpenKeycapTree(); });
            UI.Place(tile.Image.rectTransform, new Vector2(0.5f, 1), pos, size);
            if (sel) UI.AddOutline(tile.Image, 4f);
            if (mastered)
            {
                var ol = tile.Image.gameObject.AddComponent<Outline>();
                ol.effectColor = Palette.Yellow; ol.effectDistance = new Vector2(4, -4);
            }
            float icon = small ? 76 : 120; // 작은 칸(히든)은 사진을 줄여서 이름과 단계 글자가 안 겹치게
            if ((open || !hidden) && cap3d != null)
            {
                // 진짜 키캡 사진: 열린 키캡은 지금 단계 모습, 잠긴 키캡은 +0 그림자
                int shotLv = !open ? 0 : k == data.capKind ? data.level : data.capLevel[k];
                var ph = CapPhoto(tile.Image.transform, k, shotLv, new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(icon, icon));
                if (!open) ph.color = new Color(0.22f, 0.22f, 0.28f, 1f);
            }
            else if (open || !hidden)
            {
                var ic = IconImage(tile.Image.transform, CapKinds.IconName(k));
                UI.Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(icon, icon));
                if (!open) ic.color = new Color(0.25f, 0.25f, 0.3f, 1f); // 잠긴 트리 키캡은 그림자만
            }
            else
            {
                var q = UI.Label(tile.Image.transform, "?", 64, Palette.SubText);
                UI.Place(q.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(icon, icon));
            }
            string name = open || !hidden ? CapKinds.Names[k] : "";
            var nm = UI.Label(tile.Image.transform, name, small ? 22 : 28, Color.white);
            UI.Place(nm.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -icon - 10), new Vector2(size.x - 10, small ? 28 : 34));
            UI.BestFit(nm, 14);
            string st = !open ? "잠김" : on ? "<color=#5FE0A0>사용 중</color>"
                : hidden ? $"+{data.capBest[k]}" : mastered ? "<color=#FFE066>마스터!</color>" : $"+{data.capBest[k]} / +{CapKinds.MasterLevel[k]}";
            if (open && on && !hidden && !mastered) st = $"<color=#5FE0A0>사용 중</color> +{data.capBest[k]}/{CapKinds.MasterLevel[k]}";
            var sl = UI.Label(tile.Image.transform, st, small ? 20 : 24, Palette.SubText);
            UI.Place(sl.rectTransform, new Vector2(0.5f, 0), new Vector2(0, small ? 8 : 6), new Vector2(size.x - 8, small ? 26 : 32));
            UI.BestFit(sl, 12);
        }

        void BuildCapDetail(RectTransform win)
        {
            int k = Mathf.Clamp(capSel, 0, CapKinds.Count - 1);
            bool open = data.capOpen[k], hidden = CapKinds.IsHidden(k);
            var box = UI.Img(win, Palette.Plate).rectTransform;
            UI.Place(box, new Vector2(0.5f, 1), new Vector2(0, -1272), new Vector2(880, 270));

            string title = open || !hidden ? CapKinds.FullName(k) : "??? 히든 키캡";
            var t = UI.Label(box, title, 38, Palette.Yellow, TextAnchor.MiddleLeft);
            UI.Place(t.rectTransform, new Vector2(0, 1), new Vector2(30, -14), new Vector2(560, 52));
            t.rectTransform.pivot = new Vector2(0, 1); t.rectTransform.anchoredPosition = new Vector2(30, -14);

            string body;
            if (open)
            {
                body = $"특징: {CapKinds.Traits[k]}\n";
                body += hidden ? $"최고 +{data.capBest[k]}"
                    : CapKinds.Mastered(data, k) ? $"<color=#FFE066>마스터 완료</color> (최고 +{data.capBest[k]})  ·  모든 TP +5%"
                    : $"마스터: +{CapKinds.MasterLevel[k]} 도착 (지금 최고 +{data.capBest[k]})  →  모든 TP +5%";
            }
            else if (hidden)
            {
                var (now, goal) = CapKinds.Progress(data, k);
                body = $"조건: {CapKinds.Condition(k)}  ({NumberFormat.Fmt(Math.Min(now, goal))} / {NumberFormat.Fmt(goal)})\n특징: ???";
            }
            else body = $"여는 조건: {CapKinds.Condition(k)}\n특징: {CapKinds.Traits[k]}";
            var b = UI.Label(box, body, 30, Color.white, TextAnchor.UpperLeft, FontStyle.Normal);
            UI.Place(b.rectTransform, new Vector2(0, 1), new Vector2(30, -74), new Vector2(820, 100));
            b.rectTransform.pivot = new Vector2(0, 1); b.rectTransform.anchoredPosition = new Vector2(30, -74);
            UI.BestFit(b, 18);

            UIButton btn;
            if (!open) btn = UI.Btn(box, "잠겨 있어요", Palette.Disabled, 36, () => Toast(hidden ? "조건을 깨면 나타나요!" : "위 키캡을 먼저 마스터하세요!"));
            else if (k == data.capKind) btn = UI.Btn(box, "사용 중", Palette.Disabled, 36, () => Toast("지금 끼고 있는 키캡이에요"));
            else btn = UI.Btn(box, $"이 키캡 끼기  <size=26>(+{data.capLevel[k]})</size>", Palette.Green, 36, () => SwitchKeycap(k));
            UI.Place(btn.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(520, 84));
        }

        // ───────────────────────── 7일 출석 선물 ─────────────────────────
        // 하루 1번, 광고 없이 받아요 (받은 뒤 광고 보면 한 번 더). 빠진 날이 있어도 끊기지 않고 이어져요.

        UIButton attendBtn;
        bool attendAutoShown;

        bool AttendReady => Today != data.attendDay;

        /// <summary>이번 바퀴(7일)에서 이미 받은 칸 수.</summary>
        int AttendDone => Today == data.attendDay ? Math.Max(0, data.attendCount - 1) % KeycapData.AttendDays + 1 : data.attendCount % KeycapData.AttendDays;

        void RefreshAttendBtn()
        {
            if (attendBtn.Image == null) return;
            bool ready = AttendReady;
            attendBtn.Label.text = ready ? "출석\n<size=22><color=#FFE066>선물!</color></size>" : "출석\n<size=22>받음</size>";
            attendBtn.Image.color = ready ? KeycapTier.Hex("#D8404E") : Palette.Plate;
            attendBtn.Image.rectTransform.localScale = ready ? Vector3.one * (1f + 0.05f * Mathf.Sin(Time.unscaledTime * 5f)) : Vector3.one;
        }

        void OpenAttendance()
        {
            if (challenge != null) return;
            var win = OpenPanel("출석 선물", 1150);
            var sub = UI.Label(win, "하루에 한 번 받아요! 빠진 날이 있어도 이어서 받아요", 30, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -122), new Vector2(860, 50));
            UI.BestFit(sub, 18);

            int done = AttendDone;
            bool ready = AttendReady;
            int today = ready ? done : done - 1; // 오늘 받을(받은) 칸
            for (int i = 0; i < KeycapData.AttendDays; i++)
            {
                bool got = i < done;
                bool isToday = i == today;
                int c = i < 4 ? i : i - 4, row = i < 4 ? 0 : 1;
                float x = row == 0 ? -321 + c * 214 : -214 + c * 214;
                var tile = UI.Img(win, isToday ? KeycapTier.Hex("#6A4FB0") : Palette.Row).rectTransform;
                UI.Place(tile, new Vector2(0.5f, 1), new Vector2(x, -195 - row * 300), new Vector2(200, 280));
                if (isToday) UI.AddOutline(tile.GetComponent<Image>(), 4f);
                var dayT = UI.Label(tile, i == 6 ? "7일 큰 선물" : $"{i + 1}일", 28, i == 6 ? Palette.Yellow : Color.white);
                UI.Place(dayT.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(190, 40));
                UI.BestFit(dayT, 18);
                var ic = IconImage(tile, KeycapData.AttendIcons[i]);
                UI.Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -52), new Vector2(110, 110));
                var lab = UI.Label(tile, KeycapData.AttendLabel(i, data), 24, Palette.Yellow);
                UI.Place(lab.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(190, 96));
                UI.BestFit(lab, 16);
                if (got)
                {
                    var dim = UI.Img(tile, new Color(0, 0, 0, 0.55f)).rectTransform;
                    UI.Stretch(dim);
                    dim.GetComponent<Image>().raycastTarget = false;
                    var ok = UI.Label(dim, "받음", 40, KeycapTier.Hex("#5FE0A0"));
                    UI.Stretch(ok.rectTransform);
                    UI.AddOutline(ok);
                }
            }

            bool adUsed = Today == data.attendAdDay;
            var btn = ready
                ? UI.Btn(win, "선물 받기!", Palette.Green, 52, ClaimAttendance)
                : !adUsed
                    ? UI.Btn(win, AdText("광고 보고 한 번 더 받기!"), Palette.Orange, 44, ClaimAttendanceAgain)
                    : UI.Btn(win, "내일 또 만나요!", Palette.Disabled, 44, () => Toast("오늘 선물은 다 받았어요! 내일 또 와요"));
            UI.Place(btn.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 175), new Vector2(560, 130));
        }

        void ClaimAttendance()
        {
            if (!AttendReady) return;
            int day = data.attendCount % KeycapData.AttendDays;
            string msg = GiveAttendReward(day);
            data.attendDay = Today;
            data.attendCount++;
            Toast(day == 6 ? $"7일 큰 선물!\n{msg}\n<size=28>내일부터 다시 1일째예요</size>" : $"{day + 1}일째 출석 선물!\n{msg}", 3f);
            Save();
            RefreshHud();
            OpenAttendance();
        }

        /// <summary>오늘 받은 출석 선물을 광고 보고 한 번 더 (하루 1번).</summary>
        void ClaimAttendanceAgain()
        {
            if (AttendReady || Today == data.attendAdDay) return;
            AdService.ShowRewarded(this, panelLayer, () =>
            {
                if (Today == data.attendAdDay) return;
                int day = Math.Max(0, data.attendCount - 1) % KeycapData.AttendDays;
                string msg = GiveAttendReward(day);
                data.attendAdDay = Today;
                Toast($"출석 선물 한 번 더!\n{msg}", 3f);
                Save();
                RefreshHud();
                OpenAttendance();
            });
        }

        /// <summary>그날 선물을 주고 받은 내용을 글로 돌려줘요. 이미 가진 도구는 그 값만큼 TP로.</summary>
        string GiveAttendReward(int day)
        {
            double tp = KeycapData.AttendTP(day, data);
            string got = "";
            if (day == 1 || day == 5)
            {
                if (data.lube) tp += KeycapData.LubeCost(data.level);
                else { data.lube = true; got = "윤활유"; }
            }
            if (day == 3) { data.hammerTickets++; got = "장인의 망치 1개 (+15부터 강화할 때 써요)"; }
            if (day == 6)
            {
                if (data.shield) tp += KeycapData.TapeCost(data.level);
                else { data.shield = true; got = "보호 테이프"; }
            }
            data.points += tp;
            Play(discoverClip);
            string msg = tp > 0 ? $"+{NumberFormat.Fmt(tp)} TP" : "";
            if (got != "") msg += (msg != "" ? " + " : "") + got;
            return msg;
        }

        // ───────────────────────── 처음 하는 친구 안내 ─────────────────────────
        // 화살표 + 말풍선으로 하나씩 알려줘요 (화면을 막지 않음, 누르기는 그대로 돼요).
        //  0 키캡 누르기 → 1 강화하기 → 3 자동 타건기 → 4 판매하기 → 5 오라 → 99 끝

        RectTransform tutRoot, tutArrow, tutBubble;
        Text tutText;
        UIButton autoBtn;
        float tutInfoTime; // 보여주기만 하는 단계는 몇 초 뒤 저절로 넘어가요
        const int TutorialDone = 99;

        void BuildTutorial(RectTransform root)
        {
            tutRoot = UI.Rect("Tutorial", root);
            UI.Stretch(tutRoot);
            var cg = tutRoot.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            tutBubble = UI.Img(tutRoot, new Color(0.06f, 0.07f, 0.16f, 0.95f), true, 1.5f).rectTransform;
            tutBubble.sizeDelta = new Vector2(820, 130);
            var line = tutBubble.gameObject.AddComponent<Outline>();
            line.effectColor = Palette.Yellow;
            line.effectDistance = new Vector2(3, -3);
            tutText = UI.Label(tutBubble, "", 36, Color.white);
            UI.Stretch(tutText.rectTransform);
            tutText.rectTransform.offsetMin = new Vector2(20, 8);
            tutText.rectTransform.offsetMax = new Vector2(-20, -8);
            UI.BestFit(tutText, 20);

            tutArrow = IconImage(tutRoot, "tut_arrow").rectTransform;
            tutArrow.sizeDelta = new Vector2(110, 110);
            tutRoot.gameObject.SetActive(false);
        }

        void SetTutorialStep(int step)
        {
            data.tutorialStep = step;
            tutInfoTime = 0;
            Save();
        }

        void UpdateTutorial(float dt)
        {
            if (tutRoot == null) return;
            RectTransform target = null;
            string msg = null;
            bool infoOnly = false;
            int owned = 0;
            foreach (int l in data.auraLevel) if (l > 0) owned++;

            switch (data.tutorialStep)
            {
                case 0:
                    if (data.totalTaps >= 15) { SetTutorialStep(1); return; }
                    target = keycapHolder; msg = "키캡을 콕콕 눌러서 TP를 모아요!";
                    break;
                case 1:
                    if (data.enhanceCount >= 1) { SetTutorialStep(2); return; }
                    if (data.points >= KeycapData.EnhanceCost(data.level))
                    { target = enhanceBtn.Image.rectTransform; msg = "TP가 모였어요! <color=#FFE066>강화하기</color>를 눌러 보세요\n단계가 오를수록 키캡이 멋져져요"; }
                    break;
                case 2: // (예전 "다음 목표" 안내 — 지금은 없음)
                    SetTutorialStep(3); return;
                case 3:
                    if (data.autoLevel >= 1) { SetTutorialStep(4); return; }
                    if (data.points >= KeycapData.AutoCost(0))
                    { target = autoBtn.Image.rectTransform; msg = "<color=#FFE066>자동 타건기</color>를 사면\n가만히 있어도 TP가 모여요!"; }
                    break;
                case 4:
                    if (data.level >= 6)
                    { target = sellBtn.Image.rectTransform; infoOnly = true; msg = "높은 키캡은 <color=#FFE066>판매</color>하면 TP를 많이 받아요!\n<size=28>(팔면 +0부터 다시 시작해요)</size>"; }
                    break;
                case 5:
                    if (owned >= 2)
                    { target = auraBtn.Image.rectTransform; msg = "새 오라를 얻었어요!\n<color=#FFE066>꾸미기</color> 버튼에서 모으고 키울 수 있어요"; }
                    break;
            }

            bool busy = openPanel != null || enhancing || challenge != null;
            bool show = target != null && !busy;
            if (tutRoot.gameObject.activeSelf != show) tutRoot.gameObject.SetActive(show);
            if (!show) return;

            if (infoOnly)
            {
                tutInfoTime += dt;
                if (tutInfoTime > 7f) { SetTutorialStep(data.tutorialStep + 1); return; }
            }

            tutText.text = msg;
            // 목표 위쪽 가운데를 가리켜요. 목표가 화면 위쪽이면 아래에서 위로 가리켜요.
            Vector3 lp = tutRoot.InverseTransformPoint(target.TransformPoint(target.rect.center));
            float halfH = target.rect.height * 0.5f;
            bool fromBelow = lp.y > 300f;
            float bounce = 14f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f));
            float dir = fromBelow ? -1f : 1f;
            float edge = target == keycapHolder ? 40f : halfH; // 키캡은 카드 가운데쯤을 가리킴
            // 위쪽 "다음 목표"를 가리킬 땐 키캡 이름을 가리지 않게 오른쪽 끝에서 가리켜요
            float ax = fromBelow ? lp.x + target.rect.width * 0.5f - 90f : lp.x;
            tutArrow.localPosition = new Vector3(ax, lp.y + dir * (edge + 60f + bounce), 0);
            tutArrow.localRotation = Quaternion.Euler(0, 0, fromBelow ? 180f : 0f);
            float bx = Mathf.Clamp(lp.x, -120f, 120f);
            tutBubble.localPosition = new Vector3(bx, lp.y + dir * (edge + 190f), 0);
        }

        // ───────────────────────── 오라 ─────────────────────────
        // 목표를 깨면 받고(뽑기 없음), TP로 Lv.10까지 키워요.
        // 효과는 가지고만 있어도 모두 들어오고, "모양 보기"는 키캡 주위에 보일 오라만 골라요.

        int auraSel;
        bool auraNew;     // 새 오라를 받았는데 아직 오라 창을 안 열어 봄 → 버튼에 NEW!
        UIButton auraBtn;

        void CheckAuraUnlocks()
        {
            if (data == null || data.auraLevel == null) return;
            for (int i = 0; i < Auras.Count; i++)
            {
                if (data.auraLevel[i] > 0 || !Auras.Earned(i, data)) continue;
                data.auraLevel[i] = 1;
                auraNew = true;
                auraSel = i;
                Play(discoverClip);
                Toast($"새 오라를 얻었어요! <color=#FFE066>{Auras.Names[i]}</color>\n<size=30>{Auras.EffectText(i, Auras.Value(data, (AuraId)i))}</size>", 3.5f);
                Save();
                RefreshHud();
                return; // 한 번에 하나씩 알려 줘요
            }
        }

        /// <summary>오라 효과 크기 (무지개 금빛 보너스 포함)를 아무 레벨로 계산.</summary>
        float AuraValueAt(int a, int level)
        {
            float v = Auras.Raw(a, level);
            if (a != (int)AuraId.Rainbow) v *= 1f + Auras.Raw((int)AuraId.Rainbow, data.auraLevel[(int)AuraId.Rainbow]) / 100f;
            return v;
        }

        void OpenAuras()
        {
            auraNew = false;
            if (data.tutorialStep == 5) SetTutorialStep(TutorialDone);
            auraSel = Mathf.Clamp(auraSel, 0, Auras.Count - 1);
            var win = OpenPanel("오라", 1430);
            HeaderTabs(win, new[] { "오라", "키캡 친구" }, 0, OpenAuras, OpenFriends);

            int owned = 0;
            foreach (int l in data.auraLevel) if (l > 0) owned++;
            var info = UI.Label(win, $"모은 오라 {owned} / {Auras.Count}", 40, Palette.Yellow, TextAnchor.MiddleLeft);
            UI.Place(info.rectTransform, new Vector2(0, 1), new Vector2(45, -116), new Vector2(560, 68));
            UI.BestFit(info, 20);
            var all = UI.Btn(win, "보유 효과 모아보기", KeycapTier.Hex("#C04FD8"), 28, OpenAuraSummary);
            UI.Place(all.Image.rectTransform, new Vector2(1, 1), new Vector2(-40, -116), new Vector2(280, 68));

            // 오라 11개 (4칸 x 3줄)
            for (int i = 0; i < Auras.Count; i++)
            {
                int a = i, lv = data.auraLevel[i];
                bool sel = i == auraSel;
                var tile = UI.Btn(win, "", sel ? KeycapTier.Hex("#6A4FB0") : Palette.Row, 20, () => { auraSel = a; OpenAuras(); });
                UI.Place(tile.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(-318 + (i % 4) * 212, -190 - (i / 4) * 182), new Vector2(200, 170));
                if (sel) UI.AddOutline(tile.Image, 4f);

                var ic = IconImage(tile.Image.transform, Auras.IconName(i));
                UI.Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(84, 84));
                if (lv <= 0) ic.color = new Color(0, 0, 0, 0.75f); // 아직 없으면 그림자만

                var name = UI.Label(tile.Image.transform, lv > 0 ? Auras.Names[i] : "???", 24, lv > 0 ? Color.white : Palette.SubText);
                UI.Place(name.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 42), new Vector2(190, 32));
                UI.BestFit(name, 16);
                var lvT = UI.Label(tile.Image.transform, lv > 0 ? $"Lv.{lv}" : "잠김", 22, lv >= Auras.MaxLevel ? Palette.Yellow : Palette.SubText);
                UI.Place(lvT.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(190, 28));

                if (data.auraShown == i)
                {
                    var tag = UI.Img(tile.Image.transform, Palette.Green, true, 0.6f);
                    UI.Place(tag.rectTransform, new Vector2(1, 1), new Vector2(-6, -6), new Vector2(72, 30));
                    var tt = UI.Label(tag.transform, "보는 중", 17, Color.white);
                    UI.Stretch(tt.rectTransform);
                }
            }

            BuildAuraDetail(win, auraSel);
        }

        void BuildAuraDetail(RectTransform win, int a)
        {
            int lv = data.auraLevel[a];
            bool has = lv > 0, max = lv >= Auras.MaxLevel;

            var box = UI.Img(win, Palette.Row).rectTransform;
            UI.Place(box, new Vector2(0.5f, 1), new Vector2(0, -745), new Vector2(860, 430));

            var ic = IconImage(box, Auras.IconName(a));
            UI.Place(ic.rectTransform, new Vector2(0, 1), new Vector2(25, -25), new Vector2(150, 150));
            if (!has) ic.color = new Color(0, 0, 0, 0.75f);

            var title = UI.Label(box, has ? $"{Auras.Names[a]}  <color=#FFE066>Lv.{lv}</color><size=30> / {Auras.MaxLevel}</size>" : $"{Auras.Names[a]}  <size=30><color=#B8BEE8>(아직 없어요)</color></size>",
                42, Color.white, TextAnchor.MiddleLeft);
            UI.Place(title.rectTransform, new Vector2(0, 1), new Vector2(190, -25), new Vector2(640, 60));
            UI.BestFit(title, 26);

            string body;
            if (has)
            {
                body = $"지금: <color=#FFE066>{Auras.EffectText(a, AuraValueAt(a, lv))}</color>";
                body += max ? "\n<color=#5FE0A0>최고 레벨이에요!</color>" : $"\n다음 Lv: {Auras.EffectText(a, AuraValueAt(a, lv + 1))}";
            }
            else
            {
                var (now, goal) = Auras.Progress(a, data);
                body = $"받는 방법: <color=#FFE066>{Auras.Conditions[a]}</color>\n진행: {NumberFormat.Fmt(Math.Min(now, goal))} / {NumberFormat.Fmt(goal)}";
                body += $"\n받으면: {Auras.EffectText(a, AuraValueAt(a, 1))}";
            }
            var b = UI.Label(box, body, 30, Color.white, TextAnchor.UpperLeft, FontStyle.Normal);
            UI.Place(b.rectTransform, new Vector2(0, 1), new Vector2(190, -95), new Vector2(640, 160));
            UI.BestFit(b, 18);

            if (!has)
            {
                var (now, goal) = Auras.Progress(a, data);
                var bar = UI.Img(box, Palette.Socket, true, 1f).rectTransform;
                UI.Place(bar, new Vector2(0.5f, 0), new Vector2(0, 50), new Vector2(800, 40));
                var fill = UI.Img(bar, Auras.ColorOf(a), true, 1f).rectTransform;
                UI.Anchors(fill, 0, 0, (float)Math.Min(1.0, goal > 0 ? now / goal : 0), 1);
                fill.offsetMin = fill.offsetMax = Vector2.zero;
                return;
            }

            // 레벨업 (TP)
            double cost = Auras.LevelUpCost(lv);
            var up = UI.Btn(box, max ? "최고 레벨" : $"레벨업\n<size=28>{NumberFormat.Fmt(cost)} TP</size>",
                max ? Palette.Disabled : data.points >= cost ? Palette.Green : Palette.Disabled, 38, () => LevelUpAura(a));
            UI.Place(up.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-215, 30), new Vector2(400, 125));

            // 모양 보기 (효과와 상관없이 키캡 주위에 보일 오라만 골라요)
            bool shown = data.auraShown == a;
            var look = UI.Btn(box, shown ? "모양 끄기" : "이 모양 보기", shown ? Palette.Disabled : KeycapTier.Hex("#C04FD8"), 38, () =>
            {
                data.auraShown = shown ? -1 : a;
                RefreshKeycap();
                Save();
                OpenAuras();
            });
            UI.Place(look.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(215, 30), new Vector2(400, 125));
        }

        /// <summary>가지고 있는 오라 효과를 한 화면에 모아서 보여줘요 (무지개 금빛 보너스 포함한 실제 숫자).</summary>
        void OpenAuraSummary()
        {
            var ownedList = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Auras.Count; i++) if (data.auraLevel[i] > 0) ownedList.Add(i);

            const float top = -125, step = 88, rowH = 80;
            float height = -top + ownedList.Count * step + 90 + 170;
            var win = OpenPanel("보유 효과 모아보기", Mathf.Max(700, height), false, OpenAuras);

            for (int r = 0; r < ownedList.Count; r++)
            {
                int a = ownedList[r], lv = data.auraLevel[a];
                var row = UI.Img(win, Palette.Row).rectTransform;
                UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, top - r * step), new Vector2(860, rowH));
                var ic = IconImage(row, Auras.IconName(a));
                UI.Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(66, 66));
                var name = UI.Label(row, $"{Auras.Names[a]} <color=#FFE066>Lv.{lv}</color>", 28, Color.white, TextAnchor.MiddleLeft);
                UI.Place(name.rectTransform, new Vector2(0, 0.5f), new Vector2(86, 0), new Vector2(270, 70));
                UI.BestFit(name, 18);
                var eff = UI.Label(row, Auras.EffectText(a, Auras.Value(data, (AuraId)a)), 27, Palette.Yellow, TextAnchor.MiddleLeft, FontStyle.Normal);
                UI.Place(eff.rectTransform, new Vector2(0, 0.5f), new Vector2(360, 0), new Vector2(485, 70));
                UI.BestFit(eff, 16);
            }

            int locked = Auras.Count - ownedList.Count;
            string foot = locked > 0 ? $"아직 없는 오라 {locked}개 · 오라 창에서 받는 방법을 볼 수 있어요" : "오라를 전부 모았어요! 대단해요!";
            if (data.auraLevel[(int)AuraId.Rainbow] > 0) foot = "무지개 금빛 보너스가 이미 들어간 숫자예요\n" + foot;
            var f = UI.Label(win, foot, 26, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(f.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 165), new Vector2(860, 80));
            UI.BestFit(f, 16);

            var back = UI.Btn(win, "오라로 돌아가기", Palette.Blue, 40, OpenAuras);
            UI.Place(back.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(460, 110));
        }

        void LevelUpAura(int a)
        {
            int lv = data.auraLevel[a];
            if (lv <= 0) return;
            if (lv >= Auras.MaxLevel) { Toast("최고 레벨이에요!"); return; }
            if (!Spend(Auras.LevelUpCost(lv))) return;
            data.auraLevel[a] = lv + 1;
            Play(successClip);
            Toast($"{Auras.Names[a]} Lv.{lv + 1}!\n<size=30>{Auras.EffectText(a, AuraValueAt(a, lv + 1))}</size>");
            if (data.auraShown == a || a == (int)AuraId.Rainbow) RefreshKeycap();
            Save();
            RefreshHud();
            OpenAuras();
        }

        // ───────────────────────── 타건 챌린지 ─────────────────────────

        /// <summary>오늘 (0001-01-01부터 며칠째). 시계를 뒤로 돌려도 날짜는 거꾸로 가지 않아요.</summary>
        int Today { get { UpdateDay(); return data.lastDay; } }

        /// <summary>
        /// 시계를 앞뒤로 돌려 하루 선물을 또 받거나 오버클럭을 며칠씩 켜 두지 못하게.
        /// 폰 시계가 잠깐 잘못됐던 친구가 오래 갇히지 않게, 아무리 앞서도 7일까지만 기다리면 돼요.
        /// </summary>
        void UpdateDay()
        {
            int real = (int)(DateTime.Now.Date.Ticks / TimeSpan.TicksPerDay);
            if (real == data.lastDay) return;
            if (real > data.lastDay) { data.lastDay = real; return; }
            int max = real + 7;
            if (data.lastDay <= max) return;
            data.lastDay = max;
            data.attendDay = Math.Min(data.attendDay, max);
            data.attendAdDay = Math.Min(data.attendAdDay, max);
            data.adToolDay = Math.Min(data.adToolDay, max);
            data.challengeDay = Math.Min(data.challengeDay, max);
            data.missionDay = Math.Min(data.missionDay, max);
        }

        /// <summary>끝나는 시각이 말이 안 되게 멀면 (시계를 돌렸으면) 원래 길이로 줄여요.</summary>
        void ClampTimers()
        {
            long now = DateTime.UtcNow.Ticks;
            data.overclockUntil = Math.Min(data.overclockUntil, now + TimeSpan.TicksPerSecond * KeycapData.OverclockSeconds);
            for (int p = 0; p < KeycapData.PackCount; p++)
                data.packReady[p] = Math.Min(data.packReady[p], now + (p == KeycapData.DailyPack ? TimeSpan.TicksPerDay : TimeSpan.TicksPerSecond * KeycapData.PackCooldownSeconds[p]));
        }

        void ResetChallengeDay()
        {
            if (Today == data.challengeDay) return;
            data.challengeDay = Today;
            data.challengePlays = 0;
            data.challengeAdUsed = false;
        }

        int ChallengeLeft => Mathf.Max(0, KeycapData.ChallengeFreePerDay + (data.challengeAdUsed ? 1 : 0) - data.challengePlays);

        static string MedalColor(int medal) => medal == 3 ? "#FFE066" : medal == 2 ? "#DDE3F5" : medal == 1 ? "#E0A070" : "#B8BEE8";

        void OpenChallenge()
        {
            ResetChallengeDay();
            var win = OpenPanel("타건 챌린지", 1240);

            var rule = UI.Label(win,
                "30초 동안 <color=#FFE066>불이 들어온 키캡</color>을 빨리 눌러요!\n콤보가 쌓이면 점수가 더 많이 올라가고,\n틀리면 콤보가 끊겨요.",
                38, Color.white);
            UI.Place(rule.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -130), new Vector2(860, 170));

            for (int m = 1; m <= 3; m++)
            {
                var row = UI.Img(win, Palette.Row).rectTransform;
                UI.Place(row, new Vector2(0.5f, 1), new Vector2(0, -330 - (m - 1) * 125), new Vector2(860, 110));
                var name = UI.Label(row, $"<color={MedalColor(m)}>{KeycapData.MedalNames[m]}</color>  {KeycapData.MedalScores[m]}점 이상", 38, Color.white, TextAnchor.MiddleLeft);
                UI.Place(name.rectTransform, new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(460, 90));
                string reward = $"{NumberFormat.Fmt(ChallengeReward(KeycapData.MedalScores[m]))} TP~";
                if (m == 3) reward += "\n<size=28>+ 보호 테이프</size>";
                var r = UI.Label(row, reward, 36, Palette.Yellow, TextAnchor.MiddleRight);
                UI.Place(r.rectTransform, new Vector2(1, 0.5f), new Vector2(-30, 0), new Vector2(360, 100));
            }

            int left = ChallengeLeft;
            var info = UI.Label(win,
                $"내 최고 점수 {data.challengeBest}점  ·  오늘 남은 도전 {left}번\n<size=28>보상은 최고 기록 키캡이 높을수록 커져요</size>",
                34, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(info.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -720), new Vector2(860, 110));

            UIButton go;
            if (left > 0) go = UI.Btn(win, "시작!", Palette.Green, 56, StartChallenge);
            else if (!data.challengeAdUsed)
                go = UI.Btn(win, AdText("광고 보고 1번 더!"), Palette.Orange, 48, () =>
                    AdService.ShowRewarded(this, panelLayer, () => { data.challengeAdUsed = true; StartChallenge(); }));
            else go = UI.Btn(win, "내일 다시 도전할 수 있어요", Palette.Disabled, 40, () => Fail("오늘 도전을 다 했어요! 내일 또 만나요"));
            UI.Place(go.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 180), new Vector2(700, 150));
        }

        void StartChallenge()
        {
            ResetChallengeDay();
            if (ChallengeLeft <= 0) { OpenChallenge(); return; }
            data.challengePlays++;
            Save();
            ClosePanel();
            challenge = TapChallenge.Create(panelLayer,
                pitch => { sfx.pitch = pitch; sfx.PlayOneShot(RandomSwitchClip(data.switchType)); },
                () => Play(errorClip),
                () => Play(tickClip),
                OnChallengeFinished);
            openPanel = challenge.gameObject; // 챌린지 중에는 본 게임 키보드 입력 막기
            RefreshHud();
        }

        /// <summary>챌린지 보상 (물결 오라 + 황금 왕관 오라 보너스 포함).</summary>
        double ChallengeReward(int score) =>
            Math.Ceiling(KeycapData.ChallengeReward(score, data.bestLevel) * Auras.ChallengeMult(data) * Auras.AllMult(data) * CapKinds.ChallengeMult(data) * CapKinds.AllMult(data));

        void OnChallengeFinished(int score)
        {
            challenge = null;
            int medal = KeycapData.Medal(score);
            if (medal >= 2) MissionAdd(MissionKind.Silver);
            if (medal >= 3) MissionAdd(MissionKind.Gold);
            double reward = ChallengeReward(score);
            bool record = score > data.challengeBest;
            if (record) data.challengeBest = score;
            bool shieldGot = medal == 3 && !data.shield;
            if (shieldGot) data.shield = true;
            data.points += reward;
            Save();
            Play(medal > 0 ? discoverClip : coinClip);

            var win = OpenPanel(record && score > 0 ? "새 기록!" : "챌린지 끝!", 1000, false); // 챌린지 화면도 같이 닫힘
            var s = UI.Label(win, $"{score}점", 150, Color.white);
            UI.Place(s.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -130), new Vector2(860, 190));
            UI.AddOutline(s, 5);
            string medalLine = medal > 0
                ? $"<color={MedalColor(medal)}>{KeycapData.MedalNames[medal]}</color> 획득!"
                : $"동메달까지 {KeycapData.MedalScores[1] - score}점! 다음엔 할 수 있어요";
            var m = UI.Label(win, medalLine, 48, Color.white);
            UI.Place(m.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -330), new Vector2(860, 80));
            UI.BestFit(m, 24);
            string rewardLine = $"<color=#FFE066>+{NumberFormat.Fmt(reward)} TP</color>";
            if (shieldGot) rewardLine += "\n<color=#C9A8FF>+ 보호 테이프</color>";
            var r = UI.Label(win, rewardLine, 50, Color.white);
            UI.Place(r.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -430), new Vector2(860, 160));

            int left = ChallengeLeft;
            var again = left > 0
                ? UI.Btn(win, $"다시 하기\n<size=32>오늘 {left}번 남음</size>", Palette.Green, 44, StartChallenge)
                : !data.challengeAdUsed
                    ? UI.Btn(win, AdText("광고 보고\n1번 더!"), Palette.Orange, 44, () =>
                        AdService.ShowRewarded(this, panelLayer, () => { data.challengeAdUsed = true; StartChallenge(); }))
                    : UI.Btn(win, "내일 또 만나요", Palette.Disabled, 44, ClosePanel);
            UI.Place(again.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-215, 60), new Vector2(400, 150));
            var ok = UI.Btn(win, "확인", Palette.Blue, 48, ClosePanel);
            UI.Place(ok.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(215, 60), new Vector2(400, 150));
            RefreshHud();
        }

        void ShowSellConfirm()
        {
            double price = SellValue(data.level);
            var win = OpenPanel("정말 팔까요?", 640, false);
            var msg = UI.Label(win, $"{KeycapData.FullName(data.level)}을(를)\n<color=#FFE066>{NumberFormat.Fmt(price)} TP</color>에 팔아요.\n팔면 +0 키캡부터 다시 시작해요.", 42, Color.white);
            UI.Place(msg.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -140), new Vector2(860, 240));

            var no = UI.Btn(win, "안 팔래요", Palette.Disabled, 44, ClosePanel);
            UI.Place(no.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-215, 50), new Vector2(400, 140));
            var yes = UI.Btn(win, "팔기!", Palette.Green, 48, () => { ClosePanel(); DoSell(); });
            UI.Place(yes.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(215, 50), new Vector2(400, 140));
        }

        /// <summary>
        /// 다시 접속했을 때(1분 넘게 비웠을 때) 뜨는 창.
        /// 그냥 시작하거나, 광고를 보고 "모은 TP 3배 + 60초 동안 TP 2배"를 고를 수 있어요.
        /// </summary>
        void ShowOfflinePopup(double earned)
        {
            bool hasEarned = earned >= 1;
            void Claim(double amount)
            {
                if (amount < 1 || data.offlinePending <= 0) return;
                data.offlinePending = 0;
                data.points += amount;
                Save();
                Play(discoverClip);
                Toast($"+{NumberFormat.Fmt(amount)} TP 받았어요!");
                RefreshHud();
            }

            var win = OpenPanel("다녀오셨군요!", 820, false, () => Claim(earned));
            offlinePanel = openPanel;
            string text = hasEarned
                ? $"자리를 비운 동안 자동 타건기가\n<color=#FFE066>{NumberFormat.Fmt(earned)} TP</color>를 모았어요!"
                : "다시 와 줘서 반가워요!\n오늘도 최고의 키캡을 만들어 봐요!";
            var msg = UI.Label(win, text, 44, Color.white);
            UI.Place(msg.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -170), new Vector2(860, 200));

            string bonus = hasEarned ? AdText("광고를 보면 <color=#FFE066>모은 TP 3배</color> + <color=#FFE066>60초 동안 TP 2배</color>!")
                : AdText("광고를 보면 <color=#FFE066>60초 동안 TP 2배</color>!");
            var hint = UI.Label(win, bonus, 32, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(hint.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -330), new Vector2(860, 60));
            UI.BestFit(hint, 20);

            var take = UI.Btn(win, hasEarned ? "그냥 받기" : "그냥 시작", Palette.Blue, 44, () => { ClosePanel(); Claim(earned); });
            UI.Place(take.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(-215, 60), new Vector2(400, 150));

            var ad = UI.Btn(win, hasEarned ? AdText("광고 보고\n3배 + 2배 타임!") : AdText("광고 보고\n60초 2배!"), Palette.Orange, 40, () =>
                AdService.ShowRewarded(this, panelLayer, () =>
                {
                    ClosePanel();
                    Claim(earned * 3);
                    boostLeft = BoostSeconds;
                    if (!hasEarned) { Play(discoverClip); Toast("60초 동안 TP 2배!"); }
                    RefreshHud();
                }));
            UI.Place(ad.Image.rectTransform, new Vector2(0.5f, 0), new Vector2(215, 60), new Vector2(400, 150));
        }

    }
}
