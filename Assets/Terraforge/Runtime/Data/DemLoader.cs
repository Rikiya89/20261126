using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;

namespace Terraforge.Data
{
    /// <summary>Reads the stored dataset (PLAN.md §1). <see cref="LoadAsync"/> runs the read on a worker thread (T1.1).</summary>
    public static class DemLoader
    {
        public const string DatasetFolder = "Terraforge";
        public const string RawFile = "fuji_dem_z14.raw";
        public const string MetadataFile = "fuji_dem_z14.json";

        public static string DefaultDirectory => Path.Combine(Application.streamingAssetsPath, DatasetFolder);

        public static DatasetMetadata LoadMetadata(string directory)
        {
            string json = File.ReadAllText(Path.Combine(directory, MetadataFile));
            var meta = JsonUtility.FromJson<DatasetMetadata>(json);
            if (meta == null || meta.width <= 0 || meta.height <= 0)
                throw new InvalidDataException($"Invalid metadata in {directory}/{MetadataFile}");
            return meta;
        }

        public static DemRaster Load(string directory, Allocator allocator, out DatasetMetadata meta)
        {
            if (!BitConverter.IsLittleEndian)
                throw new PlatformNotSupportedException("Dataset is little-endian float32.");
            meta = LoadMetadata(directory);
            string rawPath = Path.Combine(directory, RawFile);
            long expected = (long)meta.width * meta.height * sizeof(float);
            var heights = new NativeArray<float>(meta.width * meta.height, allocator, NativeArrayOptions.UninitializedMemory);
            try
            {
                using var fs = new FileStream(rawPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
                if (fs.Length != expected)
                    throw new InvalidDataException($"{rawPath}: {fs.Length} bytes, expected {expected}");
                Span<byte> dst = heights.Reinterpret<byte>(sizeof(float)).AsSpan();
                int read = 0;
                while (read < dst.Length)
                {
                    int n = fs.Read(dst.Slice(read));
                    if (n <= 0) throw new EndOfStreamException(rawPath);
                    read += n;
                }
            }
            catch
            {
                heights.Dispose();
                throw;
            }
            return new DemRaster(meta.width, meta.height, meta.pixel_origin_x, meta.pixel_origin_y,
                                 heights, meta.nodata_value, allocator);
        }

        /// <summary>
        /// Loads metadata and raster on a thread-pool thread. Resolve <paramref name="directory"/> on the main thread
        /// (e.g. <see cref="DefaultDirectory"/>) before calling. The caller owns and must dispose the result.
        /// Never resumes on the Unity synchronization context, so blocking on the task cannot deadlock.
        /// </summary>
        public static Task<DemDataset> LoadAsync(string directory, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("directory is required", nameof(directory));
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                DemRaster raster = Load(directory, Allocator.Persistent, out DatasetMetadata meta);
                try
                {
                    ct.ThrowIfCancellationRequested();
                    return new DemDataset(raster, meta);
                }
                catch
                {
                    raster.Dispose();
                    throw;
                }
            }, ct);
        }
    }
}
