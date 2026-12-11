using System;
using System.Collections.Generic;
using System.Linq;

namespace Canasta.Core
{
    /// <summary>
    /// Pure rules logic: meld composition, canasta classification, pile-pickup
    /// eligibility and pile-freezing. No UnityEngine dependency, so this is
    /// unit-testable on its own (see Tests/RulesEngineSmokeTest).
    /// </summary>
    public static class MeldValidator
    {
        /// <summary>
        /// Classifies a set of cards as a meld. Throws if the composition is illegal.
        /// </summary>
        public static (MeldType Type, Rank? BasisRank) Classify(IReadOnlyList<Card> cards)
        {
            if (cards == null || cards.Count == 0)
                throw new ArgumentException("A meld must contain at least one card.");

            var naturals = cards.Where(c => !c.IsWild).ToList();
            var wilds = cards.Where(c => c.IsWild).ToList();

            if (naturals.Count == 0)
            {
                if (cards.Count >= GameRules.CanastaSize)
                    return (MeldType.WildCanasta, null);
                throw new InvalidOperationException("A wild-only group must be a full 7-card Wild Canasta.");
            }

            var rank = naturals[0].Rank;
            if (naturals.Any(c => c.Rank != rank))
                throw new InvalidOperationException("All natural cards in a meld must share the same rank.");

            if (cards.Count >= GameRules.CanastaSize)
            {
                if (wilds.Count == 0) return (MeldType.CleanCanasta, rank);
                if (naturals.Count >= GameRules.MinDirtyNaturalCards) return (MeldType.DirtyCanasta, rank);
                throw new InvalidOperationException("A Dirty Canasta needs at least 4 natural cards.");
            }

            if (cards.Count >= GameRules.MinBasicMeldSize) return (MeldType.Basic, rank);

            throw new InvalidOperationException("A meld needs at least 3 cards.");
        }

        public static bool MeetsThreshold(IEnumerable<Meld> newOrExtendedMelds, int threshold) =>
            newOrExtendedMelds.Sum(m => m.PointTotal) >= threshold;

        /// <summary>
        /// Per the source rules: picking up the discard pile needs the player to have
        /// already melded, and to hold 2 natural (non-wild) cards matching the top discard's rank.
        /// This applies whether the pile is frozen or not.
        /// </summary>
        public static bool CanPickUpDiscardPile(PlayerState player, IReadOnlyList<Card> discardPile)
        {
            if (discardPile == null || discardPile.Count == 0) return false;
            if (!player.HasInitialMeld) return false;

            var top = discardPile[discardPile.Count - 1];
            int naturalMatches = player.Hand.Count(c => c.Rank == top.Rank && !c.IsWild);
            return naturalMatches >= 2;
        }

        /// <summary>A black 3 or any wild card freezes the discard pile when discarded.</summary>
        public static bool DiscardFreezesPile(Card discarded) => discarded.IsBlackThree || discarded.IsWild;
    }
}
