using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Purchasing;
#endif

namespace KeycapIdle
{
    /// <summary>
    /// 앱 안 결제 (지금은 '광고 패스' 하나). 한 번 사면 계속 쓰는 상품(비소모성)이에요.
    ///
    /// - 안드로이드 폰: Unity IAP 5 (구글 플레이 결제)
    /// - PC·에디터: 진짜 결제 없이 "테스트 결제" 화면만 보여 줘요 (출시 버전은 안드로이드뿐)
    ///
    /// 출시할 때 할 일:
    ///  1. 구글 플레이 콘솔 → 수익 창출 → 인앱 상품에서 상품 ID "ad_pass" 를 만들고 가격 정하기 (활성화)
    ///  2. 테스트는 '라이선스 테스트' 계정으로 (콘솔 → 설정 → 라이선스 테스트)
    /// </summary>
    public static class IAPService
    {
        public const string AdPassId = "ad_pass";

        /// <summary>상품을 갖게 됐을 때 (새로 샀거나, 예전에 산 걸 다시 찾았을 때). 인자 = 상품 ID</summary>
        public static event Action<string> OnOwned;
        /// <summary>결제가 안 됐을 때 보여 줄 말 (취소했으면 null)</summary>
        public static event Action<string> OnFailed;
        /// <summary>가격·연결 상태가 바뀌었을 때 (상점 화면 새로 그리기)</summary>
        public static event Action OnChanged;

        /// <summary>스토어에 표시된 가격 (예: "₩5,900"). 모르면 null</summary>
        public static string AdPassPrice { get; private set; }
        public static bool Ready { get; private set; }
        public static bool Busy { get; private set; }

#if UNITY_ANDROID && !UNITY_EDITOR
        static PurchasingController ctl;
        static string storeName;

        public static async void Init()
        {
            if (ctl != null) return;
            try
            {
                ctl = new PurchasingController(UnityIAPServices.GetDefaultStore());

                // 이벤트는 Connect 전에 모두 연결 (지난번에 끝나지 않은 결제가 바로 올 수 있어요)
                ctl.OnPurchasePending += (s, order) =>
                {
                    Grant(order);              // 먼저 주고 저장한 뒤
                    ctl.ConfirmPurchase(order); // 결제 확정
                    Busy = false;
                    OnChanged?.Invoke();
                };
                ctl.OnPurchaseConfirmed += (s, order) =>
                {
                    if (order is FailedOrder f) Debug.LogWarning($"[IAP] 확정 실패: {f.FailureReason} {f.Details}");
                };
                ctl.OnPurchaseFailed += (s, f) =>
                {
                    Busy = false;
                    Debug.LogWarning($"[IAP] 결제 실패: {f.FailureReason} {f.Details}");
                    if (f.FailureReason == PurchaseFailureReason.DuplicateTransaction)
                    {
                        ctl.FetchPurchases(s); // 이미 산 상품: 다시 찾아서 주기
                        return;
                    }
                    OnFailed?.Invoke(f.FailureReason == PurchaseFailureReason.UserCancelled ? null
                        : f.FailureReason == PurchaseFailureReason.PaymentDeclined ? "결제가 거절됐어요.\n부모님께 여쭤 보세요"
                        : "결제를 마치지 못했어요.\n잠시 뒤 다시 해 보세요");
                    OnChanged?.Invoke();
                };
                ctl.OnPurchaseDeferred += (s, d) =>
                {
                    Busy = false;
                    OnFailed?.Invoke("결제가 승인을 기다리고 있어요.\n승인되면 자동으로 받아요!");
                    OnChanged?.Invoke();
                };
                ctl.OnProductsFetched += (s, list) =>
                {
                    var p = ctl.GetProductById(AdPassId, s);
                    AdPassPrice = p?.metadata?.localizedPriceString;
                    Ready = p != null && p.availableToPurchase;
                    OnChanged?.Invoke();
                    ctl.FetchPurchases(s); // 예전에 산 광고 패스 찾기 (앱을 지웠다 깔아도 돌아와요)
                };
                ctl.OnProductsFetchFailed += (s, f) => Debug.LogWarning($"[IAP] 상품 정보 실패: {f.FailureReason}");
                ctl.OnPurchasesFetched += (s, orders) =>
                {
                    foreach (var o in orders.ConfirmedOrders) Grant(o);
                };
                ctl.OnPurchasesFetchFailed += (s, f) => Debug.LogWarning($"[IAP] 구매 내역 실패: {f.Message}");
                ctl.OnStoreConnected += s =>
                {
                    storeName = s;
                    ctl.FetchProducts(new List<ProductDefinition> { new ProductDefinition(AdPassId, ProductType.NonConsumable) }, s);
                };
                ctl.OnStoreDisconnected += (s, f) =>
                {
                    Ready = false;
                    Debug.LogWarning($"[IAP] 스토어 연결 끊김: {f.Message}");
                    OnChanged?.Invoke();
                };

                await ctl.Connect();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IAP] 시작 실패: " + e.Message);
            }
        }

        static void Grant(Order order)
        {
            foreach (var item in order.CartOrdered.Items())
                if (item.Product != null && item.Product.definition.id == AdPassId) OnOwned?.Invoke(AdPassId);
        }

        /// <summary>광고 패스 사기: 구글 플레이 결제 창을 띄워요.</summary>
        public static void BuyAdPass(MonoBehaviour host, Transform overlay)
        {
            if (Busy) return;
            var p = ctl != null && storeName != null ? ctl.GetProductById(AdPassId, storeName) : null;
            if (p == null || !Ready)
            {
                if (ctl != null) ctl.Connect();
                OnFailed?.Invoke("스토어에 연결하지 못했어요.\n인터넷을 확인하고 다시 해 보세요");
                return;
            }
            Busy = true;
            OnChanged?.Invoke();
            ctl.PurchaseProduct(p);
        }

        /// <summary>예전에 산 상품 다시 찾기.</summary>
        public static void Restore(Action<bool> done)
        {
            if (ctl == null) { done?.Invoke(false); return; }
            ctl.RestoreTransactions((s, ok, err) =>
            {
                if (!ok) Debug.LogWarning("[IAP] 복원 실패: " + err);
                if (ok) ctl.FetchPurchases(s);
                done?.Invoke(ok);
            });
        }
#else
        // ── PC·에디터: 진짜 결제 대신 테스트 화면 ──
        static bool started;

        public static void Init()
        {
            if (started) return;
            started = true;
            AdPassPrice = "₩5,900 (테스트)";
            Ready = true;
            OnChanged?.Invoke();
        }

        public static void BuyAdPass(MonoBehaviour host, Transform overlay)
        {
            if (Busy) return;
            host.StartCoroutine(FakeBuy(overlay));
        }

        static IEnumerator FakeBuy(Transform parent)
        {
            Busy = true;
            OnChanged?.Invoke();
            var rt = UI.Rect("FakePay", parent);
            UI.Stretch(rt);
            rt.SetAsLastSibling();
            var bg = UI.Img(rt, new Color(0, 0, 0, 0.92f), false);
            UI.Stretch(bg.rectTransform);
            var t = UI.Label(rt, "테스트 결제 중...\n\n<size=34>(출시 버전에서는 여기에\n구글 플레이 결제 창이 나와요)</size>", 50, Color.white);
            UI.Stretch(t.rectTransform);
            yield return new WaitForSecondsRealtime(1.2f);
            UnityEngine.Object.Destroy(rt.gameObject);
            Busy = false;
            OnOwned?.Invoke(AdPassId);
            OnChanged?.Invoke();
        }

        public static void Restore(Action<bool> done) => done?.Invoke(true);
#endif
    }
}
