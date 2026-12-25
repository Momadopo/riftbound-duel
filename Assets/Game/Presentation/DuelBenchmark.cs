using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Riftbound
{
    /// <summary>
    /// Command-line performance capture: "Riftbound Duel.exe -benchmark [-graphics 0|1|2] [-uncapped] [-benchmarkOut path]".
    /// Starts a duel against the computer, records frame times for 10 s of fighting, writes a report and quits.
    /// </summary>
    internal sealed class DuelBenchmark : MonoBehaviour
    {
        private const float Duration = 10f;
        private readonly List<float> frames = new List<float>(4096);
        private LanDuelSession session;
        private string output;
        private float started = -1f;
        private int gcStart;
        private double cpuTotal, gpuTotal;
        private int timed;
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private string[] arguments;

        public static bool Requested(out string[] args)
        {
            args = System.Environment.GetCommandLineArgs();
            return System.Array.IndexOf(args, "-benchmark") >= 0;
        }

        public void Begin(LanDuelSession duel, string[] args)
        {
            session = duel;
            output = Argument(args, "-benchmarkOut") ?? Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "benchmark.txt");
            if (int.TryParse(Argument(args, "-graphics"), out int tier))
                DuelSettings.UseGraphicsForSession(tier);
            if (System.Array.IndexOf(args, "-uncapped") >= 0)
                Application.targetFrameRate = -1;
            arguments = args;
            session.PlayComputer();
            session.Begin();
        }

        /// <summary>Isolation switches: -off name,name (deactivate objects), -nopost, -noshadow, -nomsaa, -scale f.</summary>
        private void ApplyIsolation()
        {
            string off = Argument(arguments, "-off");
            if (off != null)
                foreach (var name in off.Split(','))
                    foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                        if (t.name == name) t.gameObject.SetActive(false);
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (System.Array.IndexOf(arguments, "-nopost") >= 0)
                foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                    UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = false;
            if (pipeline == null) return;
            if (System.Array.IndexOf(arguments, "-noshadow") >= 0) pipeline.shadowDistance = 0f;
            if (System.Array.IndexOf(arguments, "-nomsaa") >= 0) pipeline.msaaSampleCount = 1;
            if (float.TryParse(Argument(arguments, "-scale"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float scale))
                pipeline.renderScale = scale;
        }

        private void Update()
        {
            if (session == null)
                return;
            var phase = session.Snapshot.Phase;
            if (phase != DuelPhase.Fighting && started < 0f)
                return;
            if (started < 0f)
            {
                started = Time.unscaledTime;
                gcStart = System.GC.CollectionCount(0);
                ApplyIsolation();
                return;
            }
            if (Time.unscaledTime - started < 1f)
                return;                                                     // settle after isolation changes
            frames.Add(Time.unscaledDeltaTime * 1000f);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) == 1)
            {
                cpuTotal += timing[0].cpuMainThreadFrameTime;
                gpuTotal += timing[0].gpuFrameTime;
                timed++;
            }
            if (Time.unscaledTime - started >= Duration || phase == DuelPhase.Results)
                Finish();
        }

        private void Finish()
        {
            var sorted = new List<float>(frames);
            sorted.Sort();
            float total = 0f;
            foreach (float f in frames) total += f;
            float average = total / Mathf.Max(1, frames.Count);
            float p99 = sorted[Mathf.Clamp((int)(sorted.Count * 0.99f), 0, sorted.Count - 1)];
            float worst = sorted[sorted.Count - 1];
            int hitches = 0;
            foreach (float f in frames) if (f > 25f) hitches++;
            var report = new StringBuilder()
                .AppendLine($"== {string.Join(" ", arguments, 1, arguments.Length - 1)}")
                .AppendLine($"cpu main {cpuTotal / Mathf.Max(1, timed):F2} ms gpu {gpuTotal / Mathf.Max(1, timed):F2} ms ({timed} timed)")
                .AppendLine($"final render scale {DuelSettings.RenderScale:F2}")
                .AppendLine($"graphics {DuelSettings.GraphicsName} cap {Application.targetFrameRate} res {Screen.width}x{Screen.height} gpu {SystemInfo.graphicsDeviceName}")
                .AppendLine($"frames {frames.Count} avg {average:F2} ms ({1000f / average:F1} fps) p99 {p99:F2} ms worst {worst:F2} ms hitches>25ms {hitches}")
                .AppendLine($"gc0 collections {System.GC.CollectionCount(0) - gcStart}");
            File.AppendAllText(output, report.ToString());
            Application.Quit();
        }

        private static string Argument(string[] args, string name)
        {
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
