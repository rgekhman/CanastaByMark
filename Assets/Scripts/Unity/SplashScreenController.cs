using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Shows a full-screen logo over everything else for a couple of seconds when the
    /// game starts, then hides itself. Attached to the splash panel itself; the panel
    /// starts active (built that way) so it's the very first thing visible.
    /// </summary>
    public class SplashScreenController : MonoBehaviour
    {
        [SerializeField] private float displaySeconds = 2f;

        private void Start()
        {
            Invoke(nameof(Hide), displaySeconds);
        }

        private void Hide()
        {
            gameObject.SetActive(false);
        }
    }
}
