using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Top-of-screen File/About menu. File opens a small dropdown (New Game, Quit);
    /// About opens a simple info panel. Both panels start hidden and are plain
    /// GameObject toggles - no animation, this is a utility menu, not gameplay UI.
    /// </summary>
    public class MenuBarController : MonoBehaviour
    {
        [SerializeField] private GameObject fileDropdownPanel;
        [SerializeField] private GameObject aboutPanel;
        [SerializeField] private GameManager gameManager;

        public void FileButtonClicked()
        {
            if (fileDropdownPanel == null) return;
            bool nowOpen = !fileDropdownPanel.activeSelf;
            fileDropdownPanel.SetActive(nowOpen);
            if (nowOpen && aboutPanel != null) aboutPanel.SetActive(false);
        }

        public void AboutButtonClicked()
        {
            if (aboutPanel == null) return;
            aboutPanel.SetActive(!aboutPanel.activeSelf);
            if (fileDropdownPanel != null) fileDropdownPanel.SetActive(false);
        }

        public void NewGameClicked()
        {
            fileDropdownPanel?.SetActive(false);
            gameManager?.StartNewGame();
        }

        public void QuitClicked()
        {
            fileDropdownPanel?.SetActive(false);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void CloseAboutClicked()
        {
            aboutPanel?.SetActive(false);
        }
    }
}
