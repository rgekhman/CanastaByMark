using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// A flat, wrapping grid of CardView instances for a plain list of cards - no
    /// meld grouping or canasta badges, unlike MeldAreaView/MeldGroupView. Used for
    /// the Discard Pile dialog (read-only - every card discarded so far this round,
    /// in the order they went down) and the "All Cards In My Hand" overflow dialog
    /// (allowSelection - every hand card, click-to-select for melding/discarding,
    /// same as the main hand row).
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
        // Off by default (Discard Pile dialog's use case) - on for the "All Cards In
        // My Hand" dialog, where clicking a card should select it exactly like
        // clicking it in the main hand row does.
        [SerializeField] private bool allowSelection;

        /// <summary>Fired when a selectable card is clicked. Only ever raised when allowSelection is on.</summary>
        public event System.Action<Card> OnCardClicked;

        private readonly List<CardView> _spawned = new List<CardView>();

        public void Render(IReadOnlyList<Card> cards)
        {
            foreach (Transform child in cardParent) Destroy(child.gameObject);
            _spawned.Clear();

            foreach (var card in cards)
            {
                var view = Instantiate(cardViewPrefab, cardParent);
                view.Bind(card);
                if (allowSelection)
                {
                    view.SetSelectable(true);
                    view.Clicked += HandleClicked;
                }
                _spawned.Add(view);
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

        /// <summary>Re-applies highlight state after a selection change that didn't re-render the list. Only meaningful when allowSelection is on.</summary>
        public void SyncSelectionHighlights(ICollection<Card> selected)
        {
            foreach (var view in _spawned)
            {
                if (view.Card != null) view.SetSelected(selected.Contains(view.Card));
            }
        }

        private void HandleClicked(CardView view)
        {
            OnCardClicked?.Invoke(view.Card);
        }
    }
}
