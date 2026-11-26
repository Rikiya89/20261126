using System;
using System.Collections;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Terraforge.Data;
using UnityEngine.TestTools;

namespace Terraforge.Tests
{
    public class DemLoaderAsyncTests
    {
        static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        static IEnumerator WaitFor(Task task)
        {
            var sw = Stopwatch.StartNew();
            while (!task.IsCompleted)
            {
                if (sw.Elapsed > Timeout) Assert.Fail($"LoadAsync did not complete within {Timeout.TotalSeconds} s");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator T1_1_LoadAsync_DimensionsMatchMetadata()
        {
            string dir = DemLoader.DefaultDirectory;
            DatasetMetadata fileMeta = DemLoader.LoadMetadata(dir);

            Task<DemDataset> task = DemLoader.LoadAsync(dir);
            yield return WaitFor(task);
            Assert.IsTrue(task.Status == TaskStatus.RanToCompletion, $"task {task.Status}: {task.Exception}");

            using DemDataset ds = task.Result;
            Assert.AreEqual(fileMeta.width, ds.Raster.Width, "width");
            Assert.AreEqual(fileMeta.height, ds.Raster.Height, "height");
            Assert.AreEqual(fileMeta.width * fileMeta.height, ds.Raster.Heights.Length, "length");
            Assert.AreEqual(fileMeta.pixel_origin_x, ds.Raster.PixelOriginX, "origin x");
            Assert.AreEqual(fileMeta.pixel_origin_y, ds.Raster.PixelOriginY, "origin y");
            Assert.AreEqual(fileMeta.nodata_count, ds.Raster.NoDataCount, "nodata count");
            Assert.AreEqual(fileMeta.sha256, ds.Metadata.sha256, "bound metadata");
        }

        [UnityTest]
        public IEnumerator T1_1_LoadAsync_PreCancelled_IsCanceled()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Task<DemDataset> task = DemLoader.LoadAsync(DemLoader.DefaultDirectory, cts.Token);
            yield return WaitFor(task);
            Assert.IsTrue(task.IsCanceled, $"expected Canceled, got {task.Status}");
        }
    }
}
