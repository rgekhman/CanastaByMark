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

            if (!player.HasInitialMeld)
            {
                if (meld.PointTotal < player.MeldThreshold) return false;
                player.HasInitialMeld = true;
            }

            foreach (var card in meld.Cards)
            {
                if (!player.Hand.Remove(card)) throw new InvalidOperationException("Meld contains a card not in hand.");
            }

            player.Melds.Add(meld);
            if (meld.Type == MeldType.WildCanasta) player.HasAchievedWildCanastaEver = true;

            TryTransitionToFoot(player);
            return true;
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
                _state.Phase = TurnPhase.RoundOver;
            }
            else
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
    }
}
