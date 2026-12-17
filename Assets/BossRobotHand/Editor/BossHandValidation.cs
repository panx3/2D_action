using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace BossRobotHand
{
    [InitializeOnLoad]
    public static class BossHandValidation
    {
        private const string Enabled = "BossHandValidation.Running";
        private const string OutputDir = "BossHandValidation.Output";
        private static readonly List<string> report = new List<string>();
        private static readonly int[] sizes = {64, 128, 256, 512, 1024};
        private static int step, sizeIndex, frames, errors, priorOutputCount;
        private static int lastFrame = -1;
        private static double elapsed;
        private static long bytes;
        private static ProfilerRecorder gc;
        private static BossHandTestPanel panel;
        private static BossHandView scratch;
        private static string Output => SessionState.GetString(OutputDir, "");

        static BossHandValidation()
        {
            if (!SessionState.GetBool(Enabled, false)) return;
            EditorApplication.playModeStateChanged += OnPlay;
        }

        [MenuItem("Tools/Boss Robot Hand/Verify in Play Mode")]
        public static void RunInteractive()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Begin(Path.Combine(Path.GetTempPath(), "BossHandUnityVerification"));
        }

        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-bossHandReport");
            if (flag < 0 || flag + 1 == args.Length) throw new ArgumentException("Supply -bossHandReport");
            Begin(args[flag + 1]);
        }

        private static void Begin(string output)
        {
            step = sizeIndex = frames = errors = 0;
            lastFrame = -1;
            report.Clear();
            SessionState.SetString(OutputDir, output);
            Directory.CreateDirectory(Output);
            SessionState.SetBool(Enabled, true);
            EditorApplication.playModeStateChanged -= OnPlay;
            EditorApplication.playModeStateChanged += OnPlay;
            EditorSceneManager.OpenScene(BossHandSetup.ScenePath);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += RecordLog;
            EditorApplication.update += Tick;
        }

        private static void RecordLog(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++;
            report.Add(type + ": " + message);
        }

        private static void Tick()
        {
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                switch (step)
                {
                    case 0:
                        panel = Object.FindAnyObjectByType<BossHandTestPanel>();
                        if (!panel || Views().Length == 0) return;
                        Inspect();
                        step++;
                        break;
                    case 1:
                        CaptureAll();
                        gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                        PrepareBenchmark();
                        step++;
                        break;
                    case 2:
                        if (frames++ < 4) return;
                        elapsed += Time.unscaledDeltaTime;
                        if (gc.Valid) bytes += gc.LastValue;
                        if (frames < 24) return;
                        report.Add($"Performance two pixel + two 1024px comparison cameras, {sizes[sizeIndex]}px: {elapsed * 50:0.00} ms/frame, {20 / elapsed:0.0} FPS, {bytes / 20} global GC bytes/frame (Editor)");
                        if (++sizeIndex < sizes.Length)
                        {
                            PrepareBenchmark();
                            return;
                        }
                        priorOutputCount = CountTargets();
                        frames = 0;
                        step++;
                        break;
                    case 3:
                        if (scratch)
                        {
                            Object.Destroy(scratch.gameObject);
                            scratch = null;
                            return;
                        }
                        if (++frames <= 8)
                        {
                            scratch = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BossHandSetup.PrefabPath)).GetComponent<BossHandView>();
                            scratch.RenderFrame(0);
                            return;
                        }
                        step++;
                        break;
                    case 4:
                        Require(CountTargets() == priorOutputCount, $"Allocated capture textures grew from {priorOutputCount} to {CountTargets()}");
                        report.Add("Repeated creation/destruction: output target count restored after eight cycles.");
                        Require(errors == 0, $"{errors} errors/exceptions in captured Play Mode");
                        Finish(0);
                        break;
                }
            }
            catch (Exception ex)
            {
                report.Add(ex.ToString());
                Debug.LogException(ex);
                Finish(1);
            }
        }

        private static void PrepareBenchmark()
        {
            panel.SetComparison(true, BossHandTestPanel.Motion.Hover, .7f, sizes[sizeIndex], new Vector3(-12, -37, 0), BossHandView.Signal.Normal);
            frames = 0;
            elapsed = 0;
            bytes = 0;
        }

        private static int CountTargets() => Resources.FindObjectsOfTypeAll<RenderTexture>()
            .Count(t => t.name == "Hand Capture" || t.name == "Hand Output");
        private static BossHandView[] Views() => Object.FindObjectsByType<BossHandView>();
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Inspect()
        {
            BossHandView view = Views()[0];
            var rig = view.Rig;
            int triangles = rig.GetComponentsInChildren<MeshFilter>().Sum(f =>
                Enumerable.Range(0, f.sharedMesh.subMeshCount).Sum(i => (int)f.sharedMesh.GetIndexCount(i)/3));
            Require(triangles == 5480 && rig.joints.Length == 15, "Expected source topology and joints");
            Require(Mathf.Abs(rig.gripClip.length - .8f) < .002f, "Unexpected Grip length");
            rig.Sample(rig.gripClip, rig.gripClip.length);
            Require(rig.joints.All(j => Quaternion.Angle(j.pivot.localRotation, j.grip) < .15f), "Grip endpoint differs from the imported joint curves");
            rig.Sample(rig.openClip, 0);
            Require(rig.joints.All(j => Quaternion.Angle(j.pivot.localRotation, j.open) < .15f), "Open clip did not restore the joints");
            var values = new float[15];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = .5f;
                rig.Pose(values);
                for (int j = 0; j < values.Length; j++)
                {
                    var joint = rig.joints[j];
                    Quaternion expected = i == j ? Quaternion.Slerp(joint.open, joint.grip, .5f) : joint.open;
                    Require(Quaternion.Angle(joint.pivot.localRotation, expected) < .15f, "Independent manual pose failed");
                }
                values[i] = 0f;
            }
            report.Add("Asset: 5480 triangles, 15 independent joints, animation playback Open/Grip and manual-mode handoff verified.");
        }

        private static void CaptureAll()
        {
            var angles = new[] { Vector3.zero, new Vector3(-11, -39, 0), new Vector3(-5, -90, 0),
                new Vector3(0, 180, 0), new Vector3(90, 0, 45), new Vector3(-90, -45, -45) };
            string[] names = { "front", "diagonal", "side", "back", "top", "bottom" };
            for (int i = 0; i < angles.Length; i++)
            {
                foreach (var pose in new[] {BossHandTestPanel.Motion.Open, BossHandTestPanel.Motion.Grip})
                    CapturePair($"{names[i]}-{pose}", pose, 256, angles[i], BossHandView.Signal.Normal, .8f, i < 3);
            }

            foreach (int resolution in sizes)
                CapturePair($"resolution-{resolution}", BossHandTestPanel.Motion.Open, resolution, angles[1], BossHandView.Signal.Normal, 0, true);

            foreach (var signal in Enum.GetValues(typeof(BossHandView.Signal)).Cast<BossHandView.Signal>())
                CapturePair(signal.ToString(), BossHandTestPanel.Motion.Open, 256, angles[1], signal, 0, true);

            foreach (var motion in new[] {BossHandTestPanel.Motion.Hover, BossHandTestPanel.Motion.Point,
                         BossHandTestPanel.Motion.Grab, BossHandTestPanel.Motion.Punch, BossHandTestPanel.Motion.Slam, BossHandTestPanel.Motion.Sweep})
                CapturePair(motion.ToString(), motion, 256, angles[1], BossHandView.Signal.Normal, .56f, true);

            for (int i = 0; i <= 24; i++)
                CapturePair($"grip-{i:00}", BossHandTestPanel.Motion.Grip, 256, angles[1], BossHandView.Signal.Normal, i / 30f, i % 4 == 0);

            panel.SetComparison(true, BossHandTestPanel.Motion.Grip, .8f, 256, angles[1], BossHandView.Signal.Telegraph);
            BossHandView[] views = Views();
            Require(views.Length == 4, "Expected two independent pixel and two comparison captures.");
            BossHandView[] pixels = views.Where(v => v.style.shades > 0).OrderBy(v => v.mirrored).ToArray();
            pixels[1].signal = BossHandView.Signal.Attack;
            pixels[1].Rig.Sample(pixels[1].Rig.openClip, 0);
            foreach (BossHandView v in pixels) v.RenderFrame(0);
            Require(pixels[0].Output != pixels[1].Output, "Hands shared a render target.");
            Require(Quaternion.Angle(pixels[0].Rig.joints[4].pivot.localRotation, pixels[1].Rig.joints[4].pivot.localRotation) > 30,
                "Hands shared joint state.");
            Save(pixels[0].Output, "dual-right", true);
            Save(pixels[1].Output, "dual-left", true);
            report.Add("Capture: orthographic silhouette, transparent borders, 5 resolutions, signals, and independent mirrored hands checked.");
        }

        private static void CapturePair(string name, BossHandTestPanel.Motion motion, int resolution, Vector3 angle,
            BossHandView.Signal signal, float time, bool save)
        {
            panel.SetComparison(false, motion, time, resolution, angle, signal);
            var views = Views();
            Require(views.Length == 2, "Missing comparison view");
            foreach (BossHandView view in views)
            {
                view.RenderFrame(.09f);
                Require(view.Output && view.Output.filterMode == FilterMode.Point && !view.Output.useMipMap
                    && view.Output.antiAliasing == 1, "Invalid render target");
                if (view.style.shades > 0)
                {
                    Require(view.Output.width == resolution, "Resolution selector failed");
                    Save(view.Output, name + "-pixel", save);
                }
                else if (save && name.Contains("-") && !name.StartsWith("grip-") && !name.StartsWith("resolution-"))
                    Save(view.Output, name + "-model", true);
            }
        }

        private static void Save(RenderTexture texture, string name, bool save)
        {
            RenderTexture previous = RenderTexture.active;
            var shot = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = texture;
                shot.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);
                Color32[] pixels = shot.GetPixels32();
                int n = texture.width;
                Require(pixels.Count(p => p.a > 200) > n*n/50, name + " contains no rendered hand");
                for (int i = 0; i < n; i++)
                    Require(pixels[i].a == 0 && pixels[(n-1)*n+i].a == 0
                            && pixels[i*n].a == 0 && pixels[i*n+n-1].a == 0, name + " touches capture edge");
                if (save) File.WriteAllBytes(Path.Combine(Output,name+".png"),shot.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(shot);
            }
        }

        private static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordLog;
            if (gc.Valid) gc.Dispose();
            SessionState.SetBool(Enabled, false);
            File.WriteAllLines(Path.Combine(Output, "Unity-verification.txt"), report);
            foreach (string line in report) Debug.Log(line);
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else
            {
                EditorApplication.isPlaying = false;
                Debug.Log("Boss Hand verification output: " + Output);
            }
        }
    }
}
