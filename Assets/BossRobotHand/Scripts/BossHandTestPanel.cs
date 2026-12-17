using System;
using System.IO;
using UnityEngine;

namespace BossRobotHand
{
    public sealed partial class BossHandTestPanel : MonoBehaviour
    {
        public enum Motion { Open, Grip, Hover, Punch, Slam, Sweep, Grab, Point, Manual, Idle, Snap }
        private enum Tab { Pose, Motion, Rendering, Display }
        private enum Display { Compare, Pixel, Model, BeforeAfter }
        private enum Hands { Right, Left, Both }

        [Serializable]
        private sealed class Hand
        {
            public Motion motion = Motion.Open;
            public Vector3 angles;
            public float size = 1;
            public bool flip;
            public bool playing = true;
            public bool loop;
            public float speed = 1;
            public float t;
            [NonSerialized] public float startingIdleTime;
            [NonSerialized] public BossHandMotionSettings.Frame frame;
            [NonSerialized] public BossHandMotionSettings.IdleView idleView;
            public float[] manual = new float[15];
            public BossHandView.Style style;
            public BossHandView.Signal signal;
            public Color color;
            public float intensity, hz;
            public Vector3 emissions;

            [NonSerialized] public BossHandView pixel, model;
            [NonSerialized] public float[] motionFlex = new float[15];
        }

        [SerializeField] private BossHandView viewPrefab;
        [SerializeField] private Camera sceneCamera;
        [SerializeField] private SpriteRenderer stageBackground;
        [SerializeField, Tooltip("Runtime copy initialized from BossHandDefaultRenderPreset.")]
        private BossHandView.OutlineSettings rightOutline;
        [SerializeField, Tooltip("Runtime copy initialized from BossHandDefaultRenderPreset.")]
        private BossHandView.OutlineSettings leftOutline;

        private ref BossHandView.OutlineSettings EditingOutline =>
            ref (selected == 0 ? ref rightOutline : ref leftOutline);
        [SerializeField] private BossHandMotionSettings proceduralMotions = new BossHandMotionSettings();
        public event Action<int> SnapReleased;

        private readonly Hand[] settings = { new Hand(), new Hand() };
        private static readonly string[] Tabs = { "Pose", "Motion", "Render", "Display" };
        private static readonly Motion[] MotionChoices =
        {
            Motion.Open, Motion.Grip, Motion.Hover, Motion.Punch, Motion.Slam,
            Motion.Sweep, Motion.Grab, Motion.Point, Motion.Idle, Motion.Snap
        };
        private static readonly string[] Motions = Array.ConvertAll(MotionChoices, choice => choice.ToString());
        private static readonly string[] Digits = { "Index", "Middle", "Ring", "Little", "Thumb" };
        private static readonly string[] Signals = Enum.GetNames(typeof(BossHandView.Signal));
        private static readonly string[] Sizes = { "64", "128", "256", "512", "1024" };
        private static readonly int[] Resolutions = { 64, 128, 256, 512, 1024 };
        private static readonly string[] Palettes = { "Off", "16", "32", "64", "128" };
        private static readonly int[] PaletteValues = { 0, 16, 32, 64, 128 };
        private static readonly string[] Displays = { "Compare", "Pixel", "3D", "Before / After" };
        private static readonly string[] Sides = { "Right", "Left", "Both" };
        private Tab tab;
        private Display display;
        private Hands sides;
        private int selected, digit;
        private bool useStage;
        private string outputPath;

        public void Configure(BossHandView prefab, Camera camera, SpriteRenderer background)
        {
            viewPrefab = prefab;
            sceneCamera = camera;
            stageBackground = background;
        }

        private void Update()
        {
            Layout();
            for (int i = 0; i < settings.Length; i++)
            {
                Hand hand = settings[i];
                int releases = hand.playing ? AdvanceMotion(hand, Time.unscaledDeltaTime * hand.speed) : 0;
                UpdateHand(hand, i);
                for (int release = 0; release < releases; release++) SnapReleased?.Invoke(i);
            }
            if (tab == Tab.Motion && Editing.playing) syncTime?.Invoke();
        }

        private int AdvanceMotion(Hand hand, float elapsed)
        {
            float previous = hand.t;
            float next = previous + elapsed;
            float duration = Duration(hand.motion);
            int releases = hand.motion == Motion.Snap
                ? proceduralMotions.snap.ReleaseCrossings(previous, next, hand.loop) : 0;

            if (hand.loop || hand.motion == Motion.Hover || hand.motion == Motion.Idle)
            {
                hand.t = Mathf.Repeat(next, duration);
                if (next >= duration) hand.startingIdleTime = 0;
            }
            else if ((hand.motion == Motion.Slam || hand.motion == Motion.Snap) && next >= duration)
            {
                hand.motion = Motion.Idle;
                hand.t = Mathf.Repeat(next - duration, Duration(Motion.Idle));
                if (hand == Editing) RefreshControls();
            }
            else
            {
                hand.t = Mathf.Min(next, duration);
            }
            return releases;
        }

        private void Layout()
        {
            float pad = Mathf.Min(.48f, PanelWidth / Mathf.Max(1, Screen.width));
            sceneCamera.rect = new Rect(pad, 0, 1f - pad, 1);
            LayoutControls(pad);
            sceneCamera.orthographicSize = 4.9f;
            float width = sceneCamera.orthographicSize * 2f * sceneCamera.aspect;
            if (stageBackground)
            {
                stageBackground.enabled = useStage;
                Vector2 dim = stageBackground.sprite.bounds.size;
                float cover = Mathf.Max(width / dim.x, 9.8f / dim.y);
                stageBackground.transform.localScale = new Vector3(cover, cover, 1);
            }

            for (int i = 0; i < settings.Length; i++)
            {
                bool active = sides == Hands.Both || i == (int)sides;
                Hand hand = settings[i];
                EnsureView(ref hand.pixel, active && display != Display.Model);
                EnsureView(ref hand.model, active && display != Display.Pixel);
            }
        }

        private void EnsureView(ref BossHandView view, bool visible)
        {
            if (!view && visible)
            {
                view = Instantiate(viewPrefab, transform);
                view.PresentationCamera = sceneCamera;
            }
            if (view && view.gameObject.activeSelf != visible)
                view.gameObject.SetActive(visible);
        }

        private bool HasTwoViews => display == Display.Compare || display == Display.BeforeAfter;

        private void UpdateHand(Hand hand, int index)
        {
            bool procedural = TryProceduralClip(hand.motion, out var clip);
            float t = hand.t;
            float duration = Duration(hand.motion);
            float phase = Mathf.Clamp01(t / duration);
            Vector2 offset = Vector2.zero;
            Vector3 turn = Vector3.zero;
            switch (hand.motion)
            {
                case Motion.Hover:
                    float wave = BossHandMotionSettings.HoverWave(Mathf.Clamp(t, 0, duration));
                    offset.y = .16f * wave;
                    turn.z = 4f * wave;
                    break;
                case Motion.Punch:
                    offset.x = -.22f * Bump(phase, .16f, .18f) + .72f * Bump(phase, .58f, .24f);
                    turn.z = -18f * Bump(phase, .58f, .23f);
                    break;
                case Motion.Sweep:
                    offset.x = Mathf.Sin(phase * 2 * Mathf.PI) * .62f;
                    turn.y = 52f * Mathf.Sin(phase * 2 * Mathf.PI);
                    break;
                case Motion.Grab:
                    offset.y = -.25f * Bump(phase, .38f, .37f);
                    break;
            }

            float half = sceneCamera.orthographicSize * sceneCamera.aspect;
            float center = HasTwoViews ? half * .50f : 0;
            float y = sides == Hands.Both ? (index == 0 ? 1.85f : -1.85f) : 0f;
            float size = Mathf.Min(sides == Hands.Both ? 4.05f : 6.4f,
                                   half * (HasTwoViews ? .98f : 1.8f));
            bool mirrored = (index == 1) != hand.flip;
            BossHandRig rig = ActiveRig(hand);
            if (procedural && rig)
            {
                hand.frame = proceduralMotions.Evaluate(clip, t, index == 1, mirrored, size, rig,
                    hand.motionFlex, hand.startingIdleTime, hand.idleView);
                offset = hand.frame.offset;
            }

            Vector3 orientation = procedural ? hand.frame.rotation : hand.angles + turn;
            float displaySize = size * (procedural ? hand.frame.scale : hand.size);
            bool comparingEffects = display == Display.BeforeAfter;
            var leftStyle = comparingEffects ? hand.style.WithoutSurfaceEffects() : hand.style;
            var rightStyle = comparingEffects ? hand.style : BossHandView.Style.Standard;
            var outline = index == 0 ? rightOutline : leftOutline;
            if (hand.model) hand.model.outline = comparingEffects ? outline : default;
            if (hand.pixel)
            {
                hand.pixel.outline = outline;
                if (comparingEffects) hand.pixel.outline.occlusion = false;
            }
            Apply(hand, hand.pixel, mirrored, new Vector2(-center, y) + offset, displaySize, orientation, leftStyle, procedural);
            Apply(hand, hand.model, mirrored, new Vector2(center, y) + offset, displaySize, orientation, rightStyle, procedural);
            PlaceGroundLine(index, hand.motion == Motion.Slam && (sides == Hands.Both || index == (int)sides),
                y + proceduralMotions.slam.ground);
        }

        private static BossHandRig ActiveRig(Hand hand) =>
            hand.pixel && hand.pixel.Rig ? hand.pixel.Rig : hand.model ? hand.model.Rig : null;

        private static void Apply(Hand hand, BossHandView view, bool mirrored, Vector2 position,
            float size, Vector3 orientation, BossHandView.Style style, bool procedural)
        {
            if (!view || !view.Rig) return;
            view.transform.localPosition = position;
            view.orientation = orientation;
            view.mirrored = mirrored;
            view.displaySize = size;
            view.style = style;
            view.signal = hand.signal;
            view.customColor = hand.color;
            view.intensity = hand.intensity;
            view.blinkHz = hand.hz;
            view.wristEmission = hand.emissions.x;
            view.palmEmission = hand.emissions.y;
            view.fingerEmission = hand.emissions.z;
            if (procedural) BossHandMotionSettings.ApplyPose(view.Rig, hand.motionFlex, hand.frame);
            else Pose(hand, view.Rig);
        }

        private static void Pose(Hand hand, BossHandRig rig)
        {
            float t = hand.t;
            switch (hand.motion)
            {
                case Motion.Open: rig.Sample(rig.openClip, 0); break;
                case Motion.Grip: rig.Sample(rig.gripClip, t); break;
                case Motion.Manual: rig.Pose(hand.manual); break;
                case Motion.Point:
                    for (int i = 0; i < hand.motionFlex.Length; i++)
                        hand.motionFlex[i] = Mathf.SmoothStep(0, i < 3 ? 0f : .92f, Mathf.Clamp01(t / .35f));
                    rig.Pose(hand.motionFlex);
                    break;
                default:
                    float clipTime = 0;
                    switch (hand.motion)
                    {
                        case Motion.Hover: clipTime = BossHandMotionSettings.HoverClipTime(t); break;
                        case Motion.Grab: clipTime = Mathf.Max(0, t - .25f); break;
                        case Motion.Punch: clipTime = t * 2.25f; break;
                        case Motion.Sweep: clipTime = .12f; break;
                    }
                    rig.Sample(rig.gripClip, clipTime);
                    break;
            }
        }

        private static bool TryProceduralClip(Motion motion, out BossHandMotionSettings.Clip clip)
        {
            switch (motion)
            {
                case Motion.Idle: clip = BossHandMotionSettings.Clip.Idle; return true;
                case Motion.Slam: clip = BossHandMotionSettings.Clip.Slam; return true;
                case Motion.Snap: clip = BossHandMotionSettings.Clip.Snap; return true;
                default: clip = default; return false;
            }
        }

        private float Duration(Motion motion)
        {
            if (TryProceduralClip(motion, out var clip)) return proceduralMotions.Duration(clip);
            switch (motion)
            {
                case Motion.Hover: return BossHandMotionSettings.HoverDuration;
                case Motion.Sweep: return 1.3f;
                case Motion.Grab: return 1.15f;
                default: return .8f;
            }
        }

        private static float Bump(float x, float center, float width) =>
            Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(x - center) / width);

        // Used by the test panel and its repeatable Play Mode verification.
        public void SetComparison(bool both, Motion motion, float at, int resolution, Vector3 angle,
            BossHandView.Signal signal, bool compareSurfaceEffects = false)
        {
            sides = both ? Hands.Both : Hands.Right;
            display = compareSurfaceEffects ? Display.BeforeAfter : Display.Compare;
            for (int i = 0; i < settings.Length; i++)
            {
                Hand hand = settings[i];
                hand.motion = motion; hand.t = at; hand.playing = false; hand.startingIdleTime = 0;
                hand.angles = angle; hand.signal = signal;
                if (motion == Motion.Idle && compareSurfaceEffects)
                    hand.idleView = new BossHandMotionSettings.IdleView
                    {
                        rotation = angle, scale = (hand.idleView ?? proceduralMotions.idle.View(i == 1)).scale
                    };
                hand.style.resolution = (BossHandView.RenderSize)resolution;
            }
            Layout();
            for (int i = 0; i < settings.Length; i++) UpdateHand(settings[i], i);
            RefreshControls();
        }

        private static void ApplyRenderSettings(Hand hand, BossHandRenderPreset.Settings render)
        {
            hand.style = render.style;
            hand.signal = render.signal;
            hand.color = render.customColor;
            hand.intensity = render.intensity;
            hand.hz = render.blinkHz;
            hand.emissions = render.emissions;
        }

        private void ResetRenderSettings()
        {
            var render = BossHandRenderPreset.LoadDefault();
            rightOutline = leftOutline = render.outline;
            foreach (var hand in settings) ApplyRenderSettings(hand, render);
        }

        /// <summary>Restores the saved appearance to the selected hand.</summary>
        public bool RestoreRenderJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            ExportPose saved;
            try { saved = JsonUtility.FromJson<ExportPose>(json); }
            catch (ArgumentException) { return false; }

            if (saved?.options == null || saved.renderVersion < 0 || saved.renderVersion > 1 ||
                !Enum.IsDefined(typeof(BossHandView.RenderSize), saved.options.style.resolution))
                return false;

            var appearance = saved.options;
            ApplyRenderSettings(Editing, new BossHandRenderPreset.Settings
            {
                style = appearance.style, signal = appearance.signal, customColor = appearance.color,
                intensity = appearance.intensity, blinkHz = appearance.hz, emissions = appearance.emissions
            });
            EditingOutline = saved.renderVersion == 1 ? saved.outline : BossHandRenderPreset.LoadDefault().outline;
            RefreshControls();
            return true;
        }

#if UNITY_EDITOR
        private void RestoreRenderFromFile()
        {
            string directory = Path.Combine(Application.persistentDataPath, "BossHandExports");
            string file = UnityEditor.EditorUtility.OpenFilePanel("Restore hand rendering", directory, "json");
            if (string.IsNullOrEmpty(file)) return;
            try
            {
                outputPath = RestoreRenderJson(File.ReadAllText(file))
                    ? $"Restored rendering from {Path.GetFileName(file)}"
                    : "This file does not contain supported hand rendering settings.";
            }
            catch (IOException exception)
            {
                outputPath = exception.Message;
            }
            catch (UnauthorizedAccessException exception)
            {
                outputPath = exception.Message;
            }
            RefreshControls();
        }
#endif

        private void Export(Hand hand)
        {
            BossHandView view = display == Display.BeforeAfter || !hand.pixel || !hand.pixel.Rig
                ? hand.model : hand.pixel;
            if (!view || !view.Output || !view.Rig) return;
            string dir = Path.Combine(Application.persistentDataPath, "BossHandExports");
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            RenderTexture previous = RenderTexture.active;
            var image = new Texture2D(view.Output.width, view.Output.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = view.Output;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                File.WriteAllBytes(Path.Combine(dir, stamp + ".png"), image.EncodeToPNG());
                var pose = new ExportPose
                {
                    renderVersion = 1,
                    options = hand,
                    outline = EditingOutline,
                    jointRotations = Array.ConvertAll(view.Rig.joints, j => j.pivot.localRotation)
                };
                File.WriteAllText(Path.Combine(dir, stamp + ".json"), JsonUtility.ToJson(pose, true));
                outputPath = dir;
            }
            finally
            {
                RenderTexture.active = previous;
                Destroy(image);
            }
        }

        [Serializable] private sealed class ExportPose
        {
            public int renderVersion;
            public Hand options;
            public BossHandView.OutlineSettings outline;
            public Quaternion[] jointRotations;
        }
    }
}
