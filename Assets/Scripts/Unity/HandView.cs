using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Renders a hand along the top (opponent, face-down, not selectable) or
    /// bottom (local player, face-up and click-to-select) edge of the table.
    /// </summary>
    public class HandView : MonoBehaviour
    {
        [SerializeField] private Transform cardSlotParent;
        [SerializeField] private CardView cardViewPrefab;
        [SerializeField] private bool faceDown;
        [SerializeField] private bool allowSelection;

        /// <summary>Fired when a selectable card is clicked (local hand only).</summary>
        public event System.Action<Card> OnCardClicked;

        private readonly List<CardView> _spawned = new List<CardView>();

        // Display order left-to-right: Ace high down through Three, naturals grouped
        // by rank, with the wild Twos and Jokers pushed to the end since they aren't
        // part of any one rank's group.
        private static readonly Rank[] DisplayRankOrder =
        {
            Rank.Ace, Rank.King, Rank.Queen, Rank.Jack, Rank.Ten, Rank.Nine, Rank.Eight,
            Rank.Seven, Rank.Six, Rank.Five, Rank.Four, Rank.Three, Rank.Two, Rank.Joker
        };

        private static int DisplayRankIndex(Rank rank)
        {
            for (int i = 0; i < DisplayRankOrder.Length; i++)
            {
                if (DisplayRankOrder[i] == rank) return i;
            }
            return DisplayRankOrder.Length;
        }

        /// <summary>Groups cards by rank, then orders the groups by how many of that
        /// rank are held, descending, with ties broken by denomination (Ace high down
        /// through Three, Two/Joker last) - e.g. AAAA, JJJJ, KKK, 10-10-10, 6-6, 2-2, 3
        /// (per Roman's request). Wild Twos/Jokers are no longer pulled out to the end
        /// as a block - they're just another rank group, sorted into place by their
        /// own count like everything else. Public/static so other views (the "All
        /// Cards In My Hand" dialog) can match it exactly instead of duplicating the
        /// rank order.</summary>
        public static List<Card> OrderByCountThenDenomination(IEnumerable<Card> cards) =>
            cards.GroupBy(c => c.Rank)
                 .OrderByDescending(g => g.Count())
                 .ThenBy(g => DisplayRankIndex(g.Key))
                 .SelectMany(g => g.OrderBy(c => (int)c.Suit))
                 .ToList();

        // Overlap pitch between fanned cards in a row, at full (100%) scale.
        private const float HorizontalSpacing = -20f;
        // Gap between stacked rows.
        private const float RowSpacing = 6f;
        // Each extra row shrinks cards by this much (20% smaller per row added).
        private const float SizeStepPerRow = 0.8f;
        // Safety cap so a pathological card count can't shrink cards to nothing.
        private const int MaxRows = 5;

        public void Render(IReadOnlyList<Card> hand)
        {
            foreach (var view in _spawned) Destroy(view.gameObject);
            _spawned.Clear();

            // Only the face-up (local) hand needs grouping - the opponent's hand is
            // rendered as card backs, so sorting it would be wasted work.
            var cards = faceDown ? hand.ToList() : OrderByCountThenDenomination(hand);
            if (cards.Count == 0) return;

            var containerRect = (RectTransform)cardSlotParent;
            var cardRect = cardViewPrefab.GetComponent<RectTransform>();
            float baseCardWidth = cardRect.sizeDelta.x;
            float baseCardHeight = cardRect.sizeDelta.y;
            float availableWidth = containerRect.rect.width;

            int perRowAtFullSize = CardsPerRow(baseCardWidth, 1f, availableWidth);
            int rows;
            float scale;

            if (faceDown)
            {
                // Opponent hand: how many rows are needed is driven purely by how many
                // cards fit in one row at full size - once that's exceeded we commit to
                // a second (smaller) row rather than only shrinking just enough to still
                // squeeze into one row.
                rows = Mathf.Clamp(Mathf.CeilToInt((float)cards.Count / perRowAtFullSize), 1, MaxRows);
                scale = Mathf.Pow(SizeStepPerRow, rows - 1);
            }
            else
            {
                // Local hand: always exactly one row at full size, never shrunk into
                // extra rows - anything beyond what fits here is only reachable through
                // the "All Cards In My Hand" overflow dialog (see
                // GameManager.RefreshAll/CardsPerRowAtFullSize), not by cramming more
                // rows into the same space.
                rows = 1;
                scale = 1f;
                if (cards.Count > perRowAtFullSize) cards = cards.Take(perRowAtFullSize).ToList();
            }

            float cardWidth = baseCardWidth * scale;
            float cardHeight = baseCardHeight * scale;
            float pitch = (baseCardWidth + HorizontalSpacing) * scale;

            // Resize the container to fit however many rows are in play. Its pivot is
            // top-anchored (see CanastaSceneBuilder), so this grows the rect DOWNWARD
            // from a fixed top edge rather than up into whatever sits above it.
            float totalHeight = rows * cardHeight + Mathf.Max(0, rows - 1) * RowSpacing;
            containerRect.sizeDelta = new Vector2(containerRect.sizeDelta.x, Mathf.Max(totalHeight, baseCardHeight));

            // Split as evenly as possible across the chosen row count (rather than
            // packing each row to capacity and leaving the remainder on the last row).
            int baseCountPerRow = cards.Count / rows;
            int remainder = cards.Count % rows;

            int cardIndex = 0;
            for (int row = 0; row < rows; row++)
            {
                int cardsInRow = baseCountPerRow + (row < remainder ? 1 : 0);
                if (cardsInRow == 0) continue;

                float rowWidth = (cardsInRow - 1) * pitch + cardWidth;
                float startX = -rowWidth / 2f + cardWidth / 2f;
                float y = -(row * (cardHeight + RowSpacing) + cardHeight / 2f);

                for (int i = 0; i < cardsInRow; i++, cardIndex++)
                {
                    var card = cards[cardIndex];
                    var view = Instantiate(cardViewPrefab, cardSlotParent);
                    var rt = (RectTransform)view.transform;
                    rt.localScale = Vector3.one * scale;
                    rt.anchoredPosition = new Vector2(startX + i * pitch, y);

                    if (faceDown)
                    {
                        view.BindFaceDown();
                    }
                    else
                    {
                        view.Bind(card);
                        view.SetSelectable(allowSelection);
                        if (allowSelection) view.Clicked += HandleClicked;
                    }
                    _spawned.Add(view);
                }
            }
        }

        private static int CardsPerRow(float baseCardWidth, float scale, float availableWidth)
        {
            float pitch = (baseCardWidth + HorizontalSpacing) * scale;
            float cardWidth = baseCardWidth * scale;
            if (pitch <= 0f || availableWidth <= 0f) return 1;
            int n = Mathf.FloorToInt((availableWidth - cardWidth) / pitch) + 1;
            return Mathf.Max(1, n);
        }

        /// <summary>How many cards fit in a single full-size row at this hand row's
        /// current width - used by GameManager to decide whether the "All Cards In My
        /// Hand" overflow dialog's button should be enabled (hand count exceeds this).</summary>
        public int CardsPerRowAtFullSize()
        {
            var containerRect = (RectTransform)cardSlotParent;
            var cardRect = cardViewPrefab.GetComponent<RectTransform>();
            float baseCardWidth = cardRect.sizeDelta.x;
            float availableWidth = containerRect.rect.width;
            return CardsPerRow(baseCardWidth, 1f, availableWidth);
        }

        /// <summary>Re-applies highlight state after a selection change that didn't re-render the hand.</summary>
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
