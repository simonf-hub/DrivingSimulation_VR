using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BCRoot
{
    // Driving test results summary: shown in place of the result card when the test ends (passed, or time's up).
    // One row per scenario: first-try pass, or the tries and the mistakes made (beaver mistake captions, or the agreed
    // labels in icbc_links.json), with Practise (that scenario on its own) and Learn more (the ICBC page for the
    // mistakes made, or the scenario's own rule; IcbcLinks). The guide's chapter and page are written out too, because phone browsers often ignore the page in a
    // PDF link. Built with Unity UI buttons on its own canvas, scaled to a 720-unit-tall screen.
    public sealed partial class DrivingPractice
    {
        static readonly Color ResultsDim = new(.04f, .07f, .12f, .72f), RowShade = new(.95f, .9f, .8f, .6f);
        static readonly Color LinkBlue = new(.25f, .43f, .71f), PassGreen = new(.1f, .5f, .25f);

        GameObject testResults;

        void ShowTestResults()
        {
            if (testResults) return;
            if (!FindAnyObjectByType<EventSystem>())
                new GameObject("Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var fredoka = Resources.Load<TMP_FontAsset>("Fonts/Fredoka-SemiBold SDF");
            var dmRegular = Resources.Load<TMP_FontAsset>("Fonts/DMSans-Regular SDF");
            var dmBold = Resources.Load<TMP_FontAsset>("Fonts/DMSans-Bold SDF");

            testResults = new GameObject("Test results", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            testResults.transform.SetParent(transform, false);
            var canvas = testResults.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30; // over the pedals, cards and captions
            var scaler = testResults.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 1f; // 720 units tall; width follows the screen
            var root = (RectTransform)testResults.transform;

            var dim = Block(root, "Dim", ResultsDim, false);
            dim.raycastTarget = true; // nothing behind the summary takes taps
            var dimRect = dim.rectTransform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = dimRect.offsetMax = Vector2.zero;

            var scenes = ScenarioLauncher.SessionScenes;
            var passedAll = ScenarioLauncher.CompletedCount >= scenes.Count;
            const float header = 104f, rowHeight = 84f, footer = 96f, side = 28f;
            var canvasWidth = 720f * Screen.width / Mathf.Max(1, Screen.height);
            var width = Mathf.Min(1060f, canvasWidth - 100f);
            var height = header + rowHeight * scenes.Count + footer;
            var card = Block(root, "Results card", Cream, true).rectTransform;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, .5f);
            card.sizeDelta = new Vector2(width, height);

            var cleared = Mathf.Min(ScenarioLauncher.CompletedCount, scenes.Count);
            Label(card, passedAll ? "You passed the test!" : "Time's up", fredoka, 36f, Navy, side, 20f, width - side * 2f, 46f);
            Label(card, passedAll ? $"All {scenes.Count} scenarios cleared. Here is how each one went."
                                  : $"You cleared {cleared} of {scenes.Count}. Here is how each one went.",
                dmRegular, 19f, NavySoft, side, 64f, width - side * 2f, 26f);

            var links = IcbcLinks.Current;
            const float practiseWidth = 128f, learnWidth = 150f, buttonHeight = 44f;
            var textWidth = width - side * 2f - 24f - practiseWidth - learnWidth - 24f;
            for (var i = 0; i < scenes.Count; i++)
            {
                var y = header + i * rowHeight;
                Place(Block(card, "Row", RowShade, true).rectTransform, side, y, width - side * 2f, rowHeight - 8f);

                var mistakes = ScenarioLauncher.MistakesIn(i);
                var passed = i < cleared;
                string status;
                if (passed && mistakes.Count == 0) status = "<color=#0B5A28>Passed first try</color>";
                else if (passed) status = $"Passed after {mistakes.Count + 1} tries";
                else if (i == cleared) status = "Not finished";
                else status = "Not reached";
                var labels = mistakes.Distinct().Select(id => links.Label(id, BeaverCoach.Resolve(id, null, null)?.Caption ?? id)).Distinct().ToList();
                if (labels.Count > 0) status += ": " + string.Join(", ", labels);

                Label(card, ScenarioPicker.NameFor(scenes[i]), fredoka, 23f, Navy, side + 16f, y + 2f, textWidth, 32f);
                var statusText = Label(card, status, dmRegular, 17f, NavySoft, side + 16f, y + 30f, textWidth, 28f);
                statusText.overflowMode = TextOverflowModes.Ellipsis;

                // The topic behind most of this scenario's mistakes; with none, the scenario's own topic, so every row links
                // to the rule it practises.
                var topic = mistakes.Select(links.TopicFor).Where(t => t != null)
                    .GroupBy(t => t.id).OrderByDescending(g => g.Count()).Select(g => g.First()).FirstOrDefault()
                    ?? links.TopicForScene(scenes[i]);
                if (topic != null)
                {
                    var reference = Label(card, $"{links.guide}, {topic.chapter}, {topic.pages}", dmRegular, 14f, HintGrey, side + 16f, y + 52f, textWidth, 24f);
                    reference.overflowMode = TextOverflowModes.Ellipsis;
                    var learn = Pill(card, "Learn more", dmBold, LinkBlue, Color.white, true, width - side - 16f - practiseWidth - 12f - learnWidth, y + (rowHeight - 8f - buttonHeight) / 2f, learnWidth, buttonHeight);
                    learn.gameObject.AddComponent<LinkButton>().Url = topic.url;
                }
                var scene = scenes[i];
                var practise = Pill(card, "Practise", dmBold, NavySoft, Color.white, false, width - side - 16f - practiseWidth, y + (rowHeight - 8f - buttonHeight) / 2f, practiseWidth, buttonHeight);
                practise.gameObject.AddComponent<Button>().onClick.AddListener(() => LeaveResults(() => ScenarioLauncher.PlayScenario(scene)));
            }

            var footerY = height - footer + 18f;
            Pill(card, "New test", dmBold, GasGreen, Color.white, false, width / 2f - 220f - 8f, footerY, 220f, 58f)
                .gameObject.AddComponent<Button>().onClick.AddListener(() => LeaveResults(ScenarioLauncher.Replay));
            if (ScenarioLauncher.HasPicker)
                Pill(card, "Scenarios", dmBold, NavySoft, Color.white, false, width / 2f + 8f, footerY, 220f, 58f)
                    .gameObject.AddComponent<Button>().onClick.AddListener(() => LeaveResults(ScenarioLauncher.ShowPicker));
        }

        void LeaveResults(System.Action go)
        {
            foreach (var button in testResults.GetComponentsInChildren<Button>()) button.interactable = false; // one tap only
            enabled = false;
            go();
        }

        Image Block(Transform parent, string name, Color color, bool rounded)
        {
            var image = new GameObject(name, typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            image.raycastTarget = false;
            if (rounded)
            {
                image.sprite = roundedSprite;
                image.type = Image.Type.Sliced;
            }
            return image;
        }

        static TextMeshProUGUI Label(RectTransform parent, string text, TMP_FontAsset font, float size, Color color, float x, float y, float w, float h)
        {
            var label = new GameObject("Text", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            if (font) label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            Place(label.rectTransform, x, y, w, h);
            return label;
        }

        // A rounded button: filled, or outlined in the colour (Learn more, so it reads as a link).
        Image Pill(RectTransform parent, string text, TMP_FontAsset font, Color color, Color textColor, bool outlined, float x, float y, float w, float h)
        {
            var pill = Block(parent, text, color, true);
            pill.raycastTarget = true;
            pill.pixelsPerUnitMultiplier = .5f;
            Place(pill.rectTransform, x, y, w, h);
            if (outlined)
            {
                var fill = Block(pill.rectTransform, "Fill", Color.white, true);
                fill.pixelsPerUnitMultiplier = .5f;
                var r = fill.rectTransform;
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = Vector2.one * 2.5f;
                r.offsetMax = -Vector2.one * 2.5f;
                textColor = color;
            }
            var label = Label(pill.rectTransform, text, font, 20f, textColor, 0f, 0f, w, h);
            label.alignment = TextAlignmentOptions.Center;
            return pill;
        }

        // Top-left corner at (x, y) inside the parent, y downward.
        static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }
    }
}
