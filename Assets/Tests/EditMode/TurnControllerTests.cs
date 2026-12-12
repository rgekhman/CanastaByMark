using System;
using System.Collections.Generic;
using Canasta.Core;
using NUnit.Framework;

namespace Canasta.Core.Tests
{
    public class TurnControllerTests
    {
        private static Card N(Rank rank, Suit suit = Suit.Clubs) => new Card(suit, rank);
        private static Card RedThree() => new Card(Suit.Hearts, Rank.Three);
        private static Card Two() => new Card(Suit.Hearts, Rank.Two);
        private static Card Joker() => new Card(Suit.Joker, Rank.Joker);

        private static (GameState state, PlayerState player, TurnController controller) NewTwoPlayerTurn()
        {
            var state = new GameState();
            state.Players.Add(new PlayerState());
            state.Players.Add(new PlayerState());
            state.CurrentPlayerIndex = 0;
            state.Phase = TurnPhase.Draw;
            var controller = new TurnController(state, new Random(1));
            return (state, state.Players[0], controller);
        }

        // --- ProcessDraw ---------------------------------------------------

        [Test]
        public void ProcessDraw_WrongPhase_Throws()
        {
            var (state, _, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            Assert.Throws<InvalidOperationException>(() => controller.ProcessDraw());
        }

        [Test]
        public void ProcessDraw_DrawsTwoCards_WhenPileHasEnough()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            for (int i = 0; i < 5; i++) state.DrawPile.Push(N(Rank.Four));

            int drawn = controller.ProcessDraw();

            Assert.AreEqual(2, drawn);
            Assert.AreEqual(2, player.Hand.Count);
            Assert.AreEqual(3, state.DrawPile.Count);
            Assert.AreEqual(TurnPhase.Meld, state.Phase);
        }

        [Test]
        public void ProcessDraw_DrawsOnlyWhatsAvailable_WhenPileRunsOut()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.DrawPile.Push(N(Rank.Four));

            int drawn = controller.ProcessDraw();

            Assert.AreEqual(1, drawn);
            Assert.AreEqual(1, player.Hand.Count);
            Assert.AreEqual(0, state.DrawPile.Count);
            Assert.AreEqual(TurnPhase.Meld, state.Phase);
        }

        [Test]
        public void ProcessDraw_EmptyPile_DrawsNothingButStillAdvancesToMeldPhase()
        {
            var (state, player, controller) = NewTwoPlayerTurn();

            int drawn = controller.ProcessDraw();

            Assert.AreEqual(0, drawn);
            Assert.AreEqual(0, player.Hand.Count);
            Assert.AreEqual(TurnPhase.Meld, state.Phase);
        }

        [Test]
        public void ProcessDraw_RedThree_BankedAndReplaced_DoesNotCountAsExtraDraw()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            var replacement = N(Rank.Nine);
            state.DrawPile.Push(replacement); // pushed first -> popped second
            state.DrawPile.Push(RedThree());  // pushed last -> popped first

            int drawn = controller.ProcessDraw();

            // The red 3 draw and its automatic replacement together still only count
            // as 1 top-level draw, not 2.
            Assert.AreEqual(1, drawn);
            Assert.AreEqual(1, player.RedThreesScored.Count);
            Assert.AreEqual(1, player.Hand.Count);
            Assert.AreSame(replacement, player.Hand[0]);
            Assert.AreEqual(0, state.DrawPile.Count);
        }

        // --- TryPickUpDiscardPile -------------------------------------------

        [Test]
        public void TryPickUpDiscardPile_WrongPhase_False()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            Assert.IsFalse(controller.TryPickUpDiscardPile(player, N(Rank.Eight), N(Rank.Eight)));
        }

        [Test]
        public void TryPickUpDiscardPile_NoInitialMeldYet_False()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            player.HasInitialMeld = false;
            state.DiscardPile.Add(N(Rank.Eight));
            Assert.IsFalse(controller.TryPickUpDiscardPile(player, N(Rank.Eight), N(Rank.Eight)));
        }

        [Test]
        public void TryPickUpDiscardPile_FrozenPileWithWildMatch_False()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            player.HasInitialMeld = true;
            player.Hand.Add(N(Rank.Eight));
            player.Hand.Add(N(Rank.Eight));
            state.DiscardPile.Add(N(Rank.Eight));
            state.DiscardFrozen = true;

            bool ok = controller.TryPickUpDiscardPile(player, Two(), N(Rank.Eight));

            Assert.IsFalse(ok);
        }

        [Test]
        public void TryPickUpDiscardPile_Success_MeldsTopThreeAndMovesRestToHand()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            player.HasInitialMeld = true;

            var eight1 = N(Rank.Eight);
            var eight2 = N(Rank.Eight);
            player.Hand.Add(eight1);
            player.Hand.Add(eight2);

            var buried = N(Rank.Three, Suit.Spades);
            var topDiscard = N(Rank.Eight);
            state.DiscardPile.Add(buried);
            state.DiscardPile.Add(topDiscard);

            bool ok = controller.TryPickUpDiscardPile(player, eight1, eight2);

            Assert.IsTrue(ok);
            Assert.AreEqual(0, state.DiscardPile.Count);
            Assert.IsFalse(state.DiscardFrozen);
            Assert.AreEqual(1, player.Hand.Count);
            Assert.AreSame(buried, player.Hand[0]);
            Assert.AreEqual(1, player.Melds.Count);
            Assert.AreEqual(3, player.Melds[0].Cards.Count);
            Assert.AreEqual(TurnPhase.Meld, state.Phase);
        }

        // --- TryMeld ----------------------------------------------------------

        [Test]
        public void TryMeld_WrongPhase_False()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Draw;
            var meld = new Meld(new[] { N(Rank.King), N(Rank.King), N(Rank.King) });
            Assert.IsFalse(controller.TryMeld(player, meld));
        }

        [Test]
        public void TryMeld_BelowInitialMeldThreshold_False()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            player.HasInitialMeld = false;
            player.MeldThreshold = 50;

            var fours = new[] { N(Rank.Four), N(Rank.Four), N(Rank.Four) }; // 15 points
            player.Hand.AddRange(fours);
            var meld = new Meld(fours);

            bool ok = controller.TryMeld(player, meld);

            Assert.IsFalse(ok);
            Assert.IsFalse(player.HasInitialMeld);
            Assert.AreEqual(3, player.Hand.Count); // untouched
        }

        [Test]
        public void TryMeld_Success_RemovesCardsFromHandAndSetsInitialMeld()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            player.HasInitialMeld = false;
            player.MeldThreshold = 50;

            var aces = new[] { N(Rank.Ace), N(Rank.Ace), N(Rank.Ace) }; // 60 points
            player.Hand.AddRange(aces);
            var meld = new Meld(aces);

            bool ok = controller.TryMeld(player, meld);

            Assert.IsTrue(ok);
            Assert.IsTrue(player.HasInitialMeld);
            Assert.AreEqual(0, player.Hand.Count);
            Assert.AreEqual(1, player.Melds.Count);
        }

        [Test]
        public void TryMeld_EmptyingHand_TransitionsFootIntoHand()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            player.HasInitialMeld = true; // skip threshold logic for this test

            var kings = new[] { N(Rank.King), N(Rank.King), N(Rank.King) };
            player.Hand.AddRange(kings);
            var footCard1 = N(Rank.Nine);
            var footCard2 = N(Rank.Ten);
            player.Foot.Add(footCard1);
            player.Foot.Add(footCard2);

            bool ok = controller.TryMeld(player, new Meld(kings));

            Assert.IsTrue(ok);
            Assert.IsTrue(player.FootInPlay);
            Assert.AreEqual(2, player.Hand.Count);
            Assert.AreEqual(0, player.Foot.Count);
            CollectionAssert.Contains(player.Hand, footCard1);
            CollectionAssert.Contains(player.Hand, footCard2);
        }

        // --- TryDiscard ---------------------------------------------------

        [Test]
        public void TryDiscard_CardNotInHand_False()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            Assert.IsFalse(controller.TryDiscard(player, N(Rank.Eight)));
        }

        [Test]
        public void TryDiscard_WildCard_FreezesPileAndAdvancesTurn()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            var wild = Joker();
            player.Hand.Add(wild);
            player.Hand.Add(N(Rank.Four)); // keep hand non-empty so going-out logic doesn't engage

            bool ok = controller.TryDiscard(player, wild);

            Assert.IsTrue(ok);
            Assert.IsTrue(state.DiscardFrozen);
            CollectionAssert.Contains(state.DiscardPile, wild);
            Assert.AreEqual(1, state.CurrentPlayerIndex);
            Assert.AreEqual(TurnPhase.Draw, state.Phase);
        }

        [Test]
        public void TryDiscard_OrdinaryCard_DoesNotFreezePile()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            var card = N(Rank.Four);
            player.Hand.Add(card);
            player.Hand.Add(N(Rank.Five));

            controller.TryDiscard(player, card);

            Assert.IsFalse(state.DiscardFrozen);
        }

        private static Meld BuildCleanCanasta()
        {
            var cards = new List<Card>();
            for (int i = 0; i < 7; i++) cards.Add(N(Rank.King));
            return new Meld(cards);
        }

        private static Meld BuildDirtyCanasta()
        {
            var cards = new List<Card>
            {
                N(Rank.Nine), N(Rank.Nine), N(Rank.Nine), N(Rank.Nine),
                Two(), Two(), Joker()
            };
            return new Meld(cards);
        }

        private static Meld BuildWildCanasta()
        {
            var cards = new List<Card>();
            for (int i = 0; i < 7; i++) cards.Add(Joker());
            return new Meld(cards);
        }

        [Test]
        public void TryDiscard_EmptiesHandAndFootWithAllThreeCanastaTypes_GoesOut()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            player.Melds.Add(BuildCleanCanasta());
            player.Melds.Add(BuildDirtyCanasta());
            player.Melds.Add(BuildWildCanasta());

            var lastCard = N(Rank.Four);
            player.Hand.Add(lastCard); // Foot already empty

            bool ok = controller.TryDiscard(player, lastCard);

            Assert.IsTrue(ok);
            Assert.IsTrue(player.HasGoneOut);
            Assert.AreEqual(TurnPhase.RoundOver, state.Phase);
            Assert.AreEqual(0, state.CurrentPlayerIndex); // AdvanceTurn was NOT called
        }

        [Test]
        public void TryDiscard_EmptyHandAndFoot_MissingACanastaType_DoesNotGoOut()
        {
            var (state, player, controller) = NewTwoPlayerTurn();
            state.Phase = TurnPhase.Meld;
            player.Melds.Add(BuildCleanCanasta());
            player.Melds.Add(BuildDirtyCanasta());
            // No Wild Canasta.

            var lastCard = N(Rank.Four);
            player.Hand.Add(lastCard);

            bool ok = controller.TryDiscard(player, lastCard);

            Assert.IsTrue(ok);
            Assert.IsFalse(player.HasGoneOut);
            Assert.AreEqual(TurnPhase.Draw, state.Phase);
            Assert.AreEqual(1, state.CurrentPlayerIndex); // normal turn advance instead
        }
    }
}
