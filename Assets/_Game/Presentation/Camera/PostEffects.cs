using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.Presentation.CameraControl
{
    /// <summary>
    /// Screen-wide polish, set up from code so no scene or asset edits are needed: smooth edges (SMAA), a soft
    /// bloom so explosions, shell cores and sparks glow, and a touch of contrast and colour.
    /// </summary>
    /// <remarks>
    /// URP applies "volume" effects: a Volume holds a profile of effect overrides, and a global volume applies
    /// everywhere. The UI canvas is a screen overlay, so text and panels stay crisp and unaffected.
    /// </remarks>
    public static class PostEffects
    {
        public static void Apply(Camera camera, Transform parent)
        {
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            // SMAA smooths jagged edges on rotated sprites (barrels, debris) without needing MSAA in the URP asset.
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;

            var go = new GameObject("PostEffects");
            go.transform.SetParent(parent, false);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;

            // Only the brightest pixels (flash cores, sparks, shell hearts) pass the threshold and glow.
            Bloom bloom = profile.Add<Bloom>(true);
            // High threshold: the pale horizon, clouds and snow stay crisp; only near-white pixels bloom.
            bloom.threshold.Override(0.97f);
            // A soft, wide glow: lamps, fireflies and the low sun get a gentle halo.
            bloom.intensity.Override(0.6f);
            bloom.scatter.Override(0.78f);
            bloom.highQualityFiltering.Override(true); // smooth, round glows; the frame cost is small next to the visual gain

            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            // Restful grading: a touch of contrast and colour, slightly warm, never harsh.
            color.contrast.Override(3f);
            color.saturation.Override(4f);
            WhiteBalance warmth = profile.Add<WhiteBalance>(true);
            warmth.temperature.Override(6f);
        }
    }
}
