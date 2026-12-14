using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Canasta.UnityLayer;
using Canasta.Core;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace Canasta.EditorTools
{
    /// <summary>
    /// One-click scene builder: creates the Canvas, the CardView/MeldGroupView
    /// prefabs, the full layout from the design doc's "2D scene / UI layout"
    /// section, and wires every serialized reference on GameManager and the views.
    ///
    /// Menu: Canasta > Build Scene. Safe to re-run - it only reuses what's already
    /// there by name, it won't duplicate the canvas on a second run as long as you
    /// haven't renamed "CanastaCanvas".
    ///
    /// This builds the STATIC layout and wiring. It doesn't position every panel
    /// pixel-perfectly - nudge things in the Inspector afterwards to taste, same as
    /// you would with any generated layout.
    /// </summary>
    public static class CanastaSceneBuilder
    {
        private const string PrefabFolder = "Assets/Prefabs";
        private const string CardViewPrefabPath = PrefabFolder + "/CardView.prefab";
        private const string MeldGroupPrefabPath = PrefabFolder + "/MeldGroupView.prefab";

        // Shipped art asset (not procedurally generated like the rounded-rect sprites
        // below) - the "Canasta by Mark" logo, used both on the About page and as the
        // startup splash screen.
        private const string SplashLogoPath = "Assets/Generated/SplashLogo.png";

        // Condensed version of the project's RULES.md, shown in the scrollable
        // "Game Rules" dialog. Kept here (not loaded from RULES.md at runtime) so the
        // dialog works in a build with no filesystem access to the repo root.
        private const string RulesText =
@"DECK
2-4 players. Deck size scales with player count (N+1 standard 52-card decks,
2 jokers each): 2 players = 3 decks + 6 jokers (162 cards); 3 players = 7 decks
+ 14 jokers (378); 4 players = 9 decks + 18 jokers (486).
Each player gets a 13-card hand and a 13-card foot (a hidden second hand,
picked up once the first hand is emptied).

CARD VALUES
4-8: 5 pts   9-K: 10 pts   Ace: 20 pts
2 (wild): 25 pts   Joker (wild): 50 pts
Red 3: 100 pts each (scored separately, never melded)
Black 3: -50 pts each if still in hand/foot when the round ends

RED & BLACK 3s
A red 3 drawn goes straight to a separate scored pile and a replacement card
is drawn immediately - it's never melded or held in hand. 4 or more red 3s in
a round doubles the total red-3 bonus.
A black 3 melds only with other black 3s (never with wilds), and discarding
one freezes the pile (see below).

MELDS & CANASTAS
A basic meld is 3+ cards of one rank, plus any number of wilds, as long as at
least one natural card of that rank is present.
A meld of 7+ cards is a canasta:
  Clean canasta (all natural): +500
  Dirty canasta (has wilds, 4+ natural cards): +300
  Wild canasta (7+ cards, all wild): +2500
Every meld's own card values are added on top of any canasta bonus.

MELD THRESHOLD
Each player draws a random threshold (50, 90, 120, 150 or 180) at the start
of every round, from their own pool of those five values - once drawn, a
value leaves the pool until the pool runs out and refills. Your threshold
and your opponent's are both shown in the top bar.
The threshold isn't just for your first meld of the round - EVERY meld you
lay down that round, the whole round through, must clear it on its own.
A natural canasta CAN be used to clear it, as long as it meets the total.

GOING OUT
A player goes out by emptying both hand and foot, having melded at least one
Clean Canasta, one Dirty Canasta, and one Wild Canasta. There's no bonus for
going out first - going out just ends the round; everyone (including the
player who went out) is scored normally afterward.

DISCARDING & THE PILE
Discarding a black 3 or any wild card freezes the pile. Freezing persists
until the pile is actually picked up - every discard on top of a frozen pile
stays frozen, not just the one that caused it.

PICKING UP THE PILE
During your Draw phase (before drawing), you can pick up the whole pile if:
  - you already have your initial meld down,
  - the pile isn't empty, and
  - you hold 2 natural (non-wild) cards matching the top discard's rank.
If the pile is frozen, the same rule applies - wilds just can't be used as
either of your two matching cards.
Picking up the pile adds it all to your hand, immediately melds the top card
plus your two matches into a new meld, and clears/unfreezes the pile.

TURN STRUCTURE
1. Draw 2 cards (or pick up the discard pile instead).
2. Meld any number of valid melds.
3. Discard exactly one card to end your turn.

SCORING (per round, per player)
+ canasta bonuses (500 / 300 / 2500)
+ point value of every melded card
+ red 3 bonus (100 each, doubled at 4+)
- 50 per black 3 left in hand/foot
- point value of every card left in hand or foot

END OF GAME
Once, at the very end of the whole game: any player who never completed a
Wild Canasta in any round takes a one-time -2500 penalty.";

        [MenuItem("Canasta/Build Scene")]
        public static void BuildScene()
        {
            EnsureEventSystem();

            var canvasGo = GameObject.Find("CanastaCanvas");
            if (canvasGo != null)
            {
                if (!EditorUtility.DisplayDialog("Canasta Scene Builder",
                    "A \"CanastaCanvas\" already exists in this scene. Delete it and rebuild from scratch?",
                    "Delete & rebuild", "Cancel"))
                {
                    return;
                }
                Object.DestroyImmediate(canvasGo);
            }

            // Clean up GameManager(s) from any previous run - this used to just add a new
            // one every time without removing the old one, leaving stray, unwired copies
            // behind each time you rebuilt.
            foreach (var oldGm in Object.FindObjectsByType<GameManager>(FindObjectsSortMode.None))
            {
                Object.DestroyImmediate(oldGm.gameObject);
            }

            var cardViewPrefab = BuildCardViewPrefab();
            var meldGroupPrefab = BuildMeldGroupPrefab(cardViewPrefab);

            var canvas = BuildCanvas();
            BuildBackground(canvas.transform);

            var opponentHand = BuildHandRow(canvas.transform, "OpponentHand", cardViewPrefab,
                anchorMin: new Vector2(0f, 1f), anchorMax: new Vector2(1f, 1f),
                pivot: new Vector2(0.5f, 1f), anchoredPos: new Vector2(0, -16), size: new Vector2(0, 110),
                faceDown: true, allowSelection: false);

            // Bottom-up stacking, each row's bottom edge clear of the one below it. Now
            // that the status bar lives up near the top info bar instead of down here,
            // this whole bottom area is free, so there's room for a real margin below
            // the hand: LocalHand (52-226) -> LocalFoot (236-306).
            var localFoot = BuildFootRow(canvas.transform, cardViewPrefab,
                anchorMin: new Vector2(0f, 0f), anchorMax: new Vector2(1f, 0f),
                pivot: new Vector2(0.5f, 0f), anchoredPos: new Vector2(0, 236), size: new Vector2(0, 70));

            // Both players' meld headers live together in a column on the far-left
            // edge instead of a bottom/top strip - that strip used to overlap the
            // draw/discard piles and the Foot label once a player actually had melds.
            // Each header opens that player's own scrollable melds dialog (built
            // further down, once the HUD/GameManager exist) rather than expanding
            // inline, which used to overflow off-screen once a player had several melds.
            var meldHeaders = BuildMeldColumn(canvas.transform);

            var opponentMeldsDialog = BuildMeldsDialog(canvas.transform, "OpponentMeldsPanel", "Opponent's Melds", meldGroupPrefab);
            var localMeldsDialog = BuildMeldsDialog(canvas.transform, "MyMeldsPanel", "My Melds", meldGroupPrefab);
            var opponentMeldArea = opponentMeldsDialog.meldArea;
            var localMeldArea = localMeldsDialog.meldArea;

            // Built here too, alongside the melds dialogs, for the same reason - so
            // GameManager can be wired to its CardListView below before it exists.
            var discardPileDialog = BuildDiscardPileDialog(canvas.transform, cardViewPrefab);
            var allHandCardsDialog = BuildAllHandCardsDialog(canvas.transform, cardViewPrefab);

            // Top-pivoted (not bottom-pivoted) so that when HandView needs extra rows for
            // an overflowing hand, it grows DOWN from this fixed top edge instead of
            // growing up into the foot row above it. Raised from 186 to 226 to leave a
            // visible ~40px margin below the cards instead of them sitting flush with
            // the bottom of the screen.
            var localHand = BuildHandRow(canvas.transform, "LocalHand", cardViewPrefab,
                anchorMin: new Vector2(0f, 0f), anchorMax: new Vector2(1f, 0f),
                pivot: new Vector2(0.5f, 1f), anchoredPos: new Vector2(0, 226), size: new Vector2(0, 130),
                faceDown: false, allowSelection: true);

            var statusBar = BuildStatusBar(canvas.transform);

            var drawPile = BuildDrawPile(canvas.transform);
            var discardPile = BuildDiscardPile(canvas.transform, cardViewPrefab);
            var topInfoBar = BuildTopInfoBar(canvas.transform);
            var hud = BuildHud(canvas.transform, topInfoBar.threshold, topInfoBar.score, topInfoBar.turn);

            var hudSo = new SerializedObject(hud);
            hudSo.FindProperty("statusLabel").objectReferenceValue = statusBar.label;
            hudSo.FindProperty("statusBackground").objectReferenceValue = statusBar.background;
            hudSo.FindProperty("selectedPointsLabel").objectReferenceValue = topInfoBar.selectedPoints;
            // Lives in the meld column (built above), not this panel - see the field's
            // own doc comment on HudController.
            hudSo.FindProperty("allHandCardsButton").objectReferenceValue = meldHeaders.allCardsHeader;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            var gmGo = new GameObject("GameManager", typeof(GameManager));
            var gm = gmGo.GetComponent<GameManager>();
            var gmSo = new SerializedObject(gm);
            gmSo.FindProperty("localHandView").objectReferenceValue = localHand;
            gmSo.FindProperty("localFootView").objectReferenceValue = localFoot;
            gmSo.FindProperty("localMeldArea").objectReferenceValue = localMeldArea;
            gmSo.FindProperty("opponentHandView").objectReferenceValue = opponentHand;
            gmSo.FindProperty("opponentMeldArea").objectReferenceValue = opponentMeldArea;
            gmSo.FindProperty("discardPileListView").objectReferenceValue = discardPileDialog.cardListView;
            gmSo.FindProperty("allHandCardsListView").objectReferenceValue = allHandCardsDialog.cardListView;
            gmSo.FindProperty("discardPileView").objectReferenceValue = discardPile;
            gmSo.FindProperty("drawPileView").objectReferenceValue = drawPile;
            gmSo.FindProperty("hud").objectReferenceValue = hud;
            gmSo.ApplyModifiedPropertiesWithoutUndo();

            WireHudButtons(hud, gm);

            var confirmPanel = BuildConfirmDialog(canvas.transform);
            var newGameController = hud.gameObject.AddComponent<NewGameConfirmController>();
            var newGameSo = new SerializedObject(newGameController);
            newGameSo.FindProperty("confirmPanel").objectReferenceValue = confirmPanel;
            newGameSo.FindProperty("gameManager").objectReferenceValue = gm;
            newGameSo.ApplyModifiedPropertiesWithoutUndo();
            BindButton(hud.transform, "NewGameButton", newGameController.NewGameButtonClicked);
            BindButton(confirmPanel.transform, "Inner/ButtonRow/YesButton", newGameController.YesClicked);
            BindButton(confirmPanel.transform, "Inner/ButtonRow/NoButton", newGameController.NoClicked);

            var aboutPanel = BuildAboutPanel(canvas.transform);
            var aboutController = hud.gameObject.AddComponent<AboutPanelController>();
            var aboutSo = new SerializedObject(aboutController);
            aboutSo.FindProperty("aboutPanel").objectReferenceValue = aboutPanel.panelGo;
            aboutSo.FindProperty("versionLabel").objectReferenceValue = aboutPanel.versionLabel;
            aboutSo.ApplyModifiedPropertiesWithoutUndo();
            BindButton(hud.transform, "AboutButton", aboutController.AboutButtonClicked);
            BindButton(aboutPanel.panelGo.transform, "Inner/ButtonRow/CloseAboutButton", aboutController.CloseClicked);

            var exitConfirmPanel = BuildExitConfirmDialog(canvas.transform);
            var exitGameController = hud.gameObject.AddComponent<ExitGameConfirmController>();
            var exitGameSo = new SerializedObject(exitGameController);
            exitGameSo.FindProperty("confirmPanel").objectReferenceValue = exitConfirmPanel;
            exitGameSo.ApplyModifiedPropertiesWithoutUndo();
            BindButton(hud.transform, "ExitGameButton", exitGameController.ExitGameButtonClicked);
            BindButton(exitConfirmPanel.transform, "Inner/ButtonRow/YesButton", exitGameController.YesClicked);
            BindButton(exitConfirmPanel.transform, "Inner/ButtonRow/NoButton", exitGameController.NoClicked);

            var rulesPanel = BuildRulesDialog(canvas.transform);
            var rulesController = hud.gameObject.AddComponent<RulesPanelController>();
            var rulesSo = new SerializedObject(rulesController);
            rulesSo.FindProperty("rulesPanel").objectReferenceValue = rulesPanel;
            rulesSo.ApplyModifiedPropertiesWithoutUndo();
            BindButton(hud.transform, "GameRulesButton", rulesController.GameRulesButtonClicked);
            BindButton(rulesPanel.transform, "Inner/ButtonRow/CloseRulesButton", rulesController.CloseClicked);

            // The melds dialogs and their header buttons were already built above
            // (before GameManager, so localMeldArea/opponentMeldArea could be wired
            // in) - just hook up open/close here.
            var opponentMeldsController = hud.gameObject.AddComponent<MeldsPanelController>();
            var opponentMeldsSo = new SerializedObject(opponentMeldsController);
            opponentMeldsSo.FindProperty("panel").objectReferenceValue = opponentMeldsDialog.panelGo;
            opponentMeldsSo.FindProperty("content").objectReferenceValue = opponentMeldsDialog.content;
            opponentMeldsSo.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.Events.UnityEventTools.AddPersistentListener(meldHeaders.opponentHeader.onClick, opponentMeldsController.OpenClicked);
            BindButton(opponentMeldsDialog.panelGo.transform, "Inner/ButtonRow/CloseButton", opponentMeldsController.CloseClicked);

            var localMeldsController = hud.gameObject.AddComponent<MeldsPanelController>();
            var localMeldsSo = new SerializedObject(localMeldsController);
            localMeldsSo.FindProperty("panel").objectReferenceValue = localMeldsDialog.panelGo;
            localMeldsSo.FindProperty("content").objectReferenceValue = localMeldsDialog.content;
            localMeldsSo.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.Events.UnityEventTools.AddPersistentListener(meldHeaders.localHeader.onClick, localMeldsController.OpenClicked);
            BindButton(localMeldsDialog.panelGo.transform, "Inner/ButtonRow/CloseButton", localMeldsController.CloseClicked);

            var discardPileController = hud.gameObject.AddComponent<MeldsPanelController>();
            var discardPileControllerSo = new SerializedObject(discardPileController);
            discardPileControllerSo.FindProperty("panel").objectReferenceValue = discardPileDialog.panelGo;
            discardPileControllerSo.FindProperty("content").objectReferenceValue = discardPileDialog.content;
            discardPileControllerSo.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.Events.UnityEventTools.AddPersistentListener(meldHeaders.discardPileHeader.onClick, discardPileController.OpenClicked);
            BindButton(discardPileDialog.panelGo.transform, "Inner/ButtonRow/CloseButton", discardPileController.CloseClicked);

            var allCardsController = hud.gameObject.AddComponent<MeldsPanelController>();
            var allCardsControllerSo = new SerializedObject(allCardsController);
            allCardsControllerSo.FindProperty("panel").objectReferenceValue = allHandCardsDialog.panelGo;
            allCardsControllerSo.FindProperty("content").objectReferenceValue = allHandCardsDialog.content;
            allCardsControllerSo.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.Events.UnityEventTools.AddPersistentListener(meldHeaders.allCardsHeader.onClick, allCardsController.OpenClicked);
            BindButton(allHandCardsDialog.panelGo.transform, "Inner/ButtonRow/CloseButton", allCardsController.CloseClicked);

            // The melds dialogs were built early (right after the meld column, before
            // the draw/discard piles and HUD existed) purely so GameManager could be
            // wired to their MeldAreaViews - that made them the EARLIEST children
            // under the canvas, which in Unity UI means the BACK of the render order,
            // so the draw pile/discard pile/hand rows (all built later) were drawing
            // on top of them. Move them to the front now that everything else exists.
            opponentMeldsDialog.panelGo.transform.SetAsLastSibling();
            localMeldsDialog.panelGo.transform.SetAsLastSibling();
            discardPileDialog.panelGo.transform.SetAsLastSibling();
            allHandCardsDialog.panelGo.transform.SetAsLastSibling();

            // Built last so it's the topmost sibling under the canvas and covers
            // absolutely everything (menus, dialogs, the lot) the instant the game
            // starts, then hides itself after a couple of seconds.
            BuildSplashScreen(canvas.transform);

            Selection.activeGameObject = canvas.gameObject;
            Debug.Log("Canasta scene built. Press Play to deal a hand - select cards, then use the HUD buttons " +
                      "(Draw / Meld Selected / Discard Selected / Pick Up Pile). Nudge panel positions to taste.");
        }

        /// <summary>
        /// Creates an EventSystem with the input module that matches this project's
        /// Active Input Handling setting (Edit > Project Settings > Player). Using the
        /// wrong one doesn't fail to compile - it compiles fine and then spams
        /// InvalidOperationException every frame at runtime, and clicks silently don't
        /// register. If an EventSystem already exists with the wrong module (e.g. from
        /// an earlier run of this builder, before this fix), swap it instead of leaving
        /// it broken.
        /// </summary>
        private static void EnsureEventSystem()
        {
            var existing = Object.FindFirstObjectByType<EventSystem>();

#if ENABLE_INPUT_SYSTEM
            if (existing != null)
            {
                var legacyModule = existing.GetComponent<StandaloneInputModule>();
                if (legacyModule != null && existing.GetComponent<InputSystemUIInputModule>() == null)
                {
                    Object.DestroyImmediate(legacyModule);
                    existing.gameObject.AddComponent<InputSystemUIInputModule>();
                }
                return;
            }

            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
#else
            if (existing != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
#endif
            Undo.RegisterCreatedObjectUndo(es, "Create EventSystem");
        }

        private static Canvas BuildCanvas()
        {
            var go = new GameObject("CanastaCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);

            return canvas;
        }

        private static void BuildBackground(Transform canvasTransform)
        {
            var rect = CreateStretched("Background", canvasTransform);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.07f, 0.28f, 0.16f);
            rect.SetAsFirstSibling();
        }

        // --- Prefabs ---------------------------------------------------------

        private static CardView BuildCardViewPrefab()
        {
            EnsureFolder(PrefabFolder);

            // Always rebuild (not "reuse if present") so style tweaks here actually
            // show up next time you run Build Scene, instead of silently keeping
            // whatever was baked into the prefab on the very first run.
            var root = new GameObject("CardView", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(96, 134);

            var background = root.GetComponent<Image>();
            background.color = Color.white;
            background.sprite = GetRoundedCardFillSprite();
            background.type = Image.Type.Sliced;

            // Fixed-color outline, separate from the background so selection tinting
            // (CardView lerps `background.color` toward yellow) never discolors it.
            var outlineGo = new GameObject("Outline", typeof(RectTransform), typeof(Image));
            outlineGo.transform.SetParent(root.transform, false);
            StretchFull((RectTransform)outlineGo.transform);
            var outlineImage = outlineGo.GetComponent<Image>();
            outlineImage.sprite = GetRoundedCardOutlineSprite();
            outlineImage.type = Image.Type.Sliced;
            outlineImage.color = Color.black;
            outlineImage.raycastTarget = false; // card clicks are handled by the root's IPointerClickHandler

            // Big suit icon, centered on the face - the card's main content, per
            // Roman's "suit in the middle" request (classic playing-card layout).
            // CardView.Bind assigns one of the four sprites below by the card's
            // actual suit and tints it red/black; hidden for the Joker, which uses
            // JokerIllustration below instead since it has no real suit to draw.
            var centerSuitGo = new GameObject("CenterSuitIcon", typeof(RectTransform), typeof(Image));
            centerSuitGo.transform.SetParent(root.transform, false);
            var centerSuitRect = centerSuitGo.GetComponent<RectTransform>();
            centerSuitRect.anchorMin = new Vector2(0.5f, 0.5f);
            centerSuitRect.anchorMax = new Vector2(0.5f, 0.5f);
            centerSuitRect.pivot = new Vector2(0.5f, 0.5f);
            centerSuitRect.anchoredPosition = Vector2.zero;
            centerSuitRect.sizeDelta = new Vector2(56, 68);
            var centerSuitImage = centerSuitGo.GetComponent<Image>();
            centerSuitImage.preserveAspect = true;
            centerSuitImage.raycastTarget = false;

            // Original jester illustration, same spot the old plain "JKR" text used
            // to fill - shown only for the Joker (CardView.Bind), which has no real
            // suit for CenterSuitIcon above to draw. Roman asked for art here instead
            // of text; he first sent a watermarked stock photo, which can't be used
            // (not licensed for a distributed build), so this is an original drawing
            // instead - see GetJokerIllustrationSprite.
            var jokerIllustrationGo = new GameObject("JokerIllustration", typeof(RectTransform), typeof(Image));
            jokerIllustrationGo.transform.SetParent(root.transform, false);
            var jokerIllustrationRect = jokerIllustrationGo.GetComponent<RectTransform>();
            jokerIllustrationRect.anchorMin = Vector2.zero;
            jokerIllustrationRect.anchorMax = Vector2.one;
            jokerIllustrationRect.offsetMin = new Vector2(6, 6);
            jokerIllustrationRect.offsetMax = new Vector2(-6, -6);
            var jokerIllustrationImage = jokerIllustrationGo.GetComponent<Image>();
            jokerIllustrationImage.sprite = GetJokerIllustrationSprite();
            jokerIllustrationImage.preserveAspect = true;
            jokerIllustrationImage.raycastTarget = false;

            // Top-left corner badge: rank text stacked above a small copy of the same
            // suit icon (classic playing-card corner), per Roman's "suit and rank in
            // the top left corner" request.
            // Shared box width for both the rank text and the suit icon below it, so
            // centering each within the same width lines their centers up - rank is
            // wider (needs room for "10" at a larger font) than the suit icon, so a
            // plain shared left edge (the old layout) put the suit noticeably left of
            // the rank's visual center instead of directly under it.
            const float cornerBoxX = 4f, cornerBoxWidth = 28f;

            var cornerRankGo = new GameObject("CornerRankLabel", typeof(RectTransform), typeof(Text));
            cornerRankGo.transform.SetParent(root.transform, false);
            var cornerRankRect = cornerRankGo.GetComponent<RectTransform>();
            cornerRankRect.anchorMin = new Vector2(0f, 1f);
            cornerRankRect.anchorMax = new Vector2(0f, 1f);
            cornerRankRect.pivot = new Vector2(0f, 1f);
            cornerRankRect.anchoredPosition = new Vector2(cornerBoxX, -3);
            cornerRankRect.sizeDelta = new Vector2(cornerBoxWidth, 20);

            var cornerRankLabel = cornerRankGo.GetComponent<Text>();
            cornerRankLabel.alignment = TextAnchor.UpperCenter;
            cornerRankLabel.fontSize = 18;
            cornerRankLabel.fontStyle = FontStyle.Bold;
            cornerRankLabel.color = Color.black;
            cornerRankLabel.font = GetDefaultFont();

            const float cornerSuitSize = 18f;
            var cornerSuitGo = new GameObject("CornerSuitIcon", typeof(RectTransform), typeof(Image));
            cornerSuitGo.transform.SetParent(root.transform, false);
            var cornerSuitRect = cornerSuitGo.GetComponent<RectTransform>();
            cornerSuitRect.anchorMin = new Vector2(0f, 1f);
            cornerSuitRect.anchorMax = new Vector2(0f, 1f);
            cornerSuitRect.pivot = new Vector2(0f, 1f);
            // Horizontally centered under CornerRankLabel's box (same cornerBoxWidth),
            // directly below it (that label's own 20px height plus a 1px gap).
            cornerSuitRect.anchoredPosition = new Vector2(cornerBoxX + (cornerBoxWidth - cornerSuitSize) / 2f, -24);
            cornerSuitRect.sizeDelta = new Vector2(cornerSuitSize, cornerSuitSize);
            var cornerSuitImage = cornerSuitGo.GetComponent<Image>();
            cornerSuitImage.preserveAspect = true;
            cornerSuitImage.raycastTarget = false;

            // Small meld point value, pinned to the bottom-left corner.
            var pointValueGo = new GameObject("PointValue", typeof(RectTransform), typeof(Text));
            pointValueGo.transform.SetParent(root.transform, false);
            var pointValueRect = pointValueGo.GetComponent<RectTransform>();
            pointValueRect.anchorMin = new Vector2(0f, 0f);
            pointValueRect.anchorMax = new Vector2(0f, 0f);
            pointValueRect.pivot = new Vector2(0f, 0f);
            pointValueRect.anchoredPosition = new Vector2(4, 3);
            pointValueRect.sizeDelta = new Vector2(24, 16);

            var pointValueLabel = pointValueGo.GetComponent<Text>();
            pointValueLabel.alignment = TextAnchor.LowerLeft;
            pointValueLabel.fontSize = 11;
            pointValueLabel.fontStyle = FontStyle.Bold;
            pointValueLabel.color = new Color(0.35f, 0.35f, 0.35f);
            pointValueLabel.font = GetDefaultFont();

            // "Canasta By Mark" watermark over the face-down back, 50% opacity (see
            // GetCardBackLogoSprite). Sits above the outline, below the (face-up-only)
            // text/icons above, and starts hidden - CardView.Bind/BindFaceDown toggle
            // it based on which side is showing.
            var cardBackLogoImage = AddCardBackLogoOverlay(root.transform);
            cardBackLogoImage.gameObject.SetActive(false);

            var cardView = root.AddComponent<CardView>();
            var so = new SerializedObject(cardView);
            so.FindProperty("background").objectReferenceValue = background;
            so.FindProperty("centerSuitIcon").objectReferenceValue = centerSuitImage;
            so.FindProperty("jokerIllustration").objectReferenceValue = jokerIllustrationImage;
            so.FindProperty("cornerRankLabel").objectReferenceValue = cornerRankLabel;
            so.FindProperty("cornerSuitIcon").objectReferenceValue = cornerSuitImage;
            so.FindProperty("pointValueLabel").objectReferenceValue = pointValueLabel;
            so.FindProperty("stripedBackgroundSprite").objectReferenceValue = GetStripedCardFillSprite();
            so.FindProperty("cardBackSprite").objectReferenceValue = GetCardBackSprite();
            so.FindProperty("cardBackLogo").objectReferenceValue = cardBackLogoImage;
            so.FindProperty("clubsIconSprite").objectReferenceValue = GetSuitIconSprite(Suit.Clubs);
            so.FindProperty("diamondsIconSprite").objectReferenceValue = GetSuitIconSprite(Suit.Diamonds);
            so.FindProperty("heartsIconSprite").objectReferenceValue = GetSuitIconSprite(Suit.Hearts);
            so.FindProperty("spadesIconSprite").objectReferenceValue = GetSuitIconSprite(Suit.Spades);
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, CardViewPrefabPath);
            Object.DestroyImmediate(root);

            return prefab.GetComponent<CardView>();
        }

        private static MeldGroupView BuildMeldGroupPrefab(CardView cardViewPrefab)
        {
            EnsureFolder(PrefabFolder);

            var root = new GameObject("MeldGroup", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(200, 90);

            var vlg = root.GetComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.spacing = 4;
            // Stretched to the full row width (set by the outer Content layout - see
            // BuildMeldsDialog), so Badge/CardRow below can center within it; only
            // height still comes from the fitter, since that still varies per meld
            // (a badge-less basic meld vs. a canasta with its badge line).
            vlg.childControlWidth = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var fitter = root.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var badgeGo = new GameObject("Badge", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            badgeGo.transform.SetParent(root.transform, false);
            var badge = badgeGo.GetComponent<Text>();
            badge.alignment = TextAnchor.MiddleCenter;
            badge.fontSize = 14;
            badge.fontStyle = FontStyle.Bold;
            badge.color = Color.white;
            badge.font = GetDefaultFont();
            badgeGo.GetComponent<LayoutElement>().preferredHeight = 20;

            var rowGo = new GameObject("CardRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowGo.transform.SetParent(root.transform, false);
            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            // Real gaps between cards, not an overlapping fan - only possible without
            // overflowing the dialog's width because MeldGroupView now shrinks each
            // instantiated card to CardSizeInMeldRow (64 wide) instead of the standard
            // 96; even a full 7-card canasta (7*64 + 6*10 = 508px) comfortably fits
            // the ~572px content width.
            hlg.spacing = 10;
            // CardRow itself is stretched to the meld group's full (row-wide) width by
            // vlg above; centering the cards within that width (rather than the
            // default UpperLeft) is what actually makes a meld's cards appear centered
            // in the dialog instead of hugging its left edge.
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            rowGo.GetComponent<LayoutElement>().preferredHeight = 90;

            var meldGroupView = root.AddComponent<MeldGroupView>();
            var so = new SerializedObject(meldGroupView);
            so.FindProperty("badgeLabel").objectReferenceValue = badge;
            so.FindProperty("cardRow").objectReferenceValue = rowGo.transform;
            so.FindProperty("cardViewPrefab").objectReferenceValue = cardViewPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, MeldGroupPrefabPath);
            Object.DestroyImmediate(root);

            return prefab.GetComponent<MeldGroupView>();
        }

        // --- Layout pieces -----------------------------------------------------

        private static HandView BuildHandRow(Transform parent, string name, CardView cardViewPrefab,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size,
            bool faceDown, bool allowSelection)
        {
            var rect = CreateAnchored(name, parent, anchorMin, anchorMax, pivot, anchoredPos, size);

            // No HorizontalLayoutGroup here - HandView lays cards out itself (fanned,
            // possibly wrapped into multiple shrinking rows) so it can reflow based on
            // how many cards there are, which a single-row layout group can't do.

            var handView = rect.gameObject.AddComponent<HandView>();
            var so = new SerializedObject(handView);
            so.FindProperty("cardSlotParent").objectReferenceValue = rect;
            so.FindProperty("cardViewPrefab").objectReferenceValue = cardViewPrefab;
            so.FindProperty("faceDown").boolValue = faceDown;
            so.FindProperty("allowSelection").boolValue = allowSelection;
            so.ApplyModifiedPropertiesWithoutUndo();

            return handView;
        }

        private static FootView BuildFootRow(Transform parent, CardView cardViewPrefab,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size)
        {
            var root = CreateAnchored("LocalFoot", parent, anchorMin, anchorMax, pivot, anchoredPos, size);

            var counterGo = new GameObject("FacedownCounter", typeof(RectTransform), typeof(Text));
            counterGo.transform.SetParent(root, false);
            StretchFull((RectTransform)counterGo.transform);
            var counterText = counterGo.GetComponent<Text>();
            counterText.alignment = TextAnchor.MiddleCenter;
            counterText.color = Color.white;
            counterText.font = GetDefaultFont();
            counterText.fontStyle = FontStyle.Bold;
            counterText.fontSize = 24;
            counterText.text = "Foot (hidden)";

            var slotsGo = new GameObject("CardSlotParent", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            slotsGo.transform.SetParent(root, false);
            StretchFull((RectTransform)slotsGo.transform);
            var hlg = slotsGo.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = -20;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            slotsGo.SetActive(false);

            var footView = root.gameObject.AddComponent<FootView>();
            var so = new SerializedObject(footView);
            so.FindProperty("facedownCounterRoot").objectReferenceValue = counterGo;
            so.FindProperty("facedownCounterLabel").objectReferenceValue = counterText;
            so.FindProperty("cardSlotParent").objectReferenceValue = slotsGo.transform;
            so.FindProperty("cardViewPrefab").objectReferenceValue = cardViewPrefab;
            so.FindProperty("allowSelection").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            return footView;
        }

        /// <summary>
        /// Both players' meld headers, stacked top (opponent) / bottom (you) in a
        /// single narrow column pinned to the left edge of the table - rather than a
        /// bottom/top strip, which used to overlap the draw/discard piles and the Foot
        /// label once a player actually had cards melded. Each header is just a button
        /// now - clicking it opens that player's scrollable melds dialog (see
        /// BuildMeldsDialog) instead of expanding an inline list, since an inline list
        /// has no good way to handle a player with many melds without either
        /// overflowing off-screen or breaking (a ScrollRect/Mask tried in-column
        /// stopped the melds from rendering at all - see MeldAreaView.Render).
        /// </summary>
        private static (Button opponentHeader, Button localHeader, Button discardPileHeader, Button allCardsHeader) BuildMeldColumn(Transform parent)
        {
            // Left-middle anchored with a small fixed size now (not vertically stretched
            // the way the old full-height inline column was) - it only needs to hold
            // three VISIBLE header buttons these days (Discard Pile is created below but
            // hidden - see its SetActive(false) just after it's built - since the
            // discard pile's top card is already shown on the table), with the actual
            // meld/discard cards living in the dialogs instead. Vertically centered on
            // the left edge of the screen so it sits clear of the TopInfoBar/StatusBar
            // above and the hand row below.
            // 128 tall comfortably fits three real 32px-tall buttons plus the column's
            // own padding/spacing (24 + 2*4 + 3*32 = 128, 4px matching the Hud panel's
            // own button spacing) now that the hidden Discard Pile button's slot is no
            // longer reserved (per Roman's follow-up request to shrink the panel to
            // match, rather than leave the gap it left behind).
            var column = CreateAnchored("MeldColumn", parent, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f), new Vector2(16, 0), new Vector2(240, 128));

            var panelImage = column.gameObject.AddComponent<Image>();
            panelImage.color = new Color(0, 0, 0, 0.2f);
            // Slightly rounded corners (same sprite the HUD buttons use), rather than a
            // flat rectangle.
            panelImage.sprite = GetRoundedButtonSprite();
            panelImage.type = Image.Type.Sliced;

            var columnLayout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            columnLayout.padding = new RectOffset(8, 8, 12, 12);
            // Matches the Hud panel's own button spacing (BuildHud's vlg.spacing),
            // rather than its own wider 12px gap.
            columnLayout.spacing = 4;
            columnLayout.childControlWidth = true;
            columnLayout.childControlHeight = true;
            columnLayout.childForceExpandWidth = true;
            columnLayout.childForceExpandHeight = false;

            var opponentHeader = BuildMeldColumnHeader(column, "Opponent's melds");
            var localHeader = BuildMeldColumnHeader(column, "My melds");
            var discardPileHeader = BuildMeldColumnHeader(column, "Discard Pile");
            // Hidden per Roman's request - the discard pile's top card is already
            // visible on the table (DiscardPileView), so this button (which opened a
            // dialog listing every discarded card) isn't shown. Left wired up below
            // (OpenClicked still attached) rather than deleted, so it's a one-line
            // revert if it needs to come back. The VerticalLayoutGroup above skips
            // inactive children automatically, so the column just has one less button;
            // the column's own fixed size above is now sized for three buttons (not
            // four) to match, so there's no leftover empty space where this used to sit.
            discardPileHeader.gameObject.SetActive(false);
            var allCardsHeader = BuildMeldColumnHeader(column, "All Cards In My Hand");
            // Pulses (via PulsingButton, same component the Draw button uses) once
            // HudController enables it - i.e. once the hand has overflowed the main
            // row's single line - and disabled/non-pulsing otherwise.
            allCardsHeader.gameObject.AddComponent<PulsingButton>();
            allCardsHeader.interactable = false;

            return (opponentHeader, localHeader, discardPileHeader, allCardsHeader);
        }

        /// <summary>One meld-column header, built as a real button (rounded sprite,
        /// same green fill, same 32px height) via the same AddButton helper the rest
        /// of the HUD uses - was previously a plain text label with a Button tacked on
        /// (no visible button chrome), which didn't read as clickable.</summary>
        private static Button BuildMeldColumnHeader(Transform parent, string headerText) =>
            AddButton(parent, headerText.Replace("'", "").Replace(" ", "") + "Header", headerText);

        /// <summary>
        /// A centered, scrollable dialog listing every meld (meld groups rendered via
        /// MeldAreaView/MeldGroupView, exactly as before) one player has made so far -
        /// opened from the meld column's header buttons via MeldsPanelController.
        /// Hidden until opened. Same fixed-size ScrollArea/Viewport/Content pattern as
        /// BuildRulesDialog: no ContentSizeFitter on the scrolling content itself (a
        /// dynamically-sized Content was what broke rendering the first time a
        /// scrollable meld list was tried - see BuildMeldColumn's comment), just a
        /// generously large fixed height so even a player with many melds has room.
        /// </summary>
        private static (GameObject panelGo, MeldAreaView meldArea, RectTransform content) BuildMeldsDialog(
            Transform parent, string dialogName, string titleText, MeldGroupView meldGroupPrefab)
        {
            var (inner, _) = BuildDialogWindow(parent, dialogName, new Vector2(640, 600), titleText);

            var scrollAreaGo = new GameObject("ScrollArea", typeof(RectTransform), typeof(LayoutElement), typeof(Image));
            scrollAreaGo.transform.SetParent(inner, false);
            var scrollAreaLayout = scrollAreaGo.GetComponent<LayoutElement>();
            scrollAreaLayout.preferredHeight = 460;
            scrollAreaLayout.minHeight = 460;
            scrollAreaGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.2f);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollAreaGo.transform, false);
            StretchFull((RectTransform)viewportGo.transform);
            // Mask needs *some* Graphic to mask with - near-transparent rather than 0
            // alpha (0 alpha made a hover highlight invisible elsewhere in this file,
            // same multiply-by-alpha quirk); showMaskGraphic hides it from view anyway.
            viewportGo.GetComponent<Image>().color = new Color(1, 1, 1, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            // Fixed height, not a ContentSizeFitter - plenty of room for many melds,
            // with unused space at the bottom simply not being scrolled into rather
            // than risking the timing issue ContentSizeFitter has hit elsewhere in this
            // Editor-build-time script (see BuildRulesDialog's matching comment).
            var content = CreateAnchored("Content", viewportGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 2000));

            var contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(10, 10, 10, 10);
            contentLayout.spacing = 10;
            contentLayout.childAlignment = TextAnchor.UpperCenter;
            // Each meld group row is stretched to the full Content width (rather than
            // left to size itself via its own ContentSizeFitter and rely on alignment
            // to center the resulting box) and centers its own cards within that width
            // via its CardRow's HorizontalLayoutGroup - see BuildMeldGroupPrefab. That
            // sidesteps a ContentSizeFitter-timing dependency: relying on this outer
            // group's alignment to center a child whose width isn't resolved yet at
            // the moment this layout runs produced left-hugging rows instead of
            // centered ones.
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = false;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            var meldAreaView = content.gameObject.AddComponent<MeldAreaView>();
            var meldAreaSo = new SerializedObject(meldAreaView);
            meldAreaSo.FindProperty("meldGroupParent").objectReferenceValue = content;
            meldAreaSo.FindProperty("meldGroupPrefab").objectReferenceValue = meldGroupPrefab;
            meldAreaSo.ApplyModifiedPropertiesWithoutUndo();

            var scrollRect = scrollAreaGo.AddComponent<ScrollRect>();
            scrollRect.content = content;
            scrollRect.viewport = (RectTransform)viewportGo.transform;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 24f;

            // Same footprint as the HUD's own buttons (e.g. About, Game Rules) - fixed
            // 32px height, not expanded to fill whatever space is left over.
            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(LayoutElement));
            buttonRow.transform.SetParent(inner, false);
            var buttonRowLayout = buttonRow.GetComponent<LayoutElement>();
            buttonRowLayout.preferredHeight = 32;
            buttonRowLayout.minHeight = 32;
            var hlg = buttonRow.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var close = AddButton(buttonRow.transform, "CloseButton", "Close");
            var closeLayout = close.GetComponent<LayoutElement>();
            closeLayout.preferredWidth = 136;
            closeLayout.preferredHeight = 32;
            closeLayout.minHeight = 32;

            var panelGo = inner.parent.gameObject;
            panelGo.SetActive(false);
            return (panelGo, meldAreaView, content);
        }

        /// <summary>
        /// A centered, scrollable dialog listing every card discarded so far this
        /// round (oldest/bottom-of-pile first), as a plain wrapping grid of cards via
        /// CardListView - no meld grouping, unlike BuildMeldsDialog. Opened from the
        /// meld column's "Discard Pile" button via MeldsPanelController (that
        /// controller is generic enough to reuse here: it just toggles the panel and
        /// force-rebuilds a content RectTransform). Same fixed-size ScrollArea/
        /// Viewport/Content pattern as BuildMeldsDialog/BuildRulesDialog - a
        /// GridLayoutGroup with a fixed column count rather than one that wraps based
        /// on the parent's rendered width, since that width isn't reliably resolved
        /// yet at Editor build time (see BuildMeldColumn's comment on the same class
        /// of timing issue with ContentSizeFitter).
        /// </summary>
        private static (GameObject panelGo, CardListView cardListView, RectTransform content) BuildDiscardPileDialog(
            Transform parent, CardView cardViewPrefab)
        {
            var (inner, titleLabel) = BuildDialogWindow(parent, "DiscardPilePanel", new Vector2(640, 600), "Discard Pile");

            var scrollAreaGo = new GameObject("ScrollArea", typeof(RectTransform), typeof(LayoutElement), typeof(Image));
            scrollAreaGo.transform.SetParent(inner, false);
            var scrollAreaLayout = scrollAreaGo.GetComponent<LayoutElement>();
            scrollAreaLayout.preferredHeight = 460;
            scrollAreaLayout.minHeight = 460;
            scrollAreaGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.2f);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollAreaGo.transform, false);
            StretchFull((RectTransform)viewportGo.transform);
            viewportGo.GetComponent<Image>().color = new Color(1, 1, 1, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            // Fixed height, not a ContentSizeFitter - same reasoning as BuildMeldsDialog's
            // Content: plenty of room for a long discard pile, with unused space at the
            // bottom simply not being scrolled into.
            var content = CreateAnchored("Content", viewportGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 2000));

            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.spacing = new Vector2(10, 10);
            grid.cellSize = new Vector2(96, 134);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            // UpperCenter (not UpperLeft) so the whole 5-column block centers within
            // Content's full width instead of hugging the left edge - the 5 columns'
            // total cell width (520px incl. spacing) is narrower than Content's own
            // width, so UpperLeft left a visible empty strip down the right side.
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;

            var cardListView = content.gameObject.AddComponent<CardListView>();
            var cardListSo = new SerializedObject(cardListView);
            cardListSo.FindProperty("cardParent").objectReferenceValue = content;
            cardListSo.FindProperty("cardViewPrefab").objectReferenceValue = cardViewPrefab;
            cardListSo.FindProperty("countLabel").objectReferenceValue = titleLabel;
            cardListSo.FindProperty("titlePrefix").stringValue = "Discard Pile";
            cardListSo.ApplyModifiedPropertiesWithoutUndo();

            var scrollRect = scrollAreaGo.AddComponent<ScrollRect>();
            scrollRect.content = content;
            scrollRect.viewport = (RectTransform)viewportGo.transform;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 24f;

            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(LayoutElement));
            buttonRow.transform.SetParent(inner, false);
            var buttonRowLayout = buttonRow.GetComponent<LayoutElement>();
            buttonRowLayout.preferredHeight = 32;
            buttonRowLayout.minHeight = 32;
            var hlg = buttonRow.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var close = AddButton(buttonRow.transform, "CloseButton", "Close");
            var closeLayout = close.GetComponent<LayoutElement>();
            closeLayout.preferredWidth = 136;
            closeLayout.preferredHeight = 32;
            closeLayout.minHeight = 32;

            var panelGo = inner.parent.gameObject;
            panelGo.SetActive(false);
            return (panelGo, cardListView, content);
        }

        /// <summary>
        /// "All Cards In My Hand" overflow dialog - same scrollable, centered,
        /// spaced-out grid as BuildDiscardPileDialog above, but with allowSelection on,
        /// so clicking a card here selects it exactly like clicking it in the main hand
        /// row does (GameManager wires this list's OnCardClicked to the same
        /// HandleLocalCardClicked used by the hand/foot rows). Opened from the meld
        /// column's "All Cards In My Hand" button once HandView's single-line main row
        /// can't fit the whole hand anymore.
        /// </summary>
        private static (GameObject panelGo, CardListView cardListView, RectTransform content) BuildAllHandCardsDialog(
            Transform parent, CardView cardViewPrefab)
        {
            var (inner, titleLabel) = BuildDialogWindow(parent, "AllHandCardsPanel", new Vector2(640, 600), "All Cards In My Hand");

            var scrollAreaGo = new GameObject("ScrollArea", typeof(RectTransform), typeof(LayoutElement), typeof(Image));
            scrollAreaGo.transform.SetParent(inner, false);
            var scrollAreaLayout = scrollAreaGo.GetComponent<LayoutElement>();
            scrollAreaLayout.preferredHeight = 460;
            scrollAreaLayout.minHeight = 460;
            scrollAreaGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.2f);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollAreaGo.transform, false);
            StretchFull((RectTransform)viewportGo.transform);
            viewportGo.GetComponent<Image>().color = new Color(1, 1, 1, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            var content = CreateAnchored("Content", viewportGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 2000));

            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.spacing = new Vector2(10, 10);
            grid.cellSize = new Vector2(96, 134);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            // Same centering fix as the discard pile's grid - UpperCenter so the block
            // centers within Content's full width instead of hugging the left edge.
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;

            var cardListView = content.gameObject.AddComponent<CardListView>();
            var cardListSo = new SerializedObject(cardListView);
            cardListSo.FindProperty("cardParent").objectReferenceValue = content;
            cardListSo.FindProperty("cardViewPrefab").objectReferenceValue = cardViewPrefab;
            cardListSo.FindProperty("countLabel").objectReferenceValue = titleLabel;
            cardListSo.FindProperty("titlePrefix").stringValue = "All Cards In My Hand";
            cardListSo.FindProperty("allowSelection").boolValue = true;
            cardListSo.ApplyModifiedPropertiesWithoutUndo();

            var scrollRect = scrollAreaGo.AddComponent<ScrollRect>();
            scrollRect.content = content;
            scrollRect.viewport = (RectTransform)viewportGo.transform;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 24f;

            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(LayoutElement));
            buttonRow.transform.SetParent(inner, false);
            var buttonRowLayout = buttonRow.GetComponent<LayoutElement>();
            buttonRowLayout.preferredHeight = 32;
            buttonRowLayout.minHeight = 32;
            var hlg = buttonRow.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var close = AddButton(buttonRow.transform, "CloseButton", "Close");
            var closeLayout = close.GetComponent<LayoutElement>();
            closeLayout.preferredWidth = 136;
            closeLayout.preferredHeight = 32;
            closeLayout.minHeight = 32;

            var panelGo2 = inner.parent.gameObject;
            panelGo2.SetActive(false);
            return (panelGo2, cardListView, content);
        }

        /// <summary>
        /// A single centered line directly under the local hand, for GameManager's
        /// ShowStatus() messages ("Drew 2 cards.", "Select exactly one card to discard.", etc).
        /// </summary>
        private static (GameObject background, Text label) BuildStatusBar(Transform parent)
        {
            // Top-anchored, sitting just below the TopInfoBar (which is anchored at
            // (0,-8) with height 44, so its bottom edge is 52px down from the top).
            // Taller than before (44 instead of 32) to fit the larger status text.
            // -32 width (not 0), same as TopInfoBar above, for the same 16px-each-side
            // margin instead of running edge-to-edge.
            var rect = CreateAnchored("StatusBar", parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(-32, 44));

            // Same translucent-black background as the top info bar (score/threshold/
            // turn), so the status strip matches it instead of standing out in green.
            var background = rect.gameObject.AddComponent<Image>();
            background.color = new Color(0, 0, 0, 0.35f);
            background.sprite = GetRoundedButtonSprite();
            background.type = Image.Type.Sliced;

            // Image and Text are both Graphic components, so they can't live on the
            // same GameObject (Unity throws "A GameObject can only contain one
            // 'Graphic' component") - the label needs its own stretched child instead
            // of sitting directly on the background panel's GameObject.
            var textGo = new GameObject("StatusText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(rect, false);
            StretchFull((RectTransform)textGo.transform);
            var text = textGo.GetComponent<Text>();
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(1f, 0.92f, 0.3f);
            text.fontStyle = FontStyle.Bold;
            // Same base size and Best Fit range as the top info bar's score label.
            text.fontSize = 18;
            text.font = GetDefaultFont();
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 8;
            text.resizeTextMaxSize = 18;

            // Hidden until there's an actual message - HudController toggles this back
            // on/off as status messages come and go (and auto-clear after 15s).
            rect.gameObject.SetActive(false);

            return (rect.gameObject, text);
        }

        private static DrawPileView BuildDrawPile(Transform parent)
        {
            // Same size (96x134) and rounded-card shape as the actual CardView prefab
            // (see BuildCardViewPrefab) so this reads as a face-down stack of cards,
            // not a plain placeholder, matching the discard pile's top card. Uses the
            // same white/light-purple striped card-back texture as opponent cards
            // (CardView.cardBackSprite) rather than a flat color, so it's visually the
            // same "card back" as everywhere else in the game.
            var rect = CreateAnchored("DrawPile", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-120, 0), new Vector2(96, 134));

            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white; // neutral tint - the stripe colors are baked into the sprite itself
            image.sprite = GetCardBackSprite();
            image.type = Image.Type.Sliced;

            var outlineGo = new GameObject("Outline", typeof(RectTransform), typeof(Image));
            outlineGo.transform.SetParent(rect, false);
            StretchFull((RectTransform)outlineGo.transform);
            var outlineImage = outlineGo.GetComponent<Image>();
            outlineImage.sprite = GetRoundedCardOutlineSprite();
            outlineImage.type = Image.Type.Sliced;
            outlineImage.color = Color.black;
            outlineImage.raycastTarget = false;

            // Same "Canasta By Mark" watermark as every other face-down card back -
            // the draw pile always shows a back, so no show/hide toggle needed here.
            AddCardBackLogoOverlay(rect);

            // Below the card, not overlaid on it (per Roman's request) - previously
            // stretched full over the card face, which also meant it was competing
            // with the card-back watermark (AddCardBackLogoOverlay above) for the same
            // space. Anchored to the pile's bottom-center edge, pivoted so it grows
            // downward away from the card instead of through it - same pattern
            // BuildPileCaption below uses for the "Pickup pile" side caption.
            var countGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            countGo.transform.SetParent(rect, false);
            var countRect = (RectTransform)countGo.transform;
            countRect.anchorMin = new Vector2(0.5f, 0f);
            countRect.anchorMax = new Vector2(0.5f, 0f);
            countRect.pivot = new Vector2(0.5f, 1f);
            countRect.anchoredPosition = new Vector2(0, -6);
            countRect.sizeDelta = new Vector2(96, 24);
            var countText = countGo.GetComponent<Text>();
            countText.alignment = TextAnchor.MiddleCenter;
            // White again now that it's on the dark green table instead of on the
            // card face itself - matches BuildPileCaption's caption color.
            countText.color = Color.white;
            countText.fontStyle = FontStyle.Bold;
            countText.fontSize = 20;
            countText.font = GetDefaultFont();

            var drawPileView = rect.gameObject.AddComponent<DrawPileView>();
            var so = new SerializedObject(drawPileView);
            so.FindProperty("countLabel").objectReferenceValue = countText;
            so.ApplyModifiedPropertiesWithoutUndo();

            BuildPileCaption(rect, "Pickup pile", toRight: false);

            return drawPileView;
        }

        /// <summary>
        /// A static caption beside a pile (draw or discard), vertically centered on
        /// it rather than underneath - growing outward away from the table's center
        /// (left of the draw pile, right of the discard pile) so it never overlaps
        /// the cards between them. Free-floating (own fixed width/anchor, not a
        /// layout-group child like AddLabel's labels) since it needs to sit at an
        /// exact offset beside one specific pile rather than flow with siblings.
        /// </summary>
        private static void BuildPileCaption(RectTransform pileRect, string text, bool toRight)
        {
            var go = new GameObject("Caption", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(pileRect, false);
            var rt = (RectTransform)go.transform;
            // Anchor point sits at the pile's left-middle (toRight: false) or
            // right-middle (toRight: true) edge; the pivot on the opposite side of
            // the label's own width makes it grow away from the pile instead of
            // through it.
            float edgeX = toRight ? 1f : 0f;
            rt.anchorMin = new Vector2(edgeX, 0.5f);
            rt.anchorMax = new Vector2(edgeX, 0.5f);
            rt.pivot = new Vector2(toRight ? 0f : 1f, 0.5f);
            rt.anchoredPosition = new Vector2(toRight ? 10 : -10, 0);
            rt.sizeDelta = new Vector2(120, 24);

            var label = go.GetComponent<Text>();
            label.text = text;
            label.alignment = toRight ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            label.color = Color.white;
            label.fontStyle = FontStyle.Bold;
            label.fontSize = 16;
            label.font = GetDefaultFont();
            label.raycastTarget = false;
        }

        private static DiscardPileView BuildDiscardPile(Transform parent, CardView cardViewPrefab)
        {
            var rect = CreateAnchored("DiscardPile", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(120, 0), new Vector2(84, 118));

            var emptyGo = new GameObject("Empty", typeof(RectTransform), typeof(Image));
            emptyGo.transform.SetParent(rect, false);
            StretchFull((RectTransform)emptyGo.transform);
            emptyGo.GetComponent<Image>().color = new Color(1, 1, 1, 0.12f);

            var topCardGo = Object.Instantiate(cardViewPrefab.gameObject, rect);
            topCardGo.name = "TopCard";
            ((RectTransform)topCardGo.transform).anchoredPosition = Vector2.zero;

            var frozenGo = new GameObject("FrozenIcon", typeof(RectTransform), typeof(Text));
            frozenGo.transform.SetParent(rect, false);
            var frozenRect = (RectTransform)frozenGo.transform;
            frozenRect.anchorMin = new Vector2(1f, 1f);
            frozenRect.anchorMax = new Vector2(1f, 1f);
            frozenRect.pivot = new Vector2(1f, 1f);
            frozenRect.anchoredPosition = new Vector2(-2, -2);
            frozenRect.sizeDelta = new Vector2(24, 24);
            var frozenText = frozenGo.GetComponent<Text>();
            frozenText.text = "🔒"; // lock emoji; swap for a sprite if your font doesn't render it
            frozenText.fontSize = 18;
            frozenText.alignment = TextAnchor.MiddleCenter;
            frozenText.font = GetDefaultFont();
            frozenGo.SetActive(false);

            var discardPileView = rect.gameObject.AddComponent<DiscardPileView>();
            var so = new SerializedObject(discardPileView);
            so.FindProperty("topCardView").objectReferenceValue = topCardGo.GetComponent<CardView>();
            so.FindProperty("emptyPlaceholder").objectReferenceValue = emptyGo;
            so.FindProperty("frozenIcon").objectReferenceValue = frozenGo;
            so.ApplyModifiedPropertiesWithoutUndo();

            BuildPileCaption(rect, "Discard Pile", toRight: true);

            return discardPileView;
        }

        /// <summary>
        /// Full-width bar pinned to the top of the screen: "Need X to meld", "Score: X",
        /// "Your turn" laid out left-to-right, replacing what used to be three stacked
        /// labels at the top of the button panel.
        /// </summary>
        private static (Text threshold, Text score, Text turn, Text selectedPoints) BuildTopInfoBar(Transform parent)
        {
            // -32 width (not 0) so the bar sits 16px in from both screen edges, matching
            // MeldColumn/Hud's 16px side margins, instead of running edge-to-edge.
            var rect = CreateAnchored("TopInfoBar", parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0, -8), new Vector2(-32, 44));

            var panelImage = rect.gameObject.AddComponent<Image>();
            panelImage.color = new Color(0, 0, 0, 0.35f);
            panelImage.sprite = GetRoundedButtonSprite();
            panelImage.type = Image.Type.Sliced;

            var hlg = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(20, 20, 8, 8);
            hlg.spacing = 30;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.childAlignment = TextAnchor.MiddleCenter;

            Text threshold = AddLabel(rect, "ThresholdLabel", "Need ? to meld");
            Text score = AddLabel(rect, "ScoreLabel", "Score: 0");
            Text selectedPoints = AddLabel(rect, "SelectedPointsLabel", "Meld points selected: 0");
            Text turn = AddLabel(rect, "TurnLabel", "Your turn");
            threshold.alignment = TextAnchor.MiddleCenter;
            score.alignment = TextAnchor.MiddleCenter;
            selectedPoints.alignment = TextAnchor.MiddleCenter;
            turn.alignment = TextAnchor.MiddleCenter;

            // The score text now carries melded-card counts too ("You: -270 (11 melded)
            // Opp: -475 (9 melded)"), which can run longer than its allotted cell - let
            // it shrink to fit instead of overflowing into the neighboring label. Stays
            // on Overflow (not Wrap) so Best Fit shrinks the font instead of wrapping
            // to a second line.
            score.resizeTextForBestFit = true;
            score.resizeTextMinSize = 8;
            score.resizeTextMaxSize = 18;

            return (threshold, score, turn, selectedPoints);
        }

        private static HudController BuildHud(Transform parent, Text threshold, Text score, Text turn)
        {
            // Button panel only now (the threshold/score/turn labels live in the top
            // info bar instead). Anchored to the right edge, vertically centered - the
            // ContentSizeFitter grows the rect symmetrically up/down from that center
            // pivot as buttons are added, so it stays put in the middle of the screen.
            // 16px off the right edge, matching MeldColumn's 16px off the left edge.
            var rect = CreateAnchored("Hud", parent, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(-16, 0), new Vector2(160, 220));

            var panelImage = rect.gameObject.AddComponent<Image>();
            panelImage.color = new Color(0, 0, 0, 0.35f);
            panelImage.sprite = GetRoundedButtonSprite();
            panelImage.type = Image.Type.Sliced;

            var vlg = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 12, 12);
            vlg.spacing = 4;
            // childControlWidth/Height are what was missing: without them, each
            // button's own LayoutElement.preferredWidth/Height is just ignored for
            // actual sizing (ForceExpandWidth and the height edits were both no-ops),
            // leaving every button at its default ~100x100 RectTransform size.
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.MiddleCenter;

            var fitter = rect.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var newGameButton = AddButton(rect, "NewGameButton", "New Game");
            var drawButton = AddButton(rect, "DrawButton", "Draw");
            drawButton.gameObject.AddComponent<PulsingButton>();
            var meldButton = AddButton(rect, "MeldSelectedButton", "Meld Selected");
            var discardButton = AddButton(rect, "DiscardSelectedButton", "Discard Selected");
            var pickUpButton = AddButton(rect, "PickUpPileButton", "Pick Up Pile");
            var hintButton = AddButton(rect, "HintButton", "Hint");
            var gameRulesButton = AddButton(rect, "GameRulesButton", "Game Rules");
            var aboutButton = AddButton(rect, "AboutButton", "About");
            var exitGameButton = AddButton(rect, "ExitGameButton", "Exit Game");

            var hud = rect.gameObject.AddComponent<HudController>();
            var so = new SerializedObject(hud);
            so.FindProperty("thresholdLabel").objectReferenceValue = threshold;
            so.FindProperty("scoreLabel").objectReferenceValue = score;
            so.FindProperty("turnIndicatorLabel").objectReferenceValue = turn;
            so.FindProperty("hintButton").objectReferenceValue = hintButton;
            so.FindProperty("drawButton").objectReferenceValue = drawButton;
            so.FindProperty("meldButton").objectReferenceValue = meldButton;
            so.FindProperty("discardButton").objectReferenceValue = discardButton;
            so.FindProperty("pickUpButton").objectReferenceValue = pickUpButton;
            // statusLabel is wired up separately in BuildScene(), to the standalone
            // status bar under the local hand - not to anything inside this panel.
            so.ApplyModifiedPropertiesWithoutUndo();

            // Stash the action buttons as children we can find by name in WireHudButtons,
            // since HudController itself doesn't need references to them.
            drawButton.name = "DrawButton";
            meldButton.name = "MeldSelectedButton";
            discardButton.name = "DiscardSelectedButton";
            pickUpButton.name = "PickUpPileButton";
            hintButton.name = "HintButton";

            return hud;
        }

        private static void WireHudButtons(HudController hud, GameManager gm)
        {
            var root = hud.transform;
            BindButton(root, "DrawButton", gm.DrawButtonClicked);
            BindButton(root, "MeldSelectedButton", gm.MeldSelectedButtonClicked);
            BindButton(root, "DiscardSelectedButton", gm.DiscardSelectedButtonClicked);
            BindButton(root, "PickUpPileButton", gm.PickUpPileButtonClicked);
            BindButton(root, "HintButton", gm.HintButtonClicked);
        }

        // Shared "window dialog" look for the confirm and about popups: a lighter
        // outer panel acts as a border, with a near-opaque inset panel on top of it,
        // big enough to fully cover the draw/discard piles behind it (they span
        // roughly +-162px from screen center) instead of letting them peek out at
        // the edges like a too-small popup would.
        private static readonly Color DialogBorderColor = new Color(0.55f, 0.65f, 0.58f, 1f);
        private static readonly Color DialogPanelColor = new Color(0.07f, 0.09f, 0.08f, 0.98f);

        /// <summary>
        /// Builds the bordered window frame shared by the confirm and about popups:
        /// an outer border-colored panel, a 3px-inset dark panel on top of it with a
        /// VerticalLayoutGroup ready for content, and a bold title label already added
        /// as its first child. childControlHeight is true here (unlike the single-flat-
        /// panel approach tried first), so every child's own LayoutElement.preferredHeight
        /// actually takes effect instead of children falling back to a default 100x100
        /// RectTransform size - that defaulting is what made the Yes/No buttons balloon
        /// into oversized squares before.
        /// </summary>
        private static (RectTransform inner, Text title) BuildDialogWindow(Transform parent, string name,
            Vector2 size, string titleText)
        {
            var outer = CreateAnchored(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, size);
            outer.gameObject.AddComponent<Image>().color = DialogBorderColor;

            var inner = CreateAnchored("Inner", outer, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6, -6));
            inner.gameObject.AddComponent<Image>().color = DialogPanelColor;

            var layout = inner.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 20, 20);
            layout.spacing = 14;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var title = AddLabel(inner, "Title", titleText);
            title.alignment = TextAnchor.MiddleCenter;
            title.fontSize = 20;
            title.GetComponent<LayoutElement>().preferredHeight = 26;

            return (inner, title);
        }

        /// <summary>
        /// Centered "New Game / Are you sure?" popup with Yes/No, hidden until the
        /// HUD's New Game button is clicked. Parented to the canvas (not the HUD panel)
        /// so it floats centered over everything instead of being squeezed into the
        /// HUD's own vertical layout.
        /// </summary>
        private static GameObject BuildConfirmDialog(Transform parent)
        {
            var (inner, _) = BuildDialogWindow(parent, "NewGameConfirmPanel", new Vector2(420, 230), "New Game");

            var label = AddLabel(inner, "Message", "Are you sure? Your current progress will be lost.");
            label.alignment = TextAnchor.MiddleCenter;
            label.fontStyle = FontStyle.Normal;
            label.fontSize = 16;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.GetComponent<LayoutElement>().preferredHeight = 60;

            // Same footprint as the HUD's own buttons (e.g. Hint, About) rather than
            // stretched to fill the dialog's full width - childForceExpandWidth is off
            // here so each button keeps its own preferredWidth instead.
            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(LayoutElement));
            buttonRow.transform.SetParent(inner, false);
            var buttonRowLayout = buttonRow.GetComponent<LayoutElement>();
            buttonRowLayout.preferredHeight = 32;
            buttonRowLayout.minHeight = 32;
            var hlg = buttonRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 20;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            // Off (not forced to expand) - a button keeps its own 32px preferredHeight
            // exactly, rather than being stretched to whatever height the row ends up
            // being, which is what made Yes/No balloon into oversized squares earlier.
            hlg.childForceExpandHeight = false;

            var yes = AddButton(buttonRow.transform, "YesButton", "Yes");
            var yesLayout = yes.GetComponent<LayoutElement>();
            yesLayout.preferredWidth = 136;
            yesLayout.preferredHeight = 32;
            var no = AddButton(buttonRow.transform, "NoButton", "No");
            var noLayout = no.GetComponent<LayoutElement>();
            noLayout.preferredWidth = 136;
            noLayout.preferredHeight = 32;

            var panelGo = inner.parent.gameObject;
            panelGo.SetActive(false);
            return panelGo;
        }

        /// <summary>
        /// Centered "Exit Game / Are you sure?" popup with Yes/No, hidden until the
        /// HUD's Exit Game button is clicked. Same layout as BuildConfirmDialog above
        /// (a separate panel, not a reuse of it, so New Game and Exit Game can each be
        /// open/closed independently without fighting over one shared GameObject).
        /// </summary>
        private static GameObject BuildExitConfirmDialog(Transform parent)
        {
            var (inner, _) = BuildDialogWindow(parent, "ExitGameConfirmPanel", new Vector2(420, 230), "Exit Game");

            var label = AddLabel(inner, "Message", "Are you sure you want to exit?");
            label.alignment = TextAnchor.MiddleCenter;
            label.fontStyle = FontStyle.Normal;
            label.fontSize = 16;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.GetComponent<LayoutElement>().preferredHeight = 60;

            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(LayoutElement));
            buttonRow.transform.SetParent(inner, false);
            var buttonRowLayout = buttonRow.GetComponent<LayoutElement>();
            buttonRowLayout.preferredHeight = 32;
            buttonRowLayout.minHeight = 32;
            var hlg = buttonRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 20;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var yes = AddButton(buttonRow.transform, "YesButton", "Yes");
            var yesLayout = yes.GetComponent<LayoutElement>();
            yesLayout.preferredWidth = 136;
            yesLayout.preferredHeight = 32;
            var no = AddButton(buttonRow.transform, "NoButton", "No");
            var noLayout = no.GetComponent<LayoutElement>();
            noLayout.preferredWidth = 136;
            noLayout.preferredHeight = 32;

            var panelGo = inner.parent.gameObject;
            panelGo.SetActive(false);
            return panelGo;
        }

        /// <summary>
        /// Centered About popup, hidden until the HUD's About button is clicked.
        /// Parented to the canvas for the same reason as the confirm dialog above.
        /// </summary>
        private static (GameObject panelGo, Text versionLabel) BuildAboutPanel(Transform parent)
        {
            var (inner, title) = BuildDialogWindow(parent, "AboutPanel", new Vector2(440, 320), "Canasta by Mark");
            title.fontSize = 26;

            var copyright = AddLabel(inner, "AboutCopyright", "Copyright Pusha Inc 2026");
            copyright.alignment = TextAnchor.MiddleCenter;
            copyright.fontStyle = FontStyle.Normal;
            copyright.fontSize = 16;
            copyright.color = new Color(1f, 1f, 1f, 0.7f);
            copyright.GetComponent<LayoutElement>().preferredHeight = 24;

            var contact = AddLabel(inner, "AboutContact", "Roman Gekhman - rgekhman@outlook.com");
            contact.alignment = TextAnchor.MiddleCenter;
            contact.fontStyle = FontStyle.Normal;
            contact.fontSize = 16;
            contact.color = new Color(1f, 1f, 1f, 0.7f);
            contact.GetComponent<LayoutElement>().preferredHeight = 24;

            var contact2 = AddLabel(inner, "AboutContact2", "Gord Bradford - gordbradford02@gmail.com");
            contact2.alignment = TextAnchor.MiddleCenter;
            contact2.fontStyle = FontStyle.Normal;
            contact2.fontSize = 16;
            contact2.color = new Color(1f, 1f, 1f, 0.7f);
            contact2.GetComponent<LayoutElement>().preferredHeight = 24;

            // Placeholder text until AboutPanelController.AboutButtonClicked reads the
            // real value from Assets/StreamingAssets/canasta.config and overwrites it
            // - see GameConfig.
            var version = AddLabel(inner, "AboutVersion", "Version");
            version.alignment = TextAnchor.MiddleCenter;
            version.fontStyle = FontStyle.Normal;
            version.fontSize = 14;
            version.color = new Color(1f, 1f, 1f, 0.5f);
            version.GetComponent<LayoutElement>().preferredHeight = 20;

            // Same footprint as the HUD's own buttons - see the matching comment in
            // BuildConfirmDialog above.
            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(LayoutElement));
            buttonRow.transform.SetParent(inner, false);
            var buttonRowLayout = buttonRow.GetComponent<LayoutElement>();
            buttonRowLayout.preferredHeight = 32;
            buttonRowLayout.minHeight = 32;
            var hlg = buttonRow.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var close = AddButton(buttonRow.transform, "CloseAboutButton", "Close");
            var closeLayout = close.GetComponent<LayoutElement>();
            closeLayout.preferredWidth = 136;
            closeLayout.preferredHeight = 32;

            var panelGo = inner.parent.gameObject;
            panelGo.SetActive(false);
            return (panelGo, version);
        }

        /// <summary>
        /// Centered, scrollable "Game Rules" popup - the condensed RulesText in a
        /// ScrollRect/Viewport/Mask so the full rule set can be read without the
        /// window itself growing past the screen. Hidden until the HUD's Game Rules
        /// button is clicked.
        /// </summary>
        private static GameObject BuildRulesDialog(Transform parent)
        {
            // Wider than the other dialogs (760 vs 420-560) so the rules text has room
            // to breathe instead of wrapping into a tall, narrow column.
            var (inner, _) = BuildDialogWindow(parent, "RulesPanel", new Vector2(760, 640), "Game Rules");

            // Fixed height (not flexibleHeight) - a flexible scroll area turned out to
            // size unreliably at Editor-build time (the text's ContentSizeFitter was
            // computed before layout had settled, leaving most of the area blank).
            // 500px leaves comfortable room above/below for the title and button row
            // within the window's 640px height.
            var scrollAreaGo = new GameObject("ScrollArea", typeof(RectTransform), typeof(LayoutElement), typeof(Image));
            scrollAreaGo.transform.SetParent(inner, false);
            var scrollAreaLayout = scrollAreaGo.GetComponent<LayoutElement>();
            scrollAreaLayout.preferredHeight = 500;
            scrollAreaLayout.minHeight = 500;
            scrollAreaGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.2f);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollAreaGo.transform, false);
            StretchFull((RectTransform)viewportGo.transform);
            // Mask needs *some* Graphic to mask with - near-transparent rather than 0
            // alpha, since fully-zero alpha is what made a hover highlight invisible
            // elsewhere in this file (same multiply-by-alpha quirk); showMaskGraphic
            // hides it from view regardless.
            viewportGo.GetComponent<Image>().color = new Color(1, 1, 1, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            // Also a fixed height instead of a ContentSizeFitter, for the same reason
            // as the scroll area above - 1300px comfortably fits all ~70 lines of
            // RulesText at this font size, with a little slack at the end rather than
            // risking the text getting cut off.
            var content = CreateAnchored("Content", viewportGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 1300));
            content.offsetMin = new Vector2(content.offsetMin.x + 10, content.offsetMin.y);
            content.offsetMax = new Vector2(content.offsetMax.x - 10, content.offsetMax.y);

            var contentText = content.gameObject.AddComponent<Text>();
            contentText.text = RulesText;
            contentText.font = GetDefaultFont();
            contentText.fontSize = 14;
            contentText.color = Color.white;
            contentText.alignment = TextAnchor.UpperLeft;
            contentText.horizontalOverflow = HorizontalWrapMode.Wrap;
            contentText.verticalOverflow = VerticalWrapMode.Overflow;

            var scrollRect = scrollAreaGo.AddComponent<ScrollRect>();
            scrollRect.content = content;
            scrollRect.viewport = (RectTransform)viewportGo.transform;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 24f;

            // Same footprint as the HUD's own buttons (e.g. About) - fixed 32px height,
            // not expanded to fill whatever space is left over.
            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(LayoutElement));
            buttonRow.transform.SetParent(inner, false);
            var buttonRowLayout = buttonRow.GetComponent<LayoutElement>();
            buttonRowLayout.preferredHeight = 32;
            buttonRowLayout.minHeight = 32;
            var hlg = buttonRow.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var close = AddButton(buttonRow.transform, "CloseRulesButton", "Close");
            var closeLayout = close.GetComponent<LayoutElement>();
            closeLayout.preferredWidth = 136;
            closeLayout.preferredHeight = 32;
            closeLayout.minHeight = 32;

            var panelGo = inner.parent.gameObject;
            panelGo.SetActive(false);
            return panelGo;
        }

        /// <summary>
        /// Full-screen black backdrop with the logo centered on top, shown the instant
        /// the game starts and hidden again after a couple of seconds by
        /// SplashScreenController. Left active (not SetActive(false)) since it needs to
        /// be the very first thing visible - the controller is what hides it later.
        /// </summary>
        private static void BuildSplashScreen(Transform parent)
        {
            // Small bordered overlay window (same frame style as the confirm/about
            // dialogs) rather than a full-screen cover, so the game table is still
            // visible around the edges while it's up.
            var outer = CreateAnchored("SplashScreen", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(280, 360));
            outer.gameObject.AddComponent<Image>().color = DialogBorderColor;

            var inner = CreateAnchored("Inner", outer, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6, -6));
            inner.gameObject.AddComponent<Image>().color = DialogPanelColor;

            var logoSprite = AssetDatabase.LoadAssetAtPath<Sprite>(SplashLogoPath);
            var logoRect = CreateAnchored("Logo", inner, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-16, -16));
            var logoImage = logoRect.gameObject.AddComponent<Image>();
            logoImage.sprite = logoSprite;
            logoImage.preserveAspect = true;

            outer.gameObject.AddComponent<SplashScreenController>();
        }

        private static void BindButton(Transform root, string childName, UnityEngine.Events.UnityAction action)
        {
            var child = root.Find(childName);
            if (child == null) return;
            var button = child.GetComponent<Button>();
            if (button == null) return;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, action);
        }

        // --- Small UI helpers ---------------------------------------------------

        private static Text AddLabel(Transform parent, string name, string text)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var label = go.GetComponent<Text>();
            label.text = text;
            label.color = Color.white;
            label.fontSize = 18;
            label.fontStyle = FontStyle.Bold;
            label.font = GetDefaultFont();
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            go.GetComponent<LayoutElement>().preferredHeight = 24;
            return label;
        }

        private static Button AddButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var buttonImage = go.GetComponent<Image>();
            buttonImage.color = new Color(0.2f, 0.45f, 0.3f);
            buttonImage.sprite = GetRoundedButtonSprite();
            buttonImage.type = Image.Type.Sliced;
            // Smaller/tighter than the original 48px pass - still tall enough for a
            // wrapped two-word label ("Discard Selected") at the smaller font below.
            go.GetComponent<LayoutElement>().preferredHeight = 32;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            StretchFull((RectTransform)textGo.transform);
            // Small inset so bold letters don't butt right up against the button edge.
            var textRect = (RectTransform)textGo.transform;
            textRect.offsetMin = new Vector2(8, 2);
            textRect.offsetMax = new Vector2(-8, -2);
            var text = textGo.GetComponent<Text>();
            text.text = label;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.font = GetDefaultFont();
            text.fontStyle = FontStyle.Bold;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 9;
            text.resizeTextMaxSize = 15;

            return go.GetComponent<Button>();
        }

        private static RectTransform CreateStretched(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            StretchFull((RectTransform)go.transform);
            return (RectTransform)go.transform;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static RectTransform CreateAnchored(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;
            return rect;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static Font GetDefaultFont() => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>
        /// A small white rounded-rect mask, generated and re-imported as a 9-sliced
        /// sprite so it stretches to any size without distorting the corners. Used for
        /// the HUD buttons it's named for, and - tinted by each one's own background
        /// color - for the menu panels (MeldColumn, Hud) and both status bars
        /// (TopInfoBar, StatusBar) too, so their corners are gently rounded rather than
        /// sharp rectangles. No art assets in this project, so this is drawn
        /// procedurally rather than shipped as a PNG. Regenerated on every Build Scene
        /// run (not cached), same as the card/meld-group prefabs below, so edits here
        /// always take effect.
        /// </summary>
        private static Sprite GetRoundedButtonSprite()
        {
            const int size = 64;
            const int radius = 16;

            return BuildAndImportSprite("Assets/Generated/RoundedButton.png", radius,
                (x, y) => new Color(1f, 1f, 1f, RoundedRectAlpha(x, y, size, size, radius)), size);
        }

        /// <summary>Antialiased coverage (0-1) of a rounded rect at pixel (x, y).</summary>
        /// <summary>
        /// Antialiased coverage (0-1) of a rounded rect at pixel (x, y). With inset > 0,
        /// the rect is shrunk inward by that many pixels on every side (and its radius
        /// shrunk to match) - used to carve a ring shape out of two coverage masks for
        /// the card outline sprite below.
        /// </summary>
        private static float RoundedRectAlpha(int x, int y, int width, int height, float radius, float inset = 0f)
        {
            float px = x + 0.5f - inset;
            float py = y + 0.5f - inset;
            float w = width - 2f * inset;
            float h = height - 2f * inset;
            float r = Mathf.Max(0f, radius - inset);

            if (px < 0f || py < 0f || px > w || py > h) return 0f;

            bool nearCornerX = px < r || px > w - r;
            bool nearCornerY = py < r || py > h - r;
            if (!(nearCornerX && nearCornerY)) return 1f; // in the horizontal/vertical "cross", always opaque

            float nearestCornerX = Mathf.Clamp(px, r, w - r);
            float nearestCornerY = Mathf.Clamp(py, r, h - r);
            float dist = Vector2.Distance(new Vector2(px, py), new Vector2(nearestCornerX, nearestCornerY));

            return Mathf.Clamp01(r - dist + 0.5f); // ~1px antialiased edge
        }

        /// <summary>Plain white rounded-rect fill, used for the card background (tinted
        /// at runtime by CardView for face color / selection highlight).</summary>
        private static Sprite GetRoundedCardFillSprite()
        {
            const int size = 48;
            const int radius = 10;

            return BuildAndImportSprite("Assets/Generated/RoundedCardFill.png", radius, (x, y) =>
            {
                float a = RoundedRectAlpha(x, y, size, size, radius);
                return new Color(1f, 1f, 1f, a);
            }, size);
        }

        /// <summary>A thin black ring (transparent center, transparent outside) laid over
        /// the card fill as a fixed-color outline that selection tinting doesn't affect.</summary>
        private static Sprite GetRoundedCardOutlineSprite()
        {
            const int size = 48;
            const int radius = 10;
            const float outlineThickness = 1.5f;

            return BuildAndImportSprite("Assets/Generated/RoundedCardOutline.png", radius, (x, y) =>
            {
                float outer = RoundedRectAlpha(x, y, size, size, radius);
                float inner = RoundedRectAlpha(x, y, size, size, radius, outlineThickness);
                float ring = Mathf.Clamp01(outer - inner);
                return new Color(0f, 0f, 0f, ring);
            }, size);
        }

        /// <summary>Same rounded-rect shape as GetRoundedCardFillSprite, but with
        /// diagonal white/light-gray stripes baked into the fill instead of a flat
        /// color. CardView swaps a card's background to this sprite for rank Three -
        /// they're never meldable (see GameRules.PointValue) and scored completely
        /// differently from every other rank, so this makes that visually obvious at a
        /// glance instead of relying on the player to remember the rule - and for every
        /// face-down card back, tinted by CardBackColor there instead of white.</summary>
        private static Sprite GetStripedCardFillSprite()
        {
            const int size = 48;
            const int radius = 10;
            const int stripeWidth = 6;
            var stripeColorA = new Color(1f, 1f, 1f);
            var stripeColorB = new Color(0.8f, 0.8f, 0.78f);

            return BuildAndImportSprite("Assets/Generated/StripedCardFill.png", radius, (x, y) =>
            {
                float a = RoundedRectAlpha(x, y, size, size, radius);
                bool evenStripe = ((x + y) / stripeWidth) % 2 == 0;
                var rgb = evenStripe ? stripeColorA : stripeColorB;
                return new Color(rgb.r, rgb.g, rgb.b, a);
            }, size);
        }

        /// <summary>Same rounded-rect shape again, diagonal white/light-purple stripes
        /// this time - the face-down card back (CardView.BindFaceDown), used for the
        /// opponent's hand and any hidden foot. A separate sprite from
        /// GetStripedCardFillSprite above (rather than the same texture re-tinted)
        /// because these colors need to be baked in: a plain Image tint multiplies the
        /// existing gray/white stripe colors rather than replacing them, so it can
        /// shift that sprite's brightness but never turn it purple.</summary>
        private static Sprite GetCardBackSprite()
        {
            const int size = 48;
            const int radius = 10;
            const int stripeWidth = 6;
            var stripeColorA = new Color(1f, 1f, 1f);
            var stripeColorB = new Color(0.78f, 0.64f, 0.92f);

            return BuildAndImportSprite("Assets/Generated/CardBackFill.png", radius, (x, y) =>
            {
                float a = RoundedRectAlpha(x, y, size, size, radius);
                bool evenStripe = ((x + y) / stripeWidth) % 2 == 0;
                var rgb = evenStripe ? stripeColorA : stripeColorB;
                return new Color(rgb.r, rgb.g, rgb.b, a);
            }, size);
        }

        /// <summary>Loads the real club/diamond/heart/spade artwork Roman supplied
        /// (Assets/Art/Suit*.png - cropped from his uploaded image, alpha-only so the
        /// original black/red fill doesn't matter; CardView tints it red/black itself)
        /// as a plain (non-sliced) sprite, same import-settings pattern as
        /// GetCardBackLogoSprite below. This replaced an earlier procedurally-drawn
        /// version (plain SetPixel-painted silhouettes, same approach as every other
        /// sprite in this file) once Roman asked for these specific icons instead -
        /// CardView used to show the suit as a Unicode symbol (♣♦♥♠) appended to the
        /// rank label before either of those, but those glyphs are outside the basic
        /// Latin subset Unity's built-in WebGL font embeds and silently vanished in a
        /// WebGL build. Returns null for anything other than Clubs/Diamonds/Hearts/
        /// Spades (i.e. Joker, which isn't a real suit) - CardView hides the icon then.</summary>
        private static Sprite GetSuitIconSprite(Suit suit)
        {
            string name = suit switch
            {
                Suit.Clubs => "SuitClubs",
                Suit.Diamonds => "SuitDiamonds",
                Suit.Hearts => "SuitHearts",
                Suit.Spades => "SuitSpades",
                _ => null
            };
            if (name == null) return null;

            return LoadArtSprite($"Assets/Art/{name}.png", $"cards will show without a {suit} icon");
        }

        /// <summary>Loads the original jester illustration (Assets/Art/JokerIllustration.png)
        /// drawn for the Joker's center-of-card content (CardView.jokerIllustration) -
        /// Roman first sent a watermarked stock photo for this, which can't be used (not
        /// licensed for a distributed build - the watermark itself is the stock site's
        /// licensing mark), so this is original artwork instead.</summary>
        private static Sprite GetJokerIllustrationSprite() =>
            LoadArtSprite("Assets/Art/JokerIllustration.png", "the Joker will show without its illustration");

        /// <summary>Shared loader for a real (non-procedural) art asset in Assets/Art -
        /// forces the texture-import settings every such sprite in this file needs
        /// (Sprite type, alpha preserved, no 9-slicing, since these all have real
        /// detail 9-slice stretching would distort) on every Build Scene run, same as
        /// the procedurally generated sprites are re-imported on every run.</summary>
        private static Sprite LoadArtSprite(string path, string missingFileWarning)
        {
            if (!File.Exists(path))
            {
                Debug.LogWarning($"CanastaSceneBuilder: {path} not found - {missingFileWarning}.");
                return null;
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // Source artwork for the card-back watermark - a real (non-procedural) asset
        // checked into the project, unlike every other sprite in this file.
        private const string CardBackLogoPath = "Assets/Art/CardBackLogo.png";

        /// <summary>Loads CardBackLogo.png as a plain (non-sliced) sprite, forcing the
        /// texture-import settings it needs (Sprite type, alpha preserved, no 9-slicing
        /// - unlike the procedural sprites above, this one has real detail that 9-slice
        /// stretching would distort) every time Build Scene runs, same as the
        /// procedurally generated sprites are re-imported on every run.</summary>
        private static Sprite GetCardBackLogoSprite() =>
            LoadArtSprite(CardBackLogoPath, "card backs will show without the watermark. Drop the logo PNG there and re-run Build Scene");

        /// <summary>Adds the "Canasta By Mark" watermark as a child Image, inset a few
        /// pixels from the card edge and tinted to 90% alpha (10% transparent) per
        /// Roman's request - sits
        /// on top of whatever's already in `parent` (so add it after the background/
        /// outline, before any text that should stay readable over it). The source
        /// artwork's own transparent background is preserved - this tint multiplies
        /// the PNG's existing per-pixel alpha, it doesn't flatten it to a uniform box.</summary>
        private static Image AddCardBackLogoOverlay(Transform parent)
        {
            var go = new GameObject("CardBackLogo", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var logoRect = (RectTransform)go.transform;
            logoRect.anchorMin = Vector2.zero;
            logoRect.anchorMax = Vector2.one;
            logoRect.offsetMin = new Vector2(8, 8);
            logoRect.offsetMax = new Vector2(-8, -8);

            var image = go.GetComponent<Image>();
            image.sprite = GetCardBackLogoSprite();
            image.preserveAspect = true;
            // 10% transparent = 90% opaque.
            image.color = new Color(1f, 1f, 1f, 0.9f);
            image.raycastTarget = false;

            return image;
        }

        /// <summary>Shared plumbing for the procedurally-drawn UI sprites in this file:
        /// paints a size x size texture pixel-by-pixel, saves it to disk, and re-imports
        /// it as a 9-sliced sprite with the given border. Regenerated on every Build
        /// Scene run (not cached), same as the card/meld-group prefabs.</summary>
        private static Sprite BuildAndImportSprite(string path, int border, System.Func<int, int, Color> paint, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    tex.SetPixel(x, y, paint(x, y));
                }
            }
            tex.Apply();

            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = new Vector4(border, border, border, border);
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
