using UnityEngine;

namespace BCRoot
{
    // Phones: the scenario picker is upright, driving is sideways.
    // - Web build (Plugins/WebGL/DeviceTilt.jslib): NeedLandscape(true) shows the "turn your phone sideways" screen
    //   while the phone is upright (and locks landscape in fullscreen where the browser allows it); false hides it and
    //   unlocks. The player's default orientation is Auto Rotation, so nothing turns the screen while loading.
    // - App builds: the screen is turned with Screen.orientation.
    // Upright: a phone still held upright, so the drive waits (DrivingPractice.Update) until it is turned.
    internal static class WebScreen
    {
        internal static bool Upright => Application.isMobilePlatform && Screen.height > Screen.width;

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void DeviceTiltStart();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void DeviceTiltNeedLandscape(int need);

        internal static void NeedLandscape(bool need)
        {
            DeviceTiltStart(); // once: motion permission and fullscreen on the first tap
            DeviceTiltNeedLandscape(need ? 1 : 0);
        }
#else
        internal static void NeedLandscape(bool need)
        {
            if (Application.isMobilePlatform) Screen.orientation = need ? ScreenOrientation.LandscapeLeft : ScreenOrientation.AutoRotation;
        }
#endif
    }
}
