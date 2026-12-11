# Canasta by Mark — Unity project starter

This isn't a full Unity project folder (no `ProjectSettings`/`Library` — those only
come from the Unity Editor itself, and this environment doesn't have Unity or the
.NET SDK installed to generate or compile them). What's here is the real content:
the rules engine and the MonoBehaviour views, ready to drop into a Unity project.

See the companion design doc for the full rules reference, data model and scene
layout this code implements.

## 1. Create the Unity project

1. Open Unity Hub → **New project** → **2D (URP or Built-in, either works)** template.
2. Name it `CanastaByMark`, create it.
3. Copy this folder's `Assets/Scripts` into the new project's `Assets/` folder
   (so you end up with `CanastaByMark/Assets/Scripts/Core/...` and
   `CanastaByMark/Assets/Scripts/Unity/...`).
4. Let Unity import and compile. It should compile clean — everything under
   `Scripts/Core` is plain C# with no `UnityEngine` reference, and everything under
   `Scripts/Unity` only uses standard `UnityEngine`/`UnityEngine.UI` types.

## 2. What's in `Assets/Scripts/Core` (the rules engine)

Plain C#, no Unity dependency, so it's unit-testable on its own:

- `Card`, `Suit`, `Rank`, `GameRules` — card data and the constants from the rules
  (point values, meld thresholds, canasta sizes, deck composition per player count).
- `Meld`, `MeldType`, `MeldValidator` — meld composition and canasta classification
  (Basic / Clean / Dirty / Wild), discard-pile pickup eligibility, pile freezing.
- `PlayerState`, `GameState`, `TurnPhase` — the data model for one game in progress.
- `DeckBuilder` — builds and shuffles the right deck for 2/3/4 players.
- `ScoringService` — end-of-round scoring, including the red-3 doubling rule and
  the once-per-game Wild Canasta penalty.
- `TurnController` — orchestrates a turn (draw → meld → discard) against a
  `GameState`. This is what `GameManager` calls into.

## 3. What's in `Assets/Scripts/Unity` (the presentation layer)

MonoBehaviours that render `Core` state and route input back into it. No art
assets needed — `CardView` draws its own face (a colored background + a text
label like `7♥` or `JOKER`), so the game is playable the moment it compiles.

- `GameManager` — owns the `GameState`/`TurnController`, deals a new game, and
  calls `RefreshAll()` into every view after each action. Exposes the button
  handlers (`DrawButtonClicked`, `MeldSelectedButtonClicked`,
  `DiscardSelectedButtonClicked`, `PickUpPileButtonClicked`) the HUD buttons call,
  plus the lower-level `OnDrawPressed`/`OnMeld`/`OnDiscard`/`OnPickUpDiscardPile`.
- `CardView` — one card. **Control scheme is click-to-select, not drag-and-drop**:
  only cards in the local player's hand/foot are selectable (click toggles a
  yellow highlight); you then press a HUD button to act on the selection.
  Drag-and-drop is still the eventual goal (see design doc's Implementation
  Plan) — this is the interim scheme so the game is actually playable now.
- `HandView`, `FootView` — render a hand/foot; `allowSelection` turns click-to-select
  on (local hand/foot) or off (opponent hand, always face-down and unselectable).
- `MeldAreaView`, `MeldGroupView` — the shared center meld table: one panel per
  player, one group per active rank/canasta, with a Clean/Dirty/Wild badge.
- `DiscardPileView`, `DrawPileView` — the two center piles.
- `HudController` — bottom-right HUD (meld threshold, score, turn, buttons).

## 4. Building the scene

**Menu: `Canasta > Build Scene`** (added by `Assets/Editor/CanastaSceneBuilder.cs`).
This builds the whole hierarchy from the design doc's layout section in one go:
the Canvas, the `CardView`/`MeldGroupView` prefabs (saved under `Assets/Prefabs`),
every panel (opponent hand/meld area top, local hand/foot/meld area bottom, draw
and discard piles center, HUD bottom-right), a `GameManager` with every
serialized field wired, and the HUD's buttons bound to it. Press Play afterwards
and you should see a dealt hand you can click to select and act on.

It's a generated layout, not hand-tuned — nudge panel positions/sizes/colors in
the Inspector to taste afterwards. Re-running the menu item asks before deleting
and rebuilding an existing `CanastaCanvas`.

If you'd rather wire the scene by hand instead: build one Canvas (Screen Space -
Overlay) with, back to front: table background → `MeldAreaView` → `DrawPileView`/
`DiscardPileView` → opponent `HandView` (top edge) → local `HandView`/`FootView`
(bottom edge) → HUD (`HudController`, bottom-right), and wire each view's
serialized fields (prefabs, parents, labels) in the Inspector.

**The "Go Out" button is just an indicator** — it lights up (via
`HudController`'s `canGoOut`) when your hand and foot are both empty, but going
out actually happens automatically through `DiscardSelectedButtonClicked` once
`TurnController` sees hand+foot empty and all three canasta types on the table.
It isn't wired to its own action.

## 5. Sanity-checking the rules engine without Unity

`Tests/RulesEngineSmokeTest` compiles the `Core` scripts directly (no Unity needed)
and runs a handful of checks against the rules doc's own worked examples (deck
sizes, canasta classification, the red-3 doubling rule, discard-pile pickup
eligibility). Requires the .NET SDK (6.0+), which this environment doesn't have —
run it on your own machine:

```
cd Tests/RulesEngineSmokeTest
dotnet run
```

This was **not run in this sandbox** (no .NET SDK installed here) — review it
and run it locally before trusting it.

## Open questions (from the design doc, unresolved in the source rules)

- Is there a bonus for going out first, and how much?
- Can a player meld a natural 7-card canasta directly, before reaching their point
  threshold?
- Does discarding onto a frozen pile keep it frozen until picked up (assumed: yes),
  or does freezing only apply to the single discard that caused it?
- Which of `GameRules.MeldThresholds` (50/90/120/150/180) applies to a given
  player/game? The source doc just lists the five numbers with no mechanism
  attached. **Resolved**: flat 50 for every player, every game
  (`GameRules.InitialMeldThreshold`) - not score-bracketed, not random.

`TurnController`/`MeldValidator` took the first, listed assumption for each of the
unresolved ones. Adjust if that's not what you intended.

## Known gaps / next steps

- **Drag-and-drop** isn't implemented — click-to-select + HUD buttons stand in
  for it (see above). Swapping it in later means re-adding drag handlers to
  `CardView` and drop-zone logic on `MeldAreaView`/`DiscardPileView`.
- **3-4 players**: `GameManager`/`CanastaSceneBuilder` only wire up one local
  player + one opponent. Extending to 3-4 means adding more opponent
  `HandView`/`MeldAreaView` pairs and looping `RefreshAll()` over
  `State.Players.Skip(1)` instead of assuming index 1 is the only opponent.
- **No AI / no networking** — this is a local 2-player hotseat scaffold; whoever
  is "the opponent" just uses the same device for now.
- Nothing here has been opened in the Unity Editor — review `CanastaSceneBuilder`
  and the views once you've run `Build Scene`, before trusting the layout.
