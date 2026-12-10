using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MODDEV
{
    internal sealed class DraggablePanel : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        private RectTransform window;
        private RectTransform parent;
        private Vector2 pointerOffset;

        internal static GameObject CreateHandle(RectTransform window, Font font, string title)
        {
            var handle = new GameObject("Title bar", typeof(RectTransform), typeof(Image));
            handle.GetComponent<Image>().color = new Color(0.20f, 0.29f, 0.32f);
            var caption = new GameObject("Caption", typeof(RectTransform), typeof(Text));
            var label = caption.GetComponent<Text>();
            label.font = font;
            label.text = title;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            var captionRect = (RectTransform)caption.transform;
            captionRect.SetParent(handle.transform, false);
            captionRect.anchorMin = Vector2.zero;
            captionRect.anchorMax = Vector2.one;
            captionRect.offsetMin = captionRect.offsetMax = Vector2.zero;

            var drag = handle.AddComponent<DraggablePanel>();
            drag.window = window;
            drag.parent = (RectTransform)window.parent;
            return handle;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && TryGetPointer(eventData, out var pointer))
                pointerOffset = (Vector2)window.localPosition - pointer;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && TryGetPointer(eventData, out var pointer))
            {
                var position = window.localPosition;
                position.x = pointer.x + pointerOffset.x;
                position.y = pointer.y + pointerOffset.y;
                window.localPosition = position;
                KeepOnScreen();
            }
        }

        private bool TryGetPointer(PointerEventData eventData, out Vector2 pointer) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position,
                eventData.pressEventCamera, out pointer);

        private void LateUpdate() => KeepOnScreen();

        private void KeepOnScreen()
        {
            var frame = parent.rect;
            if (frame.width <= 0f || frame.height <= 0f)
                return;

            var bounds = window.rect;
            var position = window.localPosition;
            float right = frame.xMax - bounds.xMax;
            float top = frame.yMax - bounds.yMax;
            float x = Mathf.Clamp(position.x, Mathf.Min(frame.xMin - bounds.xMin, right), right);
            float y = Mathf.Clamp(position.y, Mathf.Min(frame.yMin - bounds.yMin, top), top);
            if (position.x != x || position.y != y)
                window.localPosition = new Vector3(x, y, position.z);
        }
    }
}
