using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// A single card in the hand, foot, meld area or discard pile, laid out like a
    /// classic playing card per Roman's request: a big suit icon centered on the
    /// face, plus a small rank-over-suit badge in the top-left corner (rank text
    /// above a small copy of the same suit icon). The Joker has no real suit, so the
    /// center instead shows a jester illustration (jokerIllustration) with "JOKER"
    /// baked into the art itself, and the corner badge (cornerRankLabel /
    /// cornerSuitIcon) is hidden entirely rather than showing a second "JOKER".
    /// Suit icons and the Joker illustration are both real image assets
    /// (Assets/Art/Suit*.png, Assets/Art/JokerIllustration.png - see
    /// CanastaSceneBuilder.GetSuitIconSprite / GetJokerIllustrationSprite), tinted
    /// red/black (suits only) here in Bind - not a Unicode suit glyph in text, which
    /// doesn't render reliably across platforms (see GetSuitIconSprite's doc comment).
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
        [SerializeField] private Text pointValueLabel;
        // Big centered suit icon - the card's main face content for a real card.
        [SerializeField] private Image centerSuitIcon;
        // Shown instead of centerSuitIcon, Joker only - there's no real suit to draw,
        // so a jester illustration (Assets/Art/JokerIllustration.png - see
        // CanastaSceneBuilder.GetJokerIllustrationSprite) takes its place instead.
        [SerializeField] private Image jokerIllustration;
        // Top-left corner badge: rank text above a small copy of the same suit icon.
        // Both hidden entirely for the Joker (see Bind) - jokerIllustration's art
        // already spells "JOKER" on its own, so a corner badge here is redundant.
        [SerializeField] private Text cornerRankLabel;
        [SerializeField] private Image cornerSuitIcon;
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
        // Drawn (not text) suit icon artwork - see CanastaSceneBuilder.
        // GetSuitIconSprite. Bind picks the right one of these four by card.Suit and
        // assigns it to both centerSuitIcon and cornerSuitIcon above (same sprite,
        // two differently-sized copies), tinted red/black.
        [SerializeField] private Sprite clubsIconSprite;
        [SerializeField] private Sprite diamondsIconSprite;
        [SerializeField] private Sprite heartsIconSprite;
        [SerializeField] private Sprite spadesIconSprite;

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

        /// <summary>Binds a face-up card: background turns white, big suit icon
        /// centered on the face, rank-over-suit badge in the top-left corner.</summary>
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

            Color suitColor = card.IsWild ? WildColor : (IsRedSuit(card.Suit) ? RedColor : BlackColor);
            // Joker has no real suit (Suit.Joker) - no icon, null here means both
            // centerSuitIcon and cornerSuitIcon get hidden below; jokerIllustration
            // and cornerRankLabel's "JKR" text carry the Joker instead.
            Sprite suitSprite = card.Suit switch
            {
                Suit.Clubs => clubsIconSprite,
                Suit.Diamonds => diamondsIconSprite,
                Suit.Hearts => heartsIconSprite,
                Suit.Spades => spadesIconSprite,
                _ => null
            };

            if (centerSuitIcon != null)
            {
                centerSuitIcon.sprite = suitSprite;
                centerSuitIcon.color = suitColor;
                centerSuitIcon.gameObject.SetActive(suitSprite != null);
            }
            if (jokerIllustration != null) jokerIllustration.gameObject.SetActive(card.IsJoker);

            if (cornerRankLabel != null)
            {
                // Hidden for the Joker - jokerIllustration's artwork already spells
                // "JOKER" itself (baked into the image, top and bottom), so a second
                // "JOKER" in the corner was redundant and has been dropped.
                cornerRankLabel.gameObject.SetActive(!card.IsJoker);
                if (!card.IsJoker)
                {
                    cornerRankLabel.text = Describe(card);
                    cornerRankLabel.color = suitColor;
                }
            }
            if (cornerSuitIcon != null)
            {
                cornerSuitIcon.sprite = suitSprite;
                cornerSuitIcon.color = suitColor;
                cornerSuitIcon.gameObject.SetActive(suitSprite != null);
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
            if (centerSuitIcon != null) centerSuitIcon.gameObject.SetActive(false);
            if (jokerIllustration != null) jokerIllustration.gameObject.SetActive(false);
            if (cornerRankLabel != null) cornerRankLabel.gameObject.SetActive(false);
            if (cornerSuitIcon != null) cornerSuitIcon.gameObject.SetActive(false);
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

            // Rank only now - the suit is shown as a drawn icon (centerSuitIcon /
            // cornerSuitIcon, set in Bind above) instead of text. This used to append
            // a Unicode suit symbol
            // (♣♦♥♠) to this same string, but those glyphs render fine in the Editor
            // (broader font fallback there) and silently vanish in a WebGL build,
            // since Unity's built-in WebGL font only embeds a basic Latin glyph
            // subset and drops anything outside it rather than showing a placeholder
            // box (per Roman's report: cards showed rank only, no suit, once shared
            // as a WebGL build). A plain ASCII letter would have dodged that, but
            // Roman asked for an actual graphic instead - see CanastaSceneBuilder.
            // GetSuitIconSprite for how it's drawn (procedurally, no font/glyph
            // dependency at all, so this can't recur on any platform).
            return rankText;
        }
    }
}
