using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BCRoot
{
    // Coaching menu: tapping the Coach button (top right) drops down the three coaching styles (BeaverCoach.Style),
    // each with its name and a one-line description, the current one highlighted. The drive waits while it is open
    // (DrivingPractice.Update). Tapping a style switches to it and closes the menu; tapping anywhere else, the Coach
    // button again or Esc just closes it.
    public sealed partial class DrivingPractice
    {
        static readonly Color OptionPlain = new(.95f, .92f, .86f), OptionPicked = new(1f, .91f, .62f);

        bool coachMenuOpen;
        RectTransform coachMenu;
        TextMeshProUGUI coachMenuHeader;
        readonly RectTransform[] menuOptions = new RectTransform[3];
        readonly Image[] menuOptionFills = new Image[3];
        readonly TextMeshProUGUI[] menuOptionTitles = new TextMeshProUGUI[3], menuOptionBlurbs = new TextMeshProUGUI[3];
        readonly Rect[] menuOptionAreas = new Rect[3]; // screen pixels, set by the layout, read by the next frame's input

        void CreateCoachMenu(Transform canvas, TMP_FontAsset titleFont, TMP_FontAsset textFont, TMP_FontAsset boldFont)
        {
            coachMenu = Card(canvas, "Coaching menu", out var rim);
            rim.color = new Color(.2f, .4f, .71f);
            coachMenuHeader = CardText(coachMenu, "Header", boldFont, HintGrey, TextAlignmentOptions.TopLeft);
            coachMenuHeader.text = "Coaching style (drive paused)";
            for (var i = 0; i < 3; i++)
            {
                var fill = Panel(coachMenu, "Option " + (BeaverCoach.Style)i, OptionPlain);
                var rect = fill.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                menuOptions[i] = rect;
                menuOptionFills[i] = fill;
                menuOptionTitles[i] = CardText(rect, "Name", titleFont, Navy, TextAlignmentOptions.TopLeft);
                menuOptionTitles[i].text = BeaverCoach.StyleName((BeaverCoach.Style)i);
                menuOptionBlurbs[i] = CardText(rect, "Description", textFont, NavySoft, TextAlignmentOptions.TopLeft);
                menuOptionBlurbs[i].text = BeaverCoach.StyleBlurb((BeaverCoach.Style)i);
            }
            coachMenu.gameObject.SetActive(false);
        }

        // Update, before the coach reads taps: opens, picks from or closes the menu. True when it used this frame's tap.
        // (The beaver pauses with the drive: DrivingPractice.Update holds it while the menu is open.)
        bool UpdateCoachMenu() => ReadCoachMenuInput();

        bool ReadCoachMenuInput()
        {
            var canOpen = result == null && coach.Coaching && !usingHeadset;
            if (coachMenuOpen && !canOpen) coachMenuOpen = false;
            if (coachMenuOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                coachMenuOpen = false;
                return true;
            }
            if (!mobileControls.PressedThisFrame(out var p)) return false;
            if (!coachMenuOpen)
            {
                if (!canOpen || !MobileDrivingControls.ModeArea(Screen.safeArea).Contains(p)) return false;
                coachMenuOpen = true;
                return true;
            }
            for (var i = 0; i < menuOptionAreas.Length; i++)
                if (menuOptionAreas[i].Contains(p))
                    coach.SetStyle((BeaverCoach.Style)i);
            coachMenuOpen = false;
            return true;
        }

        // LateUpdate (DrivingPractice.Cards.cs): below the Coach button, right-aligned with it.
        void UpdateCoachMenuLayout(bool show, Rect safe, float unit)
        {
            var open = show && coachMenuOpen;
            coachMenu.gameObject.SetActive(open);
            mobileControls.MenuArea = null;
            if (!open) return;

            var button = MobileDrivingControls.ModeArea(safe);
            var width = Mathf.Min(560f * unit, safe.width - 24f);
            var pad = 16f * unit;
            var inner = width - pad * 2f;
            var y = pad;
            coachMenuHeader.fontSize = 18f * unit;
            var headerHeight = coachMenuHeader.GetPreferredValues(coachMenuHeader.text, inner, 0f).y;
            coachMenuHeader.rectTransform.anchoredPosition = new Vector2(pad, -y);
            coachMenuHeader.rectTransform.sizeDelta = new Vector2(inner, headerHeight);
            y += headerHeight + 8f * unit;

            var right = Mathf.Min(button.xMax, safe.xMax - 12f);
            var left = Mathf.Max(right - width, safe.xMin + 12f); // narrow (portrait) screens: keep it on screen
            right = left + width;
            var top = button.yMin - 8f * unit;
            var picked = (int)BeaverCoach.CoachStyle;
            for (var i = 0; i < 3; i++)
            {
                var optionPad = 12f * unit;
                var textWidth = inner - optionPad * 2f;
                var title = menuOptionTitles[i];
                var blurb = menuOptionBlurbs[i];
                title.fontSize = 26f * unit;
                blurb.fontSize = 18f * unit;
                var titleHeight = title.GetPreferredValues(title.text, textWidth, 0f).y;
                var blurbHeight = blurb.GetPreferredValues(blurb.text, textWidth, 0f).y;
                var height = optionPad * 2f + titleHeight + 2f * unit + blurbHeight;
                title.rectTransform.anchoredPosition = new Vector2(optionPad, -optionPad);
                title.rectTransform.sizeDelta = new Vector2(textWidth, titleHeight);
                blurb.rectTransform.anchoredPosition = new Vector2(optionPad, -optionPad - titleHeight - 2f * unit);
                blurb.rectTransform.sizeDelta = new Vector2(textWidth, blurbHeight);

                menuOptions[i].anchoredPosition = new Vector2(pad, -y);
                menuOptions[i].sizeDelta = new Vector2(inner, height);
                menuOptionFills[i].color = i == picked ? OptionPicked : OptionPlain;
                menuOptionAreas[i] = new Rect(left + pad, top - y - height, inner, height);
                y += height + 8f * unit;
            }
            var total = y - 8f * unit + pad;
            coachMenu.anchoredPosition = new Vector2(left + width / 2f, top); // the card pivots on its top edge
            coachMenu.sizeDelta = new Vector2(width, total);
            mobileControls.MenuArea = new Rect(left, top - total, width, total);
        }
    }
}
