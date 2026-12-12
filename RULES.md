# Canasta by Mark — Rules

This is the actual rule set implemented in this project's code (`Assets/Scripts/Core`),
written up as a reference. Where the original source rules doc was ambiguous or
silent, the resolution that was coded is called out explicitly.

## Players and deck

- 2-4 players.
- Deck size scales with player count ("N+1 decks" from the source rules = N+1
  standard 52-card decks, each with 2 jokers):

| Players | Decks | Jokers | Total cards |
|---|---|---|---|
| 2 | 3 | 6 | 162 |
| 3 | 7 | 14 | 378 |
| 4 | 9 | 18 | 486 |

- Each player starts with a **13-card hand** and a **13-card foot** (a second,
  hidden stock of cards played after the hand is emptied).

## Card values

| Cards | Points |
|---|---|
| 4, 5, 6, 7, 8 | 5 |
| 9, 10, J, Q, K | 10 |
| Ace | 20 |
| 2 (wild) | 25 |
| Joker (wild) | 50 |
| Red 3 | 100 each (scored separately, not melded — see below) |
| Black 3 | -50 penalty each, if left in hand/foot at scoring |

**Wild cards**: 2s and Jokers.

## Red and black 3s

- A **red 3** (hearts/diamonds) drawn goes straight into a separate scored pile —
  it's never melded or held in hand — and the player immediately draws a
  replacement card from the pile.
- **Red 3 bonus**: 100 points each. If a player collects **4 or more** red 3s in a
  round, the total is **doubled**.
- A **black 3** (clubs/spades) is an ordinary card for melding purposes (groups of
  black 3s only, never mixed with wilds, and only ever played on the very last
  turn of a round since discarding one freezes the pile — see below). If a black
  3 is still in a player's hand or foot when the round ends, it's a **-50 point
  penalty** per card.

## Melds

- A basic meld is **3 or more cards of the same rank**, plus any number of wild
  cards, as long as natural (non-wild) cards of a single rank are present.
- A meld of **7 or more cards** is a **canasta**:
  - **Clean canasta** (all natural, no wilds): **+500**
  - **Dirty canasta** (has wilds, but at least 4 natural cards): **+300**
  - **Wild canasta** (7+ cards, all wild - no naturals at all): **+2500**
- Every meld's own card point values (from the table above) are added to score on
  top of any canasta bonus.

### Initial meld threshold

Every player needs a minimum point total on their **first** meld of the round
before it's accepted. The source rules doc lists five candidate values (50, 90,
120, 150, 180) with no rule for which one applies when or to whom.

**Resolved**: every player uses a **flat 50** every game
(`GameRules.InitialMeldThreshold`) — not score-bracketed by running total, not
randomized. See `README.md`'s Open Questions for this project's note on it.

### Can a natural canasta be the initial meld?

**Resolved: yes.** A player's first meld of the round can be a complete natural
(or dirty/wild) 7-card canasta outright, as long as its point total clears the
50-point threshold — there's no rule requiring the initial meld to be a small
group first.

## Going out

A player goes out (ends the round) by emptying both their hand and their foot,
**and** having melded at least one of each:
- a Clean Canasta,
- a Dirty Canasta, and
- a Wild Canasta.

**Resolved: no bonus for going out first.** The source rules doc doesn't mention
one, and this project doesn't award one — going out just ends the round and lets
scoring run; a player who doesn't go out is penalized through the usual
"subtract unmelded card values" step in scoring (see below), not through the
winner getting an explicit bonus.

Once a player empties their hand (melds every card in it) and hasn't yet brought
their foot into play, their foot is automatically picked up as their new hand.

## Discarding and the discard pile

- A player may discard once per turn, during the Draw or Meld phase.
- Discarding a **black 3** or **any wild card** (2 or Joker) **freezes** the pile.
- **Resolved: freezing persists until the pile is actually picked up**, not just
  for the single discard that caused it — every discard added on top of a frozen
  pile stays frozen until someone picks the whole thing up.

### Picking up the discard pile

To pick up the pile, a player needs, during their **Draw phase** (before
drawing):
1. At least one initial meld already down (`HasInitialMeld`).
2. A non-empty discard pile.
3. **2 natural (non-wild) cards in hand matching the rank of the top discard
   card.**

If the pile is **frozen**, the same rule applies — natural matches, no wilds —
freezing only blocks using a wild card as one of the two matches; it doesn't add
any other restriction.

Picking up the pile:
- Adds the entire discard pile to the player's hand.
- Immediately melds the top card + the two matching natural cards into a new
  meld (which may itself turn out to be a canasta if there happen to be enough
  matching cards already melded).
- Clears and unfreezes the pile.
- Moves the player straight to their Meld phase.

## Turn structure

1. **Draw phase**: draw 2 cards from the stock (red 3s drawn are set aside and
   replaced automatically — see above), or pick up the discard pile instead.
2. **Meld phase**: lay down any number of valid melds (first one must clear the
   player's initial threshold).
3. **Discard**: discard exactly one card to end the turn (unless the player has
   just gone out, which ends the round instead).

## End-of-round scoring

Per player, per round:

```
+ canasta bonuses (500 / 300 / 2500 per canasta)
+ point value of every card in every meld
+ red 3 bonus (100 each, doubled at 4+)
- 50 per black 3 still in hand/foot
- point value of every card still in hand or foot
```

## End-of-game adjustment

Once, at the very end of the whole game (not per round): any player who **never**
completed a Wild Canasta in any round takes a one-time **-2500** penalty.
(The +2500 bonus itself is awarded per round, the moment it's achieved — this is
a separate, final "didn't ever manage one" penalty.)

## Other notes

- No drag-and-drop in this build — melding/discarding/picking up is click-to-select
  + HUD buttons.
- This build only wires up 2 players (one local, one "opponent" on the same
  device) even though the rules and deck composition support 3-4; see
  `README.md`'s "Known gaps" section.
