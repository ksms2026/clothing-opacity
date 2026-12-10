using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MODDEV
{
    internal sealed class SliderDragInput : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        private Slider slider;
        private Action<int> setValue;
        private RectTransform hitRect;

        internal static void Attach(Slider slider, Action<int> setValue)
        {
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            var hitArea = new GameObject("Slider drag area", typeof(RectTransform), typeof(Image), typeof(SliderDragInput));
            var rect = (RectTransform)hitArea.transform;
            rect.SetParent(slider.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            hitArea.GetComponent<Image>().color = Color.clear;
            hitArea.GetComponent<CanvasRenderer>().cullTransparentMesh = false;

            var drag = hitArea.GetComponent<SliderDragInput>();
            drag.slider = slider;
            drag.setValue = setValue;
            drag.hitRect = rect;
        }

        // Capture presses so Unity's Slider cannot jump to a clicked position.
        public void OnPointerDown(PointerEventData eventData) { }

        public void OnDrag(PointerEventData eventData)
        {
            if (!slider.interactable || eventData.button != PointerEventData.InputButton.Left ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(hitRect, eventData.position,
                    eventData.pressEventCamera, out var point))
                return;

            var rect = hitRect.rect;
            float position = Mathf.InverseLerp(rect.xMin, rect.xMax, point.x);
            setValue(Mathf.RoundToInt(Mathf.Lerp(slider.minValue, slider.maxValue, position)));
        }
    }
}
