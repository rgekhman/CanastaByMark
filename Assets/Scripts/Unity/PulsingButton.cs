using UnityEngine;
using UnityEngine.UI;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Gently scales a button up and down on a sine wave while it is interactable,
    /// as a lightweight "this is actionable" attention cue - used on the Draw button
    /// so it's obvious at a glance when it's the player's turn to draw. Scaling via
    /// localScale (rather than resizing the RectTransform) doesn't feed back into the
    /// parent VerticalLayoutGroup, so neighboring buttons don't jitter as this pulses.
    /// Snaps back to resting scale, rather than continuing to pulse, whenever the
    /// button is not interactable.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class PulsingButton : MonoBehaviour
    {
        [SerializeField] private float minScale = 1f;
        [SerializeField] private float maxScale = 1.08f;
        [SerializeField] private float pulsesPerSecond = 1f;

        private Button _button;
        private bool _wasInteractable;

        private void Awake()
        {
            _button = GetComponent<Button>();
        }

        private void Update()
        {
            if (_button == null) return;

            bool interactable = _button.interactable;
            if (!interactable)
            {
                if (_wasInteractable) transform.localScale = Vector3.one * minScale;
                _wasInteractable = false;
                return;
            }

            _wasInteractable = true;
            float t = (Mathf.Sin(Time.unscaledTime * pulsesPerSecond * Mathf.PI * 2f) + 1f) * 0.5f;
            float scale = Mathf.Lerp(minScale, maxScale, t);
            transform.localScale = Vector3.one * scale;
        }
    }
}
