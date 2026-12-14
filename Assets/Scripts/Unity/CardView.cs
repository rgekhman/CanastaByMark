using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// A single card in the hand, foot, meld area or discard pile. No art assets
    /// required: the face is a colored background + a text label ("7♥", "2",
    /// "JOKER") drawn from the Card data itself.
    ///
    /// Interaction is click-to-select, not drag-and-drop: only cards in the local
    /// player's hand/foot are made selectable (see HandView/FootView); selecting
    /// one or more and pressing "Meld Selected" / "Discard Selected" / "Pick Up
    /// Pile" on the HUD drives GameManager. Drag-and-drop is a listed future
    /// improvement in the design doc - this is the interim control scheme so the
    /// game is actually playable without it.
    ///
    /// Prefab: RectTransform + CanvasGroup + Image (background) + Text (label, child) + this script.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class CardView : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private Image background;
        [SerializeField] private Text label;
        [SerializeField] private Text pointValueLabel;
        // Diagonal gray/white-striped variant of the plain background fill, swapped in
        // only for rank Three (CardView.Bind) - they're never meldable and scored
        // completely differently from every other rank, so this makes that visually
        // obvious.
        [SerializeField] private Sprite stripedBackgroundSprite;
        // Diagonal white/light-purple striped card-back texture, swapped in for every
        // face-down card (CardView.BindFaceDown) - a separate sprite (rather than
        // retinting stripedBackgroundSprite above) because its stripe colors are baked
        // into the texture itself, and a plain Image tint can't turn a gray/white
        // stripe into a white/purple one.
        [SerializeField] private Sprite cardBackSprite;
        // "Canasta By Mark" watermark, shown at 50% opacity over every face-down card
        // back (opponent hand, hidden foot) - see CardBackLogo.png / CanastaSceneBuilder
        // GetCardBackLogoSprite. Hidden for face-up cards (CardView.Bind).
        [SerializeField] private Image cardBackLogo;

        public Card Card { get; private set; }
        public bool IsFaceDown { get; private set; }
        public bool IsSelected { get; private set; }

        public event System.Action<CardView> Clicked;

        private bool _selectable;
        private Color _baseColor;
        private Sprite _plainBackgroundSprite;

        private static readonly Color RedColor = new Color(0.78f, 0.12f, 0.12f);
        private static readonly Color BlackColor = new Color(0.12f, 0.12f, 0.12f);
        private static readonly Color WildColor = new Color(0.07f, 0.35f, 0.75f);
        private static readonly Color CardFaceColor = Color.white;
        // White tint (not a tinting color at all) - cardBackSprite's white/light-purple
        // stripes are baked into the texture, so the tint just needs to stay neutral.
        private static readonly Color CardBackColor = Color.white;
        private static readonly Color SelectedTint = new Color(1f, 0.85f, 0.3f);

        /// <summary>Binds a face-up card: background turns white, label shows rank + suit.</summary>
        public void Bind(Card card)
        {
            Card = card;
            IsFaceDown = false;
            IsSelected = false;
            _baseColor = CardFaceColor;

            if (background != null)
            {
                background.color = _baseColor;
                if (_plainBackgroundSprite == null) _plainBackgroundSprite = background.sprite;
                background.sprite = (card.Rank == Rank.Three && stripedBackgroundSprite != null)
                    ? stripedBackgroundSprite
                    : _plainBackgroundSprite;
            }
            if (label != null)
            {
                label.gameObject.SetActive(true);
                label.text = Describe(card);
                label.color = card.IsWild ? WildColor : (IsRedSuit(card.Suit) ? RedColor : BlackColor);
            }
            if (pointValueLabel != null)
            {
                pointValueLabel.gameObject.SetActive(true);
                pointValueLabel.text = card.PointValue.ToString();
            }
            if (cardBackLogo != null) cardBackLogo.gameObject.SetActive(false);
        }

        /// <summary>Binds a face-down placeholder (opponent hand / hidden foot) - no card data shown, never selectable.</summary>
        public void BindFaceDown()
        {
            Card = null;
            IsFaceDown = true;
            IsSelected = false;
            _baseColor = CardBackColor;

            if (background != null)
            {
                background.color = _baseColor;
                if (_plainBackgroundSprite == null) _plainBackgroundSprite = background.sprite;
                background.sprite = cardBackSprite != null ? cardBackSprite : _plainBackgroundSprite;
            }
            if (label != null) label.gameObject.SetActive(false);
            if (pointValueLabel != null) pointValueLabel.gameObject.SetActive(false);
            if (cardBackLogo != null) cardBackLogo.gameObject.SetActive(true);
            SetSelectable(false);
        }

        /// <summary>Only cards in the local player's hand/foot should be selectable.</summary>
        public void SetSelectable(bool selectable)
        {
            _selectable = selectable;
            if (!selectable) SetSelected(false);
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            if (background != null) background.color = selected ? Color.Lerp(_baseColor, SelectedTint, 0.6f) : _baseColor;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!_selectable) return;
            Clicked?.Invoke(this);
        }

        private static bool IsRedSuit(Suit suit) => suit == Suit.Hearts || suit == Suit.Diamonds;

        private static string Describe(Card card)
        {
            if (card.IsJoker) return "JKR";

            string rankText = card.Rank switch
            {
                Rank.Ten => "10",
                Rank.Jack => "J",
                Rank.Queen => "Q",
                Rank.King => "K",
                Rank.Ace => "A",
                Rank.Two => "2",
                Rank.Three => "3",
                // Four..Nine: enum values 1..6, so (int)rank + 3 gives 4..9.
                _ => ((int)card.Rank + 3).ToString()
            };

            string suitSymbol = card.Suit switch
            {
                Suit.Clubs => "♣",
                Suit.Diamonds => "♦",
                Suit.Hearts => "♥",
                Suit.Spades => "♠",
                _ => ""
            };

            return rankText + suitSymbol;
        }
    }
}
