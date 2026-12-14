using System.Collections.Generic;

namespace Canasta.Core
{
    public class PlayerState
    {
        public List<Card> Hand { get; } = new List<Card>();
        public List<Card> Foot { get; } = new List<Card>();
        public bool FootInPlay { get; set; }

        public List<Meld> Melds { get; } = new List<Meld>();
        public List<Card> RedThreesScored { get; } = new List<Card>();

        public bool HasInitialMeld { get; set; }
        /// <summary>
        /// The initial-meld point requirement for THIS round - randomly drawn each
        /// round from AvailableMeldThresholds (see GameManager.DealRound), not a
        /// fixed game-wide value anymore (per Roman's request).
        /// </summary>
        public int MeldThreshold { get; set; }
        public bool HasGoneOut { get; set; }

        /// <summary>
        /// Meld-threshold tokens (see GameRules.MeldThresholds: 50/90/120/150/180)
        /// this player still has available to draw from. Starts as the full set for
        /// a brand-new game and is carried forward - not reset - round to round
        /// (GameManager.StartNextRound) within the same game. A token is removed the
        /// instant it's actually used for a successful initial meld, not merely
        /// drawn (TurnController.TryMeld); if that empties the list, it's
        /// immediately refilled back to the full set (per Roman's request).
        /// </summary>
        public List<int> AvailableMeldThresholds { get; set; } = new List<int>(GameRules.MeldThresholds);

        /// <summary>
        /// Tracks whether this player has ever completed a Wild Canasta during the game.
        /// The +2500 bonus is scored per occurrence (see ScoringService.ScoreRound); the
        /// -2500 penalty only applies once, at game end, if this is still false.
        /// </summary>
        public bool HasAchievedWildCanastaEver { get; set; }

        /// <summary>
        /// Cumulative score across rounds within the current game - banked (via
        /// ScoringService.ScoreRound) by TurnController whenever a round ends, whether
        /// by someone going out or by the new "no cards left to play" rule (see
        /// TurnController.TryEndRoundIfExhausted). A brand-new game starts every
        /// player at 0 (GameManager.StartNewGame).
        /// </summary>
        public int TotalScore { get; set; }

        public bool HandAndFootEmpty => Hand.Count == 0 && Foot.Count == 0;
    }
}
