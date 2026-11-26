using System;
using System.IO;

namespace Terraforge.Data
{
    /// <summary>A loaded raster bound to its metadata. The constructor enforces that the two agree.</summary>
    public sealed class DemDataset : IDisposable
    {
        public readonly DemRaster Raster;
        public readonly DatasetMetadata Metadata;

        public DemDataset(DemRaster raster, DatasetMetadata metadata)
        {
            Raster = raster ?? throw new ArgumentNullException(nameof(raster));
            Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            Validate(raster, metadata);
        }

        public static void Validate(DemRaster raster, DatasetMetadata meta)
        {
            if (raster.Width != meta.width || raster.Height != meta.height)
                throw new InvalidDataException($"raster {raster.Width}x{raster.Height} != metadata {meta.width}x{meta.height}");
            if (raster.Heights.Length != meta.width * meta.height)
                throw new InvalidDataException($"raster length {raster.Heights.Length} != {meta.width}*{meta.height}");
            if (raster.PixelOriginX != meta.pixel_origin_x || raster.PixelOriginY != meta.pixel_origin_y)
                throw new InvalidDataException(
                    $"raster origin ({raster.PixelOriginX},{raster.PixelOriginY}) != metadata ({meta.pixel_origin_x},{meta.pixel_origin_y})");
            if (raster.NoDataCount != meta.nodata_count)
                throw new InvalidDataException($"raster NoData count {raster.NoDataCount} != metadata {meta.nodata_count}");
        }

        public void Dispose() => Raster.Dispose();
    }
}
