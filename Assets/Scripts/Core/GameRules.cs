using System;

namespace Canasta.Core
{
    /// <summary>
    /// Constants taken from the "Canasta by Mark" house rules doc.
    /// See the design doc's "Rules clarifications" section for how the ambiguous
    /// bits (deck composition notation, meld thresholds, pile pickup) were resolved.
    /// </summary>
    public static class GameRules
    {
        // The source rules doc just lists these five numbers with no attached rule for
        // which one applies when. Originally (confirmed with Mark) that meant no
        // score-bracket mechanism at all - every player used a single flat value,
        // every game. Per Roman's later request this is now a per-round token draw
        // instead: see PlayerState.AvailableMeldThresholds and GameManager.DealRound.
        public static readonly int[] MeldThresholds = { 50, 90, 120, 150, 180 };

        public const int CleanCanastaBonus = 500;
        public const int DirtyCanastaBonus = 300;
        public const int WildCanastaBonus = 2500;
        public const int WildCanastaPenalty = -2500;
        public const int BlackThreePenalty = -50;
        public const int RedThreeValue = 100;
        public const int RedThreeDoubleThreshold = 4;

        public const int HandSize = 13;
        public const int FootSize = 13;
        public const int CanastaSize = 7;
        public const int MinBasicMeldSize = 3;
        public const int MinDirtyNaturalCards = 4;

        /// <summary>
        /// "N +1 decks" from the source rules = N+1 standard 52-card decks.
        /// Confirmed against the 2-player example: 2+1 = 3 decks (156) + 6 jokers = 162.
        /// </summary>
        public static (int Decks, int Jokers) DeckComposition(int playerCount)
        {
            switch (playerCount)
            {
                case 2: return (3, 6);    // 156 + 6 = 162
                case 3: return (7, 14);   // 364 + 14 = 378
                case 4: return (9, 18);   // 468 + 18 = 486
                default:
                    throw new ArgumentOutOfRangeException(nameof(playerCount), "Canasta by Mark supports 2-4 players.");
            }
        }

        public static int PointValue(Rank rank)
        {
            switch (rank)
            {
                case Rank.Four:
                case Rank.Five:
                case Rank.Six:
                case Rank.Seven:
                case Rank.Eight:
                    return 5;
                case Rank.Nine:
                case Rank.Ten:
                case Rank.Jack:
                case Rank.Queen:
                case Rank.King:
                    return 10;
                case Rank.Ace:
                    return 20;
                case Rank.Two:
                    return 25;
                case Rank.Joker:
                    return 50;
                case Rank.Three:
                    // 3s are never meldable and have no generic "point value" - a black 3
                    // left in hand/foot is a flat BlackThreePenalty, a red 3 is scored via
                    // RedThreeValue, and neither should ALSO be counted by
                    // ScoringService's "remainingCardValue" (player.Hand.Sum(c =>
                    // c.PointValue) + ...) at the end of a round. Returning 5 here used to
                    // do exactly that - double-penalizing a black 3 left in hand (-50 flat
                    // AND -5 more via remainingCardValue) and showing a misleading "5" on
                    // the card's point-value badge in the UI, even though a 3 can't
                    // contribute to a meld at all.
                    return 0;
                default:
                    return 0;
            }
        }
    }
}
