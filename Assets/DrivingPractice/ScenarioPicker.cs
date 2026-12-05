using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BCRoot
{
    // The scenario picker (the launcher scene's start screen, added by ScenarioLauncher), built in code like the rest
    // of the UI, after the team's mock-up: an upright phone screen (driving then asks to turn the phone sideways,
    // WebScreen). Held sideways or on a desktop it lays out wide instead.
    // - Eight numbered cards, each with Kazama's illustration (Resources/Picker/<scene name>.png) and a short name;
    //   tapping one drives just that scenario. Its result card leads back here (Scenarios).
    // - The coaching style (BeaverCoach.CoachStyle), chosen here before driving; the in-drive Coach menu still changes it.
    // - "How to drive" beside the title: the controls warm-up (DrivingPractice.Tutorial.cs), whenever the player wants it.
    // - "Final driving test" (ScenarioLauncher.PlayTest): random scenarios back to back, no coaching, a time limit.
    // - Every choice first opens a short "ready" card (as in the prototype) with Back and Start, so a stray tap doesn't
    //   start a drive.
    public sealed class ScenarioPicker : MonoBehaviour
    {
        // Card order and names as in the mock-up; descriptions from the prototype's scenario list.
        static readonly (string scene, string name, string about)[] Cards =
        {
            ("StopSign", "Stop signs", "Stop at the line, look both ways, then go."),
            ("FlashingRed", "Flashing red lights", "Stop completely, then go when it's clear."),
            ("SchoolZone", "School zones", "30 km/h on school days."),
            ("Playground", "Playground", "Watch for children and balls."),
            ("Ambulance", "Ambulance", "Pull over to the right and stop."),
            ("SchoolBus", "School bus", "Stop when its red lights flash."),
            ("Expressway", "Highway", "Keep a safe distance from the car ahead."),
            ("HiddenCrossing", "Parked truck", "Someone may step out from behind it."),
        };
        // A scenario's player-facing name (as on its card), from its scene path; the file name if it has no card.
        internal static string NameFor(string scenePath)
        {
            var scene = Path.GetFileNameWithoutExtension(scenePath);
            foreach (var card in Cards) if (card.scene == scene) return card.name;
            return scene;
        }

        static string TestAbout => $"{PortSpec.Current.modes.finalTest.scenarioCount} scenarios, no guidance. If you get one wrong, you redo that scenario.";
        const string TutorialAbout = "The car steers itself. You control the speed with the two buttons on the right, and you look around by turning your phone or swiping.";

        static readonly Color Background = new(.91f, .95f, .99f), CardFill = new(.84f, .9f, .97f), CardEdge = new(.67f, .77f, .89f);
        static readonly Color Navy = new(.09f, .16f, .37f), Blue = new(.25f, .43f, .71f), PillPale = new(.84f, .9f, .97f);
        static readonly Color Muted = new(.33f, .41f, .55f);

        const float Margin = 28f, DimReach = 4000f, LookLabelWidth = 130f, LookRowHeight = 44f;
        float lookRowWidth;

        RectTransform safeRoot, content;
        Sprite rounded;
        Texture2D roundedTexture;
        TextMeshProUGUI title, styleBlurb;
        RectTransform testButtonRect, howButton;
        readonly List<(Image fill, TextMeshProUGUI label, RawImage icon, BeaverCoach.Style style)> styleButtons = new();
        // Coaching style icons (Resources/Icons, white, tinted like the label): pause, speech bubble, speaker.
        static readonly string[] StyleIcons = { "StepByStep", "TalkMeThrough", "VoiceOnly" };
        const float PillFontSize = 23f;
        readonly List<(RectTransform card, RectTransform art, TextMeshProUGUI number, TextMeshProUGUI label)> cards = new();
        Vector2 laidOutFor, laidOutSize;
        // The ready card: dims the menu; Back (or a tap outside) closes it, Start goes.
        RectTransform readyDim, readyCard, readyArtRect, readyBack, readyStart;
        RawImage readyArt;
        TextMeshProUGUI readyTitle, readyAbout, readyNote;
        Action readyGo;
        // Phones only: look around by swiping or by moving the phone (MobileDrivingControls.MovePhoneToLook).
        RectTransform lookRow;
        TextMeshProUGUI lookHint; // what the chosen way of looking means (the prototype's wording)
        readonly List<(Image fill, TextMeshProUGUI label, bool movePhone)> lookButtons = new();
        CanvasGroup group;
        float shownAt;
        bool left; // a choice was started (Leave)

        internal void Show(List<string> scenes, Action<IReadOnlyList<string>> playOne, Action playTest, Action playTutorial)
        {
            WebScreen.NeedLandscape(false);
            rounded = DrivingPractice.RoundedSprite(out roundedTexture);
            if (!FindAnyObjectByType<EventSystem>())
                new GameObject("Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasObject = new GameObject("Scenario picker", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            // Ignores taps until the finger that brought us here (e.g. the result card's Scenarios button) has lifted,
            // so it can't also press the card under it.
            group = canvasObject.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            shownAt = Time.unscaledTime;
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(720f, 720f); // Layout rescales anyway; this keeps units sensible
            var canvasRect = (RectTransform)canvasObject.transform;

            var background = Box(canvasRect, "Background", Background, false);
            Stretch(background.rectTransform);

            safeRoot = new GameObject("Safe area", typeof(RectTransform)).GetComponent<RectTransform>();
            safeRoot.SetParent(canvasRect, false);
            // Laid out 720 units across the short side, the long side as long as the screen (Layout).
            content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(safeRoot, false);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, .5f);

            var fredoka = Resources.Load<TMP_FontAsset>("Fonts/Fredoka-SemiBold SDF");
            var dmRegular = Resources.Load<TMP_FontAsset>("Fonts/DMSans-Regular SDF");
            var dmBold = Resources.Load<TMP_FontAsset>("Fonts/DMSans-Bold SDF");

            title = Text(content, "Driving Practice", fredoka, 60f, Navy, TextAlignmentOptions.Left);
            foreach (BeaverCoach.Style style in Enum.GetValues(typeof(BeaverCoach.Style)))
            {
                var pill = Box(content, "Style " + style, PillPale, true);
                pill.pixelsPerUnitMultiplier = .5f; // fully round ends
                var label = Text(pill.rectTransform, BeaverCoach.StyleName(style), dmBold, PillFontSize, Navy, TextAlignmentOptions.MidlineLeft);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                var icon = new GameObject("Icon", typeof(RawImage)).GetComponent<RawImage>();
                icon.transform.SetParent(pill.rectTransform, false);
                icon.texture = Resources.Load<Texture2D>("Icons/" + StyleIcons[(int)style]);
                icon.raycastTarget = false;
                pill.gameObject.AddComponent<Button>().onClick.AddListener(() =>
                {
                    BeaverCoach.CoachStyle = style;
                    RefreshStyles();
                });
                styleButtons.Add((pill, label, icon, style));
            }
            styleBlurb = Text(content, "", dmRegular, 19f, Muted, TextAlignmentOptions.Left);
            styleBlurb.textWrappingMode = TextWrappingModes.NoWrap;
            styleBlurb.enableAutoSizing = true; // shrinks rather than wraps on narrow screens
            styleBlurb.fontSizeMin = 14f;
            styleBlurb.fontSizeMax = 19f;
            RefreshStyles();

            var byName = new Dictionary<string, string>();
            foreach (var scene in scenes) byName[Path.GetFileNameWithoutExtension(scene)] = scene;
            var shown = new List<(string scene, string name, string about)>();
            foreach (var card in Cards) if (byName.Remove(card.scene, out var path)) shown.Add((path, card.name, card.about));
            foreach (var other in byName) shown.Add((other.Value, other.Key, "")); // any others at the end

            for (var i = 0; i < shown.Count; i++)
            {
                var (scene, name, about) = shown[i];
                var edge = Box(content, "Card " + name, CardEdge, true);
                var fill = Box(edge.rectTransform, "Fill", CardFill, true);
                Stretch(fill.rectTransform, 2f);
                var number = Text(edge.rectTransform, (i + 1).ToString(), fredoka, 40f, Navy, TextAlignmentOptions.TopLeft);
                RectTransform art = null;
                var texture = Resources.Load<Texture2D>("Picker/" + Path.GetFileNameWithoutExtension(scene));
                if (texture)
                {
                    var picture = new GameObject("Illustration", typeof(RawImage)).GetComponent<RawImage>();
                    picture.transform.SetParent(edge.rectTransform, false);
                    picture.texture = texture;
                    picture.raycastTarget = false;
                    art = picture.rectTransform;
                }
                var label = Text(edge.rectTransform, name, fredoka, 30f, Navy, TextAlignmentOptions.Bottom);
                label.enableAutoSizing = true;
                label.fontSizeMin = 18f;
                label.fontSizeMax = 30f;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                edge.gameObject.AddComponent<Button>().onClick.AddListener(() => Ready(name, about, texture, true, () => playOne(new[] { scene })));
                cards.Add((edge.rectTransform, art, number, label));
            }

            var testButton = Box(content, "Final driving test", Blue, true);
            testButtonRect = testButton.rectTransform;
            // Named as the last step, so it doesn't read as a "confirm" button for the cards.
            var testLabel = Text(testButtonRect, "Final driving test", fredoka, 34f, Color.white, TextAlignmentOptions.Center);
            Stretch(testLabel.rectTransform);
            testButton.gameObject.AddComponent<Button>().onClick.AddListener(() => Ready("Final driving test", TestAbout, null, false, playTest));

            // How to drive: an outlined pill (not filled like the style choices), so it reads as a link, not a setting.
            if (playTutorial != null)
            {
                var outline = Box(content, "How to drive", Blue, true);
                outline.pixelsPerUnitMultiplier = .5f;
                var inside = Box(outline.rectTransform, "Fill", Color.white, true);
                inside.pixelsPerUnitMultiplier = .5f;
                Stretch(inside.rectTransform, 2.5f);
                var howLabel = Text(outline.rectTransform, "How to drive", dmBold, 22f, Blue, TextAlignmentOptions.Center);
                Stretch(howLabel.rectTransform);
                outline.gameObject.AddComponent<Button>().onClick.AddListener(() => Ready("How to drive", TutorialAbout, null, false, playTutorial));
                howButton = outline.rectTransform;
            }

            CreateReadyCard(fredoka, dmRegular, dmBold);
            Layout();
        }

        void Update()
        {
            Layout();
            if (group && !left && !group.interactable && Time.unscaledTime - shownAt > .3f && !AnyPointerDown())
                group.interactable = group.blocksRaycasts = true;
        }

        static bool AnyPointerDown()
        {
            if (UnityEngine.InputSystem.Touchscreen.current is { } touch && touch.primaryTouch.press.isPressed) return true;
            return UnityEngine.InputSystem.Mouse.current is { } mouse && mouse.leftButton.isPressed;
        }

        // Follows the screen's safe area (notches, rounded corners) and orientation: upright, the mock-up's two columns
        // under a stacked header; sideways, four columns under a one-line header. Re-runs only when the size changes.
        void Layout()
        {
            if (!safeRoot) return;
            var safe = Screen.safeArea;
            safeRoot.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            safeRoot.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
            var area = safeRoot.rect.size;
            if (area.x <= 0f || area.y <= 0f || area == laidOutFor) return;
            laidOutFor = area;

            var upright = area.y > area.x;
            var scale = Mathf.Min(area.x, area.y) / 720f;
            var size = area / scale; // 720 across the short side
            content.sizeDelta = size;
            content.localScale = Vector3.one * scale;
            laidOutSize = size;
            PlaceReadyCard();
            var width = size.x - Margin * 2f;

            // Header, top down (y grows downward from the top edge).
            // How to drive sits just after the title text, centred on it. Stacked header when upright, or sideways but too
            // narrow for the title, that button and the style pills side by side (4:3).
            const float howWidth = 184f, howHeight = 50f;
            var titleWidth = title.GetPreferredValues(title.text).x;
            var howX = Margin + titleWidth + 22f;
            float y;
            if (upright || size.x < howX + howWidth + 40f + 600f + Margin)
            {
                if (howButton) At(howButton, Mathf.Min(howX, size.x - Margin - howWidth), 30f + (76f - howHeight) / 2f, howWidth, howHeight);
                At(title.rectTransform, Margin, 30f, width, 76f);
                var x = Margin;
                float[] widths = { 196f, 262f, 174f };
                var gap = Mathf.Min(16f, (width - (widths[0] + widths[1] + widths[2])) / 2f);
                for (var i = 0; i < styleButtons.Count; i++)
                {
                    At(styleButtons[i].fill.rectTransform, x, 124f, widths[i], 60f);
                    PlacePillContents(i, widths[i], 60f);
                    x += widths[i] + gap;
                }
                At(styleBlurb.rectTransform, Margin + 4f, 194f, width, 28f);
                styleBlurb.alignment = TextAlignmentOptions.Left;
                y = 238f;
            }
            else
            {
                At(title.rectTransform, Margin, 22f, 520f, 70f);
                if (howButton) At(howButton, howX, 22f + (70f - howHeight) / 2f, howWidth, howHeight);
                var x = size.x - Margin;
                float[] widths = { 180f, 240f, 160f };
                var middle = 0f; // centre of the middle pill (Talk me through it)
                for (var i = styleButtons.Count - 1; i >= 0; i--)
                {
                    x -= widths[i];
                    At(styleButtons[i].fill.rectTransform, x, 31f, widths[i], 52f); // level with the title
                    PlacePillContents(i, widths[i], 52f);
                    if (i == 1) middle = x + widths[i] / 2f;
                    x -= 10f;
                }
                // The description centred on the middle pill, one line within the right margin (it shrinks rather than wraps).
                styleBlurb.alignment = TextAlignmentOptions.Center;
                var blurbHalf = size.x - Margin - middle;
                At(styleBlurb.rectTransform, middle - blurbHalf, 92f, blurbHalf * 2f, 26f);
                y = 140f;
            }

            // Driving test along the bottom; the cards fill what's between.
            var buttonHeight = upright ? 96f : 70f;
            var buttonWidth = upright ? width : 460f;
            At(testButtonRect, (size.x - buttonWidth) / 2f, size.y - Margin - buttonHeight, buttonWidth, buttonHeight);

            var columns = upright ? 2 : 4;
            var rows = Mathf.CeilToInt(cards.Count / (float)columns);
            const float cardGap = 20f;
            var gridHeight = size.y - y - Margin - buttonHeight - cardGap;
            var cardWidth = (width - cardGap * (columns - 1)) / columns;
            var cardHeight = Mathf.Min((gridHeight - cardGap * (rows - 1)) / rows, cardWidth * 1.1f);
            var gridTop = y + (gridHeight - (cardHeight * rows + cardGap * (rows - 1))) / 2f; // centred if capped
            for (var i = 0; i < cards.Count; i++)
            {
                var (card, art, number, label) = cards[i];
                At(card, Margin + (i % columns) * (cardWidth + cardGap), gridTop + (i / columns) * (cardHeight + cardGap), cardWidth, cardHeight);
                At(number, 18f, 10f, 60f, 50f);
                var labelHeight = Mathf.Clamp(cardHeight * .17f, 30f, 44f);
                At(label, 10f, cardHeight - labelHeight - 12f, cardWidth - 20f, labelHeight);
                if (art)
                {
                    var artSize = Mathf.Min(cardWidth * .62f, cardHeight - labelHeight - 34f);
                    At(art, (cardWidth - artSize) / 2f, 14f + (cardHeight - labelHeight - 26f - artSize) / 2f, artSize, artSize);
                }
            }
        }

        void CreateReadyCard(TMP_FontAsset fredoka, TMP_FontAsset dmRegular, TMP_FontAsset dmBold)
        {
            // Last child of the content, so it draws over the menu; it reaches well past the safe area. The dim and the
            // card are siblings, so a tap on the card doesn't bubble up to the dim's "tap outside: back".
            readyDim = new GameObject("Ready", typeof(RectTransform)).GetComponent<RectTransform>();
            readyDim.SetParent(content, false);
            Stretch(readyDim, -DimReach);
            var dim = Box(readyDim, "Dim", new Color(.05f, .09f, .18f, .55f), false);
            Stretch(dim.rectTransform);
            dim.gameObject.AddComponent<Button>().onClick.AddListener(CloseReady);

            var card = Box(readyDim, "Ready card", Color.white, true);
            readyCard = card.rectTransform;
            readyArt = new GameObject("Illustration", typeof(RawImage)).GetComponent<RawImage>();
            readyArt.transform.SetParent(readyCard, false);
            readyArt.raycastTarget = false;
            readyArtRect = readyArt.rectTransform;
            readyTitle = Text(readyCard, "", fredoka, 40f, Navy, TextAlignmentOptions.Top);
            readyAbout = Text(readyCard, "", dmRegular, 23f, Navy, TextAlignmentOptions.Top);
            readyNote = Text(readyCard, "", dmRegular, 18f, Muted, TextAlignmentOptions.Top);

            lookRow = new GameObject("Look around", typeof(RectTransform)).GetComponent<RectTransform>();
            lookRow.SetParent(readyCard, false);
            At(Text(lookRow, "Look around", dmBold, 19f, Muted, TextAlignmentOptions.Right), 0f, 0f, LookLabelWidth, LookRowHeight);
            var lookX = LookLabelWidth + 12f;
            foreach (var (text, move, width) in new[] { ("Swipe", false, 130f), ("Move phone", true, 170f) })
            {
                var pill = Box(lookRow, text, PillPale, true);
                pill.pixelsPerUnitMultiplier = .5f;
                At(pill.rectTransform, lookX, 0f, width, LookRowHeight);
                var label = Text(pill.rectTransform, text, dmBold, 20f, Navy, TextAlignmentOptions.Center);
                Stretch(label.rectTransform);
                pill.gameObject.AddComponent<Button>().onClick.AddListener(() =>
                {
                    MobileDrivingControls.MovePhoneToLook = move;
                    RefreshLook();
                });
                lookButtons.Add((pill, label, move));
                lookX += width + 10f;
            }
            lookRowWidth = lookX - 10f;
            lookHint = Text(readyCard, "", dmRegular, 17f, Muted, TextAlignmentOptions.Top);
            RefreshLook();

            var back = Box(readyCard, "Back", Blue, true);
            back.pixelsPerUnitMultiplier = .5f;
            var backFill = Box(back.rectTransform, "Fill", Color.white, true);
            backFill.pixelsPerUnitMultiplier = .5f;
            Stretch(backFill.rectTransform, 2.5f);
            Stretch(Text(back.rectTransform, "Back", dmBold, 26f, Blue, TextAlignmentOptions.Center).rectTransform);
            back.gameObject.AddComponent<Button>().onClick.AddListener(CloseReady);
            readyBack = back.rectTransform;

            var start = Box(readyCard, "Start", Blue, true);
            start.pixelsPerUnitMultiplier = .5f;
            Stretch(Text(start.rectTransform, "Start", fredoka, 30f, Color.white, TextAlignmentOptions.Center).rectTransform);
            start.gameObject.AddComponent<Button>().onClick.AddListener(() => Leave(readyGo));
            readyStart = start.rectTransform;

            readyDim.gameObject.SetActive(false);
        }

        // Opens the ready card for a choice. Practice scenarios also say which coaching style they'll use; the test has none.
        void Ready(string name, string about, Texture2D art, bool coached, Action go)
        {
            readyGo = go;
            readyTitle.text = name;
            readyAbout.text = about;
            readyNote.text = coached ? "Coaching: " + BeaverCoach.StyleName(BeaverCoach.CoachStyle) : "";
            readyArt.texture = art;
            readyArt.enabled = art;
            // Phones and tablets only (mobile browsers): a laptop with a touchscreen has no motion sensor to look with.
            lookRow.gameObject.SetActive(Application.isMobilePlatform);
            lookHint.gameObject.SetActive(lookRow.gameObject.activeSelf);
            readyDim.gameObject.SetActive(true);
            PlaceReadyCard();
        }

        void CloseReady() => readyDim.gameObject.SetActive(false);

        // Centred in the menu: picture (if any), name, description, note, then Back and Start side by side.
        void PlaceReadyCard()
        {
            if (!readyDim || !readyDim.gameObject.activeSelf || !readyStart) return; // closed, or still being built
            var width = Mathf.Min(laidOutSize.x - Margin * 2f, 600f);
            var inner = width - 64f;
            var y = 30f;
            if (readyArt.enabled)
            {
                const float art = 150f;
                At(readyArtRect, (width - art) / 2f, y, art, art);
                y += art + 12f;
            }
            y = Stacked(readyTitle, y, inner) + 10f;
            y = Stacked(readyAbout, y, inner);
            if (readyNote.text.Length > 0) y = Stacked(readyNote, y + 10f, inner);
            if (lookRow.gameObject.activeSelf)
            {
                y += 18f;
                At(lookRow, (width - lookRowWidth) / 2f, y, lookRowWidth, LookRowHeight);
                y = Stacked(lookHint, y + LookRowHeight + 6f, inner);
            }
            y += 24f;
            var buttonWidth = (inner - 16f) / 2f;
            At(readyBack, 32f, y, buttonWidth, 64f);
            At(readyStart, 32f + buttonWidth + 16f, y, buttonWidth, 64f);
            y += 64f + 28f;
            // The dim reaches DimReach past the content on every side, so the card is placed from that corner.
            At(readyCard, DimReach + (laidOutSize.x - width) / 2f, DimReach + (laidOutSize.y - y) / 2f, width, y);
        }

        // Places a wrapped text at y across `width`, as tall as it needs; returns the y under it.
        static float Stacked(TextMeshProUGUI text, float y, float width)
        {
            var height = text.GetPreferredValues(text.text, width, 0f).y;
            At(text, 32f, y, width, height);
            return y + height;
        }

        void RefreshLook()
        {
            foreach (var (fill, label, movePhone) in lookButtons)
            {
                var on = movePhone == MobileDrivingControls.MovePhoneToLook;
                fill.color = on ? Blue : PillPale;
                label.color = on ? Color.white : Navy;
            }
            lookHint.text = MobileDrivingControls.MovePhoneToLook
                ? "Hold your phone up and turn it to look around."
                : "Swipe the screen to look around.";
            PlaceReadyCard(); // the hint's length can change the card's height
        }

        // Icon then name, centred together in the pill; the name shrinks a little if the pair doesn't fit.
        void PlacePillContents(int i, float width, float height)
        {
            var (_, label, icon, _) = styleButtons[i];
            const float pad = 14f, gap = 8f;
            var iconSize = Mathf.Round(height * .46f);
            label.fontSize = PillFontSize;
            var textWidth = label.GetPreferredValues(label.text).x;
            var room = width - pad * 2f - iconSize - gap;
            if (textWidth > room)
            {
                label.fontSize = PillFontSize * room / textWidth;
                textWidth = room;
            }
            var x = (width - (iconSize + gap + textWidth)) / 2f;
            At(icon.rectTransform, x, (height - iconSize) / 2f, iconSize, iconSize);
            At(label.rectTransform, x + iconSize + gap, 0f, textWidth + 2f, height);
        }

        void RefreshStyles()
        {
            foreach (var (fill, label, icon, style) in styleButtons)
            {
                var on = style == BeaverCoach.CoachStyle;
                fill.color = on ? Blue : PillPale;
                label.color = icon.color = on ? Color.white : Navy;
            }
            styleBlurb.text = BeaverCoach.StyleBlurb(BeaverCoach.CoachStyle);
        }

        // One tap only: a second Start (or Back) while the scene loads would start a second session.
        void Leave(Action go)
        {
            if (left) return;
            left = true;
            group.interactable = group.blocksRaycasts = false;
            go();
        }

        Image Box(Transform parent, string name, Color color, bool roundedCorners)
        {
            var image = new GameObject(name, typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            if (roundedCorners)
            {
                image.sprite = rounded;
                image.type = Image.Type.Sliced;
            }
            return image;
        }

        static TextMeshProUGUI Text(Transform parent, string text, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            var label = new GameObject("Text", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            if (font) label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            return label;
        }

        // Top-left corner at (x, y) from the parent's top-left, y downward, in layout units.
        static void At(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        static void At(TextMeshProUGUI text, float x, float y, float width, float height) => At(text.rectTransform, x, y, width, height);

        static void Stretch(RectTransform rect, float inset = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * inset;
            rect.offsetMax = -Vector2.one * inset;
        }

        void OnDestroy()
        {
            if (rounded) Destroy(rounded);
            if (roundedTexture) Destroy(roundedTexture);
        }
    }
}
