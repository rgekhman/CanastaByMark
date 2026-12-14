using UnityEngine;
using UnityEngine.UI;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>Bottom-right HUD: meld threshold, running score, turn indicator.</summary>
    public class HudController : MonoBehaviour
    {
        [SerializeField] private Text thresholdLabel;
        [SerializeField] private Text scoreLabel;
        [SerializeField] private Text turnIndicatorLabel;
        [SerializeField] private Button hintButton;
        [SerializeField] private Button drawButton;
        [SerializeField] private Button meldButton;
        [SerializeField] private Button discardButton;
        [SerializeField] private Button pickUpButton;
        // Lives in the left meld column, not this panel - wired in here anyway
        // (cross-hierarchy references are already how aboutPanel/rulesPanel etc. work
        // in this project) since this is where the other button-enablement logic is.
        [SerializeField] private Button allHandCardsButton;
        [SerializeField] private Text statusLabel;
        [SerializeField] private GameObject statusBackground;
        [SerializeField] private Text selectedPointsLabel;

        // Matches the plain button color from CanastaSceneBuilder.AddButton, so the
        // Hint button blends in with the rest when there's nothing to hint at.
        private static readonly Color HintIdleColor = new Color(0.2f, 0.45f, 0.3f);
        private static readonly Color HintAvailableColor = new Color(0.85f, 0.65f, 0.1f);

        // Discard is only ever legal with exactly one card selected - cached here
        // (alongside the phase gate computed in Render) so SetSelectedPoints can
        // re-apply discardButton.interactable the instant the selection changes,
        // rather than only ever updating on the next full Render pass.
        private bool _discardPhaseOk;
        private int _lastSelectedCount;

        public void Render(PlayerState player, int runningScore, int? opponentScore, int? opponentMeldedCount, int? opponentMeldThreshold, bool isPlayerTurn, bool handOverflowing, bool hintAvailable, TurnPhase phase, int roundNumber)
        {
            // Enabled (and, via its PulsingButton, pulsing) only once the hand has more
            // cards than fit in the main row's single line - disabled otherwise, since
            // there'd be nothing extra to show in the overflow dialog.
            if (allHandCardsButton != null) allHandCardsButton.interactable = handOverflowing;

            // No longer switches to "Initial meld made" once the player's first meld
            // of the round is done - per Roman's request, the drawn threshold applies
            // to EVERY meld for the whole round now (not just the first), so that text
            // would have been misleading: the requirement never actually goes away.
            // Now also shows the opponent's threshold alongside the local player's,
            // persistently for the whole round (not just as a status-bar message that
            // fades after 10s - see GameManager.AnnounceMeldThresholds), so it's always
            // visible, not just right after the round is dealt.
            if (thresholdLabel != null)
            {
                thresholdLabel.text = opponentMeldThreshold.HasValue
                    ? $"Need {player.MeldThreshold} to meld (opp needs {opponentMeldThreshold.Value})"
                    : $"Need {player.MeldThreshold} to meld";
            }

            if (scoreLabel != null)
            {
                int localMeldedCount = 0;
                foreach (var meld in player.Melds) localMeldedCount += meld.Cards.Count;

                scoreLabel.text = opponentScore.HasValue
                    ? $"You: {runningScore} ({localMeldedCount} melded)   Opp: {opponentScore.Value} ({opponentMeldedCount ?? 0} melded)"
                    : $"Score: {runningScore} ({localMeldedCount} melded)";
            }
            // Shows the round number here instead of "Your turn"/"Waiting..." per
            // Roman's request, now that the game is round-based (see GameManager.
            // StartNextRound/DealRound) - isPlayerTurn is still passed in and used
            // below for button enablement, just no longer shown in this label.
            if (turnIndicatorLabel != null) turnIndicatorLabel.text = $"Round {roundNumber}";

            // Gate each action button to the phase it's actually legal in, so a click
            // out of turn/phase can't reach GameManager and produce a confusing
            // "didn't meet threshold, or isn't your Meld phase" message in cases where
            // the real reason was simply "wrong phase" (e.g. clicking Meld before Draw).
            bool drawPhase = isPlayerTurn && phase == TurnPhase.Draw;
            bool meldPhase = isPlayerTurn && phase == TurnPhase.Meld;
            if (drawButton != null) drawButton.interactable = drawPhase;
            if (pickUpButton != null) pickUpButton.interactable = drawPhase;
            if (meldButton != null) meldButton.interactable = meldPhase;
            // Discard's own phase gate, cached so SetDiscardInteractable (called on
            // every selection change, not just on a full Render) can re-apply it
            // without GameManager needing to recompute/pass the phase itself.
            _discardPhaseOk = drawPhase || meldPhase;
            if (discardButton != null) discardButton.interactable = _discardPhaseOk && _lastSelectedCount <= 1;

            if (hintButton != null)
            {
                hintButton.interactable = hintAvailable;
                var image = hintButton.GetComponent<Image>();
                if (image != null) image.color = hintAvailable ? HintAvailableColor : HintIdleColor;
            }
        }

        /// <summary>Shows a one-line game message (illegal move, result of an action, etc.) at the bottom of the HUD.</summary>
        public void SetStatus(string message)
        {
            if (statusLabel != null) statusLabel.text = message;
            // The status strip (and its green background) is only shown while there's
            // an actual message - GameManager clears it back to "" after 15s, which
            // hides the strip entirely instead of leaving an empty green bar up.
            if (statusBackground != null) statusBackground.SetActive(!string.IsNullOrEmpty(message));
        }

        /// <summary>Shows the combined point value of whatever hand/foot cards are currently
        /// selected, and re-applies discardButton.interactable for the new selection count
        /// (Discard is only ever legal with exactly one card selected) without waiting for
        /// the next full Render pass.</summary>
        public void SetSelectedPoints(int points, int selectedCount)
        {
            if (selectedPointsLabel != null) selectedPointsLabel.text = $"Meld points selected: {points}";

            _lastSelectedCount = selectedCount;
            if (discardButton != null) discardButton.interactable = _discardPhaseOk && selectedCount <= 1;
        }
    }
}
