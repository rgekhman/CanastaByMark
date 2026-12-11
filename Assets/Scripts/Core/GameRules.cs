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
        // which one applies when - confirmed with Mark there's no score-bracket (or
        // other) mechanism behind them. So every player uses a single flat value,
        // every game, rather than picking amongst the five.
        public static readonly int[] MeldThresholds = { 50, 90, 120, 150, 180 };
        public const int InitialMeldThreshold = 50;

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
                    // Black 3s are scored as a flat -50 penalty (see ScoringService), not by face value.
                    // Red 3s are scored separately via RedThreeValue. This case only covers a bare
                    // face-value lookup if one is ever needed outside scoring.
                    return 5;
                default:
                    return 0;
            }
        }
    }
}
