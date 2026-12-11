using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Canasta.UnityLayer;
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
            BuildWatermark(canvas.transform);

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

            // Both players' melds live together in a column on the far-left edge
            // instead of a bottom/top strip - that strip used to overlap the
            // draw/discard piles and the Foot label once a player actually had melds.
            var meldColumn = BuildMeldColumn(canvas.transform, meldGroupPrefab);
            var opponentMeldArea = meldColumn.opponent;
            var localMeldArea = meldColumn.local;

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
            hudSo.FindProperty("statusLabel").objectReferenceValue = statusBar;
            hudSo.FindProperty("selectedPointsLabel").objectReferenceValue = topInfoBar.selectedPoints;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            var gmGo = new GameObject("GameManager", typeof(GameManager));
            var gm = gmGo.GetComponent<GameManager>();
            var gmSo = new SerializedObject(gm);
            gmSo.FindProperty("localHandView").objectReferenceValue = localHand;
            gmSo.FindProperty("localFootView").objectReferenceValue = localFoot;
            gmSo.FindProperty("localMeldArea").objectReferenceValue = localMeldArea;
            gmSo.FindProperty("opponentHandView").objectReferenceValue = opponentHand;
            gmSo.FindProperty("opponentMeldArea").objectReferenceValue = opponentMeldArea;
            gmSo.FindProperty("discardPileView").objectReferenceValue = discardPile;
            gmSo.FindProperty("drawPileView").objectReferenceValue = drawPile;
            gmSo.FindProperty("hud").objectReferenceValue = hud;
            gmSo.ApplyModifiedPropertiesWithoutUndo();

            WireHudButtons(hud, gm);

            var menuBar = BuildMenuBar(canvas.transform);
            var menuBarSo = new SerializedObject(menuBar);
            menuBarSo.FindProperty("gameManager").objectReferenceValue = gm;
            menuBarSo.ApplyModifiedPropertiesWithoutUndo();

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

        /// <summary>
        /// Faint, rotated "Canasta by Mark" text sitting on the table background,
        /// behind every other element (added right after the background, before
        /// anything else is parented under the canvas). Not clickable.
        /// </summary>
        private static void BuildWatermark(Transform canvasTransform)
        {
            var rect = CreateAnchored("Watermark", canvasTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000, 180));

            var text = rect.gameObject.AddComponent<Text>();
            text.text = "Canasta by Mark";
            text.font = GetDefaultFont();
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 72;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(1f, 1f, 1f, 0.08f);
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            rect.localEulerAngles = new Vector3(0, 0, 15f);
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

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(root.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(4, 4);
            labelRect.offsetMax = new Vector2(-4, -4);

            var label = labelGo.GetComponent<Text>();
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 32;
            label.fontStyle = FontStyle.Bold;
            label.color = Color.black;
            label.font = GetDefaultFont();
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 18;
            label.resizeTextMaxSize = 32;

            // Small meld point value, pinned to the top-left corner.
            var pointValueGo = new GameObject("PointValue", typeof(RectTransform), typeof(Text));
            pointValueGo.transform.SetParent(root.transform, false);
            var pointValueRect = pointValueGo.GetComponent<RectTransform>();
            pointValueRect.anchorMin = new Vector2(0f, 1f);
            pointValueRect.anchorMax = new Vector2(0f, 1f);
            pointValueRect.pivot = new Vector2(0f, 1f);
            pointValueRect.anchoredPosition = new Vector2(4, -3);
            pointValueRect.sizeDelta = new Vector2(24, 16);

            var pointValueLabel = pointValueGo.GetComponent<Text>();
            pointValueLabel.alignment = TextAnchor.UpperLeft;
            pointValueLabel.fontSize = 11;
            pointValueLabel.fontStyle = FontStyle.Bold;
            pointValueLabel.color = new Color(0.35f, 0.35f, 0.35f);
            pointValueLabel.font = GetDefaultFont();

            var cardView = root.AddComponent<CardView>();
            var so = new SerializedObject(cardView);
            so.FindProperty("background").objectReferenceValue = background;
            so.FindProperty("label").objectReferenceValue = label;
            so.FindProperty("pointValueLabel").objectReferenceValue = pointValueLabel;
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
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            var fitter = root.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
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
            hlg.spacing = -40; // overlap the fanned cards so a canasta's 7 cards still fit
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            rowGo.GetComponent<LayoutElement>().preferredHeight = 118;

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
        /// Both players' meld groups, stacked top (opponent) / bottom (you) in a single
        /// narrow column pinned to the left edge of the table - rather than a bottom/top
        /// strip, which used to overlap the draw/discard piles and the Foot label once a
        /// player actually had cards melded.
        /// </summary>
        private static (MeldAreaView opponent, MeldAreaView local) BuildMeldColumn(Transform parent, MeldGroupView meldGroupPrefab)
        {
            // Inset off the top so the "Opponent's melds" header clears the MenuBar,
            // TopInfoBar and StatusBar stacked above it (together they occupy roughly
            // the top 124px of the 900-tall canvas) instead of overlapping them.
            var column = CreateAnchored("MeldColumn", parent, new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(0f, 0.5f), new Vector2(16, -70), new Vector2(240, -140));

            var panelImage = column.gameObject.AddComponent<Image>();
            panelImage.color = new Color(0, 0, 0, 0.2f);

            var columnLayout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            columnLayout.padding = new RectOffset(8, 8, 12, 12);
            columnLayout.spacing = 16;
            columnLayout.childControlWidth = true;
            columnLayout.childControlHeight = true;
            columnLayout.childForceExpandWidth = true;
            columnLayout.childForceExpandHeight = true; // split the column evenly between the two sections below

            var opponent = BuildMeldColumnSection(column, "Opponent's melds", meldGroupPrefab);
            var local = BuildMeldColumnSection(column, "Your melds", meldGroupPrefab);

            return (opponent, local);
        }

        /// <summary>One player's half of the meld column: a small header label over a
        /// vertically-stacked MeldAreaView (one box per rank/canasta they've melded).</summary>
        private static MeldAreaView BuildMeldColumnSection(Transform parent, string headerText, MeldGroupView meldGroupPrefab)
        {
            var section = new GameObject(headerText.Replace("'", "").Replace(" ", ""), typeof(RectTransform));
            section.transform.SetParent(parent, false);

            var sectionLayout = section.AddComponent<VerticalLayoutGroup>();
            sectionLayout.spacing = 6;
            // Small left inset so the header (and the meld area below it) aren't flush
            // against the column's edge - a child's own RectTransform offsets get
            // overwritten every layout pass while childControlWidth is true, so this has
            // to be done via the group's own padding instead.
            sectionLayout.padding = new RectOffset(6, 0, 0, 0);
            sectionLayout.childControlWidth = true;
            sectionLayout.childControlHeight = true;
            sectionLayout.childForceExpandWidth = true;
            sectionLayout.childForceExpandHeight = false;

            // Clickable header - the whole label doubles as a button, via a Button whose
            // targetGraphic is the Text itself (no separate background Image needed).
            var header = AddLabel(section.transform, "Header", "▶ " + headerText);
            header.fontSize = 14;
            header.alignment = TextAnchor.MiddleLeft;
            var headerButton = header.gameObject.AddComponent<Button>();
            headerButton.targetGraphic = header;

            // The meld area itself takes whatever space is left in this section, and the
            // meld groups inside it stack vertically too - a narrow column has no room
            // for the old side-by-side layout once a player has more than one meld.
            // Collapsed by default (see CollapsiblePanel below) - clicking the header
            // expands it, which also sidesteps the earlier many-melds overflow problem
            // since it's now the player's choice when to take up that space.
            //
            // (A ScrollRect/Mask/Viewport version of this was tried here to handle
            // overflow, but it made the melds stop rendering at all, which is worse than
            // the overflow it was meant to fix - reverted to this simpler layout.)
            var meldAreaGo = new GameObject("MeldArea", typeof(RectTransform));
            meldAreaGo.transform.SetParent(section.transform, false);
            var meldAreaLayoutElement = meldAreaGo.AddComponent<LayoutElement>();
            meldAreaLayoutElement.flexibleHeight = 1;

            var meldAreaLayout = meldAreaGo.AddComponent<VerticalLayoutGroup>();
            meldAreaLayout.spacing = 8;
            meldAreaLayout.childAlignment = TextAnchor.UpperCenter;
            // Each meld group box has its own ContentSizeFitter sizing it to its cards
            // (3 to 7, overlapped) - leave width alone here and just center them, rather
            // than fighting that fitter by forcing a width from this layout group too.
            meldAreaLayout.childControlWidth = false;
            meldAreaLayout.childForceExpandWidth = false;
            meldAreaLayout.childForceExpandHeight = false;

            var meldAreaView = meldAreaGo.AddComponent<MeldAreaView>();
            var so = new SerializedObject(meldAreaView);
            so.FindProperty("meldGroupParent").objectReferenceValue = meldAreaGo.transform;
            so.FindProperty("meldGroupPrefab").objectReferenceValue = meldGroupPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();

            var collapsible = section.AddComponent<CollapsiblePanel>();
            var collapsibleSo = new SerializedObject(collapsible);
            collapsibleSo.FindProperty("content").objectReferenceValue = meldAreaGo;
            collapsibleSo.FindProperty("headerLabel").objectReferenceValue = header;
            collapsibleSo.FindProperty("headerText").stringValue = headerText;
            collapsibleSo.FindProperty("startExpanded").boolValue = false;
            collapsibleSo.ApplyModifiedPropertiesWithoutUndo();
            meldAreaGo.SetActive(false);

            UnityEditor.Events.UnityEventTools.AddPersistentListener(headerButton.onClick, collapsible.ToggleClicked);

            return meldAreaView;
        }

        /// <summary>
        /// A single centered line directly under the local hand, for GameManager's
        /// ShowStatus() messages ("Drew 2 cards.", "Select exactly one card to discard.", etc).
        /// </summary>
        private static Text BuildStatusBar(Transform parent)
        {
            // Top-anchored, sitting just below the TopInfoBar (which is now anchored at
            // (0,-44) with height 44, so its bottom edge is 88px down from the top).
            var rect = CreateAnchored("StatusBar", parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0, -92), new Vector2(0, 32));

            var text = rect.gameObject.AddComponent<Text>();
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(1f, 0.92f, 0.6f);
            text.fontStyle = FontStyle.Italic;
            text.fontSize = 18;
            text.font = GetDefaultFont();

            return text;
        }

        private static DrawPileView BuildDrawPile(Transform parent)
        {
            var rect = CreateAnchored("DrawPile", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-120, 0), new Vector2(84, 118));

            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.16f, 0.4f, 0.26f);

            var countGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            countGo.transform.SetParent(rect, false);
            StretchFull((RectTransform)countGo.transform);
            var countText = countGo.GetComponent<Text>();
            countText.alignment = TextAnchor.MiddleCenter;
            countText.color = Color.white;
            countText.fontStyle = FontStyle.Bold;
            countText.fontSize = 20;
            countText.font = GetDefaultFont();

            var drawPileView = rect.gameObject.AddComponent<DrawPileView>();
            var so = new SerializedObject(drawPileView);
            so.FindProperty("countLabel").objectReferenceValue = countText;
            so.ApplyModifiedPropertiesWithoutUndo();

            return drawPileView;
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

            return discardPileView;
        }

        /// <summary>
        /// Full-width bar pinned to the top of the screen: "Need X to meld", "Score: X",
        /// "Your turn" laid out left-to-right, replacing what used to be three stacked
        /// labels at the top of the button panel.
        /// </summary>
        private static (Text threshold, Text score, Text turn, Text selectedPoints) BuildTopInfoBar(Transform parent)
        {
            // Dropped from -8 to -44 to leave room for the 32px MenuBar above it.
            var rect = CreateAnchored("TopInfoBar", parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0, -44), new Vector2(0, 44));

            var panelImage = rect.gameObject.AddComponent<Image>();
            panelImage.color = new Color(0, 0, 0, 0.35f);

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

        /// <summary>
        /// Thin File/About bar pinned to the very top of the screen. File opens a
        /// small dropdown (New Game, Quit); About opens a centered info panel. Built
        /// last (so it, and its popups, render above every other element) and wired
        /// to a GameManager reference afterwards once one exists.
        /// </summary>
        // Classic flat colors, à la Windows 95/2000-era menus - light gray bar/panel,
        // black text, no rounding, a thin border on the dropdown, light-blue highlight
        // on hover. Distinct from the game's own green/rounded button styling below.
        private static readonly Color ClassicMenuBarColor = new Color(0.90f, 0.90f, 0.90f, 1f);
        private static readonly Color ClassicMenuPanelColor = new Color(0.96f, 0.96f, 0.96f, 1f);
        private static readonly Color ClassicMenuBorderColor = new Color(0.45f, 0.45f, 0.45f, 1f);
        private static readonly Color ClassicMenuHighlight = new Color(0.16f, 0.38f, 0.78f, 1f);

        private static MenuBarController BuildMenuBar(Transform parent)
        {
            var bar = CreateAnchored("MenuBar", parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0, 0), new Vector2(0, 32));

            var barImage = bar.gameObject.AddComponent<Image>();
            barImage.color = ClassicMenuBarColor;

            // Thin 1px separator along the bottom edge of the bar.
            var barBorder = CreateAnchored("BottomBorder", bar, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0, 1));
            barBorder.gameObject.AddComponent<Image>().color = ClassicMenuBorderColor;

            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(4, 4, 0, 0);
            hlg.spacing = 0;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            hlg.childAlignment = TextAnchor.MiddleLeft;

            var fileButton = AddMenuItem(bar, "FileButton", "File", 56);
            var aboutButton = AddMenuItem(bar, "AboutButton", "About", 56);

            // Dropdown anchored under the File button - flat panel, thin border, items
            // left-aligned with a hover highlight instead of the game's rounded buttons.
            var dropdown = CreateAnchored("FileDropdown", bar, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(0f, 1f), new Vector2(4, -1), new Vector2(150, 0));
            var dropdownImage = dropdown.gameObject.AddComponent<Image>();
            dropdownImage.color = ClassicMenuBorderColor;
            var dropdownLayout = dropdown.gameObject.AddComponent<VerticalLayoutGroup>();
            dropdownLayout.padding = new RectOffset(1, 1, 1, 1);
            dropdownLayout.spacing = 1;
            dropdownLayout.childControlWidth = true;
            dropdownLayout.childControlHeight = true;
            dropdownLayout.childForceExpandWidth = true;
            dropdownLayout.childForceExpandHeight = false;
            var dropdownFitter = dropdown.gameObject.AddComponent<ContentSizeFitter>();
            dropdownFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddMenuItem(dropdown, "NewGameButton", "New Game", 0, ClassicMenuPanelColor);
            AddMenuItem(dropdown, "QuitButton", "Quit", 0, ClassicMenuPanelColor);
            dropdown.gameObject.SetActive(false);

            // Small centered modal, hidden until "About" is clicked - same flat style.
            var about = CreateAnchored("AboutPanel", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(382, 182));
            about.gameObject.AddComponent<Image>().color = ClassicMenuBorderColor;
            var aboutInner = CreateAnchored("Inner", about, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-2, -2));
            aboutInner.gameObject.AddComponent<Image>().color = ClassicMenuPanelColor;
            var aboutLayout = aboutInner.gameObject.AddComponent<VerticalLayoutGroup>();
            aboutLayout.padding = new RectOffset(16, 16, 16, 16);
            aboutLayout.spacing = 10;
            aboutLayout.childAlignment = TextAnchor.MiddleCenter;
            aboutLayout.childControlWidth = true;
            aboutLayout.childControlHeight = false;
            aboutLayout.childForceExpandWidth = true;
            aboutLayout.childForceExpandHeight = false;

            var titleLabel = AddLabel(aboutInner, "AboutTitle", "Canasta by Mark");
            titleLabel.fontSize = 22;
            titleLabel.color = Color.black;
            titleLabel.alignment = TextAnchor.MiddleCenter;
            var bodyLabel = AddLabel(aboutInner, "AboutBody", "A hand-built 2-player Canasta game.");
            bodyLabel.fontStyle = FontStyle.Normal;
            bodyLabel.fontSize = 14;
            bodyLabel.color = Color.black;
            bodyLabel.alignment = TextAnchor.MiddleCenter;
            var closeButton = AddMenuItem(aboutInner, "CloseAboutButton", "Close", 100, ClassicMenuPanelColor);
            closeButton.GetComponent<LayoutElement>().flexibleWidth = 0;
            about.gameObject.SetActive(false);

            var menuBar = bar.gameObject.AddComponent<MenuBarController>();
            var so = new SerializedObject(menuBar);
            so.FindProperty("fileDropdownPanel").objectReferenceValue = dropdown.gameObject;
            so.FindProperty("aboutPanel").objectReferenceValue = about.gameObject;
            // gameManager is wired separately in BuildScene(), once a GameManager exists.
            so.ApplyModifiedPropertiesWithoutUndo();

            BindButton(bar, "FileButton", menuBar.FileButtonClicked);
            BindButton(bar, "AboutButton", menuBar.AboutButtonClicked);
            BindButton(dropdown, "NewGameButton", menuBar.NewGameClicked);
            BindButton(dropdown, "QuitButton", menuBar.QuitClicked);
            BindButton(aboutInner, "CloseAboutButton", menuBar.CloseAboutClicked);

            return menuBar;
        }

        /// <summary>
        /// A flat, text-only clickable menu item (no rounded sprite, no bold) with a
        /// solid-color hover/press highlight - used for the File/About bar and its
        /// dropdown, as opposed to AddButton's green rounded game buttons.
        /// </summary>
        private static Button AddMenuItem(Transform parent, string name, string label, float preferredWidth,
            Color? normalColor = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            // Opaque (matching the bar's own background when no color is given), not
            // transparent - Unity's Button color tinting multiplies the Image's own
            // color, so a transparent (alpha 0) base would make the hover highlight
            // invisible too.
            var image = go.GetComponent<Image>();
            image.color = normalColor ?? ClassicMenuBarColor;

            var layoutElement = go.GetComponent<LayoutElement>();
            if (preferredWidth > 0) layoutElement.preferredWidth = preferredWidth;
            layoutElement.preferredHeight = 24;

            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = ClassicMenuHighlight;
            colors.pressedColor = ClassicMenuHighlight;
            colors.selectedColor = Color.white;
            button.colors = colors;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            StretchFull((RectTransform)textGo.transform);
            var textRect = (RectTransform)textGo.transform;
            textRect.offsetMin = new Vector2(10, 0);
            textRect.offsetMax = new Vector2(-10, 0);
            var text = textGo.GetComponent<Text>();
            text.text = label;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = Color.black;
            text.font = GetDefaultFont();
            text.fontStyle = FontStyle.Normal;
            text.fontSize = 13;
            text.raycastTarget = false;

            return button;
        }

        private static HudController BuildHud(Transform parent, Text threshold, Text score, Text turn)
        {
            // Button panel only now (the threshold/score/turn labels live in the top
            // info bar instead). Anchored to the right edge, vertically centered - the
            // ContentSizeFitter grows the rect symmetrically up/down from that center
            // pivot as buttons are added, so it stays put in the middle of the screen.
            var rect = CreateAnchored("Hud", parent, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(-8, 0), new Vector2(160, 220));

            var panelImage = rect.gameObject.AddComponent<Image>();
            panelImage.color = new Color(0, 0, 0, 0.35f);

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

            var goOutButton = AddButton(rect, "GoOutButton", "Go Out");
            var drawButton = AddButton(rect, "DrawButton", "Draw");
            var meldButton = AddButton(rect, "MeldSelectedButton", "Meld Selected");
            var discardButton = AddButton(rect, "DiscardSelectedButton", "Discard Selected");
            var pickUpButton = AddButton(rect, "PickUpPileButton", "Pick Up Pile");
            var hintButton = AddButton(rect, "HintButton", "Hint");

            var hud = rect.gameObject.AddComponent<HudController>();
            var so = new SerializedObject(hud);
            so.FindProperty("thresholdLabel").objectReferenceValue = threshold;
            so.FindProperty("scoreLabel").objectReferenceValue = score;
            so.FindProperty("turnIndicatorLabel").objectReferenceValue = turn;
            so.FindProperty("goOutButton").objectReferenceValue = goOutButton;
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
        /// sprite so it stretches to any button size without distorting the corners.
        /// No art assets in this project, so this is drawn procedurally rather than
        /// shipped as a PNG. Regenerated on every Build Scene run (not cached), same
        /// as the card/meld-group prefabs below, so edits here always take effect.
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
