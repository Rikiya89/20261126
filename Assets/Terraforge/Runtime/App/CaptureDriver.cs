using System;
using System.Collections;
using System.IO;
using Terraforge.Geo;
using Terraforge.Interaction;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UIElements;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.App
{
    /// <summary>Play-mode capture driver (T1.14), added by the editor CaptureTool. Runtime assembly because Unity cannot attach editor scripts.
    /// Play-mode driver: waits for the app, sets a fixed showcase state, captures each mode/size.</summary>
    public sealed class CaptureDriver : MonoBehaviour
    {
        public static bool Finished;
        public static int ExitCode = 1;
        public string OutDir;
        public static readonly Vector2Int[] Sizes = { new Vector2Int(1920, 1080), new Vector2Int(2560, 1440) };

        /// <summary>Phase-3 shots rendered after the six modes at every size: name, setup (may wait), teardown.</summary>
        sealed class Extra
        {
            public string Name;
            public Func<TerraforgeApp, IEnumerator> Setup;
            public Action<TerraforgeApp> Teardown;
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static readonly Extra[] Extras =
        {
            new Extra
            {
                Name = "suitability",
                Setup = SetupSuitability,
                Teardown = a => a.State.SetSuitabilityVisible(false),
            },
            new Extra
            {
                Name = "resource",
                Setup = a => { a.State.SetMode(TfRenderMode.Solid); a.State.SetResourceVisible(true); return Frames(4); },
                Teardown = a => a.State.SetResourceVisible(false),
            },
            new Extra
            {
                Name = "geology",
                Setup = a => { a.State.SetMode(TfRenderMode.Solid); a.State.SetGeologyVisible(true); return Frames(4); },
                Teardown = a => a.State.SetGeologyVisible(false),
            },
            new Extra
            {
                Name = "infrastructure",
                Setup = a => { a.State.SetMode(TfRenderMode.Solid); a.State.SetInfrastructureVisible(true); return Frames(4); },
                Teardown = a => a.State.SetInfrastructureVisible(false),
            },
            new Extra
            {
                Name = "scan",
                Setup = a => { a.State.SetMode(TfRenderMode.Solid); a.ScanPhase = 0.55f; return Frames(4); },
                Teardown = a => a.ScanPhase = 1f,
            },
            new Extra
            {
                Name = "presentation",
                Setup = SetupPresentation,
                Teardown = a => { a.State.SetPresentation(false); a.PresentationFrozen = false; a.CameraRig.ResetView(); a.CameraRig.SnapToTarget(); },
            },
            new Extra
            {
                Name = "contourpulse",
                Setup = SetupPulse,
                Teardown = a => { a.PulsePhase = 1f; double3 s = a.Frame.ToLocal(Summit); a.State.Select(a.Picker.Probe(s.x, s.z)); },
            },
        };

        public static string[] ExtraNames { get { var n = new string[Extras.Length]; for (int i = 0; i < n.Length; i++) n[i] = Extras[i].Name; return n; } }

        // A flank point (~2400 m) whose iso-line is long enough to see the pulse; the summit's 3771 m line is a tiny loop.
        static readonly GeoPoint PulsePoint = new GeoPoint(35.3606, 138.7000);

        static IEnumerator SetupPulse(TerraforgeApp a)
        {
            a.State.SetMode(TfRenderMode.Solid);
            double3 p = a.Frame.ToLocal(PulsePoint);
            a.State.Select(a.Picker.Probe(p.x, p.z));
            float t0 = Time.realtimeSinceStartup;
            yield return null;
            while (a.SelectedContourPending && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            a.PulsePhase = 0.5f;
        }

        static IEnumerator SetupPresentation(TerraforgeApp a)
        {
            a.State.SetMode(TfRenderMode.Solid);
            a.PresentationFrozen = true;
            a.State.SetPresentation(true);
            yield return null;
            a.CameraRig.SnapToTarget();
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 0.6f) yield return null; // 180 ms USS panel transitions
        }

        static IEnumerator SetupSuitability(TerraforgeApp a)
        {
            a.State.SetMode(TfRenderMode.Solid);
            a.State.SetSuitabilityVisible(true);
            float t0 = Time.realtimeSinceStartup;
            while (!a.SuitabilityReady && Time.realtimeSinceStartup - t0 < 20f) yield return null;
        }

        // Showcase state: select the summit; profile from the western flank across the summit to Lake Yamanaka.
        static readonly GeoPoint Summit = new GeoPoint(35.3606, 138.7275);
        static readonly GeoPoint ProfileA = new GeoPoint(35.352, 138.655);
        static readonly GeoPoint ProfileB = new GeoPoint(35.415, 138.865);

        IEnumerator Start()
        {
            Finished = false;
            Debug.Log("TERRAFORGE capture: driver started");
            int written = 0;
            TerraforgeApp app = FindFirstObjectByType<TerraforgeApp>();
            float t0 = Time.realtimeSinceStartup;
            float beat = 0f;
            while (app != null && !app.IsReady && app.State.Status != LoadStatus.Failed && Time.realtimeSinceStartup - t0 < 150f)
            {
                if (Time.realtimeSinceStartup - beat > 5f)
                {
                    beat = Time.realtimeSinceStartup;
                    Debug.Log($"TERRAFORGE capture: waiting, status={app.State.Status} detail={app.State.StatusDetail} enabled={app.isActiveAndEnabled}");
                }
                yield return null;
            }
            if (app == null || !app.IsReady)
            {
                Debug.LogError($"TERRAFORGE capture: app not ready ({app?.State.Status})");
                Done(1);
                yield break;
            }

            AppState st = app.State;
            app.PointerHoverEnabled = false; // the driver owns hover + profile cursor; batchmode pointer is (0,0)
            double3 s = app.Frame.ToLocal(Summit);
            st.Select(app.Picker.Probe(s.x, s.z));
            st.AddProfilePoint(ProfileA);
            st.AddProfilePoint(ProfileB);
            st.SetProfileCursor(0.42f);
            st.SetHover(true, app.Picker.Probe(s.x, s.z));
            // Mode shots show effects at rest; extras set explicit phases.
            app.EffectsFrozen = true;
            app.ScanPhase = app.PulsePhase = 1f;
            float tl = Time.realtimeSinceStartup;
            while (!ContourJobsIdle(app) && Time.realtimeSinceStartup - tl < 30f) yield return null;
            for (int i = 0; i < 30; i++) yield return null;

            // Probe: the UI must not swallow viewport input, and panels must be pickable.
            VisualElement uiRoot = app.Ui.rootVisualElement;
            IPanel panel = uiRoot.panel;
            VisualElement vpPick = panel.Pick(uiRoot.Q("tf-viewport").worldBound.center);
            VisualElement leftPick = panel.Pick(uiRoot.Q("tf-left").worldBound.center);
            bool pickOk = vpPick == null && leftPick != null;
            Debug.Log($"TERRAFORGE capture: pick probe viewport={(vpPick == null ? "null" : vpPick.name + "/" + vpPick.GetType().Name)} left={(leftPick == null ? "null" : leftPick.name + "/" + leftPick.GetType().Name)} ok={pickOk}");

            Camera cam = app.CameraRig.Camera;
            PanelSettings ps = app.Ui.panelSettings;
            RenderTexture oldPanelTarget = ps.targetTexture;
            bool oldClear = ps.clearColor;
            Color oldClearValue = ps.colorClearValue;
            try
            {
                foreach (Vector2Int size in Sizes)
                {
                    var camRt = new RenderTexture(size.x, size.y, 24, GraphicsFormat.R8G8B8A8_SRGB) { antiAliasing = 4, name = "TF_CaptureCam" };
                    var uiRt = new RenderTexture(size.x, size.y, 24, GraphicsFormat.R8G8B8A8_SRGB) { name = "TF_CaptureUi" };
                    cam.targetTexture = camRt;
                    ps.targetTexture = uiRt;
                    ps.clearColor = true;
                    ps.colorClearValue = Color.clear;
                    for (int m = 0; m < Rendering.RenderModes.Count; m++)
                    {
                        st.SetMode((TfRenderMode)m);
                        // WaitForEndOfFrame never resumes in batchmode (no game view), so step frames and render explicitly.
                        for (int f = 0; f < 8; f++) yield return null;
                        cam.Render();
                        string path = Path.Combine(OutDir, $"{Rendering.RenderModes.Labels[m].ToLowerInvariant()}_{size.x}x{size.y}.png");
                        File.WriteAllBytes(path, Composite(camRt, uiRt).EncodeToPNG());
                        Debug.Log($"TERRAFORGE capture: wrote {path}");
                        written++;
                    }
                    foreach (Extra x in Extras)
                    {
                        IEnumerator setup = x.Setup(app);
                        while (setup.MoveNext()) yield return setup.Current;
                        for (int f = 0; f < 8; f++) yield return null;
                        cam.Render();
                        string xp = Path.Combine(OutDir, $"{x.Name}_{size.x}x{size.y}.png");
                        File.WriteAllBytes(xp, Composite(camRt, uiRt).EncodeToPNG());
                        Debug.Log($"TERRAFORGE capture: wrote {xp}");
                        written++;
                        x.Teardown(app);
                    }
                    if (size.x == 1920)
                    {
                        VisualElement modal = uiRoot.Q("tf-attribution");
                        modal.RemoveFromClassList("tf-hidden");
                        for (int f = 0; f < 8; f++) yield return null;
                        cam.Render();
                        string ap = Path.Combine(OutDir, $"attribution_{size.x}x{size.y}.png");
                        File.WriteAllBytes(ap, Composite(camRt, uiRt).EncodeToPNG());
                        Debug.Log($"TERRAFORGE capture: wrote {ap}");
                        modal.AddToClassList("tf-hidden");
                    }
                    cam.targetTexture = null;
                    ps.targetTexture = oldPanelTarget;
                    camRt.Release();
                    uiRt.Release();
                    Destroy(camRt);
                    Destroy(uiRt);
                }
            }
            finally
            {
                cam.targetTexture = null;
                ps.targetTexture = oldPanelTarget;
                ps.clearColor = oldClear;
                ps.colorClearValue = oldClearValue;
            }
            Done(pickOk && written == Sizes.Length * (Rendering.RenderModes.Count + Extras.Length) ? 0 : 1);
        }

        static bool ContourJobsIdle(TerraforgeApp app) => app.ContourLabels.Count > 0;

        static Texture2D Composite(RenderTexture scene, RenderTexture ui)
        {
            Texture2D a = Read(scene), b = Read(ui);
            Color32[] pa = a.GetPixels32(), pb = b.GetPixels32();
            for (int i = 0; i < pa.Length; i++)
            {
                int ia = 255 - pb[i].a;
                pa[i].r = (byte)Mathf.Min(255, pb[i].r + pa[i].r * ia / 255);
                pa[i].g = (byte)Mathf.Min(255, pb[i].g + pa[i].g * ia / 255);
                pa[i].b = (byte)Mathf.Min(255, pb[i].b + pa[i].b * ia / 255);
                pa[i].a = 255;
            }
            a.SetPixels32(pa);
            a.Apply(false);
            Destroy(b);
            return a;
        }

        static Texture2D Read(RenderTexture rt)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            t.Apply(false);
            RenderTexture.active = prev;
            return t;
        }

        static void Done(int code)
        {
            ExitCode = code;
            Finished = true;
        }
    }
}
