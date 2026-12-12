using UnityEngine;
using UnityEngine.UI;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Opens/closes one player's scrollable "melds" dialog (see
    /// CanastaSceneBuilder.BuildMeldsDialog). Two instances live on the HUD - one for
    /// "Your melds", one for "Opponent's melds" - mirroring how AboutPanelController
    /// and RulesPanelController each own a single dialog.
    /// </summary>
    public class MeldsPanelController : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private RectTransform content;

        public void OpenClicked()
        {
            if (panel == null) return;
            panel.SetActive(true);

            // MeldAreaView.Render() can populate this content while the dialog is
            // inactive (every RefreshAll(), not just when the dialog is open), and
            // Unity doesn't retroactively lay out a hierarchy that was disabled at the
            // time - without this, the meld groups inside can appear blank until
            // something else happens to trigger a layout pass.
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        }

        public void CloseClicked()
        {
            if (panel != null) panel.SetActive(false);
        }
    }
}
