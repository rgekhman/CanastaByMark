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
        public int MeldThreshold { get; set; }
        public bool HasGoneOut { get; set; }

        /// <summary>
        /// Tracks whether this player has ever completed a Wild Canasta during the game.
        /// The +2500 bonus is scored per occurrence (see ScoringService.ScoreRound); the
        /// -2500 penalty only applies once, at game end, if this is still false.
        /// </summary>
        public bool HasAchievedWildCanastaEver { get; set; }

        public bool HandAndFootEmpty => Hand.Count == 0 && Foot.Count == 0;
    }
}
