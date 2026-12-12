using System;
using System.Linq;
using Canasta.Core;
using NUnit.Framework;

namespace Canasta.Core.Tests
{
    public class GameRulesTests
    {
        [TestCase(Rank.Four, 5)]
        [TestCase(Rank.Five, 5)]
        [TestCase(Rank.Six, 5)]
        [TestCase(Rank.Seven, 5)]
        [TestCase(Rank.Eight, 5)]
        [TestCase(Rank.Nine, 10)]
        [TestCase(Rank.Ten, 10)]
        [TestCase(Rank.Jack, 10)]
        [TestCase(Rank.Queen, 10)]
        [TestCase(Rank.King, 10)]
        [TestCase(Rank.Ace, 20)]
        [TestCase(Rank.Two, 25)]
        [TestCase(Rank.Joker, 50)]
        public void PointValue_MatchesRulesTable(Rank rank, int expected)
        {
            Assert.AreEqual(expected, GameRules.PointValue(rank));
        }

        [Test]
        public void PointValue_Three_IsZero()
        {
            // Regression: this used to return 5 ("a bare face-value lookup, never used
            // in scoring" - which was wrong), causing ScoringService.ScoreRound's
            // remainingCardValue term to double-penalize a black 3 left in hand/foot
            // (-50 flat BlackThreePenalty AND an extra -5 here). See ScoringServiceTests
            // for the end-to-end regression test of that bug.
            Assert.AreEqual(0, GameRules.PointValue(Rank.Three));
        }

        [TestCase(2, 3, 6)]
        [TestCase(3, 7, 14)]
        [TestCase(4, 9, 18)]
        public void DeckComposition_MatchesPlayerCount(int playerCount, int expectedDecks, int expectedJokers)
        {
            var (decks, jokers) = GameRules.DeckComposition(playerCount);
            Assert.AreEqual(expectedDecks, decks);
            Assert.AreEqual(expectedJokers, jokers);
        }

        [TestCase(1)]
        [TestCase(5)]
        public void DeckComposition_UnsupportedPlayerCount_Throws(int playerCount)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => GameRules.DeckComposition(playerCount));
        }

        [TestCase(2, 162)]
        [TestCase(3, 378)]
        [TestCase(4, 486)]
        public void BuildShuffledDeck_TotalCardCount_MatchesRulesTable(int playerCount, int expectedTotal)
        {
            var deck = DeckBuilder.BuildShuffledDeck(playerCount, new Random(12345));
            Assert.AreEqual(expectedTotal, deck.Count);
        }

        [Test]
        public void BuildShuffledDeck_TwoPlayers_HasExactlySixJokersAndNineOfEachOtherCard()
        {
            // 3 decks (162 cards total, see BuildShuffledDeck_TotalCardCount test) means
            // 3 copies of every standard rank/suit combination, plus 6 jokers (2 per deck).
            var deck = DeckBuilder.BuildShuffledDeck(2, new Random(12345));

            Assert.AreEqual(6, deck.Count(c => c.Rank == Rank.Joker));

            foreach (Suit suit in new[] { Suit.Clubs, Suit.Diamonds, Suit.Hearts, Suit.Spades })
            {
                foreach (Rank rank in Enum.GetValues(typeof(Rank)))
                {
                    if (rank == Rank.Joker) continue;
                    int count = deck.Count(c => c.Suit == suit && c.Rank == rank);
                    Assert.AreEqual(3, count, $"Expected 3 copies of {rank} of {suit}");
                }
            }
        }
    }
}
