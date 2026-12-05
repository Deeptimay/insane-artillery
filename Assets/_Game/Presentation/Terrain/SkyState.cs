using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>How the sky and its light look at one moment: what <see cref="TimeOfDay"/> and the weather produce.</summary>
    public struct SkyState
    {
        public Color Zenith;       // sky straight up
        public Color Middle;       // sky part way up
        public Color Horizon;      // sky at the horizon, also the colour of distance haze
        public Color LightColor;   // the sun by day, the moon by night
        public float LightIntensity;
        public Color AmbientSky;
        public Color AmbientEquator;
        public Color AmbientGround;
        public Color SpriteTint;   // multiplies unlit sprites (the ground's cut face) so they match the lit 3D parts
        public Color CloudTint;
        public float Night;        // 0 day .. 1 full night: stars, fireflies, bats
        public float SunUp;        // 0 below the horizon .. 1 high
        public float MoonUp;
        public Vector2 SunAnchor;  // screen position, (0, 0) centre, (1, 1) top-right
        public Vector2 MoonAnchor;
        public Quaternion LightRotation;

        /// <summary>Blends every field; rotations by slerp.</summary>
        public static SkyState Lerp(SkyState a, SkyState b, float t) => new SkyState
        {
            Zenith = Color.Lerp(a.Zenith, b.Zenith, t),
            Middle = Color.Lerp(a.Middle, b.Middle, t),
            Horizon = Color.Lerp(a.Horizon, b.Horizon, t),
            LightColor = Color.Lerp(a.LightColor, b.LightColor, t),
            LightIntensity = Mathf.Lerp(a.LightIntensity, b.LightIntensity, t),
            AmbientSky = Color.Lerp(a.AmbientSky, b.AmbientSky, t),
            AmbientEquator = Color.Lerp(a.AmbientEquator, b.AmbientEquator, t),
            AmbientGround = Color.Lerp(a.AmbientGround, b.AmbientGround, t),
            SpriteTint = Color.Lerp(a.SpriteTint, b.SpriteTint, t),
            CloudTint = Color.Lerp(a.CloudTint, b.CloudTint, t),
            Night = Mathf.Lerp(a.Night, b.Night, t),
            SunUp = Mathf.Lerp(a.SunUp, b.SunUp, t),
            MoonUp = Mathf.Lerp(a.MoonUp, b.MoonUp, t),
            SunAnchor = Vector2.Lerp(a.SunAnchor, b.SunAnchor, t),
            MoonAnchor = Vector2.Lerp(a.MoonAnchor, b.MoonAnchor, t),
            LightRotation = Quaternion.Slerp(a.LightRotation, b.LightRotation, t),
        };
    }
}
