using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Renders the foot. Stays hidden (a face-down counter is enough) until the
    /// player's hand empties and FootInPlay flips true, per the Turn structure
    /// section. Once revealed for the local player, its cards are click-to-select
    /// the same way the hand's are.
    /// </summary>
    public class FootView : MonoBehaviour
    {
        [SerializeField] private GameObject facedownCounterRoot;
        [SerializeField] private Text facedownCounterLabel;
        [SerializeField] private Transform cardSlotParent;
        [SerializeField] private CardView cardViewPrefab;
        [SerializeField] private bool allowSelection;

        public event System.Action<Card> OnCardClicked;

        private readonly List<CardView> _spawned = new List<CardView>();

        public void Render(PlayerState player)
        {
            bool revealed = player.FootInPlay;
            if (facedownCounterRoot != null) facedownCounterRoot.SetActive(!revealed);
            if (cardSlotParent != null) cardSlotParent.gameObject.SetActive(revealed);
            if (!revealed && facedownCounterLabel != null)
            {
                facedownCounterLabel.text = $"Foot (hidden) - {player.Foot.Count} cards";
            }

            foreach (var view in _spawned) Destroy(view.gameObject);
            _spawned.Clear();

            if (!revealed) return;

            foreach (var card in player.Foot)
            {
                var view = Instantiate(cardViewPrefab, cardSlotParent);
                view.Bind(card);
                view.SetSelectable(allowSelection);
                if (allowSelection) view.Clicked += HandleClicked;
                _spawned.Add(view);
            }
        }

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
