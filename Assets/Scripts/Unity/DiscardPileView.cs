using UnityEngine;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>Discard pile, right of center: top card face-up (via a CardView), padlock icon when frozen.</summary>
    public class DiscardPileView : MonoBehaviour
    {
        [SerializeField] private CardView topCardView;
        [SerializeField] private GameObject emptyPlaceholder;
        [SerializeField] private GameObject frozenIcon;

        public void Render(Card topCard, bool frozen)
        {
            bool hasCard = topCard != null;

            if (topCardView != null)
            {
                topCardView.gameObject.SetActive(hasCard);
                if (hasCard) topCardView.Bind(topCard);
            }

            if (emptyPlaceholder != null) emptyPlaceholder.SetActive(!hasCard);
            if (frozenIcon != null) frozenIcon.SetActive(frozen);
        }
    }
}
