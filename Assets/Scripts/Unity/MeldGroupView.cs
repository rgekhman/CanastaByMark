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

        public void Render(Meld meld)
        {
            foreach (Transform child in cardRow) Destroy(child.gameObject);

            foreach (var card in meld.Cards)
            {
                var view = Instantiate(cardViewPrefab, cardRow);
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
