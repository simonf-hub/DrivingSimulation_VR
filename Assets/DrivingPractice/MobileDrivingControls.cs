using UnityEngine;
using UnityEngine.InputSystem;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace BCRoot
{
    // Screen input for phones and the editor: taps on the two pedals (bottom right, side by side, so one thumb rocks
    // between them like a foot on real pedals), the Ahead button (top right), and swipes (or mouse drags) anywhere else
    // to look around.
    // The pedals are drawn by DrivingPractice.Pedals.cs using the same rectangles.
    internal sealed class MobileDrivingControls
    {
        Touchscreen lastScreen;
        int[] activeTouchIds;
        bool mouseLooking;

        internal static bool UsesTouch => Application.isMobilePlatform || Touchscreen.current != null;

        // Phones: look around by moving the phone (held up like a window into the car, DrivingPractice.TryTilt) or by
        // swiping. The player picks on the scenario picker's ready card; remembered. Default: move the phone.
        const string MovePhonePref = "BCRoot.MovePhoneToLook";
        internal static bool MovePhoneToLook
        {
            get => PlayerPrefs.GetInt(MovePhonePref, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(MovePhonePref, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        // The mouse works whenever no finger touched the screen in the last moment. Not gated on UsesTouch: browsers
        // on PCs can report a touchscreen (Unity web), which used to switch the mouse off. The delay ignores the
        // mouse clicks a phone browser fakes after a tap, so a pedal tap never counts twice.
        float lastTouchTime = float.NegativeInfinity;
        internal bool MouseAllowed => Time.unscaledTime - lastTouchTime > .8f;

        // A press this frame on any pointer (touch, pen, mouse), for buttons outside the pedals (CC, Coach menu, cards).
        // Skips the mouse click a phone browser fakes just after a tap, so one tap never counts twice.
        internal bool PressedThisFrame(out Vector2 position)
        {
            position = default;
            var pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame) return false;
            if (pointer is Mouse && !MouseAllowed) return false;
            position = pointer.position.ReadValue();
            return true;
        }

        // While the result card shows: its Retry button (screen pixels), set by DrivingPractice.Cards.cs. A tap on it
        // counts as the right tap; the hidden pedals don't take taps.
        internal Rect? RetryArea;

        // While the coaching menu is open: its area (screen pixels), set by DrivingPractice.CoachMenu.cs. Touches and
        // drags that start on it pick a style; they don't look around.
        internal Rect? MenuArea;

        // Rectangles in screen pixels (origin bottom left).
        internal (bool LeftTap, bool RightTap, bool AheadTap, Vector2 LookDelta) Read()
        {
            var (slower, faster, ahead) = ButtonAreas(Screen.safeArea);
            if (RetryArea is { } retry) (slower, faster) = (default, retry);
            bool left = false, right = false, aheadTap = false;
            var lookDelta = Vector2.zero;

            if (Touchscreen.current is { } touchscreen)
                foreach (var t in touchscreen.touches)
                    if (t.isInProgress) lastTouchTime = Time.unscaledTime;

            // Mouse (editor, desktop): a click on a pedal presses it; a drag that starts anywhere else looks around,
            // like a swipe on a phone.
            if (MouseAllowed && Mouse.current is { } mouse)
            {
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    var p = mouse.position.ReadValue();
                    left = slower.Contains(p);
                    right = faster.Contains(p);
                    aheadTap = ahead.Contains(p);
                    mouseLooking = !left && !right && !aheadTap && !CcArea(Screen.safeArea).Contains(p) && !ModeArea(Screen.safeArea).Contains(p) &&
                                   !(MenuArea is { } menu && menu.Contains(p));
                }
                else if (mouse.leftButton.isPressed && mouseLooking) lookDelta = mouse.delta.ReadValue();
            }

            if (Touchscreen.current is not { } screen) return (left, right, aheadTap, lookDelta);
            if (screen != lastScreen)
            {
                lastScreen = screen;
                activeTouchIds = new int[screen.touches.Count];
            }

            var hasLookFinger = false;
            for (var i = 0; i < screen.touches.Count; i++)
            {
                var touch = screen.touches[i];
                var phase = touch.phase.ReadValue();
                if (phase is TouchPhase.None or TouchPhase.Ended or TouchPhase.Canceled)
                {
                    activeTouchIds[i] = 0;
                    continue;
                }

                var id = touch.touchId.ReadValue();
                var isNew = phase == TouchPhase.Began && activeTouchIds[i] != id;
                activeTouchIds[i] = id;
                var start = touch.startPosition.ReadValue();
                if (slower.Contains(start)) left |= isNew;
                else if (faster.Contains(start)) right |= isNew;
                else if (ahead.Contains(start)) aheadTap |= isNew;
                else if (CcArea(Screen.safeArea).Contains(start) || ModeArea(Screen.safeArea).Contains(start) ||
                         MenuArea is { } menu && menu.Contains(start)) { } // buttons and the menu, read elsewhere
                else if (!hasLookFinger && !isNew)
                {
                    lookDelta = touch.delta.ReadValue();
                    hasLookFinger = true;
                }
            }
            return (left, right, aheadTap, lookDelta);
        }

        // Brake (Slower) wide and flat, accelerator (Faster) tall and narrow, bottoms aligned, in the bottom-right corner.
        // The CC button: top right corner, right of Ahead.
        internal static Rect CcArea(Rect safeArea)
        {
            var pill = Mathf.Clamp(Mathf.Min(safeArea.width, safeArea.height) * .09f, 44f, 110f);
            return new Rect(safeArea.xMax - 12f - pill * 1.6f, safeArea.yMax - 12f - pill, pill * 1.6f, pill);
        }

        // The Coach button (opens the coaching menu): top right, left of Ahead.
        internal static Rect ModeArea(Rect safeArea)
        {
            var ahead = ButtonAreas(safeArea).Ahead;
            var width = ahead.height * 3.6f;
            return new Rect(ahead.x - 10f - width, ahead.y, width, ahead.height);
        }

        internal static (Rect Slower, Rect Faster, Rect Ahead) ButtonAreas(Rect safeArea)
        {
            var shortSide = Mathf.Min(safeArea.width, safeArea.height);
            var margin = Mathf.Max(14f, shortSide * .04f);
            var gasHeight = Mathf.Clamp(shortSide * .3f, 110f, 300f);
            var gas = new Rect(safeArea.xMax - margin - gasHeight * .56f, safeArea.yMin + margin, gasHeight * .56f, gasHeight);
            var brakeWidth = gasHeight * .9f;
            var brake = new Rect(gas.x - margin * .7f - brakeWidth, gas.y, brakeWidth, gasHeight * .62f);

            // Ahead: a small pill along the top right, left of the CC button.
            var pill = Mathf.Clamp(shortSide * .09f, 44f, 110f);
            var ahead = new Rect(safeArea.xMax - 12f - pill * 1.6f - 10f - pill * 2.1f, safeArea.yMax - 12f - pill, pill * 2.1f, pill);
            return (brake, gas, ahead);
        }
    }
}
