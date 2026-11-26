namespace Terraforge.Terrain
{
    /// <summary>Distance-based LOD choice with hysteresis (PLAN.md T1.3). LOD i uses stride TerrainChunkBuilder.LodStrides[i].</summary>
    public static class LodSelector
    {
        /// <summary>Nominal switch distances in metres: LOD i → i+1 at Thresholds[i]. One 256-quad chunk is ≈2 km wide.</summary>
        public static readonly float[] DefaultThresholds = { 3000f, 7000f, 15000f };

        /// <summary>Width of the dead band as a fraction of each threshold (0.15 = ±15%).</summary>
        public const float DefaultHysteresis = 0.15f;

        /// <summary>
        /// Returns the LOD (0 = finest … thresholds.Length = coarsest) for a chunk at <paramref name="distance"/> metres.
        /// <paramref name="current"/> is the chunk's LOD from the previous frame, or −1 if it has none yet.
        /// Contract (see LodSelectorTests):
        ///  • with current = −1, pick the plain band: the number of thresholds that distance is ≥ to;
        ///  • otherwise only move to a coarser LOD when distance exceeds threshold·(1 + hysteresis),
        ///    and only move to a finer LOD when distance drops below threshold·(1 − hysteresis);
        ///  • may jump several LODs in one call if the distance changed a lot (e.g. after Reset camera);
        ///  • result is always in [0, thresholds.Length]; no allocations.
        /// </summary>
        public static int SelectLod(float distance, int current, float[] thresholds, float hysteresis)
        {
            int n = thresholds.Length;
            int lod;
            if (current < 0 || current > n)
            {
                lod = 0;
                while (lod < n && distance >= thresholds[lod]) lod++;
                return lod;
            }
            lod = current;
            while (lod < n && distance > thresholds[lod] * (1f + hysteresis)) lod++;
            while (lod > 0 && distance < thresholds[lod - 1] * (1f - hysteresis)) lod--;
            return lod;
        }
    }
}
