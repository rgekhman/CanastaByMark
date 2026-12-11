using System.Collections.Generic;
using System.Linq;

namespace Canasta.Core
{
    /// <summary>
    /// A simple, legal-moves-only stand-in for a second human player. Every action it
    /// takes - drawing, melding, discarding - goes through TurnController's normal
    /// public API, the exact same calls GameManager makes for the local player's
    /// button clicks. That means it can never take an action MeldValidator/
    /// TurnController itself would reject; it only ever gets to be as "smart" as the
    /// moves it chooses to attempt, never as "lenient" as skipping a rule check.
    ///
    /// It is deliberately not a strategist: it never picks up the discard pile, and it
    /// only ever forms brand-new melds (TurnController has no "extend an existing
    /// table meld" operation, so neither does this). Good enough to give the local
    /// player someone to actually play a full round against.
    /// </summary>
    public static class SimpleOpponentAi
    {
        /// <summary>Plays one full turn (draw, meld as much as legally possible, discard)
        /// for whichever player is current in the given state.</summary>
        public static void PlayTurn(GameState state, TurnController turnController)
        {
            var player = state.CurrentPlayer;

            if (state.Phase == TurnPhase.Draw)
            {
                turnController.ProcessDraw();
            }

            if (state.Phase != TurnPhase.Meld) return; // draw somehow failed/round already over

            PlayMelds(player, turnController);

            Discard(player, turnController);
        }

        private static void PlayMelds(PlayerState player, TurnController turnController)
        {
            if (!player.HasInitialMeld)
            {
                // Nothing met this round's threshold - stop melding for this turn.
                // (Still legal: the initial meld is required before going out, not
                // before discarding on any single turn.)
                if (!TryPlayInitialMeld(player, turnController)) return;
            }

            // Keep melding any further natural groups (rank not already on the table,
            // 3+ copies in hand) until none remain. Recomputed every pass since TryMeld
            // (and the hand<-foot transition it can trigger) changes player.Hand under us.
            while (true)
            {
                var group = MeldFinder.BestNaturalGroup(player);
                if (group == null) break;

                var meld = new Meld(group);
                if (!turnController.TryMeld(player, meld)) break; // shouldn't happen, but don't spin forever
            }
        }

        private static bool TryPlayInitialMeld(PlayerState player, TurnController turnController)
        {
            var best = MeldFinder.BestInitialMeld(player);
            if (best == null) return false;
            return turnController.TryMeld(player, new Meld(best));
        }

        private static void Discard(PlayerState player, TurnController turnController)
        {
            // Shouldn't happen (Draw always leaves at least 1 card, and this AI never
            // melds its very last card without the hand<-foot transition refilling it
            // first) - but don't throw if it ever does; just leave the turn where it is
            // rather than crash, same as a human player would be stuck too.
            if (player.Hand.Count == 0) return;

            // Prefer shedding a black 3 (pure -50 dead weight if left in hand at
            // scoring); otherwise the lowest-value non-wild card, to keep 2s/Jokers in
            // hand for future melds; if only wilds are left, discard has no choice.
            Card choice = player.Hand.FirstOrDefault(c => c.IsBlackThree)
                ?? player.Hand.Where(c => !c.IsWild).OrderBy(c => c.PointValue).FirstOrDefault()
                ?? player.Hand[0];

            turnController.TryDiscard(player, choice);
        }
    }
}
