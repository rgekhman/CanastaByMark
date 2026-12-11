using System;
using System.Linq;
using Canasta.Core;

// Not a full test framework - just quick, readable checks against the rules
// doc's own worked examples, runnable with `dotnet run` from this folder
// (no Unity install needed, since Core has no UnityEngine dependency).

int pass = 0, fail = 0;

void Check(string name, bool condition)
{
    if (condition) { pass++; Console.WriteLine($"PASS  {name}"); }
    else { fail++; Console.WriteLine($"FAIL  {name}"); }
}

// Deck composition
Check("2-player deck = 162 cards", DeckBuilder.BuildShuffledDeck(2).Count == 162);
Check("3-player deck = 378 cards", DeckBuilder.BuildShuffledDeck(3).Count == 378);
Check("4-player deck = 486 cards", DeckBuilder.BuildShuffledDeck(4).Count == 486);

// Meld classification
var sevenSevens = Enumerable.Range(0, 7)
    .Select(i => new Card(i % 2 == 0 ? Suit.Clubs : Suit.Spades, Rank.Seven))
    .ToList();
var cleanMeld = new Meld(sevenSevens);
Check("7 natural 7s = Clean Canasta", cleanMeld.Type == MeldType.CleanCanasta);

var fourKingsPlusThreeTwos = Enumerable.Range(0, 4).Select(i => new Card(Suit.Hearts, Rank.King))
    .Concat(Enumerable.Range(0, 3).Select(i => new Card(Suit.Spades, Rank.Two)))
    .ToList();
var dirtyMeld = new Meld(fourKingsPlusThreeTwos);
Check("4 Kings + 3 wild 2s = Dirty Canasta", dirtyMeld.Type == MeldType.DirtyCanasta);

var sevenWilds = Enumerable.Range(0, 7).Select(i => new Card(Suit.Joker, Rank.Joker)).ToList();
var wildMeld = new Meld(sevenWilds);
Check("7 Jokers = Wild Canasta", wildMeld.Type == MeldType.WildCanasta);

var threeNines = Enumerable.Range(0, 3).Select(i => new Card(Suit.Diamonds, Rank.Nine)).ToList();
var basicMeld = new Meld(threeNines);
Check("3 Nines = Basic meld, 30 points", basicMeld.Type == MeldType.Basic && basicMeld.PointTotal == 30);

// Red 3 scoring doubling (from the rules doc's own examples)
var player3Reds = new PlayerState();
player3Reds.RedThreesScored.AddRange(new[]
{
    new Card(Suit.Hearts, Rank.Three), new Card(Suit.Diamonds, Rank.Three), new Card(Suit.Hearts, Rank.Three)
});
Check("3 red 3s score 300 (no doubling)", ScoringService.ScoreRound(player3Reds) == 300);

var player5Reds = new PlayerState();
for (int i = 0; i < 5; i++) player5Reds.RedThreesScored.Add(new Card(Suit.Hearts, Rank.Three));
Check("5 red 3s score 1000 (doubled)", ScoringService.ScoreRound(player5Reds) == 1000);

// Black 3 penalty
var playerWithBlack3 = new PlayerState();
playerWithBlack3.Hand.Add(new Card(Suit.Clubs, Rank.Three));
Check("1 black 3 in hand scores -50", ScoringService.ScoreRound(playerWithBlack3) == -50);

// Clean canasta bonus
var playerWithCleanCanasta = new PlayerState();
playerWithCleanCanasta.Melds.Add(cleanMeld); // 7 sevens = 7*5 = 35 face value + 500 bonus
Check("Clean Canasta of 7s scores 535", ScoringService.ScoreRound(playerWithCleanCanasta) == 535);

// Discard pile pickup eligibility
var pickupPlayer = new PlayerState { HasInitialMeld = true };
pickupPlayer.Hand.Add(new Card(Suit.Clubs, Rank.Eight));
pickupPlayer.Hand.Add(new Card(Suit.Hearts, Rank.Eight));
var discardPile = new System.Collections.Generic.List<Card> { new Card(Suit.Spades, Rank.Eight) };
Check("2 natural 8s in hand + melded = can pick up pile", MeldValidator.CanPickUpDiscardPile(pickupPlayer, discardPile));

var notYetMeldedPlayer = new PlayerState { HasInitialMeld = false };
notYetMeldedPlayer.Hand.Add(new Card(Suit.Clubs, Rank.Eight));
notYetMeldedPlayer.Hand.Add(new Card(Suit.Hearts, Rank.Eight));
Check("Same hand but no initial meld yet = cannot pick up pile", !MeldValidator.CanPickUpDiscardPile(notYetMeldedPlayer, discardPile));

Console.WriteLine();
Console.WriteLine($"{pass} passed, {fail} failed");
Environment.Exit(fail == 0 ? 0 : 1);
