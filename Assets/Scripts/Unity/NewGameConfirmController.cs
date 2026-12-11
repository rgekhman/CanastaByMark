using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Wires the HUD's "New Game" button to a confirm/cancel popup instead of
    /// restarting immediately, so an accidental click doesn't wipe the current round.
    /// </summary>
    public class NewGameConfirmController : MonoBehaviour
    {
        [SerializeField] private GameObject confirmPanel;
        [SerializeField] private GameManager gameManager;

        public void NewGameButtonClicked()
        {
            confirmPanel?.SetActive(true);
        }

        public void YesClicked()
        {
            confirmPanel?.SetActive(false);
            gameManager?.StartNewGame();
        }

        public void NoClicked()
        {
            confirmPanel?.SetActive(false);
        }
    }
}
