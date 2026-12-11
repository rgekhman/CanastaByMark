namespace Canasta.Core
{
    public class Card
    {
        public Suit Suit { get; }
        public Rank Rank { get; }

        public Card(Suit suit, Rank rank)
        {
            Suit = suit;
            Rank = rank;
        }

        public bool IsJoker => Rank == Rank.Joker;
        public bool IsRedThree => Rank == Rank.Three && (Suit == Suit.Hearts || Suit == Suit.Diamonds);
        public bool IsBlackThree => Rank == Rank.Three && (Suit == Suit.Clubs || Suit == Suit.Spades);
        public bool IsWild => Rank == Rank.Two || Rank == Rank.Joker;

        public int PointValue => GameRules.PointValue(Rank);

        public override string ToString() => IsJoker ? "Joker" : $"{Rank} of {Suit}";
    }
}
