using System;
using System.Collections;
using System.IO;
using Terraforge.App;
using Terraforge.Geo;
using Terraforge.Interaction;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UIElements;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.Editor
{
    /// <summary>
    /// T1.14: batchmode (with graphics) → Play mode → renders every render mode at 1920×1080 and 2560×1440 to
    /// Docs/screenshots/&lt;mode&gt;_&lt;w&gt;x&lt;h&gt;.png. Camera and UI Toolkit panel render to separate RTs and are
    /// composited (premultiplied UI over scene). Run: Tools/capture.sh
    /// </summary>
    [InitializeOnLoad]
    public static class CaptureTool
    {
        const string KeyOut = "TF_CAPTURE_OUT";
        const string KeyStart = "TF_CAPTURE_START";
        const double TimeoutSeconds = 400;
        static double _lastBeat;

        static CaptureTool()
        {
            if (string.IsNullOrEmpty(SessionState.GetString(KeyOut, ""))) return;
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Watchdog;
        }

        public static void CaptureFromCommandLine()
        {
            string outDir = Path.GetFullPath("Docs/screenshots");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(KeyOut, outDir);
            SessionState.SetString(KeyStart, DateTime.UtcNow.Ticks.ToString());
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Watchdog;
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayMode(PlayModeStateChange s)
        {
            Debug.Log($"TERRAFORGE capture: play mode state {s}");
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            try
            {
                var go = new GameObject("TF_CaptureDriver");
                go.AddComponent<CaptureDriver>().OutDir = SessionState.GetString(KeyOut, "Docs/screenshots");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Finish(1);
            }
        }

        static void Watchdog()
        {
            if (EditorApplication.timeSinceStartup - _lastBeat > 10)
            {
                _lastBeat = EditorApplication.timeSinceStartup;
                Debug.Log($"TERRAFORGE capture: heartbeat playing={EditorApplication.isPlaying} paused={EditorApplication.isPaused} frame={Time.frameCount} driver={(UnityEngine.Object.FindFirstObjectByType<CaptureDriver>() != null)}");
            }
            if (CaptureDriver.Finished)
            {
                Finish(CaptureDriver.ExitCode);
                return;
            }
            if (long.TryParse(SessionState.GetString(KeyStart, "0"), out long t0) &&
                (DateTime.UtcNow - new DateTime(t0, DateTimeKind.Utc)).TotalSeconds > TimeoutSeconds)
            {
                Debug.LogError("TERRAFORGE capture: timeout");
                Finish(1);
            }
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Watchdog;
            SessionState.EraseString(KeyOut);
            SessionState.EraseString(KeyStart);
            Debug.Log($"TERRAFORGE capture: exit {code}");
            EditorApplication.Exit(code);
        }
    }
}
