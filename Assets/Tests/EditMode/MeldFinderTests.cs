using System.Linq;
using Canasta.Core;
using NUnit.Framework;

namespace Canasta.Core.Tests
{
    public class MeldFinderTests
    {
        private static Card N(Rank rank, Suit suit = Suit.Clubs) => new Card(suit, rank);
        private static Card Two() => new Card(Suit.Hearts, Rank.Two);
        private static Card Joker() => new Card(Suit.Joker, Rank.Joker);

        [Test]
        public void NaturalGroupsByRank_ExcludesShortGroupsThreesAndWilds()
        {
            var player = new PlayerState();
            player.Hand.Add(N(Rank.Seven));
            player.Hand.Add(N(Rank.Seven)); // only 2 - below MinBasicMeldSize
            player.Hand.Add(N(Rank.Three)); // Threes never group
            player.Hand.Add(Two());
            player.Hand.Add(Two());
            player.Hand.Add(Two()); // 3 wilds - still excluded, wilds never group

            Assert.AreEqual(0, MeldFinder.NaturalGroupsByRank(player).Count);
        }

        [Test]
        public void NaturalGroupsByRank_IncludesGroupsOfThreeOrMore()
        {
            var player = new PlayerState();
            player.Hand.Add(N(Rank.Seven));
            player.Hand.Add(N(Rank.Seven));
            player.Hand.Add(N(Rank.Seven));

            var groups = MeldFinder.NaturalGroupsByRank(player);
            Assert.AreEqual(1, groups.Count);
            Assert.AreEqual(3, groups[Rank.Seven].Count);
        }

        [Test]
        public void BestNaturalGroup_PicksHighestValueGroup()
        {
            var player = new PlayerState();
            player.Hand.Add(N(Rank.Four));
            player.Hand.Add(N(Rank.Four));
            player.Hand.Add(N(Rank.Four)); // 3 * 5 = 15
            player.Hand.Add(N(Rank.King));
            player.Hand.Add(N(Rank.King));
            player.Hand.Add(N(Rank.King)); // 3 * 10 = 30

            var best = MeldFinder.BestNaturalGroup(player);
            Assert.IsNotNull(best);
            Assert.IsTrue(best.All(c => c.Rank == Rank.King));
        }

        [Test]
        public void BestInitialMeld_PadsShortNaturalGroupWithWildsToClearThreshold()
        {
            // Regression: BestInitialMeld used to only ever start from
            // NaturalGroupsByRank (3+ naturals required before any wild padding), so
            // a hand with just a PAIR plus plenty of wilds could never be suggested as
            // an initial meld, even when wild-padding it would easily clear the
            // threshold.
            var player = new PlayerState { MeldThreshold = 50 };
            player.Hand.Add(N(Rank.Ace));
            player.Hand.Add(N(Rank.Ace)); // 2 naturals, 20 each = 40
            player.Hand.Add(Two());        // wild, 25
            player.Hand.Add(Joker());      // wild, 50

            var best = MeldFinder.BestInitialMeld(player);
            Assert.IsNotNull(best);
            Assert.AreEqual(3, best.Count);
            Assert.GreaterOrEqual(best.Sum(c => c.PointValue), player.MeldThreshold);
            var (type, rank) = MeldValidator.Classify(best);
            Assert.AreEqual(MeldType.Basic, type);
            Assert.AreEqual(Rank.Ace, rank);
        }

        [Test]
        public void BestAnyMeld_CompletesDirtyCanastaWhenHandHasEnoughNaturalsAndWilds()
        {
            // Regression: Hint used to stop at the bare 3-card minimum and never
            // consider completing a Dirty Canasta even when the hand had enough
            // wilds to reach 7.
            var player = new PlayerState();
            player.Hand.Add(N(Rank.Five));
            player.Hand.Add(N(Rank.Five));
            player.Hand.Add(N(Rank.Five));
            player.Hand.Add(N(Rank.Five)); // 4 naturals
            player.Hand.Add(Two());
            player.Hand.Add(Two());
            player.Hand.Add(Joker());      // 3 wilds -> 4 + 3 = 7

            var best = MeldFinder.BestAnyMeld(player);
            Assert.IsNotNull(best);
            Assert.AreEqual(7, best.Count);
            var (type, _) = MeldValidator.Classify(best);
            Assert.AreEqual(MeldType.DirtyCanasta, type);
        }

        [Test]
        public void BestAnyMeld_FindsWildCanastaFromAnAllWildHand()
        {
            // Regression: Hint used to never consider an all-wild Wild Canasta at all.
            var player = new PlayerState();
            for (int i = 0; i < 4; i++) player.Hand.Add(Two());
            for (int i = 0; i < 3; i++) player.Hand.Add(Joker());

            var best = MeldFinder.BestAnyMeld(player);
            Assert.IsNotNull(best);
            Assert.AreEqual(7, best.Count);
            var (type, _) = MeldValidator.Classify(best);
            Assert.AreEqual(MeldType.WildCanasta, type);
        }

        [Test]
        public void BestInitialMeld_AllWildHand_CountsTowardThreshold()
        {
            var player = new PlayerState { MeldThreshold = 50 };
            for (int i = 0; i < 7; i++) player.Hand.Add(Joker()); // 7 * 50 = 350

            var best = MeldFinder.BestInitialMeld(player);
            Assert.IsNotNull(best);
            Assert.AreEqual(7, best.Count);
            var (type, _) = MeldValidator.Classify(best);
            Assert.AreEqual(MeldType.WildCanasta, type);
        }

        [Test]
        public void FindAnyLegalMeld_BeforeInitialMeld_RespectsThreshold()
        {
            var player = new PlayerState { MeldThreshold = 50, HasInitialMeld = false };
            player.Hand.Add(N(Rank.Four));
            player.Hand.Add(N(Rank.Four));
            player.Hand.Add(N(Rank.Four)); // 3 * 5 = 15, below the 50 threshold, no wilds to pad with

            Assert.IsNull(MeldFinder.FindAnyLegalMeld(player));
        }

        [Test]
        public void FindAnyLegalMeld_AfterInitialMeld_StillRespectsThreshold()
        {
            // Was "...IgnoresThreshold" - per Roman's request, every meld (not just
            // the player's first one of the round) now has to clear the drawn
            // threshold, so HasInitialMeld being true no longer exempts a meld
            // attempt from the check.
            var player = new PlayerState { MeldThreshold = 50, HasInitialMeld = true };
            player.Hand.Add(N(Rank.Four));
            player.Hand.Add(N(Rank.Four));
            player.Hand.Add(N(Rank.Four)); // 3 * 5 = 15, still below the 50 threshold, no wilds to pad with

            Assert.IsNull(MeldFinder.FindAnyLegalMeld(player));
        }
    }
}
