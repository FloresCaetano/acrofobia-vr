using System.Collections;
using Acrofobia.UI.Spatial;
using UnityEngine;

namespace Acrofobia.Core
{
    /// <summary>
    /// Fade to and from black with a veil in front of the camera (a screen overlay would not show in a
    /// headset). The veil is drawn after the windows, so it covers them too. Starts opaque so the first
    /// frame never shows an empty world.
    /// </summary>
    public sealed class FadeController : MonoBehaviour
    {
        [SerializeField] private CameraVeil veil;

        public bool IsOpaque => veil.Alpha >= 0.999f;

        private void Awake() => veil.Alpha = 1f;

        public IEnumerator FadeOut(float seconds) => FadeTo(1f, seconds);

        public IEnumerator FadeIn(float seconds) => FadeTo(0f, seconds);

        private IEnumerator FadeTo(float alpha, float seconds)
        {
            float start = veil.Alpha;
            for (float t = 0f; t < seconds && !Mathf.Approximately(veil.Alpha, alpha); t += Time.unscaledDeltaTime)
            {
                veil.Alpha = Mathf.Lerp(start, alpha, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            veil.Alpha = alpha;
        }
    }
}
