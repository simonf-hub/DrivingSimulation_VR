using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BCRoot
{
    // The beaver's words on screen, in the prototype's style: cream cards with a coloured edge by line type
    // (yellow cue/tip, red alert/fail, green praise/go, blue info), titles in Fredoka, text in DM Sans.
    // - Pause-and-explain card: just above the middle of the screen, never over the rear-view mirror.
    // - Caption: compact, in a low band at the bottom, clear of the pedals; CC adds the full line underneath.
    // - Result card (fail or pass) in the centre, with its own green button (Retry / Drive again) and, when the game
    //   was started from the scenario picker, a Scenarios button back to it, at the
    //   bottom; the pedals hide meanwhile. MobileDrivingControls.RetryArea routes taps on it.
    // - CC button: top right, beside Ahead; the Coach pill (Pause / Live) left of Ahead.
    // - Live coaching: no pause card; the caption is a speech bubble from the beaver (DrivingPractice.Bubble.cs).
    // Drawn on the pedal canvas; not shown in a headset (the dashboard text carries the words there).
    public sealed partial class DrivingPractice
    {
        static readonly Color Cream = new(1f, .97f, .91f), Navy = new(.08f, .15f, .29f), NavySoft = new(.2f, .27f, .4f);
        static readonly Color HintGrey = new(.42f, .47f, .56f), PillDark = new(.07f, .12f, .16f, .85f);

        RectTransform cardPanel, captionPanel, ccButton, modeButton, cardPortrait, captionPortrait, retryButton, doneTag;
        Image cardRim, captionRim, ccImage, doneImage;
        TextMeshProUGUI cardTitle, cardBody, cardRecap, cardHint, captionTitle, captionSub, ccLabel, modeLabel, retryLabel, doneLabel;
        BeaverCoach.Line resultLine; // the fail line on the result card; null after a pass
        (int lines, string title, string body, int width, int height) recapFitKey;
        int recapFitShown;
        readonly System.Collections.Generic.List<(RectTransform bar, Image image, Vector2 from, Vector2 to)> tickStrokes = new();
        RectTransform doneLinePanel, backButton;
        GameObject turnPanel; // "Turn your phone sideways to drive", while the drive waits for that
        Rect? resultBackArea; // the result card's Scenarios button (screen pixels), when shown
        TextMeshProUGUI doneLine;

        static Color KindColor(string kind) => kind switch
        {
            "alert" or "fail" => new Color(.88f, .27f, .18f),
            "praise" or "go" => new Color(.18f, .75f, .36f),
            "info" => new Color(.2f, .4f, .71f),
            _ => new Color(.95f, .76f, .2f) // cue, tip
        };

        void CreateCards()
        {
            var fredoka = Resources.Load<TMP_FontAsset>("Fonts/Fredoka-SemiBold SDF");
            var dmRegular = Resources.Load<TMP_FontAsset>("Fonts/DMSans-Regular SDF");
            var dmBold = Resources.Load<TMP_FontAsset>("Fonts/DMSans-Bold SDF");
            var canvas = pedalCanvas.transform;

            // A phone still upright when the drive starts: the drive waits (DrivingPractice.Update). The web page shows
            // its own turn screen over this where it can (DeviceTilt.jslib); this covers the rest (embedded in a page,
            // tablets with a mouse, app builds before they turn).
            var turn = Panel(canvas, "Turn your phone", new Color(.075f, .14f, .23f));
            turn.sprite = null; // square: it fills the screen
            var turnText = PedalLabel(turn.rectTransform, fredoka, "Turn your phone sideways to drive");
            turnText.rectTransform.anchorMin = new Vector2(.1f, .35f);
            turnText.rectTransform.anchorMax = new Vector2(.9f, .65f);
            turnText.fontSizeMax = 48f;
            turnPanel = turn.gameObject;
            turnPanel.SetActive(false);

            cardPanel = Card(canvas, "Beaver card", out cardRim);
            cardTitle = CardText(cardPanel, "Title", fredoka, Navy, TextAlignmentOptions.TopLeft);
            cardBody = CardText(cardPanel, "Text", dmRegular, NavySoft, TextAlignmentOptions.TopLeft);
            cardRecap = CardText(cardPanel, "Recap", dmRegular, NavySoft, TextAlignmentOptions.TopLeft);
            cardRecap.lineSpacing = 12f;
            cardHint = CardText(cardPanel, "Hint", dmRegular, HintGrey, TextAlignmentOptions.Top);
            retryButton = Panel(cardPanel, "Retry button", GasGreen).rectTransform;
            retryButton.anchorMin = retryButton.anchorMax = retryButton.pivot = new Vector2(.5f, 0f); // bottom centre
            retryLabel = PedalLabel(retryButton, dmBold, "Retry");
            retryLabel.rectTransform.anchorMin = new Vector2(.08f, .18f);
            retryLabel.rectTransform.anchorMax = new Vector2(.92f, .82f);
            backButton = Panel(cardPanel, "Scenarios button", NavySoft).rectTransform;
            backButton.anchorMin = backButton.anchorMax = backButton.pivot = new Vector2(.5f, 0f);
            var backLabel = PedalLabel(backButton, dmBold, "Scenarios");
            backLabel.rectTransform.anchorMin = new Vector2(.08f, .18f);
            backLabel.rectTransform.anchorMax = new Vector2(.92f, .82f);

            captionPanel = Card(canvas, "Beaver caption", out captionRim);
            captionTitle = CardText(captionPanel, "Caption", fredoka, Navy, TextAlignmentOptions.Top);
            captionSub = CardText(captionPanel, "Subtitle", dmRegular, NavySoft, TextAlignmentOptions.Top);
            cardPortrait = Portrait(cardPanel);
            captionPortrait = Portrait(captionPanel);

            ccButton = PedalPanel(canvas, "CC button", PillDark, out ccImage);
            ccLabel = PedalLabel(ccButton, dmBold, "CC");
            ccLabel.rectTransform.anchorMin = new Vector2(.12f, .18f);
            ccLabel.rectTransform.anchorMax = new Vector2(.88f, .82f);

            modeButton = PedalPanel(canvas, "Coach mode button", PillDark, out _);
            modeLabel = PedalLabel(modeButton, dmBold, "Step by step");
            modeLabel.rectTransform.anchorMin = new Vector2(.08f, .18f);
            modeLabel.rectTransform.anchorMax = new Vector2(.92f, .82f);
            CreateCoachMenu(canvas, fredoka, dmRegular, dmBold);

            // "Scenario cleared" tag, top centre (BeaverCoach.Done): a quick, quiet confirmation, not an instruction.
            doneTag = PedalPanel(canvas, "Cleared tag", GasGreen, out doneImage);
            doneTag.pivot = new Vector2(.5f, 1f);
            doneLabel = PedalLabel(doneTag, fredoka, "Scenario cleared");
            doneLabel.rectTransform.anchorMin = new Vector2(.2f, .14f);
            doneLabel.rectTransform.anchorMax = new Vector2(.94f, .86f);
            // A tick drawn from two white bars (the fonts have no check-mark character).
            var tick = new GameObject("Tick", typeof(RectTransform)).GetComponent<RectTransform>();
            tick.SetParent(doneTag, false);
            tick.anchorMin = new Vector2(.06f, .2f);
            tick.anchorMax = new Vector2(.19f, .8f);
            tick.offsetMin = tick.offsetMax = Vector2.zero;
            foreach (var (from, to) in new[] { (new Vector2(.12f, .52f), new Vector2(.4f, .22f)), (new Vector2(.4f, .22f), new Vector2(.9f, .82f)) })
            {
                var image = Panel(tick, "Stroke", Color.white);
                var bar = image.rectTransform;
                bar.anchorMin = bar.anchorMax = (from + to) / 2f;
                bar.pivot = new Vector2(.5f, .5f);
                tickStrokes.Add((bar, image, from, to));
            }
            // With CC on, the beaver's own end line under the tag (every line's words stay available).
            doneLinePanel = Panel(canvas, "Cleared line", Cream).rectTransform;
            doneLinePanel.anchorMin = doneLinePanel.anchorMax = Vector2.zero;
            doneLinePanel.pivot = new Vector2(.5f, 1f);
            doneLine = CardText(doneLinePanel, "Line", dmRegular, Navy, TextAlignmentOptions.Top);

            CreateBubble(canvas, fredoka, dmRegular);
        }

        RectTransform Card(Transform parent, string name, out Image rim)
        {
            var image = Panel(parent, name, Cream);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(.5f, 1f); // positioned by its top edge
            rim = Panel(rect, "Edge", Color.white);
            rim.fillCenter = false;
            rim.pixelsPerUnitMultiplier = 3.2f; // a slim coloured edge
            return rect;
        }

        // The beaver's live portrait (filmed in the passenger seat by DrivingPractice.Beaver.cs), in a rounded frame.
        RectTransform Portrait(RectTransform card)
        {
            var frame = Panel(card, "Beaver portrait", new Color(.93f, .87f, .76f));
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var rect = frame.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            var picture = new GameObject("Picture").AddComponent<RawImage>();
            picture.transform.SetParent(rect, false);
            picture.texture = BeaverPortrait;
            picture.raycastTarget = false;
            var pictureRect = picture.rectTransform;
            pictureRect.anchorMin = Vector2.zero;
            pictureRect.anchorMax = Vector2.one;
            pictureRect.offsetMin = pictureRect.offsetMax = Vector2.zero;
            return rect;
        }

        static TextMeshProUGUI CardText(RectTransform card, string name, TMP_FontAsset font, Color color, TextAlignmentOptions align)
        {
            var text = new GameObject(name).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(card, false);
            if (font) text.font = font;
            text.color = color;
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            return text;
        }

        // Lays out title / text / hint top to bottom inside a card of the given width; returns the card height.
        static float Stack(float width, float pad, float gap, float indent, params (TextMeshProUGUI text, string content, float size)[] lines)
        {
            var y = pad;
            var inner = width - pad * 2f - indent;
            var first = true;
            foreach (var (text, content, size) in lines)
            {
                var show = !string.IsNullOrEmpty(content);
                text.gameObject.SetActive(show);
                if (!show) continue;
                if (!first) y += gap;
                first = false;
                text.text = content;
                text.fontSize = size;
                var height = text.GetPreferredValues(content, inner, 0f).y;
                text.rectTransform.anchoredPosition = new Vector2(pad + indent, -y);
                text.rectTransform.sizeDelta = new Vector2(inner, height);
                y += height;
            }
            return y + pad;
        }

        // LateUpdate: after this frame's driving and coach changes.
        void LateUpdate()
        {
            UpdateBackdrop(); // DrivingPractice.Backdrop.cs: mountains follow the camera
            if (!cardPanel) return;
            var show = !usingHeadset;
            var safe = Screen.safeArea;
            var unit = Mathf.Min(Screen.width, Screen.height) / 720f;

            ccButton.gameObject.SetActive(show && result == null);
            if (show)
            {
                var cc = MobileDrivingControls.CcArea(safe);
                Place(ccButton, cc, 1f);
                ccImage.color = coach.Subtitles ? HudTarget : PillDark;
                ccLabel.color = coach.Subtitles ? Navy : Color.white;
            }
            var cleared = show && result == null && coach.Card == null && coach.Done != null && coach.ShowsTextWhileDriving && !coachMenuOpen;
            doneTag.gameObject.SetActive(cleared);
            if (cleared)
            {
                var size = new Vector2(330f * unit, 58f * unit);
                var mode = MobileDrivingControls.ModeArea(safe);
                var x = Mathf.Min(safe.center.x, mode.xMin - 12f - size.x / 2f); // beside the top buttons
                var y = safe.yMax - 12f;
                if (x - size.x / 2f < safe.xMin + 12f) // no room beside them (narrow screen): under them
                {
                    x = safe.center.x;
                    y = mode.yMin - 10f;
                }
                doneTag.anchoredPosition = new Vector2(x, y);
                doneTag.sizeDelta = size;
                var a = coach.DoneAlpha;
                doneImage.color = new Color(GasGreen.r, GasGreen.g, GasGreen.b, .92f * a);
                doneLabel.alpha = a;
                var box = new Vector2(size.x * .13f, size.y * .6f); // the tick area, in pixels
                foreach (var (bar, image, from, to) in tickStrokes)
                {
                    var d = Vector2.Scale(to - from, box);
                    bar.sizeDelta = new Vector2(d.magnitude + 5f * unit, 6f * unit);
                    bar.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                    image.color = new Color(1f, 1f, 1f, a);
                }
            }
            var clearedLine = cleared && coach.Subtitles;
            doneLinePanel.gameObject.SetActive(clearedLine);
            if (clearedLine)
            {
                var width = Mathf.Min(460f * unit, safe.width - 24f);
                var height = Stack(width, 10f * unit, 0f, 0f, (doneLine, coach.Done.Text, 20f * unit));
                var under = doneTag.anchoredPosition;
                doneLinePanel.anchoredPosition = new Vector2(Mathf.Clamp(under.x, safe.xMin + 12f + width / 2f, safe.xMax - 12f - width / 2f), under.y - doneTag.sizeDelta.y - 6f * unit);
                doneLinePanel.sizeDelta = new Vector2(width, height);
                var fade = coach.DoneAlpha;
                doneLinePanel.GetComponent<Image>().color = new Color(Cream.r, Cream.g, Cream.b, .95f * fade);
                doneLine.alpha = fade;
            }
            // Top right: the Coach button; in the driving test, where coaching is off, the test's progress.
            var test = ScenarioLauncher.IsTest;
            modeButton.gameObject.SetActive(show && result == null && (coach.Coaching || test));
            if (show)
            {
                Place(modeButton, MobileDrivingControls.ModeArea(safe), 1f);
                modeLabel.text = test ? TestStatus() : BeaverCoach.StyleName(BeaverCoach.CoachStyle);
            }
            UpdateCoachMenuLayout(show, safe, unit);

            // Result card (after a fail or a pass) or the pause card.
            string title = null, body = null, hint = null, kind = null, button = null;
            if (result != null && !testResults) // the driving test's end shows its summary instead
            {
                if (resultLine != null)
                    (title, body, kind, button) = (resultLine.Caption, resultLine.Text, "fail", timeUp ? "New test" : "Retry");
                else if (IsTutorial)
                    (title, body, kind, button) = ("Warm-up done!", "You know the controls: Slower and Faster, one tap at a time. Now pick a scenario to practise.", "praise", "Warm up again");
                else if (completedSessionScenario && ScenarioLauncher.IsTest && BeaverCoach.Resolve("final_cleared", null, null) is { } passed)
                    (title, body, kind, button) = (passed.Caption, passed.Text, "praise", "New test");
                else if (completedSessionScenario && ScenarioLauncher.ScenarioCount > 1)
                    (title, body, kind, button) = ($"All done  {ScenarioLauncher.CompletedCount}/{ScenarioLauncher.ScenarioCount}", "Well done! Every scenario cleared.", "praise", "Drive again");
                else
                    (title, body, kind, button) = ("You passed!", "Well done. You can drive it again for practice.", "praise", "Drive again");
            }
            else if (coach.Card is { } card)
            {
                (title, body, kind) = (card.Caption, card.Text != card.Caption ? card.Text : null, card.Kind);
                hint = "Tap anywhere to continue";
            }

            cardPanel.gameObject.SetActive(show && title != null);
            mobileControls.RetryArea = null;
            resultBackArea = null;
            if (show && title != null)
            {
                // Voice coaching: the result card also lists what the beaver said during the drive (not in the driving
                // test, where it only says the result).
                var recapLines = result != null && coach.Coaching && BeaverCoach.CoachStyle == BeaverCoach.Style.Voice ? coach.Heard.Count : 0;
                var width = Mathf.Min(safe.width * (recapLines > 0 ? .72f : .62f), (recapLines > 0 ? 1050f : 900f) * unit);
                var portrait = BeaverPortrait ? 112f * unit : 0f;
                var indent = portrait > 0f ? portrait + 18f * unit : 0f;
                // The result card's button, under the text: big enough for a thumb.
                var buttonSize = new Vector2(Mathf.Min(width * .5f, 320f * unit), 72f * unit);
                var buttonPad = 24f * unit;
                var room = safe.height - 24f * unit - (button != null ? buttonSize.y + buttonPad : 0f);
                float height;
                // Fit on screen: fewer recap lines (newest kept) until it does. The fitted count is kept while nothing
                // changes, so later frames lay the card out once.
                var fitKey = (recapLines, title, body, Screen.width, Screen.height);
                var shown = fitKey.Equals(recapFitKey) ? recapFitShown : recapLines;
                while (true)
                {
                    height = Mathf.Max(portrait + 52f * unit, Stack(width, 26f * unit, 10f * unit, indent,
                        (cardTitle, title, 40f * unit), (cardBody, body, 27f * unit), (cardRecap, Recap(shown), 22f * unit), (cardHint, hint, 19f * unit)));
                    if (height <= room || shown <= 1) break;
                    shown--;
                }
                recapFitKey = fitKey;
                recapFitShown = shown;
                // From the scenario picker: a second button beside it goes back to the picker.
                var back = button != null && ScenarioLauncher.HasPicker;
                if (back) buttonSize.x = Mathf.Min(width * .4f, 280f * unit);
                retryButton.gameObject.SetActive(button != null);
                backButton.gameObject.SetActive(back);
                if (button != null) height += buttonSize.y + buttonPad;
                PlacePortrait(cardPortrait, portrait, 26f * unit);
                // Just above the middle; below the mirror; the result card sits in the middle.
                var top = result != null ? Screen.height / 2f + height / 2f : Mathf.Min(safe.yMax - 8f, Screen.height - MirrorBottomOnScreen() - 10f, Screen.height / 2f + height + 6f);
                cardPanel.anchoredPosition = new Vector2(safe.center.x, top);
                cardPanel.sizeDelta = new Vector2(width, height);
                cardRim.color = KindColor(kind);
                if (button != null)
                {
                    var gap = 16f * unit;
                    var shift = back ? (buttonSize.x + gap) / 2f : 0f; // main button left, Scenarios right
                    retryLabel.text = button;
                    retryButton.anchoredPosition = new Vector2(-shift, buttonPad);
                    retryButton.sizeDelta = buttonSize * (gasPress > 0f ? .95f : 1f); // pressed: shrinks a little
                    mobileControls.RetryArea = new Rect(safe.center.x - shift - buttonSize.x / 2f, top - height + buttonPad, buttonSize.x, buttonSize.y);
                    if (back)
                    {
                        backButton.anchoredPosition = new Vector2(shift, buttonPad);
                        backButton.sizeDelta = buttonSize;
                        resultBackArea = new Rect(safe.center.x + shift - buttonSize.x / 2f, top - height + buttonPad, buttonSize.x, buttonSize.y);
                    }
                }
            }

            // Caption: only while driving with no card up.
            var caption = result == null && coach.Card == null ? coach.Caption : null;
            var live = BeaverCoach.Live;
            UpdateBubble(live && coach.ShowsTextWhileDriving ? caption : null, show, safe, unit); // Voice: only with CC
            if (live) caption = null; // Live: the bubble carries it
            captionPanel.gameObject.SetActive(show && caption != null);
            if (show && caption != null)
            {
                var sub = coach.Subtitles && caption.Text != caption.Caption ? caption.Text : null;
                var width = Mathf.Min(safe.width * .5f, 760f * unit);
                var portrait = BeaverPortrait ? 52f * unit : 0f;
                var indent = portrait > 0f ? portrait + 12f * unit : 0f;
                var height = Mathf.Max(portrait + 28f * unit, Stack(width, 14f * unit, 4f * unit, indent, (captionTitle, caption.Caption, 30f * unit), (captionSub, sub, 21f * unit)));
                PlacePortrait(captionPortrait, portrait, 14f * unit);
                var bottom = safe.yMin + Mathf.Max(14f, Mathf.Min(safe.width, safe.height) * .04f);
                captionPanel.anchoredPosition = new Vector2(safe.center.x - safe.width * .06f, bottom + height);
                captionPanel.sizeDelta = new Vector2(width, height);
                captionRim.color = KindColor(caption.Kind);
            }

            // The portrait camera only renders while a portrait is on screen.
            UpdateBeaver(show && (title != null || caption != null));
        }

        // The last `count` lines the beaver said (BeaverCoach.Heard), as rich text: caption in bold, then the full line.
        string Recap(int count)
        {
            if (count <= 0) return null;
            var heard = coach.Heard;
            var sb = new System.Text.StringBuilder("<b>What the beaver said</b>");
            var skipped = heard.Count - count;
            if (skipped > 0) sb.Append($"  <size=80%>({skipped} earlier not shown)</size>");
            for (var i = skipped; i < heard.Count; i++)
            {
                var line = heard[i];
                sb.Append("\n<b>").Append(line.Caption).Append("</b>");
                // The full line, unless it only restates the caption ("Someone stepping out!" / "Someone is stepping out!").
                if (line.Text.Length > line.Caption.Length + 6) sb.Append(":  ").Append(line.Text);
            }
            return sb.ToString();
        }

        static void PlacePortrait(RectTransform portrait, float size, float pad)
        {
            portrait.gameObject.SetActive(size > 0f);
            portrait.anchoredPosition = new Vector2(pad, -pad);
            portrait.sizeDelta = new Vector2(size, size);
        }

        // "Test 2/5": the scenario being driven. The time limit is kept but not shown (no clock pressure).
        static string TestStatus() =>
            $"Test {Mathf.Min(ScenarioLauncher.CompletedCount + 1, ScenarioLauncher.ScenarioCount)}/{ScenarioLauncher.ScenarioCount}";
    }
}
