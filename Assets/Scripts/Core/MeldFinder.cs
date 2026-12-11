using System.Collections.Generic;
using System.Linq;

namespace Canasta.Core
{
    /// <summary>
    /// Finds legal meld candidates in a player's hand - the same rank-grouping logic
    /// SimpleOpponentAi uses to decide its own moves, pulled out here so the local
    /// player's "Hint" button can point at an identical, guaranteed-legal combination
    /// instead of re-implementing (and possibly drifting from) the AI's rules.
    /// Read-only: nothing here mutates GameState/PlayerState or touches TurnController.
    /// </summary>
    public static class MeldFinder
    {
        /// <summary>
        /// Natural (non-wild), non-Three cards in hand, grouped by rank, kept only for
        /// ranks with 3+ copies that this player hasn't already melded (there's no
        /// TurnController call to extend an existing table meld, only to create a new one).
        /// </summary>
        public static Dictionary<Rank, List<Card>> NaturalGroupsByRank(PlayerState player)
        {
            var meldedRanks = new HashSet<Rank>(player.Melds
                .Where(m => m.BasisRank.HasValue)
                .Select(m => m.BasisRank.Value));

            return player.Hand
                .Where(c => !c.IsWild && c.Rank != Rank.Three && !meldedRanks.Contains(c.Rank))
                .GroupBy(c => c.Rank)
                .Where(g => g.Count() >= GameRules.MinBasicMeldSize)
                .ToDictionary(g => g.Key, g => g.ToList());
        }

        /// <summary>The highest-value plain natural group (no wilds) currently available, or null.</summary>
        public static List<Card> BestNaturalGroup(PlayerState player)
        {
            var groups = NaturalGroupsByRank(player);
            if (groups.Count == 0) return null;
            return groups.Values.OrderByDescending(g => g.Sum(c => c.PointValue)).First();
        }

        /// <summary>
        /// The best natural group, wild-padded (up to 2 wilds, Twos spent before Jokers)
        /// if needed to clear this player's initial-meld threshold, or null if nothing
        /// in hand can reach it.
        /// </summary>
        public static List<Card> BestInitialMeld(PlayerState player)
        {
            var groups = NaturalGroupsByRank(player);
            if (groups.Count == 0) return null;

            var availableWilds = player.Hand.Where(c => c.IsWild)
                .OrderBy(c => c.Rank == Rank.Two ? 0 : 1)
                .ToList();

            List<Card> best = null;
            int bestTotal = 0;

            foreach (var naturals in groups.Values)
            {
                var cards = new List<Card>(naturals);
                int wildsUsed = 0;

                while (cards.Sum(c => c.PointValue) < player.MeldThreshold
                       && wildsUsed < 2 && wildsUsed < availableWilds.Count)
                {
                    cards.Add(availableWilds[wildsUsed]);
                    wildsUsed++;
                }

                int total = cards.Sum(c => c.PointValue);
                if (total < player.MeldThreshold) continue;

                if (best == null || total > bestTotal)
                {
                    best = cards;
                    bestTotal = total;
                }
            }

            return best;
        }

        /// <summary>
        /// Any single legal meld this player could lay down right now: the
        /// threshold-aware search if they haven't made their initial meld yet,
        /// otherwise any natural group. Null if nothing in hand qualifies.
        /// </summary>
        public static List<Card> FindAnyLegalMeld(PlayerState player) =>
            !player.HasInitialMeld ? BestInitialMeld(player) : BestNaturalGroup(player);
    }
}
