using System;
using System.Collections.Generic;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Solid 3D chunks thrown by blasts: clods of earth and pieces of wrecked tanks. They tumble in all three
    /// directions, cast shadows, bounce on the ground's top and settle, then shrink away. Pooled.
    /// </summary>
    /// <remarks>
    /// The bounce is presentation-only physics (a few lines, no Rigidbody): chunks never affect the simulation.
    /// The ground under a chunk is the terrain height at its x, because the ground's top runs straight back from
    /// the battlefield; in front of the battlefield plane there's no ground, so chunks there just fall away.
    /// </remarks>
    public sealed class DebrisChunks
    {
        private sealed class Chunk
        {
            public MeshRenderer Renderer;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 Spin;      // degrees per second about each axis
            public Quaternion Rotation;
            public float Size;
            public Vector3 Scale;
            public float Age;
            public float Life;
            public bool Active;
        }

        private const int MaxChunks = 140;
        private const float Gravity = 30f;
        private const float Bounce = 0.3f;
        // Near the front the ground's top is flat front-to-back, so the height at x is right there. Further back
        // it has bumps of up to a unit, which this simple check can't see: chunks are kept to this band.
        private const float GroundBackEdge = 4f;
        private const float ShrinkFrom = 0.75f;   // fraction of life after which a chunk shrinks to nothing

        private readonly Transform _parent;
        private readonly List<Chunk> _chunks = new List<Chunk>();
        private int _next;

        public DebrisChunks(Transform parent)
        {
            _parent = parent;
        }

        /// <summary>Ground height at a world x. Without it, chunks fall through and simply expire.</summary>
        public Func<float, float> GroundAt { get; set; }

        /// <param name="velocity">On the battlefield plane; a random push into or out of the screen is added.</param>
        public void Throw(Vector2 at, Vector2 velocity, Color color, float size, float life, bool blocky)
        {
            Chunk chunk = NextChunk();
            chunk.Position = new Vector3(at.x, at.y, UnityEngine.Random.Range(0.2f, 1.2f));
            // A small push into or out of the screen: enough to tumble in 3D, while most still land on the flat
            // front band of the ground (a flight lasts under 2 seconds). The odd one falls off the front edge.
            chunk.Velocity = new Vector3(velocity.x, velocity.y, UnityEngine.Random.Range(-0.8f, 1.4f));
            chunk.Spin = UnityEngine.Random.insideUnitSphere * 720f;
            chunk.Rotation = UnityEngine.Random.rotation;
            chunk.Size = size;
            chunk.Age = 0f;
            chunk.Life = life;
            chunk.Active = true;

            Transform transform = chunk.Renderer.transform;
            // Clods are lumpy (uneven boxes); wreck pieces are flat plates.
            chunk.Scale = blocky
                ? new Vector3(size, size * UnityEngine.Random.Range(0.6f, 1f), size * UnityEngine.Random.Range(0.7f, 1.1f))
                : new Vector3(size * 1.4f, size * 0.25f, size);
            transform.localScale = chunk.Scale;
            transform.localPosition = chunk.Position;
            transform.localRotation = chunk.Rotation;
            MeshFactory.SetColor(chunk.Renderer, color);
            chunk.Renderer.gameObject.SetActive(true);
        }

        public void Update(float deltaTime)
        {
            foreach (Chunk chunk in _chunks)
            {
                if (!chunk.Active) continue;
                chunk.Age += deltaTime;
                float t = chunk.Age / chunk.Life;
                if (t >= 1f || chunk.Position.y < -8f)
                {
                    chunk.Active = false;
                    chunk.Renderer.gameObject.SetActive(false);
                    continue;
                }

                chunk.Velocity.y -= Gravity * deltaTime;
                chunk.Position += chunk.Velocity * deltaTime;

                bool overGround = chunk.Position.z > 0f && chunk.Position.z < GroundBackEdge && GroundAt != null;
                float rest = overGround ? GroundAt(chunk.Position.x) + chunk.Size * 0.3f : float.MinValue;
                if (chunk.Position.y < rest && chunk.Velocity.y < 0f)
                {
                    chunk.Position.y = rest;
                    chunk.Velocity.y = -chunk.Velocity.y * Bounce;
                    chunk.Velocity.x *= 0.55f;
                    chunk.Velocity.z *= 0.55f;
                    chunk.Spin *= 0.5f;
                    if (chunk.Velocity.y < 1.5f) // settled: stop hopping in place
                    {
                        chunk.Velocity = Vector3.zero;
                        chunk.Spin = Vector3.zero;
                    }
                }

                chunk.Rotation *= Quaternion.Euler(chunk.Spin * deltaTime);
                Transform transform = chunk.Renderer.transform;
                transform.localPosition = chunk.Position;
                transform.localRotation = chunk.Rotation;
                float shrink = t > ShrinkFrom ? 1f - (t - ShrinkFrom) / (1f - ShrinkFrom) : 1f;
                transform.localScale = chunk.Scale * shrink;
            }
        }

        private Chunk NextChunk()
        {
            if (_chunks.Count < MaxChunks)
            {
                foreach (Chunk candidate in _chunks)
                    if (!candidate.Active) return candidate;

                var created = new Chunk
                {
                    Renderer = MeshFactory.CreatePart("Chunk", _parent, PrimitiveType.Cube, Color.white),
                };
                created.Renderer.gameObject.SetActive(false);
                _chunks.Add(created);
                return created;
            }

            Chunk reused = _chunks[_next];
            _next = (_next + 1) % _chunks.Count;
            return reused;
        }
    }
}
