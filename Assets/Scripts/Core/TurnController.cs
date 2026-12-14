using System;
using System.Linq;

namespace Canasta.Core
{
    /// <summary>
    /// Orchestrates one player's turn against a GameState. Plain C#, no UnityEngine
    /// dependency - GameManager (Unity layer) calls into this from UI events.
    /// </summary>
    public class TurnController
    {
        private readonly GameState _state;
        private readonly Random _rng;

        public TurnController(GameState state, Random rng = null)
        {
            _state = state;
            _rng = rng ?? new Random();
        }

        /// <summary>
        /// Draws up to 2 cards, same as always - the loop already stops as soon as
        /// the draw pile runs dry, so if only 1 card is left it draws that one last
        /// card instead of failing or leaving it behind. Returns how many top-level
        /// draws actually happened (0-2) so callers can show an accurate message
        /// instead of always assuming 2 (a red 3, which gets banked and silently
        /// replaced by HandleDrawnCard, doesn't count as an extra draw here - from
        /// the player's perspective it's still just one draw that happened to turn
        /// into a banked bonus card).
        ///
        /// Deliberately does NOT fall back to the discard pile when the stock is dry:
        /// an earlier attempt at that let a player draw the top discard card and then
        /// discard right back, so the pile just bounced between players forever with
        /// neither hand ever shrinking - a real deadlock with no guaranteed way to end
        /// the round. Drawing nothing once the stock is empty keeps the simple
        /// guarantee that every dry-stock turn costs each player a net -1 card (they
        /// still must discard without a replacement), so someone's hand/foot is
        /// guaranteed to empty out and end the round in finite time.
        /// </summary>
        public int ProcessDraw()
        {
            if (_state.Phase != TurnPhase.Draw) throw new InvalidOperationException("Not in the Draw phase.");

            var player = _state.CurrentPlayer;
            int drawsPerformed = 0;
            for (int i = 0; i < 2 && _state.DrawPile.Count > 0; i++)
            {
                HandleDrawnCard(player, _state.DrawPile.Pop());
                drawsPerformed++;
            }

            _state.Phase = TurnPhase.Meld;
            return drawsPerformed;
        }

        private void HandleDrawnCard(PlayerState player, Card card)
        {
            if (card.IsRedThree)
            {
                player.RedThreesScored.Add(card);
                if (_state.DrawPile.Count > 0)
                {
                    HandleDrawnCard(player, _state.DrawPile.Pop());
                }
            }
            else
            {
                player.Hand.Add(card);
            }
        }

        /// <summary>
        /// Picks up the whole discard pile. The two matching natural cards plus the
        /// top discard are melded immediately, as the source rules describe.
        /// </summary>
        public bool TryPickUpDiscardPile(PlayerState player, Card firstMatch, Card secondMatch)
        {
            if (_state.Phase != TurnPhase.Draw) return false;
            if (!MeldValidator.CanPickUpDiscardPile(player, _state.DiscardPile)) return false;
            if (_state.DiscardFrozen && (firstMatch.IsWild || secondMatch.IsWild)) return false;

            var topCard = _state.DiscardPile[_state.DiscardPile.Count - 1];
            player.Hand.AddRange(_state.DiscardPile);
            _state.DiscardPile.Clear();
            _state.DiscardFrozen = false;

            player.Hand.Remove(firstMatch);
            player.Hand.Remove(secondMatch);
            player.Hand.Remove(topCard);

            var meld = new Meld(new[] { firstMatch, secondMatch, topCard });
            player.Melds.Add(meld);
            if (meld.Type == MeldType.WildCanasta) player.HasAchievedWildCanastaEver = true;

            _state.Phase = TurnPhase.Meld;
            return true;
        }

        public bool TryMeld(PlayerState player, Meld meld)
        {
            if (_state.Phase != TurnPhase.Meld) return false;

            // Per Roman's request: the drawn threshold applies for the whole round,
            // to EVERY meld - not just the player's first one. MeldThreshold itself
            // never changes mid-round (only DealRound assigns it, once per round),
            // so this check alone is what makes it "stay through the duration of the
            // round" - every single TryMeld call re-checks it, every time.
            if (meld.PointTotal < player.MeldThreshold) return false;

            if (!player.HasInitialMeld)
            {
                player.HasInitialMeld = true;
                SpendMeldThresholdToken(player);
            }

            foreach (var card in meld.Cards)
            {
                if (!player.Hand.Remove(card)) throw new InvalidOperationException("Meld contains a card not in hand.");
            }

            player.Melds.Add(meld);
            if (meld.Type == MeldType.WildCanasta) player.HasAchievedWildCanastaEver = true;

            TryTransitionToFoot(player);

            // Melding away a player's literal last cards (rather than discarding them)
            // can also empty hand+foot - check the same two round-ending conditions
            // here as in TryDiscard below, so a round can't quietly get stuck mid-meld.
            if (CheckGoneOut(player))
            {
                player.HasGoneOut = true;
                EndRound();
            }
            else
            {
                TryEndRoundIfExhausted(player);
            }

            return true;
        }

        /// <summary>
        /// Removes the threshold token this player's successful initial meld just
        /// used (player.MeldThreshold) from their AvailableMeldThresholds pool, so
        /// it can't be drawn again in a future round. If that empties the pool,
        /// immediately refills it back to the full set (per Roman's request: once
        /// exhausted, all 5 become available again) rather than leaving the player
        /// with nothing left to draw from next round.
        /// </summary>
        private void SpendMeldThresholdToken(PlayerState player)
        {
            player.AvailableMeldThresholds.Remove(player.MeldThreshold);
            if (player.AvailableMeldThresholds.Count == 0)
            {
                player.AvailableMeldThresholds.AddRange(GameRules.MeldThresholds);
            }
        }

        private void TryTransitionToFoot(PlayerState player)
        {
            if (player.Hand.Count == 0 && !player.FootInPlay && player.Foot.Count > 0)
            {
                player.FootInPlay = true;
                player.Hand.AddRange(player.Foot);
                player.Foot.Clear();
            }
        }

        public bool TryDiscard(PlayerState player, Card card)
        {
            if (_state.Phase != TurnPhase.Meld && _state.Phase != TurnPhase.Draw) return false;
            if (!player.Hand.Remove(card)) return false;

            _state.DiscardPile.Add(card);
            if (MeldValidator.DiscardFreezesPile(card)) _state.DiscardFrozen = true;

            TryTransitionToFoot(player);

            if (CheckGoneOut(player))
            {
                player.HasGoneOut = true;
                EndRound();
            }
            else if (!TryEndRoundIfExhausted(player))
            {
                _state.AdvanceTurn();
            }

            return true;
        }

        private bool CheckGoneOut(PlayerState player)
        {
            if (player.Hand.Count != 0 || player.Foot.Count != 0) return false;

            bool hasClean = player.Melds.Any(m => m.Type == MeldType.CleanCanasta);
            bool hasDirty = player.Melds.Any(m => m.Type == MeldType.DirtyCanasta);
            bool hasWild = player.Melds.Any(m => m.Type == MeldType.WildCanasta);
            return hasClean && hasDirty && hasWild;
        }

        /// <summary>
        /// New round-ending rule (per Roman's request): a round ends - even without a
        /// proper go-out (Clean+Dirty+Wild) - once a player is out of cards (hand and
        /// foot both empty) AND there are no cards left in the draw/pickup pile to
        /// keep the game moving. Whoever has the higher score at that point wins the
        /// round (see EndRound/GameManager's round-result announcement). Requiring the
        /// draw pile to also be empty (rather than ending the instant hand+foot are
        /// empty, whatever the stock) is the literal rule as given; a player's hand
        /// can in rare cases go to empty via a meld while the stock still holds cards
        /// (see TryMeld above) - that specific edge case isn't covered by this rule
        /// and is flagged separately, not silently "fixed" by widening this check.
        /// </summary>
        private bool TryEndRoundIfExhausted(PlayerState player)
        {
            if (_state.Phase == TurnPhase.RoundOver) return true; // already ended
            if (!player.HandAndFootEmpty || _state.DrawPile.Count > 0) return false;

            EndRound();
            return true;
        }

        /// <summary>Ends the round and banks every player's ScoringService.ScoreRound
        /// result into their cumulative PlayerState.TotalScore - whether the round
        /// ended via a proper go-out or via TryEndRoundIfExhausted above. Scores are
        /// never banked more than once per round since both callers only reach here
        /// through a Phase transition that hasn't already happened (see the
        /// Phase == RoundOver guards above).</summary>
        private void EndRound()
        {
            _state.Phase = TurnPhase.RoundOver;
            foreach (var p in _state.Players)
            {
                p.TotalScore += ScoringService.ScoreRound(p);
            }
        }
    }
}
