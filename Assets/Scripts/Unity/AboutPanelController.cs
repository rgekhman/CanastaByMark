using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Wires the HUD's "About" button to show/hide the About popup.
    /// </summary>
    public class AboutPanelController : MonoBehaviour
    {
        [SerializeField] private GameObject aboutPanel;

        public void AboutButtonClicked()
        {
            aboutPanel?.SetActive(true);
        }

        public void CloseClicked()
        {
            aboutPanel?.SetActive(false);
        }
    }
}
