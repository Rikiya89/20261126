using UnityEngine;

namespace Terraforge.Rendering
{
    /// <summary>
    /// Shared sRGB lookup textures for the data scales (PLAN.md §5). The shader and the UI legends (T1.11) use these
    /// same instances, so a legend always shows exactly the pixels the terrain uses.
    /// </summary>
    public static class LegendTextures
    {
        /// <summary>Slope class lower bounds in degrees (classes 0–5, last is 60+).</summary>
        public static readonly float[] SlopeBreaksDeg = { 0f, 5f, 15f, 30f, 45f, 60f };
        public static readonly string[] AspectLabels = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        static Texture2D _elevation, _slope, _aspect;

        public static Texture2D Elevation => _elevation != null ? _elevation : _elevation = Make("TF_Lut_Elevation", LegendData.Cividis256, FilterMode.Bilinear);
        public static Texture2D Slope => _slope != null ? _slope : _slope = Make("TF_Lut_Slope", LegendData.SlopeClasses6, FilterMode.Point);
        public static Texture2D Aspect => _aspect != null ? _aspect : _aspect = Make("TF_Lut_Aspect", LegendData.AspectClasses8, FilterMode.Point);

        public static Color32 ToColor(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        static Texture2D Make(string name, int[] rgb, FilterMode filter)
        {
            var tex = new Texture2D(rgb.Length, 1, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = filter,
                hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[rgb.Length];
            for (int i = 0; i < rgb.Length; i++) px[i] = ToColor(rgb[i]);
            tex.SetPixels32(px);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return tex;
        }
    }
}
