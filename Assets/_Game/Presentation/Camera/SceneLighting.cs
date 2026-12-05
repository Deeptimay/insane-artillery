using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.Presentation.CameraControl
{
    /// <summary>
    /// The sun and sky light for the 3D scene: one directional light from the upper right (where the sky's sun
    /// glow is drawn, so shading and the visible sun agree) with soft shadows, plus three-colour ambient light so
    /// faces turned away from the sun are tinted by the sky and the ground instead of going black.
    /// </summary>
    /// <remarks>
    /// Only meshes (the terrain's top surface, and later the tanks and debris) are lit; sprites stay unlit, so the
    /// hand-shaded terrain cut-away, effects and UI look exactly as designed.
    /// </remarks>
    public static class SceneLighting
    {
        // The whole-map view stands about 200-240 units back and the ground runs about 30 behind the battlefield.
        // Not more: the same shadow map is spread over this distance, so a longer reach means blurrier shadows.
        private const float ShadowDistance = 300f;

        /// <summary>The scene's one directional light; the atmosphere moves and colours it with the time of day.</summary>
        public static Light Sun { get; private set; }

        public static Light Create(Transform parent)
        {
            // The scene may still hold a light from the project template; a second sun would double the lighting.
            foreach (Light existing in Object.FindObjectsByType<Light>())
                if (existing.type == LightType.Directional) existing.enabled = false;

            var go = new GameObject("Sun");
            go.transform.SetParent(parent, false);
            // Pointing down, into the scene and to the left: light arriving from the upper right, slightly in front.
            go.transform.rotation = Quaternion.Euler(42f, -32f, 0f);

            Light sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 1f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.65f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.56f, 0.64f);
            RenderSettings.ambientEquatorColor = new Color(0.43f, 0.44f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.23f, 0.20f);
            RenderSettings.sun = sun;
            Sun = sun;

            // The project's URP asset decides how far shadows draw. Raise it at runtime only (and only if lower).
            // In the Editor, changes to an asset made in Play Mode are saved to its file, so put the old value back
            // when play stops rather than silently editing the shared settings.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && urp.shadowDistance < ShadowDistance)
            {
                float original = urp.shadowDistance;
                urp.shadowDistance = ShadowDistance;
                Application.quitting += () => urp.shadowDistance = original;
            }

            return sun;
        }

        /// <summary>
        /// A material for lit meshes. Uses URP's Simple Lit shader; falls back to Lit, then to an unlit shader, so
        /// a missing shader shows plain colour instead of magenta.
        /// </summary>
        /// <remarks>
        /// Builds only include shaders something references. Since these materials are made in code, add
        /// "Universal Render Pipeline/Simple Lit" to Project Settings → Graphics → Always Included Shaders.
        /// </remarks>
        public static Material CreateLitMaterial(string name)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit")
                            ?? Shader.Find("Universal Render Pipeline/Lit")
                            ?? Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Sprites/Default")
                            ?? Shader.Find("Hidden/InternalErrorShader"); // new Material(null) would throw
            if (shader == null || !shader.name.Contains("Lit") || shader.name.Contains("Unlit"))
                Debug.LogWarning("Lit shader not found; 3D surfaces will be unlit. Add 'Universal Render Pipeline/Simple Lit' " +
                                 "to Project Settings > Graphics > Always Included Shaders.");
            return new Material(shader) { name = name };
        }
    }
}
