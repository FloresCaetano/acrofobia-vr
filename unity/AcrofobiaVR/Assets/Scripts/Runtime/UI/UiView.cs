using Acrofobia.UI.Spatial;
using UnityEngine;

namespace Acrofobia.UI
{
    /// <summary>
    /// Base for the app's windows. Each one is its own world-space canvas with a <see cref="FloatingWindow"/>
    /// that places it in front of the user, and builds its uGUI hierarchy from code on Awake.
    /// Interactive windows get a grab bar underneath to move them.
    /// </summary>
    [RequireComponent(typeof(Canvas), typeof(FloatingWindow))]
    public abstract class UiView : MonoBehaviour
    {
        private const float GrabBarGap = 22f;

        [SerializeField] private UiTheme theme;

        protected UiFactory Factory { get; private set; }
        protected UiTheme Theme => theme;
        protected RectTransform Root { get; private set; }
        protected FloatingWindow Window { get; private set; }

        /// <summary>Size of the window in canvas units (see <see cref="WindowLayout.MetersPerUnit"/>).</summary>
        protected abstract Vector2 Size { get; }

        protected virtual WindowPlacement Placement => WindowPlacement.Front();

        /// <summary>Windows the user can click on get a grab bar; status displays do not.</summary>
        protected virtual bool Movable => true;

        /// <summary>Draw order among windows: higher values are drawn on top when they overlap.</summary>
        protected virtual int SortingOrder => 0;

        protected virtual void Awake()
        {
            Factory = new UiFactory(theme);

            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = SortingOrder;
            ((RectTransform)transform).sizeDelta = Size;

            Window = GetComponent<FloatingWindow>();
            Window.Placement = Placement;

            Root = UiFactory.Rect(GetType().Name, transform);
            UiFactory.Stretch(Root);
            if (Movable) BuildGrabBar();
            Build(Root);
        }

        protected abstract void Build(RectTransform root);

        protected bool IsVisible => Root.gameObject.activeSelf;

        /// <summary>Shows or hides the window. Showing it brings it back in front of the user.</summary>
        protected void SetVisible(bool visible)
        {
            if (visible && !Root.gameObject.activeSelf) Window.Recenter();
            Root.gameObject.SetActive(visible);
        }

        /// <summary>For windows that fade instead of toggling: places them in front of the user before they appear.</summary>
        protected void Recenter() => Window.Recenter();

        private void BuildGrabBar()
        {
            // A wide, invisible hit area makes the thin pill easy to catch with a controller ray.
            var hit = UiFactory.Rect("Grab Bar", Root);
            UiFactory.Anchor(hit, new Vector2(0.5f, 0f), new Vector2(360f, 56f), new Vector2(0f, -GrabBarGap - 56f));
            hit.pivot = new Vector2(0.5f, 0f);
            var hitImage = hit.gameObject.AddComponent<UnityEngine.UI.Image>();
            hitImage.color = Color.clear;

            var pill = Factory.Panel("Pill", hit, Color.white);
            UiFactory.Anchor(pill.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(220f, 16f), Vector2.zero);
            pill.raycastTarget = false;

            var bar = hit.gameObject.AddComponent<WindowGrabBar>();
            Color idle = Theme.textSecondary;
            idle.a = 0.55f;
            bar.Initialize(Window, pill, idle, Theme.textPrimary);
        }
    }
}
