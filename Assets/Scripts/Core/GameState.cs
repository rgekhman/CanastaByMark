using System.Collections.Generic;

namespace Canasta.Core
{
    public class GameState
    {
        public List<PlayerState> Players { get; } = new List<PlayerState>();
        public int CurrentPlayerIndex { get; set; }

        public Stack<Card> DrawPile { get; } = new Stack<Card>();
        public List<Card> DiscardPile { get; } = new List<Card>();
        public bool DiscardFrozen { get; set; }

        public TurnPhase Phase { get; set; } = TurnPhase.Draw;
        public int RoundNumber { get; set; } = 1;

        public PlayerState CurrentPlayer => Players[CurrentPlayerIndex];

        public void AdvanceTurn()
        {
            CurrentPlayerIndex = (CurrentPlayerIndex + 1) % Players.Count;
            Phase = TurnPhase.Draw;
        }
    }
}
