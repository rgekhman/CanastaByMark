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
        /// ranks with 3+ copies. TurnController.TryMeld has no rule against melding a
        /// rank the player has already melded this round (it just adds another
        /// separate meld of that rank - there's no "extend the existing table meld"
        /// call, but nothing stops a second one either), so this used to wrongly
        /// filter those ranks out here, leaving Hint with nothing to suggest right
        /// after a meld even when more of that same rank - or any rank - were still
        /// meldable.
        /// </summary>
        public static Dictionary<Rank, List<Card>> NaturalGroupsByRank(PlayerState player)
        {
            return player.Hand
                .Where(c => !c.IsWild && c.Rank != Rank.Three)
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
        /// The best meld, wild-padded as needed (Twos spent before Jokers, no cap -
        /// RULES.md allows "any number of wild cards" in a basic meld), that both
        /// reaches 3+ cards and clears this player's initial-meld threshold, or null
        /// if nothing in hand can. Starts from groups with as few as 1 natural card
        /// (NaturalGroupsByRank alone would miss a hand like "a pair of Aces + wilds"
        /// entirely, since that pair has only 2 naturals, never reaching the 3+
        /// NaturalGroupsByRank itself requires before any wild padding happens), and
        /// prefers completing a Clean/Dirty Canasta over a plain meld when the hand
        /// has enough cards for one (see BuildMeldForRank).
        /// </summary>
        public static List<Card> BestInitialMeld(PlayerState player)
        {
            var groups = NaturalGroupsByRankIncludingShortGroups(player);
            var wilds = OrderedWilds(player);

            List<Card> best = null;
            int bestTotal = 0;

            foreach (var naturals in groups.Values)
            {
                var candidate = BuildMeldForRank(naturals, wilds, player.MeldThreshold);
                if (candidate == null) continue;
                int total = candidate.Sum(c => c.PointValue);
                if (total < player.MeldThreshold) continue;

                if (best == null || total > bestTotal)
                {
                    best = candidate;
                    bestTotal = total;
                }
            }

            // An all-wild hand can also clear the threshold as a Wild Canasta on its own.
            var wildCanasta = BestWildCanasta(player);
            if (wildCanasta != null)
            {
                int total = wildCanasta.Sum(c => c.PointValue);
                if (total >= player.MeldThreshold && (best == null || total > bestTotal))
                {
                    best = wildCanasta;
                }
            }

            return best;
        }

        /// <summary>
        /// The best legal meld obtainable right now with no threshold to clear: a
        /// natural group of 3+, or - per RULES.md ("a basic meld is 3 or more cards
        /// of the same rank, plus any number of wild cards, as long as natural cards
        /// of a single rank are present") - a smaller natural group (as few as 1
        /// card) topped up with wild cards to reach 3. Also considers a Clean, Dirty
        /// or Wild Canasta whenever the hand has enough cards to complete one (see
        /// BuildMeldForRank / BestWildCanasta) - BestNaturalGroup alone only ever
        /// finds plain natural groups, never a wild-padded or all-wild meld.
        /// </summary>
        public static List<Card> BestAnyMeld(PlayerState player)
        {
            var naturalsByRank = NaturalGroupsByRankIncludingShortGroups(player);
            var wilds = OrderedWilds(player);

            List<Card> best = null;
            int bestTotal = 0;

            foreach (var naturals in naturalsByRank.Values)
            {
                var candidate = BuildMeldForRank(naturals, wilds, minTotal: 0);
                if (candidate == null) continue;

                int total = candidate.Sum(c => c.PointValue);
                if (best == null || total > bestTotal)
                {
                    best = candidate;
                    bestTotal = total;
                }
            }

            var wildCanasta = BestWildCanasta(player);
            if (wildCanasta != null)
            {
                int total = wildCanasta.Sum(c => c.PointValue);
                if (best == null || total > bestTotal)
                {
                    best = wildCanasta;
                }
            }

            return best;
        }

        /// <summary>
        /// Builds the best legal meld for one rank's natural cards plus the player's
        /// available wilds. Prefers completing a Clean Canasta (7+ naturals, no wilds
        /// added - mixing in a wild would only demote it to Dirty) or a Dirty Canasta
        /// (4+ naturals topped up to 7 with wilds) when the hand has enough cards for
        /// one; otherwise pads up to a plain Basic meld. Never returns an illegal mix -
        /// MeldValidator.Classify throws on a 7+ card set with 1-3 naturals that isn't
        /// all-wild, so anything short of Dirty-eligible is capped at 6 cards even
        /// when more wilds are available and minTotal isn't cleared yet. Keeps padding
        /// with wilds (within that cap) until minTotal is met, for the initial-meld
        /// threshold check; pass 0 when there's no threshold to clear.
        /// </summary>
        private static List<Card> BuildMeldForRank(List<Card> naturals, List<Card> wilds, int minTotal)
        {
            var cards = new List<Card>(naturals);

            if (naturals.Count >= GameRules.CanastaSize)
            {
                // Already a Clean Canasta by itself - leave the wilds for elsewhere.
                return cards;
            }

            if (naturals.Count >= GameRules.MinDirtyNaturalCards
                && naturals.Count + wilds.Count >= GameRules.CanastaSize)
            {
                int wildsToAdd = GameRules.CanastaSize - naturals.Count;
                cards.AddRange(wilds.Take(wildsToAdd));
                return cards;
            }

            int wildsNeeded = GameRules.MinBasicMeldSize - naturals.Count;
            if (wildsNeeded > wilds.Count) return null;

            int wildIndex = 0;
            if (wildsNeeded > 0)
            {
                cards.AddRange(wilds.Take(wildsNeeded));
                wildIndex = wildsNeeded;
            }

            while (cards.Sum(c => c.PointValue) < minTotal
                   && cards.Count < GameRules.CanastaSize - 1
                   && wildIndex < wilds.Count)
            {
                cards.Add(wilds[wildIndex]);
                wildIndex++;
            }

            return cards.Count >= GameRules.MinBasicMeldSize ? cards : null;
        }

        /// <summary>All wild cards in hand, if there are enough for a 7+ card Wild Canasta
        /// (no naturals at all - MeldValidator.Classify's only all-wild case), else null.</summary>
        private static List<Card> BestWildCanasta(PlayerState player)
        {
            var wilds = player.Hand.Where(c => c.IsWild).ToList();
            return wilds.Count >= GameRules.CanastaSize ? wilds : null;
        }

        /// <summary>Like NaturalGroupsByRank, but keeps ranks with fewer than 3 copies too,
        /// since BuildMeldForRank can top a short group up with wilds.</summary>
        private static Dictionary<Rank, List<Card>> NaturalGroupsByRankIncludingShortGroups(PlayerState player) =>
            player.Hand
                .Where(c => !c.IsWild && c.Rank != Rank.Three)
                .GroupBy(c => c.Rank)
                .ToDictionary(g => g.Key, g => g.ToList());

        /// <summary>This player's wild cards, Twos spent before Jokers.</summary>
        private static List<Card> OrderedWilds(PlayerState player) =>
            player.Hand.Where(c => c.IsWild)
                .OrderBy(c => c.Rank == Rank.Two ? 0 : 1)
                .ToList();

        /// <summary>
        /// Any single legal meld this player could lay down right now. Always
        /// threshold-aware (BestInitialMeld) now, not just before the player's first
        /// meld of the round - per Roman's request, the drawn threshold applies to
        /// EVERY meld for the whole round, so there's no longer a "no threshold to
        /// clear" case once the initial meld is out of the way (that's what
        /// BestAnyMeld below used to be for; it's kept for its own tests/possible
        /// future use, but no longer called from here). Null if nothing in hand
        /// clears the current threshold.
        /// </summary>
        public static List<Card> FindAnyLegalMeld(PlayerState player) => BestInitialMeld(player);
    }
}
