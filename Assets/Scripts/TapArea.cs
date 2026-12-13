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
}
