using System.Collections.Generic;
using Game.Presentation.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Presentation.Common
{
    /// <summary>
    /// Lit 3D parts built from Unity's primitive shapes (cube, sphere, cylinder): the 3D counterpart of
    /// <see cref="SpriteFactory"/>. Every part shares one material and gets its colour per renderer.
    /// </summary>
    /// <remarks>
    /// A MaterialPropertyBlock overrides material values (here the colour) for one renderer without creating a
    /// new material. That means nothing to clean up when a part is destroyed, and recolouring (a wreck going
    /// dark) is just another SetPropertyBlock call.
    /// </remarks>
    public static class MeshFactory
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color"); // the fallback shaders' name for it
        private static readonly Dictionary<PrimitiveType, Mesh> Meshes = new Dictionary<PrimitiveType, Mesh>();
        private static MaterialPropertyBlock _block;
        private static Material _material;

        /// <summary>The shared lit material. Lives for the whole session, like the generated sprites.</summary>
        public static Material LitMaterial => _material != null ? _material : (_material = CreateMaterial());

        /// <summary>
        /// A lit part. Cube: 1 unit each way. Sphere: 1 unit across. Cylinder: 1 across, 2 tall along its y axis.
        /// </summary>
        public static MeshRenderer CreatePart(string name, Transform parent, PrimitiveType shape, Color color,
            bool castShadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = MeshOf(shape);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = LitMaterial;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            SetColor(renderer, color);
            return renderer;
        }

        public static void SetColor(Renderer renderer, Color color)
        {
            _block ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, color);
            _block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(_block);
        }

        /// <summary>
        /// The primitive's mesh, without the GameObject (and physics collider) CreatePrimitive comes with.
        /// Shared meshes are never edited, only drawn.
        /// </summary>
        private static Mesh MeshOf(PrimitiveType shape)
        {
            if (Meshes.TryGetValue(shape, out Mesh mesh) && mesh != null) return mesh;
            GameObject temporary = GameObject.CreatePrimitive(shape);
            mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
            // Immediately, so it never draws for a frame at the origin.
            Object.DestroyImmediate(temporary);
            Meshes[shape] = mesh;
            return mesh;
        }

        private static Material CreateMaterial()
        {
            Material material = SceneLighting.CreateLitMaterial("LitParts");
            // Painted metal: a little sheen where the shader supports it.
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.35f);
            return material;
        }
    }
}
