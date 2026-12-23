using System;
using System.Collections;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using GoogleMobileAds.Api;
#endif

namespace KeycapIdle
{
    /// <summary>
    /// 보상형 광고. 안드로이드 앱은 구글 AdMob, PC와 에디터는 1.5초짜리 "테스트 광고" 화면이에요.
    ///
    /// 어린이 게임이라 꼭 지킬 것 (빼거나 바꾸지 않기):
    ///  - 아동 대상(AgeRestrictedTreatment.Child) + 전체 이용가(G) 광고만 + 맞춤형 광고 끄기. 광고를 켜기 "전에" 정해요
    ///  - 광고 번호(AD_ID) 권한 빼기: Editor/ChildAdManifest.cs
    ///  - AdMob 말고 다른 광고 회사를 붙이려면 구글 플레이 "가족 정책 인증 광고 SDK" 목록에 있는지 먼저 확인
    /// </summary>
    public static class AdService
    {
        /// <summary>
        /// 광고 자리 번호. 지금은 구글이 누구나 쓰라고 준 테스트 번호라서 수입이 없어요.
        /// 출시할 때 내 AdMob 번호로 바꾸기 (앱 번호는 Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings).
        /// 진짜 번호로 바꾼 뒤에는 내 광고를 직접 누르면 안 돼요 (계정이 막힐 수 있어요).
        /// </summary>
        public const string RewardedUnitId = "ca-app-pub-3940256099942544/5224354917";

        public static bool IsShowing { get; private set; }

        /// <summary>광고 패스를 샀으면 true: 광고 없이 보상을 바로 줘요.</summary>
        public static bool Pass;

        /// <summary>광고를 못 보여 줬거나 끝까지 안 봤을 때 화면에 띄울 말.</summary>
        public static event Action<string> OnFailed;

        public static void ShowRewarded(MonoBehaviour host, Transform overlayParent, Action onRewarded)
        {
            if (IsShowing) return;
            if (Pass) { onRewarded?.Invoke(); return; } // 광고 패스: 바로 보상
            IsShowing = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            host.StartCoroutine(RealAd(overlayParent, onRewarded));
#else
            host.StartCoroutine(FakeAd(overlayParent, onRewarded));
#endif
        }

        /// <summary>화면을 덮고 글을 보여 줘요 (뒤의 버튼이 안 눌리게).</summary>
        static GameObject Cover(Transform parent, string text)
        {
            var rt = UI.Rect("AdCover", parent);
            UI.Stretch(rt);
            rt.SetAsLastSibling();
            var bg = UI.Img(rt, new Color(0, 0, 0, 0.92f), false);
            UI.Stretch(bg.rectTransform);
            var t = UI.Label(rt, text, 50, Color.white);
            UI.Stretch(t.rectTransform);
            return rt.gameObject;
        }

        static void Finish(GameObject cover, bool rewarded, Action onRewarded, string failMsg)
        {
            if (cover != null) UnityEngine.Object.Destroy(cover);
            IsShowing = false;
            if (rewarded) onRewarded?.Invoke();
            else OnFailed?.Invoke(failMsg);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        const float LoadWait = 10f;       // 광고를 기다려 주는 시간 (초)
        const float OpenWait = 8f;        // 광고 화면이 안 열릴 때 포기하는 시간
        const double KeepMinutes = 50;    // 받아 둔 광고는 1시간이 지나면 못 써요

        // 광고 부품의 콜백은 다른 스레드에서 올 수 있어서 값만 적어 두고, 화면은 코루틴에서만 만져요.
        static volatile RewardedAd ready;
        static volatile bool loading, started, opened, closed, broken, earned;
        static DateTime loadedAt;

        /// <summary>게임을 켤 때 한 번. 광고 패스가 있으면 광고 부품을 아예 안 켜요.</summary>
        public static void Init()
        {
            if (started || Pass) return;
            started = true;
            // 어린이 설정은 반드시 Initialize보다 먼저
            MobileAds.SetRequestConfiguration(new RequestConfiguration
            {
                AgeRestrictedTreatment = AgeRestrictedTreatment.Child,
                MaxAdContentRating = MaxAdContentRating.G,
                PublisherPrivacyPersonalizationState = PublisherPrivacyPersonalizationState.Disabled,
                PublisherFirstPartyIdEnabled = false,
            });
            MobileAds.Initialize(_ => Load());
        }

        static bool Usable => ready != null && ready.CanShowAd() && (DateTime.UtcNow - loadedAt).TotalMinutes < KeepMinutes;

        static void Load()
        {
            if (loading || Pass) return;
            loading = true;
            RewardedAd.Load(RewardedUnitId, new AdRequest(), (ad, error) =>
            {
                if (error != null || ad == null) Debug.LogWarning("광고 받기 실패: " + error);
                else { loadedAt = DateTime.UtcNow; ready = ad; }
                loading = false;
            });
        }

        static IEnumerator RealAd(Transform parent, Action onRewarded)
        {
            var cover = Cover(parent, "광고를 불러오는 중...");
            Init();
            if (!Usable)
            {
                if (ready != null) { ready.Destroy(); ready = null; }
                Load();
                float until = Time.realtimeSinceStartup + LoadWait;
                yield return null;
                while (!Usable && Time.realtimeSinceStartup < until)
                {
                    if (!loading) { yield return new WaitForSecondsRealtime(1.5f); if (!Usable) Load(); } // 실패했으면 조금 뒤 다시
                    yield return null;
                }
            }
            if (!Usable)
            {
                Finish(cover, false, onRewarded, "지금은 볼 수 있는 광고가 없어요.\n인터넷을 확인하고 조금 뒤에 다시 해 주세요!");
                yield break;
            }

            var ad = ready;
            ready = null;
            opened = closed = broken = earned = false;
            ad.OnAdFullScreenContentOpened += () => opened = true;
            ad.OnAdFullScreenContentClosed += () => closed = true;
            ad.OnAdFullScreenContentFailed += e => { Debug.LogWarning("광고 보여 주기 실패: " + e); broken = true; };
            ad.Show(_ => earned = true);

            // 광고가 떠 있는 동안에는 게임이 멈춰서 이 시간이 거의 안 흘러요
            float waited = 0;
            while (!closed && !broken && (opened || waited < OpenWait))
            {
                waited += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                yield return null;
            }
            // 보상 신호가 닫힘 신호보다 조금 늦게 올 수 있어요
            for (float t = 0; closed && !earned && t < 0.5f; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f)) yield return null;

            ad.Destroy();
            Load(); // 다음 광고 미리 받기
            Finish(cover, earned, onRewarded, closed ? "광고를 끝까지 봐야 받을 수 있어요!" : "광고를 못 열었어요.\n조금 뒤에 다시 해 주세요!");
        }
#else
        public static void Init() { }

        static IEnumerator FakeAd(Transform parent, Action onRewarded)
        {
            var cover = Cover(parent, "테스트 광고 재생 중...\n\n<size=34>(안드로이드 앱에서는 여기에\nAdMob 보상형 광고가 나와요)</size>");
            yield return new WaitForSecondsRealtime(1.5f);
            Finish(cover, true, onRewarded, null);
        }
#endif
    }
}
