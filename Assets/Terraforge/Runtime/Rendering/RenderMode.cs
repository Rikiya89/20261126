namespace Terraforge.Rendering
{
    /// <summary>Terrain render modes (PLAN.md §6 left panel). Order matches <see cref="RenderModes.Keywords"/>.</summary>
    public enum RenderMode
    {
        Solid = 0,
        Wireframe = 1,
        Contours = 2,
        Elevation = 3,
        Slope = 4,
        Aspect = 5,
    }

    public static class RenderModes
    {
        public const int Count = 6;

        /// <summary>Local shader keywords in TerraforgeTerrain.shader, one per mode.</summary>
        public static readonly string[] Keywords =
        {
            "_TF_MODE_SOLID", "_TF_MODE_WIREFRAME", "_TF_MODE_CONTOURS",
            "_TF_MODE_ELEVATION", "_TF_MODE_SLOPE", "_TF_MODE_ASPECT",
        };

        public static readonly string[] Labels = { "SOLID", "WIREFRAME", "CONTOURS", "ELEVATION", "SLOPE", "ASPECT" };
    }
}
