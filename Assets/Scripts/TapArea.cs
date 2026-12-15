using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KeycapIdle
{
    /// <summary>손가락이 닿는 순간 바로 반응 (여러 손가락 연타 가능).</summary>
    public class TapArea : MonoBehaviour, IPointerDownHandler
    {
        public Action OnTap;

        public void OnPointerDown(PointerEventData e) => OnTap?.Invoke();
    }

    /// <summary>꾹 누르고 있는지 (누르는 동안 Held = true).</summary>
    public class HoldArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool Held;
        public void OnPointerDown(PointerEventData e) => Held = true;
        public void OnPointerUp(PointerEventData e) => Held = false;
        void OnDisable() => Held = false;
    }
}
