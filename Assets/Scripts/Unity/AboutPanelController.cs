using UnityEngine;
using UnityEngine.UI;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Wires the HUD's "About" button to show/hide the About popup.
    /// </summary>
    public class AboutPanelController : MonoBehaviour
    {
        [SerializeField] private GameObject aboutPanel;
        [SerializeField] private Text versionLabel;

        public void AboutButtonClicked()
        {
            aboutPanel?.SetActive(true);
            // Read fresh every time the dialog opens, rather than caching once at
            // startup - cheap (one SQLite lookup) and means a config edit shows up
            // without needing a restart.
            if (versionLabel != null)
            {
                versionLabel.text = "Version " + ConfigDatabase.GetValue("version", "unknown");
            }
        }

        public void CloseClicked()
        {
            aboutPanel?.SetActive(false);
        }
    }
}
