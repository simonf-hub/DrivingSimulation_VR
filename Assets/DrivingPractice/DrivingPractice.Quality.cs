using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BCRoot
{
    // Phones (web builds on a phone or tablet browser, and native phone builds): lighter rendering so mid and low-end
    // phones stay smooth and cool. Desktop and the Editor keep the full settings.
    // - Render resolution: the 3D view is drawn at most about 800 px on its short side (a 3x iPhone draws ~1170),
    //   then scaled up; the on-screen UI stays sharp (it is drawn after, at full resolution).
    // - 2x anti-aliasing instead of 4x; one shadow cascade, a smaller shadow map and a shorter shadow distance.
    // - Mirrors: the rear-view and the two side mirrors take turns, one camera per frame (DrivingPractice.SideMirrors.cs).
    public sealed partial class DrivingPractice
    {
        const float PhoneMaxShortSide = 800f;

        static bool LowPower => Application.isMobilePlatform && !Application.isEditor;

        // The pipeline asset is shared by every scene; set once, then the render scale follows the screen size
        // (rotation, fullscreen).
        static bool phoneQualityApplied;
        static int phoneScaledFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPhoneQuality()
        {
            phoneQualityApplied = false;
            phoneScaledFor = 0;
        }

        static void UpdatePhoneQuality()
        {
            if (!LowPower || GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp) return;
            if (!phoneQualityApplied)
            {
                phoneQualityApplied = true;
                urp.msaaSampleCount = 2;
                urp.shadowCascadeCount = 1;
                urp.mainLightShadowmapResolution = 1024;
                urp.shadowDistance = 40f;
            }
            var shortSide = Mathf.Min(Screen.width, Screen.height);
            if (shortSide == phoneScaledFor || shortSide <= 0) return;
            phoneScaledFor = shortSide;
            urp.renderScale = Mathf.Clamp(PhoneMaxShortSide / shortSide, .5f, 1f);
        }
    }
}
