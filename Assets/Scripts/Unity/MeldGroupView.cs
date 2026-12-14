using UnityEngine;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>One rank's meld group inside a player's panel in the shared meld area.</summary>
    public class MeldGroupView : MonoBehaviour
    {
        [SerializeField] private Text badgeLabel;
        [SerializeField] private Transform cardRow;
        [SerializeField] private CardView cardViewPrefab;

        // Smaller than the standard 96x134 CardView size, specifically so a 7-card
        // canasta can be laid out with real gaps between cards (CardRow's spacing,
        // see BuildMeldGroupPrefab) instead of needing the heavy overlap the full
        // size would require to fit the dialog's width. HorizontalLayoutGroup sizes
        // children off their RectTransform rect, not localScale, so this has to be
        // an actual sizeDelta override, not a visual-only scale-down.
        private static readonly Vector2 CardSizeInMeldRow = new Vector2(64, 90);

        public void Render(Meld meld)
        {
            foreach (Transform child in cardRow) Destroy(child.gameObject);

            foreach (var card in meld.Cards)
            {
                var view = Instantiate(cardViewPrefab, cardRow);
                ((RectTransform)view.transform).sizeDelta = CardSizeInMeldRow;
                view.Bind(card);
            }

            if (badgeLabel == null) return;

            // Always shown now (per Roman's request) rather than only for an actual
            // 7+ card canasta - every meld gets its point total, and a canasta also
            // gets its type prefixed on. PointTotal is just the cards' own face
            // values (same number TurnController/HudController check against the
            // round's threshold) - it does NOT include the end-of-round canasta
            // bonus from ScoringService.ScoreRound, which only applies once the
            // round is scored, not per meld.
            string canastaType = meld.Type switch
            {
                MeldType.CleanCanasta => "Clean Canasta",
                MeldType.DirtyCanasta => "Dirty Canasta",
                MeldType.WildCanasta => "Wild Canasta",
                _ => null
            };
            badgeLabel.text = canastaType != null
                ? $"{canastaType} - {meld.PointTotal} pts"
                : $"{meld.PointTotal} pts";
            badgeLabel.gameObject.SetActive(true);
        }
    }
}
