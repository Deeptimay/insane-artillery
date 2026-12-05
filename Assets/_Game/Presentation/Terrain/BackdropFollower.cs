using Game.Presentation.CameraControl;
using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>
    /// Keeps a far-away backdrop piece (the sky gradient, the sun) fixed on screen at its depth, however the
    /// camera moves or zooms. Things that far away barely shift when the viewer moves, so screen-fixed looks right.
    /// </summary>
    /// <remarks>
    /// LateUpdate is a Unity callback that runs after every Update of the frame, so the camera has already moved
    /// by the time this places the piece.
    /// </remarks>
    public sealed class BackdropFollower : MonoBehaviour
    {
        private const float FillMargin = 1.25f; // the camera looks down, so the far plane is seen slightly slanted

        private float _depth;
        private Vector2 _anchor;
        private bool _fill;

        /// <param name="depth">World z of the piece.</param>
        /// <param name="anchor">Where on screen: (0, 0) centre, (1, 1) top-right corner.</param>
        /// <param name="fill">Stretch a bottom-left-pivot sprite to cover the whole screen (the sky gradient).</param>
        public void Init(float depth, Vector2 anchor, bool fill)
        {
            _depth = depth;
            _anchor = anchor;
            _fill = fill;
            LateUpdate();
        }

        /// <summary>Moves the piece on screen (the sun and moon crossing the sky).</summary>
        public Vector2 Anchor
        {
            get => _anchor;
            set => _anchor = value;
        }

        private void LateUpdate()
        {
            Camera camera = Camera.main;
            if (camera == null) return;

            float half = CameraRig.HalfHeightAt(camera, _depth);
            Vector2 centre = CameraRig.CentreAt(camera, _depth);
            float aspect = Mathf.Max(0.1f, camera.aspect);
            if (_fill)
            {
                float width = half * aspect * 2f * FillMargin, height = half * 2f * FillMargin;
                transform.position = new Vector3(centre.x - width / 2f, centre.y - height / 2f, _depth);
                transform.localScale = new Vector3(width, height, 1f);
            }
            else
            {
                transform.position = new Vector3(centre.x + _anchor.x * half * aspect, centre.y + _anchor.y * half, _depth);
                transform.localScale = new Vector3(half, half, 1f); // children are sized in half-screen-heights
            }
        }
    }
}
