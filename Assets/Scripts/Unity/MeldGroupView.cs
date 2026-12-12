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

            badgeLabel.text = meld.Type switch
            {
                MeldType.CleanCanasta => "Clean Canasta",
                MeldType.DirtyCanasta => "Dirty Canasta",
                MeldType.WildCanasta => "Wild Canasta",
                _ => string.Empty
            };
            badgeLabel.gameObject.SetActive(meld.IsCanasta);
        }
    }
}
