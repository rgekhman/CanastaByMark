using System.Collections.Generic;
using Canasta.Core;
using NUnit.Framework;

namespace Canasta.Core.Tests
{
    public class ScoringServiceTests
    {
        private static Card N(Rank rank, Suit suit = Suit.Clubs) => new Card(suit, rank);
        private static Card RedThree() => new Card(Suit.Hearts, Rank.Three);
        private static Card BlackThree() => new Card(Suit.Clubs, Rank.Three);

        [Test]
        public void ScoreRound_EmptyPlayer_IsZero()
        {
            var player = new PlayerState();
            Assert.AreEqual(0, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_BasicMeld_AddsOnlyCardPoints_NoCanastaBonus()
        {
            var player = new PlayerState();
            // 3 Kings = 3 * 10 = 30, Basic (not a canasta, so no bonus).
            player.Melds.Add(new Meld(new[] { N(Rank.King), N(Rank.King), N(Rank.King) }));
            Assert.AreEqual(30, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_CleanCanasta_AddsBonusPlusCardPoints()
        {
            var player = new PlayerState();
            var cards = new List<Card>();
            for (int i = 0; i < 7; i++) cards.Add(N(Rank.King)); // 7 * 10 = 70
            player.Melds.Add(new Meld(cards));
            Assert.AreEqual(GameRules.CleanCanastaBonus + 70, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_DirtyCanasta_AddsBonusPlusCardPoints()
        {
            var player = new PlayerState();
            // 4 Fours (4*5=20) + 2 Twos (2*25=50) + 1 Joker (50) = 120, Dirty Canasta.
            var cards = new List<Card>
            {
                N(Rank.Four), N(Rank.Four), N(Rank.Four), N(Rank.Four),
                new Card(Suit.Hearts, Rank.Two), new Card(Suit.Spades, Rank.Two),
                new Card(Suit.Joker, Rank.Joker)
            };
            player.Melds.Add(new Meld(cards));
            Assert.AreEqual(GameRules.DirtyCanastaBonus + 120, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_WildCanasta_AddsBonusPlusCardPoints()
        {
            var player = new PlayerState();
            var cards = new List<Card>();
            for (int i = 0; i < 7; i++) cards.Add(new Card(Suit.Joker, Rank.Joker)); // 7 * 50 = 350
            player.Melds.Add(new Meld(cards));
            Assert.AreEqual(GameRules.WildCanastaBonus + 350, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_RedThrees_FewerThanFour_NotDoubled()
        {
            var player = new PlayerState();
            player.RedThreesScored.Add(RedThree());
            player.RedThreesScored.Add(RedThree());
            player.RedThreesScored.Add(RedThree());
            Assert.AreEqual(3 * GameRules.RedThreeValue, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_RedThrees_FourOrMore_Doubled()
        {
            var player = new PlayerState();
            for (int i = 0; i < 4; i++) player.RedThreesScored.Add(RedThree());
            Assert.AreEqual(4 * GameRules.RedThreeValue * 2, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_BlackThreeInHand_PenalizedOnceNotTwice()
        {
            // Regression test for the double-penalty bug: GameRules.PointValue(Three)
            // used to return 5, so a black 3 left in hand was hit by BOTH the flat
            // BlackThreePenalty (-50) AND an extra -5 via remainingCardValue (which
            // sums PointValue across every card still in hand/foot). The rules only
            // call for the flat -50.
            var player = new PlayerState();
            player.Hand.Add(BlackThree());

            Assert.AreEqual(GameRules.BlackThreePenalty, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_BlackThreeInFoot_AlsoPenalized()
        {
            var player = new PlayerState();
            player.Foot.Add(BlackThree());
            Assert.AreEqual(GameRules.BlackThreePenalty, ScoringService.ScoreRound(player));
        }

        [Test]
        public void ScoreRound_RemainingHandCards_SubtractedAtFaceValue()
        {
            var player = new PlayerState();
            player.Hand.Add(N(Rank.King)); // 10
            player.Hand.Add(N(Rank.Four)); // 5
            Assert.AreEqual(-15, ScoringService.ScoreRound(player));
        }

        [Test]
        public void EndOfGameWildCanastaAdjustment_NeverAchieved_IsPenalty()
        {
            var player = new PlayerState { HasAchievedWildCanastaEver = false };
            Assert.AreEqual(GameRules.WildCanastaPenalty, ScoringService.EndOfGameWildCanastaAdjustment(player));
        }

        [Test]
        public void EndOfGameWildCanastaAdjustment_Achieved_IsZero()
        {
            var player = new PlayerState { HasAchievedWildCanastaEver = true };
            Assert.AreEqual(0, ScoringService.EndOfGameWildCanastaAdjustment(player));
        }
    }
}
