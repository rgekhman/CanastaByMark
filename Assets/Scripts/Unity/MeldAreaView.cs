using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// One player's panel in the shared meld table: a row of MeldGroupView,
    /// one per rank/canasta the player has melded. Now lives inside a scrollable
    /// dialog (see CanastaSceneBuilder.BuildMeldsDialog / MeldsPanelController)
    /// instead of a fixed-height inline column, so a player with many melds doesn't
    /// overflow off the edge of the screen.
    /// </summary>
    public class MeldAreaView : MonoBehaviour
    {
        [SerializeField] private Transform meldGroupParent;
        [SerializeField] private MeldGroupView meldGroupPrefab;

        public void Render(IReadOnlyList<Meld> melds)
        {
            foreach (Transform child in meldGroupParent) Destroy(child.gameObject);

            foreach (var meld in melds)
            {
                var group = Instantiate(meldGroupPrefab, meldGroupParent);
                group.Render(meld);
            }

            // Each MeldGroupView sizes itself via its own ContentSizeFitter. This can
            // run while meldGroupParent sits inside a dialog that's currently
            // SetActive(false) (RefreshAll() calls this every turn, not just while the
            // dialog is open) - Unity won't lay out a disabled hierarchy on its own, so
            // without forcing a rebuild here the groups can come up blank/zero-sized
            // even after the dialog is opened later. (MeldsPanelController.OpenClicked
            // also forces one, as a second safety net for exactly this.)
            if (meldGroupParent is RectTransform rt) LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }
    }
}
