using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Canasta.Core;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Owns the GameState/TurnController, is the single entry point UI events call
    /// into, and pushes state into the views after every change. Attach to an
    /// empty GameObject in the scene (e.g. "GameManager"); wire the view fields
    /// below to the matching objects built by CanastaSceneBuilder (or by hand).
    ///
    /// Control scheme is click-to-select, not drag-and-drop (see CardView): select
    /// cards in your hand/foot, then press one of the three buttons below.
    ///
    /// Assumes 2 players: Players[0] is the local player, Players[1] the opponent.
    /// For 3-4 players, add more opponent HandView/MeldAreaView pairs and extend
    /// RefreshAll() to loop over all non-local players.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Game setup")]
        [SerializeField] private int playerCount = 2;

        [Header("Local player views")]
        [SerializeField] private HandView localHandView;
        [SerializeField] private FootView localFootView;
        [SerializeField] private MeldAreaView localMeldArea;

        [Header("Opponent views")]
        [SerializeField] private HandView opponentHandView;
        [SerializeField] private MeldAreaView opponentMeldArea;

        [Header("Shared piles & HUD")]
        [SerializeField] private DiscardPileView discardPileView;
        [SerializeField] private CardListView discardPileListView;
        [SerializeField] private CardListView allHandCardsListView;
        [SerializeField] private DrawPileView drawPileView;
        [SerializeField] private HudController hud;

        [Header("Opponent AI")]
        [Tooltip("Pause before the AI's turn resolves, just so its move is visible rather than instant.")]
        [SerializeField] private float aiMoveDelaySeconds = 0.6f;

        public GameState State { get; private set; }
        private TurnController _turnController;
        private System.Random _rng;
        private readonly HashSet<Card> _selectedCards = new HashSet<Card>();
        private bool _aiTurnScheduled;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (localHandView != null) localHandView.OnCardClicked += HandleLocalCardClicked;
            if (localFootView != null) localFootView.OnCardClicked += HandleLocalCardClicked;
            if (allHandCardsListView != null) allHandCardsListView.OnCardClicked += HandleLocalCardClicked;
        }

        private void Start()
        {
            StartNewGame();
        }

        /// <summary>Starts a brand-new game: fresh players, scores reset to 0 for
        /// everyone. Use StartNextRound (below) instead when a round just ended and
        /// the same game should continue - per Roman's request, scores accumulate
        /// across rounds within a game and must NOT reset until an actual new game.</summary>
        public void StartNewGame()
        {
            var freshPlayers = new List<PlayerState>();
            for (int i = 0; i < playerCount; i++)
            {
                freshPlayers.Add(new PlayerState
                {
                    // Explicit per Roman's request ("new game scores start at 0 for
                    // all players") - redundant with C#'s own int default, but states
                    // the intent plainly rather than relying on that default silently
                    // doing the right thing. StartNextRound below deliberately does
                    // NOT do this - that's the whole difference between the two.
                    TotalScore = 0
                    // AvailableMeldThresholds isn't set here - PlayerState's own field
                    // initializer already gives a brand-new player the full token set
                    // (50/90/120/150/180). MeldThreshold itself (this round's drawn
                    // token) is assigned below in DealRound, not here.
                });
            }

            DealRound(freshPlayers, roundNumber: 1);
        }

        /// <summary>Continues the current game into its next round: same players,
        /// same accumulated TotalScore and HasAchievedWildCanastaEver (that's a
        /// whole-game flag, not a per-round one) carried forward - only the per-round
        /// play state (hand, foot, melds, this round's meld threshold, etc.) is reset
        /// by dealing a fresh shuffled deck. Scheduled automatically a few seconds
        /// after AnnounceRoundResult shows who won the round that just ended.</summary>
        private void StartNextRound()
        {
            if (State == null) return;

            var carriedPlayers = State.Players.Select(p => new PlayerState
            {
                TotalScore = p.TotalScore,
                HasAchievedWildCanastaEver = p.HasAchievedWildCanastaEver,
                // Carried forward, not reset - this is the whole point of the token
                // system (a used token stays spent across rounds within a game). New
                // list instance so the next round's spend/refill doesn't mutate the
                // previous round's PlayerState object.
                AvailableMeldThresholds = new List<int>(p.AvailableMeldThresholds)
            }).ToList();

            DealRound(carriedPlayers, roundNumber: State.RoundNumber + 1);
        }

        /// <summary>Shared dealing logic for both StartNewGame and StartNextRound - the
        /// only difference between them is what TotalScore/HasAchievedWildCanastaEver
        /// the incoming PlayerState list already carries.</summary>
        private void DealRound(List<PlayerState> players, int roundNumber)
        {
            CancelInvoke(nameof(PlayOpponentTurn));
            CancelInvoke(nameof(ClearStatus));
            CancelInvoke(nameof(StartNextRound));
            _aiTurnScheduled = false;

            _rng = new System.Random();
            State = new GameState { RoundNumber = roundNumber };
            _selectedCards.Clear();

            var deck = DeckBuilder.BuildShuffledDeck(players.Count, _rng);
            State.Players.AddRange(players);

            foreach (var player in State.Players)
            {
                // This round's meld-threshold token: a random draw from whatever this
                // player still has left in their pool (per Roman's request - every
                // player, human and AI alike, draws the same way). TurnController.
                // TryMeld spends the token - and refills the pool if that empties it
                // - the moment it's actually used for a successful initial meld.
                player.MeldThreshold = player.AvailableMeldThresholds[_rng.Next(player.AvailableMeldThresholds.Count)];

                player.Hand.AddRange(deck.GetRange(0, GameRules.HandSize));
                deck.RemoveRange(0, GameRules.HandSize);

                player.Foot.AddRange(deck.GetRange(0, GameRules.FootSize));
                deck.RemoveRange(0, GameRules.FootSize);
            }

            foreach (var card in deck)
            {
                State.DrawPile.Push(card);
            }
            State.DiscardPile.Add(State.DrawPile.Pop());

            _turnController = new TurnController(State, _rng);

            RefreshAll();
            AnnounceMeldThresholds();
        }

        /// <summary>Announces, in the status bar, every player's freshly-drawn meld
        /// threshold for the round that was just dealt (per Roman's request). Called
        /// once per round, right after DealRound assigns each player's
        /// PlayerState.MeldThreshold.</summary>
        private void AnnounceMeldThresholds()
        {
            var local = State.Players[0];
            if (State.Players.Count < 2)
            {
                ShowStatus($"Round {State.RoundNumber} - you need {local.MeldThreshold} to meld.");
                return;
            }

            var opponent = State.Players[1];
            ShowStatus($"Round {State.RoundNumber} - you need {local.MeldThreshold} to meld, opponent needs {opponent.MeldThreshold}.");
        }

        // --- Low-level entry points (used internally and available for custom UI) ---

        /// <summary>Returns how many cards were actually drawn (0-2 - fewer than 2 if
        /// the draw pile ran low, same as TurnController.ProcessDraw), or null if it
        /// wasn't the Draw phase and nothing happened.</summary>
        public int? OnDrawPressed()
        {
            if (State.Phase != TurnPhase.Draw) return null;
            int drawn = _turnController.ProcessDraw();
            RefreshAll();
            return drawn;
        }

        public bool OnMeld(Meld meld)
        {
            bool ok = _turnController.TryMeld(State.CurrentPlayer, meld);
            if (ok) RefreshAll();
            return ok;
        }

        public bool OnDiscard(Card card)
        {
            bool ok = _turnController.TryDiscard(State.CurrentPlayer, card);
            if (ok) RefreshAll();
            return ok;
        }

        public bool OnPickUpDiscardPile(Card firstMatch, Card secondMatch)
        {
            bool ok = _turnController.TryPickUpDiscardPile(State.CurrentPlayer, firstMatch, secondMatch);
            if (ok) RefreshAll();
            return ok;
        }

        // --- HUD button handlers (wire these to the Draw/Meld/Discard/PickUp buttons) ---

        public void DrawButtonClicked()
        {
            var drawn = OnDrawPressed();
            switch (drawn)
            {
                case null:
                    ShowStatus("Can't draw right now - not your Draw phase.", warning: true);
                    break;
                case 0:
                    ShowStatus("Draw pile is empty - nothing left to draw.", warning: true);
                    break;
                case 1:
                    ShowStatus("Drew the last card - draw pile is now empty.");
                    break;
                default:
                    ShowStatus("Drew 2 cards.");
                    break;
            }
        }

        public void MeldSelectedButtonClicked()
        {
            if (_selectedCards.Count == 0)
            {
                ShowStatus("Select at least 3 cards of the same rank (plus optional wilds) to meld.", warning: true);
                return;
            }

            Meld meld;
            try
            {
                meld = new Meld(_selectedCards.ToList());
            }
            catch (System.Exception e)
            {
                ShowStatus($"Not a legal meld: {e.Message}", warning: true);
                return;
            }

            if (OnMeld(meld))
            {
                if (State.Phase == TurnPhase.RoundOver) AnnounceRoundResult();
                else ShowStatus($"Melded {meld.Cards.Count} cards ({meld.Type}).");
                ClearSelection();
            }
            else
            {
                var local = State.Players[0];
                if (State.CurrentPlayer != local || State.Phase != TurnPhase.Meld)
                {
                    ShowStatus("Can't meld right now - draw your 2 cards first.", warning: true);
                }
                else if (!local.HasInitialMeld && meld.PointTotal < local.MeldThreshold)
                {
                    ShowStatus($"That's only {meld.PointTotal} points - you need {local.MeldThreshold} for your initial meld.", warning: true);
                }
                else
                {
                    ShowStatus("Meld didn't meet this round's point threshold, or it isn't your Meld phase.", warning: true);
                }
            }
        }

        public void DiscardSelectedButtonClicked()
        {
            if (_selectedCards.Count != 1)
            {
                ShowStatus("Select exactly one card to discard.", warning: true);
                return;
            }

            var local = State.Players[0];
            var card = _selectedCards.First();
            if (OnDiscard(card))
            {
                if (State.Phase == TurnPhase.RoundOver)
                {
                    AnnounceRoundResult();
                }
                else if (local.HandAndFootEmpty && !local.HasGoneOut)
                {
                    // Reaching here (rather than RoundOver above) means hand/foot are
                    // empty but the draw pile still has cards - the one case the "out
                    // of cards + empty pickup pile" round-over rule doesn't cover, so
                    // the round is technically still stuck rather than over. Rare in
                    // practice; flagged to Roman separately rather than silently
                    // widened to also end the round here.
                    bool hasClean = local.Melds.Any(m => m.Type == MeldType.CleanCanasta);
                    bool hasDirty = local.Melds.Any(m => m.Type == MeldType.DirtyCanasta);
                    bool hasWild = local.Melds.Any(m => m.Type == MeldType.WildCanasta);
                    var missing = new List<string>();
                    if (!hasClean) missing.Add("a Clean Canasta");
                    if (!hasDirty) missing.Add("a Dirty Canasta");
                    if (!hasWild) missing.Add("a Wild Canasta");

                    ShowStatus($"Hand and foot are empty, but you still need {string.Join(" and ", missing)} on the table to go out.", warning: true);
                }
                else
                {
                    ShowStatus("Discarded.");
                }
                ClearSelection();
            }
            else
            {
                ShowStatus("Can't discard that right now.", warning: true);
            }
        }

        public void PickUpPileButtonClicked()
        {
            // "Matching the top discard's rank" wasn't clear enough on its own - name
            // the actual denomination the player needs to select, right in the message.
            var topDiscard = State.DiscardPile.Count > 0 ? State.DiscardPile[State.DiscardPile.Count - 1] : null;
            string denomination = topDiscard != null ? topDiscard.Rank.ToString() : "the top card's";

            if (_selectedCards.Count != 2)
            {
                ShowStatus($"Select 2 natural {denomination} cards from your hand - same denomination as the top of the pile - then press Pick Up Pile.", warning: true);
                return;
            }

            var cards = _selectedCards.ToList();
            if (OnPickUpDiscardPile(cards[0], cards[1]))
            {
                ShowStatus("Picked up the discard pile.");
                ClearSelection();
            }
            else
            {
                ShowStatus($"Can't pick up the pile - you need to have melded already, and both selected cards must be natural {denomination} cards (same denomination as the top of the pile).", warning: true);
            }
        }

        /// <summary>Selects (highlights) a legal meld combination in the local player's hand, if one exists.</summary>
        public void HintButtonClicked()
        {
            var local = State.Players[0];
            var hint = MeldFinder.FindAnyLegalMeld(local);

            if (hint == null || hint.Count == 0)
            {
                ShowStatus("No meld available in your hand right now.", warning: true);
                return;
            }

            _selectedCards.Clear();
            foreach (var card in hint) _selectedCards.Add(card);

            localHandView?.SyncSelectionHighlights(_selectedCards);
            localFootView?.SyncSelectionHighlights(_selectedCards);
            allHandCardsListView?.SyncSelectionHighlights(_selectedCards);
            hud?.SetSelectedPoints(_selectedCards.Sum(c => c.PointValue), _selectedCards.Count);

            ShowStatus($"Hint: select these {hint.Count} cards and press Meld Selected ({hint.Sum(c => c.PointValue)} pts).");
        }

        private const float StatusMessageLifetimeSeconds = 10f;

        /// <summary>Shows a one-line message on the HUD's status line, and mirrors it to the Console.
        /// The message clears itself after <see cref="StatusMessageLifetimeSeconds"/>.</summary>
        private void ShowStatus(string message, bool warning = false)
        {
            if (warning) Debug.LogWarning(message);
            else Debug.Log(message);
            hud?.SetStatus(message);

            CancelInvoke(nameof(ClearStatus));
            Invoke(nameof(ClearStatus), StatusMessageLifetimeSeconds);
        }

        private void ClearStatus()
        {
            hud?.SetStatus(string.Empty);
        }

        // How long the round-result message stays up before the next round is dealt
        // automatically - long enough to read, short enough that a long multi-round
        // game doesn't stall waiting on a click that was never going to come (there's
        // no "Next Round" button; this class only has New Game, which resets scores
        // and would be the wrong thing to reach for between rounds of the same game).
        private const float NextRoundDelaySeconds = 4f;

        /// <summary>Shown exactly once, right when a round transitions into RoundOver
        /// (via the go-out path or the new "out of cards, pickup pile empty" rule -
        /// see TurnController.EndRound) - compares each player's cumulative
        /// PlayerState.TotalScore, which EndRound has just updated for this round, and
        /// declares the higher one the winner. 2-player only, matching the rest of
        /// this class's existing assumption (see the class doc comment). Also queues
        /// up the next round (StartNextRound) - this is a long, multi-round game per
        /// Roman's request, not a single hand that just stops here.</summary>
        private void AnnounceRoundResult()
        {
            var local = State.Players[0];
            string result;
            if (State.Players.Count < 2)
            {
                result = $"Round over. Score: {local.TotalScore}.";
            }
            else
            {
                var opponent = State.Players[1];
                if (local.TotalScore > opponent.TotalScore)
                    result = $"Round over - you win, {local.TotalScore} to {opponent.TotalScore}!";
                else if (opponent.TotalScore > local.TotalScore)
                    result = $"Round over - opponent wins, {opponent.TotalScore} to {local.TotalScore}.";
                else
                    result = $"Round over - it's a tie at {local.TotalScore} points!";
            }

            ShowStatus($"{result} Dealing round {State.RoundNumber + 1}...");
            CancelInvoke(nameof(StartNextRound));
            Invoke(nameof(StartNextRound), NextRoundDelaySeconds);
        }

        // --- Selection state (drives button enablement / highlight; see CardView) ---

        private void HandleLocalCardClicked(Card card)
        {
            // Shared by the main hand row, the foot row, and the "All Cards In My
            // Hand" overflow dialog - whichever one a click came from, all three stay
            // in sync (the same underlying Card may be visible in more than one at
            // once), and the HUD action buttons work on _selectedCards regardless of
            // where the selection happened.
            if (!_selectedCards.Remove(card)) _selectedCards.Add(card);
            localHandView?.SyncSelectionHighlights(_selectedCards);
            localFootView?.SyncSelectionHighlights(_selectedCards);
            allHandCardsListView?.SyncSelectionHighlights(_selectedCards);
            hud?.SetSelectedPoints(_selectedCards.Sum(c => c.PointValue), _selectedCards.Count);
        }

        private void ClearSelection()
        {
            _selectedCards.Clear();
            hud?.SetSelectedPoints(0, 0);
            // RefreshAll() (called by the On* method above) re-renders the hand/foot with
            // fresh, unselected CardViews, so no explicit highlight sync is needed here.
        }

        private void RefreshAll()
        {
            if (State == null) return;

            var local = State.Players[0];
            localHandView?.Render(local.Hand);
            // Same grouping/order as the main hand row (count descending, ties broken
            // by denomination) rather than raw hand order, now that this dialog shows
            // everything.
            allHandCardsListView?.Render(HandView.OrderByCountThenDenomination(local.Hand));
            localFootView?.Render(local);
            localMeldArea?.Render(local.Melds);

            int? opponentScore = null;
            int? opponentMeldedCount = null;
            int? opponentMeldThreshold = null;
            if (State.Players.Count > 1)
            {
                var opponent = State.Players[1];
                opponentHandView?.Render(opponent.Hand);
                opponentMeldArea?.Render(opponent.Melds);
                opponentScore = ScoringService.EarnedPointsSoFar(opponent);
                opponentMeldedCount = opponent.Melds.Sum(m => m.Cards.Count);
                // Passed through so HudController can show both players' thresholds in
                // the (persistent) top info bar, not just in the status bar's 10s-then-
                // gone announcement (AnnounceMeldThresholds below) - per Roman's report
                // that the status-bar version "needs to be there, but it is not": a
                // toast that's long gone by the time you look up reads as never having
                // shown at all, so this keeps it visible for the whole round instead.
                opponentMeldThreshold = opponent.MeldThreshold;
            }

            Card topDiscard = State.DiscardPile.Count > 0 ? State.DiscardPile[State.DiscardPile.Count - 1] : null;
            discardPileView?.Render(topDiscard, State.DiscardFrozen);
            discardPileListView?.Render(State.DiscardPile);
            drawPileView?.Render(State.DrawPile.Count);

            // Live HUD display only - deliberately not the full ScoreRound (see
            // ScoringService.EarnedPointsSoFar's doc comment), so a freshly dealt
            // round reads 0 instead of a large negative unmelded-cards deficit.
            int runningScore = ScoringService.EarnedPointsSoFar(local);
            bool isLocalTurn = State.CurrentPlayer == local;
            // More cards than fit in the main hand row's single line - the "All Cards
            // In My Hand" button is the only way to reach the rest (HandView now caps
            // the main row at one line instead of shrinking into extra rows).
            bool handOverflowing = localHandView != null && local.Hand.Count > localHandView.CardsPerRowAtFullSize();
            bool hintAvailable = isLocalTurn && State.Phase == TurnPhase.Meld
                                  && MeldFinder.FindAnyLegalMeld(local) != null;
            hud?.Render(local, runningScore, opponentScore, opponentMeldedCount, opponentMeldThreshold, isLocalTurn, handOverflowing, hintAvailable, State.Phase, State.RoundNumber);

            MaybeScheduleOpponentTurn(local);
        }

        // --- Opponent AI (2-player assumption, same as the rest of this class) -------

        private void MaybeScheduleOpponentTurn(PlayerState local)
        {
            if (State.Phase == TurnPhase.RoundOver) return;
            if (State.CurrentPlayer == local) return; // local player's turn - nothing to schedule
            if (_aiTurnScheduled) return;

            _aiTurnScheduled = true;
            Invoke(nameof(PlayOpponentTurn), aiMoveDelaySeconds);
        }

        private void PlayOpponentTurn()
        {
            _aiTurnScheduled = false;
            if (State == null || State.Phase == TurnPhase.RoundOver) return;
            if (State.CurrentPlayer == State.Players[0]) return; // became local's turn some other way

            SimpleOpponentAi.PlayTurn(State, _turnController);
            if (State.Phase == TurnPhase.RoundOver) AnnounceRoundResult();
            else ShowStatus("Opponent played their turn.");
            RefreshAll();
        }
    }
}
