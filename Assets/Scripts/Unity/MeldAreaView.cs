using System.Collections.Generic;
using UnityEngine;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// One player's panel in the shared meld table: a row of MeldGroupView,
    /// one per rank/canasta the player has melded.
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
        }
    }
}
