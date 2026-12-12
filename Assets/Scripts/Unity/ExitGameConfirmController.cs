using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Wires the HUD's "Exit Game" button to a confirm/cancel popup instead of
    /// quitting immediately, so an accidental click doesn't close the app mid-round.
    /// Mirrors NewGameConfirmController's pattern.
    /// </summary>
    public class ExitGameConfirmController : MonoBehaviour
    {
        [SerializeField] private GameObject confirmPanel;

        public void ExitGameButtonClicked()
        {
            confirmPanel?.SetActive(true);
        }

        public void YesClicked()
        {
            confirmPanel?.SetActive(false);

#if UNITY_EDITOR
            // Application.Quit() is a no-op in the Editor's Play mode - stop Play
            // mode instead so "Yes" actually does something while testing in-Editor.
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void NoClicked()
        {
            confirmPanel?.SetActive(false);
        }
    }
}
