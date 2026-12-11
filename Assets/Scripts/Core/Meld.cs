using System.Collections.Generic;
using System.Linq;

namespace Canasta.Core
{
    public class Meld
    {
        public List<Card> Cards { get; } = new List<Card>();
        public MeldType Type { get; private set; } = MeldType.Basic;
        public Rank? BasisRank { get; private set; }

        public Meld(IEnumerable<Card> initialCards)
        {
            Cards.AddRange(initialCards);
            Recompute();
        }

        public void Add(Card card)
        {
            Cards.Add(card);
            Recompute();
        }

        public bool IsCanasta => Cards.Count >= GameRules.CanastaSize;

        public int PointTotal => Cards.Sum(c => c.PointValue);

        private void Recompute()
        {
            var (type, rank) = MeldValidator.Classify(Cards);
            Type = type;
            BasisRank = rank;
        }
    }
}
