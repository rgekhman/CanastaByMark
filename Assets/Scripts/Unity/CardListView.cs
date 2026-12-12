using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// A flat, wrapping grid of CardView instances for a plain list of cards - no
    /// meld grouping or canasta badges, unlike MeldAreaView/MeldGroupView. Used for
    /// the Discard Pile dialog, which just needs to show every card discarded so
    /// far this round, in the order they went down (bottom of the pile first).
    /// </summary>
    public class CardListView : MonoBehaviour
    {
        [SerializeField] private Transform cardParent;
        [SerializeField] private CardView cardViewPrefab;
        // Optional - when set, shown as "<titlePrefix> (N cards)" and kept in sync
        // with the card count on every Render, since the dialog's own static title
        // (set once at build time) can't track a count that changes every turn.
        [SerializeField] private Text countLabel;
        [SerializeField] private string titlePrefix = "Discard Pile";

        public void Render(IReadOnlyList<Card> cards)
        {
            foreach (Transform child in cardParent) Destroy(child.gameObject);

            foreach (var card in cards)
            {
                var view = Instantiate(cardViewPrefab, cardParent);
                view.Bind(card);
            }

            if (countLabel != null)
            {
                countLabel.text = $"{titlePrefix} ({cards.Count} card{(cards.Count == 1 ? "" : "s")})";
            }

            // Same reasoning as MeldAreaView.Render: this can run while the dialog is
            // closed (SetActive(false)), and Unity won't lay out a disabled hierarchy
            // on its own, so force a rebuild here rather than relying on it happening
            // automatically once the dialog is opened later.
            if (cardParent is RectTransform rt) LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }
    }
}
