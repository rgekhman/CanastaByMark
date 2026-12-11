using System.Linq;

namespace Canasta.Core
{
    public static class ScoringService
    {
        /// <summary>
        /// End-of-round score for one player: canasta bonuses + melded card values
        /// + red 3s (with the 4-or-more doubling rule) + black 3 penalty - cards left
        /// in hand/foot. Does NOT include the game-end Wild Canasta penalty - that's
        /// a once-per-game adjustment, see EndOfGameWildCanastaAdjustment.
        /// </summary>
        public static int ScoreRound(PlayerState player)
        {
            int score = 0;

            foreach (var meld in player.Melds)
            {
                switch (meld.Type)
                {
                    case MeldType.CleanCanasta: score += GameRules.CleanCanastaBonus; break;
                    case MeldType.DirtyCanasta: score += GameRules.DirtyCanastaBonus; break;
                    case MeldType.WildCanasta: score += GameRules.WildCanastaBonus; break;
                }

                score += meld.Cards.Sum(c => c.PointValue);
            }

            int redThreeCount = player.RedThreesScored.Count;
            int redThreeTotal = redThreeCount * GameRules.RedThreeValue;
            if (redThreeCount >= GameRules.RedThreeDoubleThreshold) redThreeTotal *= 2;
            score += redThreeTotal;

            int blackThreeCount = player.Hand.Count(c => c.IsBlackThree) + player.Foot.Count(c => c.IsBlackThree);
            score += blackThreeCount * GameRules.BlackThreePenalty;

            int remainingCardValue = player.Hand.Sum(c => c.PointValue) + player.Foot.Sum(c => c.PointValue);
            score -= remainingCardValue;

            return score;
        }

        /// <summary>
        /// Apply once, at the end of the whole game: -2500 if the player never
        /// completed a Wild Canasta in any round; 0 otherwise (the bonus was
        /// already scored per occurrence in ScoreRound).
        /// </summary>
        public static int EndOfGameWildCanastaAdjustment(PlayerState player) =>
            player.HasAchievedWildCanastaEver ? 0 : GameRules.WildCanastaPenalty;
    }
}
