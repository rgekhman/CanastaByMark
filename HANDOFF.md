# Canasta by Mark — Handoff

Snapshot as of 2026-12-13. This is a hand-written Unity C# project built entirely
through an AI coding session with no Unity Editor or .NET SDK available in that
session — every change was verified by brace/paren/bracket balance checks and,
for the trickiest logic (meld-finding, the SQLite-format reader that preceded the
current config file), by porting the algorithm to Python and running it against
real data. **Nothing here has been compiled or run in a real Unity Editor yet.**
Treat the first real `Canasta > Build Scene` + Play as the actual first test pass.

## 1. What this is

A 2D "Canasta" card game, playable local-hotseat (one human + one scripted
opponent on the same machine), built with legacy Unity uGUI — no art assets,
every card/panel is drawn procedurally (rounded-rect sprites generated at
scene-build time, text labels for ranks/suits).

See `RULES.md` for the full rules reference and `README.md` for the original
project-structure writeup (slightly stale in places — this file supersedes it
on anything that conflicts; worth reconciling the two at some point).

## 2. Project layout

```
Assets/
  Scripts/Core/        Plain C#, zero UnityEngine dependency (enforced by
                        Canasta.Core.asmdef's noEngineReferences: true).
                        The rules engine - unit-testable on its own.
  Scripts/Unity/        MonoBehaviours: views + GameManager. Uses UnityEngine/
                        UnityEngine.UI only.
  Editor/CanastaSceneBuilder.cs
                        Canasta > Build Scene menu command. Generates the ENTIRE
                        scene hierarchy from code - Canvas, every panel/dialog,
                        every prefab, every serialized field wired. This is the
                        only place scene structure is defined; there's no hand-
                        tuned .unity scene to diverge from it.
  Tests/EditMode/        NUnit tests (Unity Test Framework) for Scripts/Core,
                        via Canasta.Core.Tests.asmdef. Run from the Editor's
                        Window > General > Test Runner, EditMode tab.
  StreamingAssets/canasta.config
                        Plain key=value settings file (see GameConfig.cs).
Tests/RulesEngineSmokeTest/
                        Older, separate ad-hoc dotnet-run console smoke test
                        against Core directly. Predates the EditMode suite;
                        left in place, not removed, not extended further.
```

### Core (`Assets/Scripts/Core`)
`Card`, `Suit`, `Rank`, `GameRules` (point values, meld thresholds, deck
composition per player count) · `Meld`/`MeldType`/`MeldValidator` (canasta
classification, pickup eligibility, pile freezing) · `PlayerState`/`GameState`/
`TurnPhase` (the data model) · `DeckBuilder` · `ScoringService` · `MeldFinder`
(Hint logic) · `TurnController` (draw → meld → discard orchestration against a
`GameState` — this is what `GameManager` and the AI both call into) ·
`SimpleOpponentAi` (legal-moves-only stand-in opponent — draws, melds everything
it legally can, discards; never picks up the discard pile, never extends an
existing table meld, since `TurnController` has no API for that) ·
`ConfigFileReader` (parses the `key=value` config format).

### Unity layer (`Assets/Scripts/Unity`)
`GameManager` (owns `GameState`/`TurnController`, deals, drives the opponent's
turn via `SimpleOpponentAi`, calls `RefreshAll()` into every view after each
action) · `CardView` (click-to-select, not drag-and-drop — the interim control
scheme) · `HandView`/`FootView` (local hand is capped to **one row, full size**;
anything that doesn't fit is reachable only through the "All Cards In My Hand"
dialog, not by shrinking into extra rows — opponent hand still shrinks into
extra rows since it has no such dialog) · `MeldAreaView`/`MeldGroupView` (center
meld table) · `CardListView` (flat scrollable grid — used read-only for the
Discard Pile dialog, and selectable [`allowSelection`] for the All Cards dialog)
· `DiscardPileView`/`DrawPileView` · `HudController` (score/threshold/turn,
button enablement) · `MeldsPanelController` (generic open/close for the
melds/discard/all-cards dialogs) · `AboutPanelController`/`RulesPanelController`/
`NewGameConfirmController`/`ExitGameConfirmController` · `GameConfig` (reads
`canasta.config`) · `PulsingButton` (pulses while `interactable`, used on Draw
and on "All Cards In My Hand" when it has overflow to show).

## 3. Recent session's work (most recent first)

- Renamed the "Your Melds" button/dialog to **"My Melds"**.
- **"All Cards In My Hand"** feature: new button in the left meld column, below
  Discard Pile. Disabled/non-pulsing normally; enabled + pulsing once the hand
  has more cards than fit in the main row's one line. Opens a scrollable,
  centered, spaced dialog (grouped/sorted by denomination descending, same
  order as the main row) showing the *entire* hand. Cards are click-to-select
  there too, wired into the same selection set as the main hand/foot rows, so
  the existing Meld/Discard/Pick Up buttons work on dialog selections with no
  new game logic.
- Left/right menu button spacing unified (4px, matching the HUD panel).
- Left menu panel's spacing-from-edge matched to the right panel's; both status
  bars given left/right margins (16px, matching the meld column).
- Menu panels and both status bars given subtly rounded corners.
- **Removed the "Go Out" button** — it was built but never actually wired to a
  click handler (a real latent bug). Going out is, and always was, fully
  automatic: discard your last card with hand+foot empty and all three canasta
  types already melded, and `TurnController.TryDiscard` ends the round. (This
  makes the README's "Go Out button" section, item 4 above, **stale** — it
  still describes the old, removed button.)
- Opponent card backs and the pickup/draw pile changed from a flat solid color
  to a generated white/light-purple diagonal-stripe texture; pickup pile's
  count label switched from white to black text to stay readable on it.
- Added an **Exit Game** button (below About) with its own Yes/No confirm
  dialog, mirroring the existing New Game confirm pattern.
- **Removed SQLite entirely.** The About dialog's version number used to come
  from a hand-written, dependency-free SQLite file-format reader
  (`MiniSqliteReader.cs`) reading `Assets/StreamingAssets/canasta.db`, built
  after `Mono.Data.Sqlite` turned out to not be available in this Unity
  version. That whole approach is gone now, replaced by the much simpler
  `ConfigFileReader`/`GameConfig` + `Assets/StreamingAssets/canasta.config`
  (plain `key=value` text, currently just `version=1.0.0.0`).
- Added the **EditMode NUnit test suite** (`Assets/Tests/EditMode/`, ~50 cases
  across `GameRulesTests`, `MeldValidatorTests`, `ScoringServiceTests`,
  `MeldFinderTests`, `TurnControllerTests`, `ConfigFileReaderTests`), which
  required splitting `Scripts/Core` into its own `Canasta.Core.asmdef`
  (`noEngineReferences: true` — now *enforced*, not just a doc-comment promise,
  that Core stays plain C#).
- Several dialog layout fixes: meld-row centering (outer layout now stretches
  full width and centers the cards *inside* that, rather than relying on the
  outer layout to center a self-sized box — that approach silently failed),
  meld-card spacing (shrunk card size in meld rows + positive spacing instead
  of heavy negative overlap), Discard Pile grid centering
  (`GridLayoutGroup.childAlignment`).

None of the above has been confirmed working in a real Unity Editor yet —
several items (the SQLite→config swap in particular, and anything layout-
related) were explicitly flagged as unverified when delivered.

## 4. How to pick this up

1. Unzip into a Unity project's `Assets/` folder (or sync file-by-file if
   there's already a working copy on the Unity machine — most turns this
   session only touched a handful of files, not everything).
2. Let Unity import/recompile. **Any change under `Editor/` or that touches
   scene structure (new GameObjects, new dialogs, layout changes, prefab
   changes) needs `Canasta > Build Scene` re-run afterward** — a plain
   recompile only picks up pure-logic changes. Each change was flagged one way
   or the other when delivered; when in doubt, re-run Build Scene, it's safe
   to re-run (it asks before deleting/rebuilding an existing `CanastaCanvas`).
3. Press Play. Deal a hand, click cards to select, use the HUD buttons.
4. Run the EditMode tests: `Window > General > Test Runner` → EditMode tab →
   Run All. **These have never been run** — this is the first real signal on
   whether the hand-verified logic actually holds up.
5. Check the Console for compile errors/warnings on first import — several
   fixes this session (the SQLite removal in particular) were direct responses
   to real Unity compiler errors pasted back from a prior build.

## 5. Known gaps / open items

- **README.md is stale** in a few places (describes the old SQLite config
  path and the removed Go Out button as current). Worth a pass to reconcile
  it with this file and with `RULES.md`.
- **Drag-and-drop** was never implemented — click-to-select + HUD buttons is
  the long-standing interim scheme.
- **Only 2 players wired up** (`GameManager`/`CanastaSceneBuilder` assume one
  local + one opponent); extending to 3-4 means more opponent
  `HandView`/`MeldAreaView` pairs and looping over `State.Players.Skip(1)`.
- **No networking** — "opponent" is `SimpleOpponentAi`, not a second human
  over the network.
- `Tests/RulesEngineSmokeTest/` (the older ad-hoc `dotnet run` smoke test) was
  left in place untouched; the new EditMode suite is the one to extend going
  forward.
- A few rules-ambiguity resolutions from the original design doc are recorded
  in `README.md`'s "Open questions" section and were never revisited this
  session — still worth double-checking against your actual house rules.
