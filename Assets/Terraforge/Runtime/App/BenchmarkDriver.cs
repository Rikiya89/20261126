using System;
using System.Globalization;
using System.IO;
using System.Text;
using Terraforge.Geo;
using Terraforge.Interaction;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.App
{
    /// <summary>
    /// T2.2 benchmark: active only with <c>-terraforgeBenchmark</c>. After the app is ready it runs a 20 s scripted orbit
    /// (yaw 360°, pitch 25–55°, distance 12–35 km so every LOD band is crossed) through every render mode, with a selection
    /// and a profile set, vSync off and no frame cap. Writes avg / p95 / p99 frame ms, GC allocations per frame and peak
    /// memory to <c>-benchOut &lt;path&gt;</c> (default Logs/bench.json next to the player) and quits.
    /// </summary>
    public sealed class BenchmarkDriver : MonoBehaviour
    {
        public const string Flag = "-terraforgeBenchmark";
        public const float DurationSeconds = 20f;
        public const float WarmupSeconds = 2f;
        const int MaxFrames = 1 << 16;

        static readonly GeoPoint Summit = new GeoPoint(35.3606, 138.7275);
        static readonly GeoPoint ProfileA = new GeoPoint(35.352, 138.655);
        static readonly GeoPoint ProfileB = new GeoPoint(35.415, 138.865);

        readonly float[] _frameMs = new float[MaxFrames];
        readonly long[] _gcBytes = new long[MaxFrames];
        readonly int[] _gcCount = new int[MaxFrames];
        int _n;
        long _peakUsed, _peakReserved, _peakSystem;
        string _outPath;
        bool _allLayers;
        TerraforgeApp _app;
        float _t0 = -1f, _warmupStart = -1f;
        ProfilerRecorder _gcAlloc, _gcAllocCount, _usedMem, _reservedMem, _systemMem;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, Flag) < 0) return;
            var go = new GameObject("TF_BenchmarkDriver");
            DontDestroyOnLoad(go);
            var d = go.AddComponent<BenchmarkDriver>();
            int i = Array.IndexOf(args, "-benchOut");
            d._outPath = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Logs", "bench.json");
            d._allLayers = Array.IndexOf(args, "-benchAllLayers") >= 0;
        }

        void Start()
        {
            // An unfocused player pauses unless this is set (the benchmark is launched from a shell, usually in the background).
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            _app = FindFirstObjectByType<TerraforgeApp>();
            _gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _gcAllocCount = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
            _usedMem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            _reservedMem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Reserved Memory");
            _systemMem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            Debug.Log($"TERRAFORGE bench: driver started, out={_outPath}");
        }

        void OnDestroy()
        {
            _gcAlloc.Dispose(); _gcAllocCount.Dispose(); _usedMem.Dispose(); _reservedMem.Dispose(); _systemMem.Dispose();
        }

        void Update()
        {
            if (_app == null) { Finish("no TerraforgeApp in scene", 2); return; }
            if (_app.State.Status == LoadStatus.Failed) { Finish("load failed: " + _app.State.StatusDetail, 3); return; }
            if (!_app.IsReady) return;

            float now = Time.realtimeSinceStartup;
            if (_warmupStart < 0f)
            {
                AppState st = _app.State;
                double3 s = _app.Frame.ToLocal(Summit);
                st.Select(_app.Picker.Probe(s.x, s.z));
                st.AddProfilePoint(ProfileA);
                st.AddProfilePoint(ProfileB);
                _app.CameraRig.InputEnabled = false;
                if (_allLayers)
                {
                    st.SetSuitabilityVisible(true);
                    st.SetGeologyVisible(true);
                    st.SetInfrastructureVisible(true);
                    st.SetResourceVisible(true);
                }
                _warmupStart = now;
            }
            if (now - _warmupStart < WarmupSeconds) { Drive(0f); return; }

            if (_t0 < 0f) _t0 = now;
            float t = now - _t0;
            // Record the frame that just finished (exclude the first measured frame: it spans the warm-up boundary).
            if (_n < MaxFrames && t > 0f)
            {
                _frameMs[_n] = Time.unscaledDeltaTime * 1000f;
                _gcBytes[_n] = _gcAlloc.Valid ? _gcAlloc.LastValue : -1;
                _gcCount[_n] = _gcAllocCount.Valid ? (int)_gcAllocCount.LastValue : -1;
                _n++;
            }
            if (_usedMem.Valid) _peakUsed = Math.Max(_peakUsed, _usedMem.LastValue);
            if (_reservedMem.Valid) _peakReserved = Math.Max(_peakReserved, _reservedMem.LastValue);
            if (_systemMem.Valid) _peakSystem = Math.Max(_peakSystem, _systemMem.LastValue);

            if (t >= DurationSeconds) { Finish(null, 0); return; }
            Drive(t / DurationSeconds);
        }

        void Drive(float u)
        {
            CameraRig rig = _app.CameraRig;
            float yaw = rig != null ? 360f * u : 0f;
            float pitch = 40f + 15f * Mathf.Sin(u * Mathf.PI * 4f);
            float dist = Mathf.Lerp(12000f, 35000f, 0.5f + 0.5f * Mathf.Cos(u * Mathf.PI * 2f));
            rig?.SetTargetPose(rig.HomeFocus, yaw, pitch, dist);
            int mode = Mathf.Min(Rendering.RenderModes.Count - 1, (int)(u * Rendering.RenderModes.Count));
            _app.State.SetMode((TfRenderMode)mode);
        }

        bool _done;

        void Finish(string error, int code)
        {
            if (_done) return;
            _done = true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_outPath)));
                File.WriteAllText(_outPath, BuildJson(error));
                Debug.Log($"TERRAFORGE bench: wrote {_outPath}");
            }
            catch (Exception e) { Debug.LogException(e); code = 4; }
            Application.Quit(code);
        }

        string BuildJson(string error)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(2048);
            sb.Append("{\n");
            void Kv(string k, string v, bool last = false) => sb.Append("  \"").Append(k).Append("\": ").Append(v).Append(last ? "\n" : ",\n");
            string Q(string v) => "\"" + (v ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            string F(double v) => double.IsNaN(v) ? "null" : v.ToString("0.###", inv);

            Kv("status", Q(error == null ? "OK" : "ERROR"));
            if (error != null) Kv("error", Q(error));
            Kv("build", Q(Debug.isDebugBuild ? "development" : "release"));
            Kv("unity", Q(Application.unityVersion));
            Kv("platform", Q(Application.platform.ToString()));
            Kv("device", Q(SystemInfo.deviceModel));
            Kv("cpu", Q(SystemInfo.processorType));
            Kv("gpu", Q(SystemInfo.graphicsDeviceName));
            Kv("graphics_api", Q(SystemInfo.graphicsDeviceType.ToString()));
            Kv("screen", Q($"{Screen.width}x{Screen.height}"));
            Kv("vsync_count", QualitySettings.vSyncCount.ToString(inv));
            Kv("target_frame_rate", Application.targetFrameRate.ToString(inv));
            Kv("run_in_background", Application.runInBackground ? "true" : "false");
            Kv("scenario", Q($"{DurationSeconds:0}s orbit, yaw 360, pitch 25-55, distance 12-35 km, all {Rendering.RenderModes.Count} render modes, selection + profile set, {WarmupSeconds:0}s warm-up excluded"));
            Kv("phase3_layers", _allLayers ? "\"suitability+geology+infrastructure+resource ON\"" : "\"off (defaults)\"");
            Kv("frames", _n.ToString(inv));

            if (_n > 0)
            {
                var sorted = new float[_n];
                Array.Copy(_frameMs, sorted, _n);
                Array.Sort(sorted);
                double sum = 0; for (int i = 0; i < _n; i++) sum += _frameMs[i];
                long gcSum = 0; int gcFrames = 0, gcValid = 0; long gcMax = 0; long countSum = 0;
                for (int i = 0; i < _n; i++)
                {
                    if (_gcBytes[i] < 0) continue;
                    gcValid++;
                    gcSum += _gcBytes[i];
                    gcMax = Math.Max(gcMax, _gcBytes[i]);
                    if (_gcBytes[i] > 0) gcFrames++;
                    if (_gcCount[i] > 0) countSum += _gcCount[i];
                }
                Kv("frame_ms_avg", F(sum / _n));
                Kv("frame_ms_p50", F(Percentile(sorted, 0.50)));
                Kv("frame_ms_p95", F(Percentile(sorted, 0.95)));
                Kv("frame_ms_p99", F(Percentile(sorted, 0.99)));
                Kv("frame_ms_max", F(sorted[_n - 1]));
                Kv("fps_avg", F(1000.0 * _n / sum));
                if (gcValid > 0)
                {
                    Kv("gc_alloc_bytes_per_frame_avg", F((double)gcSum / gcValid));
                    Kv("gc_alloc_bytes_per_frame_max", gcMax.ToString(inv));
                    Kv("gc_alloc_count_per_frame_avg", F((double)countSum / gcValid));
                    Kv("frames_with_gc_alloc", gcFrames.ToString(inv));
                }
                else Kv("gc_alloc_bytes_per_frame_avg", Q("UNMEASURED (recorder unavailable)"));
            }
            Kv("peak_total_used_memory_mb", _peakUsed > 0 ? F(_peakUsed / 1048576.0) : Q("UNMEASURED"));
            Kv("peak_total_reserved_memory_mb", _peakReserved > 0 ? F(_peakReserved / 1048576.0) : Q("UNMEASURED"));
            Kv("peak_system_used_memory_mb", _peakSystem > 0 ? F(_peakSystem / 1048576.0) : Q("UNMEASURED"), last: true);
            sb.Append("}\n");
            return sb.ToString();
        }

        /// <summary>Nearest-rank percentile on an ascending array.</summary>
        static double Percentile(float[] sorted, double p)
        {
            int rank = (int)Math.Ceiling(p * sorted.Length);
            return sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)];
        }
    }
}
