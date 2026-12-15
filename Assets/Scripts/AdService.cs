using System;
using System.Collections;
using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 보상형 광고 자리. 지금은 1.5초짜리 "테스트 광고" 화면만 보여 주고 보상을 줍니다.
    ///
    /// 출시할 때 할 일 (초·중학생 대상이므로 꼭 지킬 것):
    ///  1. Google Mobile Ads(AdMob) Unity 플러그인 설치
    ///  2. 구글 플레이 '가족 정책' 인증 광고만 사용, 아동 대상 설정
    ///     (RequestConfiguration: TagForChildDirectedTreatment = True, MaxAdContentRating = G)
    ///  3. 맞춤형(개인화) 광고 끄기
    ///  4. 아래 FakeAd 대신 RewardedAd.Load → Show 를 호출하고, 보상 콜백에서 onRewarded 실행
    /// </summary>
    public static class AdService
    {
        public static bool IsShowing { get; private set; }

        /// <summary>광고 패스를 샀으면 true: 광고 없이 보상을 바로 줘요.</summary>
        public static bool Pass;

        /// <summary>광고를 끝까지 보고 보상을 받았을 때 (패스로 바로 받은 건 빼고).</summary>
        public static event Action Watched;

        public static void ShowRewarded(MonoBehaviour host, Transform overlayParent, Action onRewarded)
        {
            if (IsShowing) return;
            if (Pass) { onRewarded?.Invoke(); return; } // 광고 패스: 바로 보상
            host.StartCoroutine(FakeAd(overlayParent, onRewarded));
        }

        static IEnumerator FakeAd(Transform parent, Action onRewarded)
        {
            IsShowing = true;
            var rt = UI.Rect("FakeAd", parent);
            UI.Stretch(rt);
            rt.SetAsLastSibling();
            var bg = UI.Img(rt, new Color(0, 0, 0, 0.92f), false);
            UI.Stretch(bg.rectTransform);
            var t = UI.Label(rt, "테스트 광고 재생 중...\n\n<size=34>(출시 버전에서는 여기에\nAdMob 보상형 광고가 나와요)</size>", 50, Color.white);
            UI.Stretch(t.rectTransform);

            yield return new WaitForSecondsRealtime(1.5f);

            UnityEngine.Object.Destroy(rt.gameObject);
            IsShowing = false;
            onRewarded?.Invoke();
            Watched?.Invoke();
        }
    }
}
