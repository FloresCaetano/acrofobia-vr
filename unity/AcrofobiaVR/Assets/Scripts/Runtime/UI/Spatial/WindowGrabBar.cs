using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Acrofobia.UI.Spatial
{
    /// <summary>
    /// The handle under a window. Dragging it moves the window around the user, with the mouse today
    /// and with a controller ray in the headset: both arrive here as a pointer ray.
    /// </summary>
    public sealed class WindowGrabBar : MonoBehaviour, IBeginDragHandler, IDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private FloatingWindow window;
        [SerializeField] private Graphic pill;
        [SerializeField] private Color idleColor = new(1f, 1f, 1f, 0.35f);
        [SerializeField] private Color activeColor = new(1f, 1f, 1f, 0.9f);

        private bool hovered;
        private bool dragging;

        public void Initialize(FloatingWindow target, Graphic handle, Color idle, Color active)
        {
            window = target;
            pill = handle;
            idleColor = idle;
            activeColor = active;
            Refresh();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            dragging = true;
            Refresh();
            if (TryGetRay(eventData, out Ray ray)) window.BeginMove(ray);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (TryGetRay(eventData, out Ray ray)) window.Move(ray);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            Refresh();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            dragging = eventData.dragging && dragging;
            Refresh();
        }

        private void OnDisable()
        {
            hovered = dragging = false;
            Refresh();
        }

        private void Refresh()
        {
            if (pill != null) pill.color = hovered || dragging ? activeColor : idleColor;
        }

        /// <summary>A controller provides its own pose; a mouse is a ray from the camera through the cursor.</summary>
        private static bool TryGetRay(PointerEventData eventData, out Ray ray)
        {
            if (eventData is ExtendedPointerEventData extended && extended.pointerType == UIPointerType.Tracked)
            {
                ray = new Ray(extended.trackedDevicePosition, extended.trackedDeviceOrientation * Vector3.forward);
                return true;
            }

            Camera camera = eventData.pressEventCamera != null ? eventData.pressEventCamera : eventData.enterEventCamera;
            if (camera == null)
            {
                ray = default;
                return false;
            }
            ray = camera.ScreenPointToRay(eventData.position);
            return true;
        }
    }
}
