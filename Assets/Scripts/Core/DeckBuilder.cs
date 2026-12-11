using System;
using System.Collections.Generic;

namespace Canasta.Core
{
    public static class DeckBuilder
    {
        private static readonly Suit[] StandardSuits = { Suit.Clubs, Suit.Diamonds, Suit.Hearts, Suit.Spades };

        private static readonly Rank[] StandardRanks =
        {
            Rank.Three, Rank.Four, Rank.Five, Rank.Six, Rank.Seven, Rank.Eight,
            Rank.Nine, Rank.Ten, Rank.Jack, Rank.Queen, Rank.King, Rank.Ace, Rank.Two
        };

        public static List<Card> BuildShuffledDeck(int playerCount, Random rng = null)
        {
            rng ??= new Random();
            var (decks, jokers) = GameRules.DeckComposition(playerCount);
            var cards = new List<Card>();

            for (int d = 0; d < decks; d++)
            {
                foreach (var suit in StandardSuits)
                {
                    foreach (var rank in StandardRanks)
                    {
                        cards.Add(new Card(suit, rank));
                    }
                }
            }

            for (int j = 0; j < jokers; j++)
            {
                cards.Add(new Card(Suit.Joker, Rank.Joker));
            }

            Shuffle(cards, rng);
            return cards;
        }

        private static void Shuffle(List<Card> cards, Random rng)
        {
            for (int i = cards.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (cards[i], cards[j]) = (cards[j], cards[i]);
            }
        }
    }
}
