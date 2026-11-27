using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Terraforge.Interaction;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UIElements;

namespace Terraforge.App
{
    /// <summary>
    /// T5.2 reel recorder (PLAN.md §11.4), added by CaptureTool.ReelFromCommandLine. Steps <see cref="ReelTimeline"/> one frame at a
    /// time and writes 300 composited 1920×1080 PNGs. The pose is snapped every frame so rig damping and frame timing never affect the image.
    /// Reports through <see cref="CaptureDriver.Finished"/> / <see cref="CaptureDriver.ExitCode"/>.
    /// </summary>
    public sealed class ReelDriver : MonoBehaviour
    {
        public string OutDir;
        const int W = 1920, H = 1080;

        static void Done(int code)
        {
            CaptureDriver.ExitCode = code;
            CaptureDriver.Finished = true;
        }

        IEnumerator Start()
        {
            CaptureDriver.Finished = false;
            CaptureDriver.ExitCode = 1;
            using IEnumerator<object> recording = Record();
            try
            {
                while (recording.MoveNext()) yield return recording.Current;
            }
            finally
            {
                if (!CaptureDriver.Finished) Done(1);
            }
        }

        IEnumerator<object> Record()
        {
            Debug.Log("TERRAFORGE reel: driver started");
            TerraforgeApp app = FindFirstObjectByType<TerraforgeApp>();
            float t0 = Time.realtimeSinceStartup, beat = 0f;
            while (app != null && !app.IsReady && app.State.Status != LoadStatus.Failed && Time.realtimeSinceStartup - t0 < 150f)
            {
                if (Time.realtimeSinceStartup - beat > 5f)
                {
                    beat = Time.realtimeSinceStartup;
                    Debug.Log($"TERRAFORGE reel: waiting, status={app.State.Status} detail={app.State.StatusDetail}");
                }
                yield return null;
            }
            if (app == null || !app.IsReady)
            {
                Debug.LogError($"TERRAFORGE reel: app not ready ({app?.State.Status})");
                yield break;
            }

            AppState st = app.State;
            CameraRig rig = app.CameraRig;
            app.PointerHoverEnabled = false;
            rig.InputEnabled = false;
            double3 s = app.Frame.ToLocal(CaptureDriver.Summit);
            st.Select(app.Picker.Probe(s.x, s.z));
            st.AddProfilePoint(CaptureDriver.ProfileA);
            st.AddProfilePoint(CaptureDriver.ProfileB);
            st.SetProfileCursor(ReelTimeline.Cursor(0f));
            app.EffectsFrozen = true;
            app.ScanPhase = app.PulsePhase = 1f;
            float tl = Time.realtimeSinceStartup;
            while (app.ContourJobsPending && Time.realtimeSinceStartup - tl < 30f) yield return null;
            if (app.ContourJobsPending)
            {
                Debug.LogError("TERRAFORGE reel: contour jobs did not finish within 30 seconds");
                yield break;
            }
            for (int i = 0; i < 30; i++) yield return null;

            rig.ResetView();
            rig.SnapToTarget();
            float yaw0 = rig.Yaw, pitch0 = rig.Pitch, dist0 = rig.Distance;
            double3 pA = app.Frame.ToLocal(CaptureDriver.ProfileA);
            double3 pB = app.Frame.ToLocal(CaptureDriver.ProfileB);
            Debug.Log($"TERRAFORGE reel: home pose yaw={yaw0} pitch={pitch0} dist={dist0}");

            Camera cam = rig.Camera;
            PanelSettings ps = app.Ui.panelSettings;
            RenderTexture oldCameraTarget = cam.targetTexture;
            RenderTexture oldPanelTarget = ps.targetTexture;
            bool oldClear = ps.clearColor;
            Color oldClearValue = ps.colorClearValue;
            var camRt = new RenderTexture(W, H, 24, GraphicsFormat.R8G8B8A8_SRGB) { antiAliasing = 4, name = "TF_ReelCam" };
            var uiRt = new RenderTexture(W, H, 24, GraphicsFormat.R8G8B8A8_SRGB) { name = "TF_ReelUi" };
            int written = 0;
            try
            {
                cam.targetTexture = camRt;
                ps.targetTexture = uiRt;
                ps.clearColor = true;
                ps.colorClearValue = Color.clear;

                foreach (Rendering.RenderMode m in ReelTimeline.Modes)
                {
                    st.SetMode(m);
                    for (int i = 0; i < 8; i++) yield return null;
                }

                int lastSeg = -1;
                for (int f = 0; f < ReelTimeline.Frames; f++)
                {
                    int seg = ReelTimeline.Segment(f);
                    if (seg != lastSeg)
                    {
                        lastSeg = seg;
                        st.SetMode(ReelTimeline.Modes[seg]);
                        float ts = Time.realtimeSinceStartup;
                        int frames = 0;
                        while (frames < 8 || Time.realtimeSinceStartup - ts < 0.25f) { frames++; yield return null; }
                    }

                    float u = ReelTimeline.U(f);
                    ReelTimeline.Pose(u, yaw0, pitch0, dist0, out float yaw, out float pitch, out float dist);
                    rig.SetTargetPose(rig.HomeFocus, yaw, pitch, dist);
                    rig.SnapToTarget();

                    float c = ReelTimeline.Cursor(u);
                    st.SetProfileCursor(c);
                    double3 p = math.lerp(pA, pB, (double)c);
                    st.SetHover(true, app.Picker.Probe(p.x, p.z));

                    yield return null;
                    yield return null;
                    rig.SnapToTarget();
                    WriteFrame(cam, camRt, uiRt, f);
                    written++;
                    if (f % 30 == 0) Debug.Log($"TERRAFORGE reel: frame {f}/{ReelTimeline.Frames}");
                }
            }
            finally
            {
                cam.targetTexture = oldCameraTarget;
                ps.targetTexture = oldPanelTarget;
                ps.clearColor = oldClear;
                ps.colorClearValue = oldClearValue;
                camRt.Release();
                uiRt.Release();
                Destroy(camRt);
                Destroy(uiRt);
            }
            Debug.Log($"TERRAFORGE reel: wrote {written} frames to {OutDir}");
            Done(written == ReelTimeline.Frames ? 0 : 1);
        }

        void WriteFrame(Camera cam, RenderTexture camRt, RenderTexture uiRt, int frame)
        {
            string path = Path.Combine(OutDir, $"game_{frame:D4}.png");
            Texture2D img = null;
            try
            {
                cam.Render();
                img = CaptureDriver.Composite(camRt, uiRt);
                File.WriteAllBytes(path, img.EncodeToPNG());
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"TERRAFORGE reel: failed to capture frame {frame} to '{path}'", e);
            }
            finally
            {
                if (img != null) Destroy(img);
            }
        }
    }
}
