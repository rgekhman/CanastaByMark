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

            // 3s are never meldable (see GameRules.PointValue's comment, and
            // MeldFinder's hint logic, which already excludes them) - a black 3 is a
            // flat penalty if left in hand/foot, a red 3 is an automatic bonus banked
            // the moment it's drawn, and neither is a card a player ever holds onto to
            // meld deliberately. This was previously only documented, not actually
            // enforced here: nothing stopped a player from selecting 3+ Threes (or a
            // Three mixed with wilds) and melding them, since the generic
            // same-rank check below has no special case for rank Three.
            if (naturals.Any(c => c.Rank == Rank.Three))
                throw new InvalidOperationException("3s can never be melded.");

            if (naturals.Count == 0)
            {
                // All wild cards can meld (per Roman's request) - a wild-only group of
                // 7+ is still the special Wild Canasta (big bonus, see GameRules.
                // WildCanastaBonus), but a smaller all-wild group (3-6 cards) is now a
                // legal Basic meld too, same minimum size as any other meld, rather
                // than being rejected outright. BasisRank stays null for both - no
                // natural rank to anchor it to - which the rest of the codebase already
                // had to handle for the 7+ Wild Canasta case, so nothing downstream
                // (scoring, meld-group labeling) needed to change for this.
                if (cards.Count >= GameRules.CanastaSize)
                    return (MeldType.WildCanasta, null);
                if (cards.Count >= GameRules.MinBasicMeldSize)
                    return (MeldType.Basic, null);
                throw new InvalidOperationException("A meld needs at least 3 cards.");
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
