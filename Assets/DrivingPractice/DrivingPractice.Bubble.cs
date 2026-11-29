using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BCRoot
{
    // Live coaching (BeaverCoach.Live): the beaver's words in a speech bubble that comes from the beaver itself,
    // instead of a pause card. Kept out of the way of the drive:
    // - Beaver in view (the player looked or tilted toward the passenger seat): the bubble sits above its head and
    //   follows it, a pointer on the edge facing the head.
    // - Beaver out of view (looking ahead): the bubble waits at that side's screen edge, pointing toward it.
    // - Never over the pedals, the top buttons or the rear-view mirror; small, short caption (CC adds the full line); fades in and out;
    //   takes no taps. It stays while the line is being said (BeaverCoach extends the caption to the clip).
    public sealed partial class DrivingPractice
    {
        RectTransform bubble, bubblePointer;
        Image bubbleRim, bubblePointerImage;
        CanvasGroup bubbleGroup;
        TextMeshProUGUI bubbleTitle, bubbleSub;
        BeaverCoach.Line bubbleLine; // kept while fading out
        Vector2 bubblePosition;
        float bubbleAlpha;
        bool bubblePlaced;
        Camera viewCamera;

        void CreateBubble(Transform canvas, TMP_FontAsset titleFont, TMP_FontAsset textFont)
        {
            bubblePointerImage = Panel(canvas, "Speech bubble pointer", Color.white);
            bubblePointer = bubblePointerImage.rectTransform;
            bubblePointer.anchorMin = bubblePointer.anchorMax = Vector2.zero;
            bubblePointer.pivot = new Vector2(.5f, .5f);
            bubblePointer.localRotation = Quaternion.Euler(0f, 0f, 45f); // a diamond, half under the bubble

            bubble = Card(canvas, "Speech bubble", out bubbleRim);
            bubble.pivot = new Vector2(.5f, .5f);
            bubbleGroup = bubble.gameObject.AddComponent<CanvasGroup>();
            bubbleGroup.blocksRaycasts = bubbleGroup.interactable = false;
            bubbleTitle = CardText(bubble, "Caption", titleFont, Navy, TextAlignmentOptions.Top);
            bubbleSub = CardText(bubble, "Subtitle", textFont, NavySoft, TextAlignmentOptions.Top);
        }

        void UpdateBubble(BeaverCoach.Line line, bool show, Rect safe, float unit)
        {
            var want = show && line != null;
            if (want) bubbleLine = line;
            bubbleAlpha = Mathf.MoveTowards(bubbleAlpha, want ? 1f : 0f, Time.unscaledDeltaTime / .2f);
            var visible = bubbleAlpha > 0f && bubbleLine != null && show;
            bubble.gameObject.SetActive(visible);
            bubblePointer.gameObject.SetActive(visible);
            if (!visible)
            {
                bubblePlaced = false;
                return;
            }

            var sub = coach.Subtitles && bubbleLine.Text != bubbleLine.Caption ? bubbleLine.Text : null;
            // As wide as the words need (short lines make a small bubble), up to a third of the screen.
            var pad = 14f * unit;
            var maxWidth = Mathf.Min(safe.width * .32f, 480f * unit);
            var words = Mathf.Max(bubbleTitle.GetPreferredValues(bubbleLine.Caption).x * 28f * unit / Mathf.Max(bubbleTitle.fontSize, 1f),
                sub != null ? maxWidth : 0f);
            var width = Mathf.Clamp(words + pad * 2f + 8f * unit, 160f * unit, maxWidth);
            var height = Stack(width, 14f * unit, 4f * unit, 0f, (bubbleTitle, bubbleLine.Caption, 28f * unit), (bubbleSub, sub, 20f * unit));

            // Where the beaver's head is on screen (just above it).
            if (!viewCamera) viewCamera = driverView.GetComponentInChildren<Camera>();
            var turn = Quaternion.Euler(0f, BeaverTurn, 0f);
            var headWorld = vehicle.TransformPoint(BeaverSeat + turn * (BeaverHead * BeaverScale) + Vector3.up * .12f);
            var p = viewCamera ? viewCamera.WorldToScreenPoint(headWorld) : new Vector3(safe.xMax + 100f, safe.center.y, 1f);
            var margin = 16f * unit;
            var inView = p.z > 0f && p.x > safe.xMin + margin && p.x < safe.xMax - margin && p.y > safe.yMin && p.y < safe.yMax;

            // Keep clear of the pedals (bottom right) and the top row of buttons.
            var (_, faster, ahead) = MobileDrivingControls.ButtonAreas(safe);
            var minY = faster.yMax + margin + height / 2f;
            var maxY = ahead.yMin - margin - height / 2f;
            if (minY > maxY) minY = maxY = (minY + maxY) / 2f;

            Vector2 target, goal;
            if (inView)
            {
                target = p;
                goal = new Vector2(p.x - width * .2f, p.y + height / 2f + 34f * unit); // above the head, leaning inward
                if (goal.y > maxY) // no room above (the top buttons): beside the head, on the driver's side
                    goal = new Vector2(p.x - width / 2f - 46f * unit, p.y - 30f * unit);
            }
            else
            {
                // Out of view: the side it is on, seen from the camera (it is often level with or just behind it).
                var right = !viewCamera || viewCamera.transform.InverseTransformPoint(headWorld).x >= 0f;
                var x = right ? safe.xMax - margin - width / 2f : safe.xMin + margin + width / 2f;
                goal = new Vector2(x, safe.yMin + safe.height * .58f);
                target = new Vector2(right ? safe.xMax + 200f : safe.xMin - 200f, goal.y - height * .25f);
            }
            goal.x = Mathf.Clamp(goal.x, safe.xMin + margin + width / 2f, safe.xMax - margin - width / 2f);
            goal.y = Mathf.Clamp(goal.y, minY, maxY);
            // Never over the rear-view mirror: drop below it.
            if (MirrorRectOnScreen() is { } mirror &&
                goal.x + width / 2f > mirror.xMin && goal.x - width / 2f < mirror.xMax &&
                goal.y + height / 2f > mirror.yMin && goal.y - height / 2f < mirror.yMax)
                goal.y = Mathf.Max(minY, mirror.yMin - margin - height / 2f);

            // Glide rather than jump when the view turns or the beaver comes into view.
            bubblePosition = bubblePlaced ? Vector2.Lerp(bubblePosition, goal, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f)) : goal;
            bubblePlaced = true;
            bubble.anchoredPosition = bubblePosition;
            bubble.sizeDelta = new Vector2(width, height);
            bubbleGroup.alpha = bubbleAlpha;

            // Pointer: on the bubble's edge, toward the beaver.
            var toward = target - bubblePosition;
            if (toward.sqrMagnitude < 1f) toward = Vector2.down;
            var reach = Mathf.Min(width / 2f / Mathf.Max(Mathf.Abs(toward.x), .001f), height / 2f / Mathf.Max(Mathf.Abs(toward.y), .001f));
            var size = 34f * unit;
            bubblePointer.anchoredPosition = bubblePosition + toward * reach + toward.normalized * size * .5f;
            bubblePointer.sizeDelta = new Vector2(size, size);
            var color = KindColor(bubbleLine.Kind);
            bubbleRim.color = color;
            bubblePointerImage.color = new Color(color.r, color.g, color.b, bubbleAlpha);
        }

        // The rear-view mirror's screen rectangle (pixels, origin bottom left), clipped to the screen; null when it is
        // not in front of the camera. Unlike MirrorBottomOnScreen it also counts a mirror partly off the screen edge.
        Rect? MirrorRectOnScreen()
        {
            if (!viewCamera || !mirrorBody) return null;
            var half = new Vector2(MirrorWidth * .5f + MirrorRim, MirrorHeight * .5f + MirrorRim);
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (var corner in new[] { new Vector3(-half.x, -half.y), new Vector3(half.x, -half.y), new Vector3(-half.x, half.y), new Vector3(half.x, half.y) })
            {
                var s = viewCamera.WorldToScreenPoint(mirrorBody.TransformPoint(corner));
                if (s.z <= 0f) return null;
                xMin = Mathf.Min(xMin, s.x); xMax = Mathf.Max(xMax, s.x);
                yMin = Mathf.Min(yMin, s.y); yMax = Mathf.Max(yMax, s.y);
            }
            xMin = Mathf.Max(xMin, 0f); xMax = Mathf.Min(xMax, Screen.width);
            yMin = Mathf.Max(yMin, 0f); yMax = Mathf.Min(yMax, Screen.height);
            return xMax > xMin && yMax > yMin ? Rect.MinMaxRect(xMin, yMin, xMax, yMax) : null;
        }
    }
}
