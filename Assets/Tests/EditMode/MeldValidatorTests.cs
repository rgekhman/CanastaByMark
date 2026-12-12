using System;
using System.Collections.Generic;
using Canasta.Core;
using NUnit.Framework;

namespace Canasta.Core.Tests
{
    public class MeldValidatorTests
    {
        private static Card N(Rank rank, Suit suit = Suit.Clubs) => new Card(suit, rank);
        private static Card Two() => new Card(Suit.Hearts, Rank.Two);
        private static Card Joker() => new Card(Suit.Joker, Rank.Joker);

        [Test]
        public void Classify_ThreeSameRank_IsBasic()
        {
            var cards = new List<Card> { N(Rank.Seven), N(Rank.Seven), N(Rank.Seven) };
            var (type, rank) = MeldValidator.Classify(cards);
            Assert.AreEqual(MeldType.Basic, type);
            Assert.AreEqual(Rank.Seven, rank);
        }

        [Test]
        public void Classify_SevenNaturalsNoWilds_IsCleanCanasta()
        {
            var cards = new List<Card>();
            for (int i = 0; i < 7; i++) cards.Add(N(Rank.King));
            var (type, _) = MeldValidator.Classify(cards);
            Assert.AreEqual(MeldType.CleanCanasta, type);
        }

        [Test]
        public void Classify_FourNaturalsPlusThreeWilds_IsDirtyCanasta()
        {
            var cards = new List<Card> { N(Rank.Nine), N(Rank.Nine), N(Rank.Nine), N(Rank.Nine), Two(), Two(), Joker() };
            var (type, rank) = MeldValidator.Classify(cards);
            Assert.AreEqual(MeldType.DirtyCanasta, type);
            Assert.AreEqual(Rank.Nine, rank);
        }

        [Test]
        public void Classify_SevenWildsNoNaturals_IsWildCanasta()
        {
            var cards = new List<Card>();
            for (int i = 0; i < 7; i++) cards.Add(Joker());
            var (type, rank) = MeldValidator.Classify(cards);
            Assert.AreEqual(MeldType.WildCanasta, type);
            Assert.IsNull(rank);
        }

        [Test]
        public void Classify_SevenCardsOnlyThreeNaturals_Throws()
        {
            // 3 naturals + 4 wilds = 7 cards, but fewer than MinDirtyNaturalCards (4)
            // naturals - not a legal Dirty Canasta.
            var cards = new List<Card> { N(Rank.Five), N(Rank.Five), N(Rank.Five), Two(), Two(), Two(), Joker() };
            Assert.Throws<InvalidOperationException>(() => MeldValidator.Classify(cards));
        }

        [Test]
        public void Classify_LessThanThreeWildsOnly_Throws()
        {
            var cards = new List<Card> { Two(), Joker() };
            Assert.Throws<InvalidOperationException>(() => MeldValidator.Classify(cards));
        }

        [Test]
        public void Classify_MixedNaturalRanks_Throws()
        {
            var cards = new List<Card> { N(Rank.Five), N(Rank.Five), N(Rank.Six) };
            Assert.Throws<InvalidOperationException>(() => MeldValidator.Classify(cards));
        }

        [Test]
        public void Classify_TwoCards_Throws()
        {
            var cards = new List<Card> { N(Rank.Five), N(Rank.Five) };
            Assert.Throws<InvalidOperationException>(() => MeldValidator.Classify(cards));
        }

        [Test]
        public void Classify_EmptyList_Throws()
        {
            Assert.Throws<ArgumentException>(() => MeldValidator.Classify(new List<Card>()));
        }

        [Test]
        public void CanPickUpDiscardPile_EmptyPile_False()
        {
            var player = new PlayerState { HasInitialMeld = true };
            Assert.IsFalse(MeldValidator.CanPickUpDiscardPile(player, new List<Card>()));
        }

        [Test]
        public void CanPickUpDiscardPile_NoInitialMeldYet_False()
        {
            var player = new PlayerState { HasInitialMeld = false };
            player.Hand.Add(N(Rank.Eight));
            player.Hand.Add(N(Rank.Eight));
            var pile = new List<Card> { N(Rank.Eight) };
            Assert.IsFalse(MeldValidator.CanPickUpDiscardPile(player, pile));
        }

        [Test]
        public void CanPickUpDiscardPile_TwoNaturalMatches_True()
        {
            var player = new PlayerState { HasInitialMeld = true };
            player.Hand.Add(N(Rank.Eight));
            player.Hand.Add(N(Rank.Eight));
            var pile = new List<Card> { N(Rank.Three, Suit.Spades), N(Rank.Eight) };
            Assert.IsTrue(MeldValidator.CanPickUpDiscardPile(player, pile));
        }

        [Test]
        public void CanPickUpDiscardPile_OnlyOneNaturalMatch_False()
        {
            var player = new PlayerState { HasInitialMeld = true };
            player.Hand.Add(N(Rank.Eight));
            var pile = new List<Card> { N(Rank.Eight) };
            Assert.IsFalse(MeldValidator.CanPickUpDiscardPile(player, pile));
        }

        [Test]
        public void CanPickUpDiscardPile_WildCardsDoNotCountAsMatches()
        {
            // Two Twos matching the top discard's rank in VALUE would never happen
            // (a discarded Two is itself wild, never a "natural Two"), but the real
            // point of this test is that wild cards in hand never count toward the
            // 2-natural-match requirement even when the top card's rank is something
            // else entirely.
            var player = new PlayerState { HasInitialMeld = true };
            player.Hand.Add(Two());
            player.Hand.Add(Joker());
            player.Hand.Add(N(Rank.Eight)); // only 1 natural match
            var pile = new List<Card> { N(Rank.Eight) };
            Assert.IsFalse(MeldValidator.CanPickUpDiscardPile(player, pile));
        }

        [Test]
        public void DiscardFreezesPile_BlackThree_True()
        {
            Assert.IsTrue(MeldValidator.DiscardFreezesPile(N(Rank.Three, Suit.Clubs)));
        }

        [Test]
        public void DiscardFreezesPile_Wild_True()
        {
            Assert.IsTrue(MeldValidator.DiscardFreezesPile(Two()));
            Assert.IsTrue(MeldValidator.DiscardFreezesPile(Joker()));
        }

        [Test]
        public void DiscardFreezesPile_OrdinaryCard_False()
        {
            Assert.IsFalse(MeldValidator.DiscardFreezesPile(N(Rank.Eight)));
        }
    }
}
