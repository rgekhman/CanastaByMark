using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Wires the HUD's "Game Rules" button to show/hide the scrollable rules popup.
    /// </summary>
    public class RulesPanelController : MonoBehaviour
    {
        [SerializeField] private GameObject rulesPanel;

        public void GameRulesButtonClicked()
        {
            rulesPanel?.SetActive(true);
        }

        public void CloseClicked()
        {
            rulesPanel?.SetActive(false);
        }
    }
}
