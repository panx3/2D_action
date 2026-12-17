using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BossRobotHand
{
    public sealed partial class BossHandTestPanel
    {
        private const float PanelUnits = 424f;
        private static readonly Color PanelColor = new Color32(22, 30, 46, 255);
        private static readonly Color SurfaceColor = new Color32(38, 49, 67, 255);
        private static readonly Color HoverColor = new Color32(61, 81, 104, 255);
        private static readonly Color AccentColor = new Color32(42, 109, 131, 255);
        private static readonly Color TextColor = new Color32(232, 240, 252, 255);
        private static readonly string[] Editors = { "Right hand", "Left hand" };
        private readonly List<Action> syncControls = new List<Action>();
        private readonly RectTransform[] pages = new RectTransform[Tabs.Length];
        private Font font;
        private Canvas controlsCanvas;
        private RectTransform rail;
        private ScrollRect scroll;
        private Text pixelHeading, modelHeading, exportLabel;
        private readonly RectTransform[] groundLines = new RectTransform[2];
        private Action syncTime;

        private Hand Editing => settings[selected];
        private float PanelWidth => controlsCanvas
            ? Mathf.Min(PanelUnits * controlsCanvas.scaleFactor, Screen.width * .45f)
            : Mathf.Min(PanelUnits, Screen.width * .45f);

        private void Awake()
        {
            ResetRenderSettings();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = Rect("Boss Hand Controls", transform);
            controlsCanvas = root.gameObject.AddComponent<Canvas>();
            controlsCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            controlsCanvas.sortingOrder = 20;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            root.gameObject.AddComponent<GraphicRaycaster>();
            EnsurePointerEvents(root);

            rail = Rect("Controls", root);
            rail.anchorMin = Vector2.zero;
            rail.anchorMax = Vector2.up;
            rail.pivot = Vector2.zero;
            rail.sizeDelta = new Vector2(PanelUnits, 0);
            AddImage(rail, PanelColor);
            var stack = rail.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset(16, 16, 14, 14);
            stack.spacing = 8;
            stack.childForceExpandHeight = false;

            Label(rail, "BOSS ROBOT HAND", 27, 40, FontStyle.Bold);
            Choices(rail, "Hand", Editors, 2, () => selected, SelectHand);
            Choices(rail, "Tabs", Tabs, 4, () => (int)tab, i => ShowPage((Tab)i));
            BuildScroll(rail);
            BuildPose(pages[(int)Tab.Pose]);
            BuildMotion(pages[(int)Tab.Motion]);
            BuildRender(pages[(int)Tab.Rendering]);
            BuildDisplay(pages[(int)Tab.Display]);
            ButtonControl(rail, "Reset all", ResetAll);

            pixelHeading = Heading(root, "PIXEL ART");
            modelHeading = Heading(root, "3D MODEL");
            for (int i = 0; i < groundLines.Length; i++)
            {
                var line = Rect(i == 0 ? "Right Slam ground" : "Left Slam ground", root);
                AddImage(line, new Color32(132, 203, 224, 200)).raycastTarget = false;
                line.gameObject.SetActive(false);
                groundLines[i] = line;
            }
            ShowPage(tab);
        }

        private void OnEnable()
        {
            if (controlsCanvas) controlsCanvas.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (controlsCanvas) controlsCanvas.gameObject.SetActive(false);
        }

        private static void EnsurePointerEvents(Transform root)
        {
            // A host scene can already own the EventSystem and its input actions.
            var system = EventSystem.current ?? FindAnyObjectByType<EventSystem>();
            if (!system)
            {
                var events = new GameObject("Boss Hand EventSystem");
                events.transform.SetParent(root, false);
                system = events.AddComponent<EventSystem>();
            }

            var module = system.GetComponent<InputSystemUIInputModule>();
            if (!module) module = system.gameObject.AddComponent<InputSystemUIInputModule>();
            if (!module.actionsAsset) module.AssignDefaultActions();
        }

        private void LayoutControls(float pad)
        {
            if (!controlsCanvas) return;
            rail.sizeDelta = new Vector2(PanelWidth / Mathf.Max(.001f, controlsCanvas.scaleFactor), 0);
            bool compare = HasTwoViews;
            pixelHeading.text = display == Display.BeforeAfter ? "BEFORE" : "PIXEL ART";
            modelHeading.text = display == Display.BeforeAfter ? "AFTER" : "3D MODEL";
            float center = (1 + pad) / 2;
            PlaceHeading(pixelHeading, display != Display.Model, compare ? Mathf.Lerp(pad, 1, .25f) : center);
            PlaceHeading(modelHeading, display != Display.Pixel, compare ? Mathf.Lerp(pad, 1, .75f) : center);
        }

        private void PlaceGroundLine(int index, bool visible, float y)
        {
            RectTransform line = groundLines[index];
            line.gameObject.SetActive(visible);
            if (!visible) return;
            float height = sceneCamera.WorldToViewportPoint(transform.TransformPoint(new Vector3(0, y, 0))).y;
            line.anchorMin = new Vector2(sceneCamera.rect.xMin, height);
            line.anchorMax = new Vector2(sceneCamera.rect.xMax, height);
            line.offsetMin = new Vector2(0, -1f);
            line.offsetMax = Vector2.zero;
        }

        private void SelectHand(int index)
        {
            selected = index;
            if (sides != Hands.Both) sides = (Hands)index;
            RefreshControls();
        }

        private void ShowPage(Tab page)
        {
            tab = page;
            for (int i = 0; i < pages.Length; i++) pages[i].gameObject.SetActive(i == (int)tab);
            scroll.content = pages[(int)tab];
            scroll.StopMovement();
            scroll.content.anchoredPosition = Vector2.zero;
            RefreshControls();
        }

        private void ResetAll()
        {
            for (int i = 0; i < settings.Length; i++)
            {
                Hand old = settings[i];
                settings[i] = new Hand { pixel = old.pixel, model = old.model };
            }
            ResetRenderSettings();
            display = Display.Compare;
            sides = Hands.Right;
            useStage = false;
            selected = digit = 0;
            outputPath = null;
            ShowPage(Tab.Pose);
        }

        private void RefreshControls()
        {
            foreach (Action sync in syncControls) sync();
        }

        private void BuildPose(RectTransform page)
        {
            for (int i = 0; i < 3; i++)
            {
                int axis = i;
                Meter(page, $"{(char)('X' + axis)} rotation", -180, 180,
                    () => (Editing.motion == Motion.Idle ? IdleView.rotation :
                           IsEditingMotion ? Editing.frame.rotation : Editing.angles)[axis],
                    v =>
                    {
                        if (Editing.motion == Motion.Idle) EditIdleView().rotation[axis] = v;
                        else { CaptureMotionPose(); Editing.angles[axis] = v; }
                    });
            }
            Meter(page, "Scale", .45f, 1.35f, () => Editing.motion == Motion.Idle ? IdleView.scale :
                IsEditingMotion ? Editing.frame.scale : Editing.size, v =>
                {
                    if (Editing.motion == Motion.Idle) EditIdleView().scale = v;
                    else { CaptureMotionPose(); Editing.size = v; }
                });
            Check(page, "Mirror hand", () => Editing.flip, b => Editing.flip = b);
            var row = Row("View angles", page, 42);
            ButtonControl(row, "Front", () => SetAngles(Vector3.zero));
            ButtonControl(row, "Angle", () => SetAngles(new Vector3(-11, -39, 0)));
            ButtonControl(row, "Side", () => SetAngles(new Vector3(-5, -90, 0)));
            ButtonControl(row, "Back", () => SetAngles(new Vector3(0, 180, 0)));
            ButtonControl(page, "Reset rotation", () => SetAngles(Vector3.zero));
            Caption(page, "Finger");
            Choices(page, "Finger", Digits, 3, () => digit, i => { digit = i; RefreshControls(); });
            for (int j = 0; j < 3; j++)
            {
                int joint = j;
                Meter(page, $"Joint {joint + 1} (deg)", 0, 1,
                    () => DisplayFlexion(digit * 3 + joint),
                    v => { CaptureMotionPose(); Editing.manual[digit * 3 + joint] = v; UseManualPose(); },
                    valueText: v => $"{v * JointRange(digit * 3 + joint):0.#}");
            }
            ButtonControl(page, "Manual pose", UseManualPose);
            ButtonControl(page, "Fixed idle reference", UseFixedIdleReference);
        }

        private void SetAngles(Vector3 angles)
        {
            if (Editing.motion == Motion.Idle) EditIdleView().rotation = angles;
            else
            {
                CaptureMotionPose();
                Editing.angles = angles;
            }
            RefreshControls();
        }

        private BossHandMotionSettings.IdleView IdleView => Editing.idleView ?? proceduralMotions.idle.View(selected == 1);

        private BossHandMotionSettings.IdleView EditIdleView()
        {
            var current = IdleView;
            return Editing.idleView ??= new BossHandMotionSettings.IdleView { rotation = current.rotation, scale = current.scale };
        }

        private float DisplayFlexion(int joint)
        {
            if (!IsEditingMotion) return Editing.manual[joint];
            var rig = ActiveRig(Editing);
            if (!rig || Editing.frame.hoverWeight <= 0) return Editing.motionFlex[joint];
            var pivot = rig.joints[joint];
            return Mathf.Clamp01(Quaternion.Angle(pivot.open, pivot.pivot.localRotation) /
                Mathf.Max(.001f, rig.FlexionDegrees(joint)));
        }

        private float JointRange(int index)
        {
            BossHandRig rig = ActiveRig(Editing);
            return rig ? rig.FlexionDegrees(index) : 90f;
        }

        private bool IsEditingMotion => TryProceduralClip(Editing.motion, out _);

        private void CaptureMotionPose()
        {
            if (!IsEditingMotion) return;
            Hand hand = Editing;
            for (int i = 0; i < hand.manual.Length; i++) hand.manual[i] = DisplayFlexion(i);
            hand.angles = hand.frame.rotation;
            hand.size = hand.frame.scale;
            hand.motion = Motion.Manual;
            hand.playing = false;
            hand.t = 0;
        }

        private void UseFixedIdleReference()
        {
            BossHandRig rig = ActiveRig(Editing);
            if (!rig) return;
            CaptureMotionPose();
            BossHandMotionSettings.SampleFixedIdleReference(rig, Editing.manual);
            Editing.angles = BossHandMotionSettings.FixedIdleReferenceRotation;
            Editing.size = BossHandMotionSettings.FixedIdleReferenceScale;
            UseManualPose();
        }

        private void UseManualPose()
        {
            CaptureMotionPose();
            Editing.motion = Motion.Manual;
            Editing.playing = false;
            RefreshControls();
        }

        private void BuildMotion(RectTransform page)
        {
            Choices(page, "Motion", Motions, 2,
                () => Array.IndexOf(MotionChoices, Editing.motion), i =>
                {
                    Hand hand = Editing;
                    Motion motion = MotionChoices[i];
                    if (hand.motion == motion) return;
                    hand.startingIdleTime = hand.motion == Motion.Idle ? hand.t : 0;
                    if (motion == Motion.Slam || motion == Motion.Snap) hand.loop = false;
                    hand.motion = motion;
                    hand.t = 0;
                    hand.playing = true;
                    RefreshControls();
                });

            var row = Row("Playback", page, 42);
            ButtonControl(row, "Restart", () =>
            {
                Editing.t = 0;
                Editing.startingIdleTime = 0;
                Editing.playing = true;
                RefreshControls();
            });
            ButtonControl(row, "Stop", () =>
            {
                Editing.t = 0;
                Editing.playing = false;
                RefreshControls();
            });
            var playback = ButtonControl(row, "Pause", () =>
            {
                var hand = Editing;
                if (!hand.playing && hand.t >= Duration(hand.motion)) hand.t = 0;
                hand.playing = !hand.playing;
                RefreshControls();
            });
            Text playbackLabel = playback.GetComponentInChildren<Text>();
            syncControls.Add(() => playbackLabel.text = Editing.playing ? "Pause" : "Play");

            Check(page, "Loop", () => Editing.loop, b => Editing.loop = b);
            Meter(page, "Speed", .1f, 2f, () => Editing.speed, v => Editing.speed = v);
            syncTime = Meter(page, "Time (s)", 0, 1, () => Editing.t / Duration(Editing.motion), v =>
            {
                Editing.t = v * Duration(Editing.motion);
                Editing.playing = false;
                RefreshControls();
            }, valueText: v => $"{v * Duration(Editing.motion):0.00}");
        }

        private void BuildRender(RectTransform page)
        {
            Caption(page, "Resolution");
            Choices(page, "Resolution", Sizes, 5, () => Array.IndexOf(Resolutions, (int)Editing.style.resolution),
                i => { Editing.style.resolution = (BossHandView.RenderSize)Resolutions[i]; RefreshControls(); });
            Check(page, "Compare before / after", () => display == Display.BeforeAfter, b =>
            {
                display = b ? Display.BeforeAfter : Display.Compare;
                RefreshControls();
            });
            Check(page, "Outlines", () => EditingOutline.enabled, b => EditingOutline.enabled = b);
            Check(page, "Silhouette", () => EditingOutline.silhouette, b => EditingOutline.silhouette = b);
            Meter(page, "Silhouette (px at 1080p)", 0, BossHandView.OutlineSettings.MaxWidth,
                () => EditingOutline.silhouetteWidth,
                v => EditingOutline.silhouetteWidth = v);
            Check(page, "Occlusion outline", () => EditingOutline.occlusion, b => EditingOutline.occlusion = b);
            Meter(page, "Occlusion (px at 1080p)", 0, BossHandView.OutlineSettings.MaxWidth,
                () => EditingOutline.occlusionWidth,
                v => EditingOutline.occlusionWidth = v);
            Meter(page, "Depth threshold", .015f, .25f, () => EditingOutline.depthThreshold,
                v => EditingOutline.depthThreshold = v, valueText: v => v.ToString("0.000"));
            Meter(page, "Edge sensitivity", 0, 1, () => EditingOutline.sensitivity, v => EditingOutline.sensitivity = v);
            Caption(page, "Silhouette color");
            Meter(page, "Silhouette red", 0, 1, () => EditingOutline.silhouetteColor.r, v => EditingOutline.silhouetteColor.r = v);
            Meter(page, "Silhouette green", 0, 1, () => EditingOutline.silhouetteColor.g, v => EditingOutline.silhouetteColor.g = v);
            Meter(page, "Silhouette blue", 0, 1, () => EditingOutline.silhouetteColor.b, v => EditingOutline.silhouetteColor.b = v);

            Caption(page, "Occlusion color");
            Meter(page, "Occlusion red", 0, 1, () => EditingOutline.occlusionColor.r, v => EditingOutline.occlusionColor.r = v);
            Meter(page, "Occlusion green", 0, 1, () => EditingOutline.occlusionColor.g, v => EditingOutline.occlusionColor.g = v);
            Meter(page, "Occlusion blue", 0, 1, () => EditingOutline.occlusionColor.b, v => EditingOutline.occlusionColor.b = v);

            Check(page, "Contact AO", () => Editing.style.ambientOcclusion, b => Editing.style.ambientOcclusion = b);
            Meter(page, "AO strength", 0, 1, () => Editing.style.aoStrength, v => Editing.style.aoStrength = v);
            Meter(page, "Depth shade", 0, .4f, () => Editing.style.depthShade, v => Editing.style.depthShade = v);
            Check(page, "Stepped face shading", () => Editing.style.steppedFaces, b => Editing.style.steppedFaces = b);
            Meter(page, "Shade steps", 3, 5, () => Editing.style.shades, v => Editing.style.shades = (int)v, true);
            Caption(page, "Color limit");
            Choices(page, "Color limit", Palettes, 5, () => Array.IndexOf(PaletteValues, (int)Editing.style.palette),
                i => { Editing.style.palette = (BossHandView.Palette)PaletteValues[i]; RefreshControls(); });
            Caption(page, "Emission");
            Choices(page, "Emission", Signals, 2, () => (int)Editing.signal,
                i => { Editing.signal = (BossHandView.Signal)i; RefreshControls(); });
            Meter(page, "Intensity", 0, 4, () => Editing.intensity, v => Editing.intensity = v);
            Meter(page, "Blink (Hz)", 0, 16, () => Editing.hz, v => Editing.hz = v);
            Meter(page, "Wrist", 0, 1, () => Editing.emissions.x, v => Editing.emissions.x = v);
            Meter(page, "Palm", 0, 1, () => Editing.emissions.y, v => Editing.emissions.y = v);
            Meter(page, "Fingers", 0, 1, () => Editing.emissions.z, v => Editing.emissions.z = v);

            var custom = Rect("Custom color", page);
            Vertical(custom, 6);
            Meter(custom, "Red", 0, 1, () => Editing.color.r, v => Editing.color.r = v);
            Meter(custom, "Green", 0, 1, () => Editing.color.g, v => Editing.color.g = v);
            Meter(custom, "Blue", 0, 1, () => Editing.color.b, v => Editing.color.b = v);
            syncControls.Add(() => custom.gameObject.SetActive(Editing.signal == BossHandView.Signal.Custom));
        }

        private void BuildDisplay(RectTransform page)
        {
            Caption(page, "Draw");
            Choices(page, "Draw", Displays, 2, () => (int)display,
                i => { display = (Display)i; RefreshControls(); });
            Caption(page, "Hands shown");
            Choices(page, "Hands shown", Sides, 3, () => (int)sides, i =>
            {
                sides = (Hands)i;
                if (sides != Hands.Both) selected = i;
                RefreshControls();
            });
            Check(page, "Stage 2 background", () => useStage, b => useStage = b);
            ButtonControl(page, "Export current PNG and JSON", () =>
            {
                Export(Editing);
                RefreshControls();
            });
#if UNITY_EDITOR
            ButtonControl(page, "Restore drawing from JSON", RestoreRenderFromFile);
#endif
            exportLabel = Label(page, "", 17);
            syncControls.Add(() =>
            {
                exportLabel.text = outputPath;
                exportLabel.gameObject.SetActive(!string.IsNullOrEmpty(outputPath));
            });
        }

        private void BuildScroll(RectTransform parent)
        {
            var body = Rect("Scroll", parent);
            body.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            scroll = body.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 42;

            var viewport = Rect("Viewport", body);
            Stretch(viewport, Vector2.zero, new Vector2(-14, 0));
            AddImage(viewport, PanelColor);
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            for (int i = 0; i < pages.Length; i++)
            {
                var content = Rect(Tabs[i] + " page", viewport);
                content.anchorMin = Vector2.up;
                content.anchorMax = Vector2.one;
                content.pivot = new Vector2(.5f, 1);
                content.sizeDelta = Vector2.zero;
                Vertical(content, 6);
                content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                pages[i] = content;
            }

            var bar = Rect("Scrollbar", body);
            Anchor(bar, Vector2.right, Vector2.one, new Vector2(-10, 0), Vector2.zero);
            var track = AddImage(bar, SurfaceColor);
            var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var area = Rect("Sliding area", bar);
            Stretch(area, new Vector2(1, 2), new Vector2(-1, -2));
            var grip = Rect("Grip", area);
            Stretch(grip, Vector2.zero, Vector2.zero);
            var thumb = AddImage(grip, AccentColor);
            scrollbar.handleRect = grip;
            scrollbar.targetGraphic = thumb;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private void Caption(Transform parent, string text) => Label(parent, text, 19, 26, FontStyle.Bold);

        private void Choices(Transform parent, string name, string[] values, int columns, Func<int> read, Action<int> write)
        {
            Transform row = null;
            var buttons = new Button[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (i % columns == 0) row = Row(name + " row", parent, 42);
                int index = i;
                buttons[i] = ButtonControl(row, values[i], () => write(index));
            }
            syncControls.Add(() =>
            {
                int active = read();
                for (int i = 0; i < buttons.Length; i++) SetButtonColors(buttons[i], i == active);
            });
        }

        private void Check(Transform parent, string name, Func<bool> read, Action<bool> write)
        {
            var panel = Row(name, parent, 42);
            var image = AddImage(panel, SurfaceColor);
            var toggle = panel.gameObject.AddComponent<Toggle>();
            var marker = Label(panel, "✓", 21, 0, FontStyle.Bold);
            marker.alignment = TextAnchor.MiddleCenter;
            marker.gameObject.AddComponent<LayoutElement>().preferredWidth = 34;
            toggle.targetGraphic = image;
            toggle.graphic = marker;
            var title = Label(panel, name, 19);
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            toggle.onValueChanged.AddListener(write.Invoke);
            syncControls.Add(() => toggle.SetIsOnWithoutNotify(read()));
        }

        private Action Meter(Transform parent, string name, float min, float max, Func<float> read, Action<float> write,
            bool whole = false, Func<float, string> valueText = null)
        {
            var box = Rect(name + " field", parent);
            Vertical(box, 0);
            var title = Label(box, "", 19, 23);
            var track = Rect(name, box);
            track.gameObject.AddComponent<LayoutElement>().preferredHeight = 28;
            AddImage(track, Color.clear);
            var line = Rect("Track", track);
            Anchor(line, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(9, -3), new Vector2(-9, 3));
            AddImage(line, HoverColor, false);
            var area = Rect("Handle area", track);
            Stretch(area, new Vector2(10, 3), new Vector2(-10, -3));
            var handle = Rect("Handle", area);
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = Vector2.up;
            handle.sizeDelta = new Vector2(20, 0);
            var knob = AddImage(handle, AccentColor);
            var slider = track.gameObject.AddComponent<Slider>();
            slider.targetGraphic = knob;
            slider.handleRect = handle;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = whole;

            void Show(float value)
            {
                string label = $"{name}  {valueText?.Invoke(value) ?? value.ToString("0.##")}";
                if (title.text != label) title.text = label;
            }

            slider.onValueChanged.AddListener(value => { write(value); Show(value); });
            void Sync()
            {
                float value = read();
                slider.SetValueWithoutNotify(value);
                Show(value);
            }
            syncControls.Add(Sync);
            return Sync;
        }

        private Button ButtonControl(Transform parent, string name, Action clicked)
        {
            var control = Rect(name, parent);
            var layout = control.gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight = 42;
            layout.flexibleWidth = 1;
            var button = control.gameObject.AddComponent<Button>();
            button.targetGraphic = AddImage(control, Color.white);
            SetButtonColors(button, false);
            var label = Label(control, name, 19);
            label.alignment = TextAnchor.MiddleCenter;
            Stretch(label.rectTransform, new Vector2(2, 0), new Vector2(-2, 0));
            button.onClick.AddListener(clicked.Invoke);
            return button;
        }

        private static void SetButtonColors(Button button, bool selected)
        {
            var colors = button.colors;
            colors.normalColor = selected ? AccentColor : SurfaceColor;
            colors.highlightedColor = selected ? (Color)new Color32(62, 132, 157, 255) : HoverColor;
            colors.pressedColor = new Color32(32, 147, 171, 255);
            colors.selectedColor = selected ? (Color)new Color32(53, 122, 148, 255) : HoverColor;
            button.colors = colors;
        }

        private Text Heading(RectTransform parent, string text)
        {
            var heading = Label(parent, text, 22, 0, FontStyle.Bold);
            heading.alignment = TextAnchor.MiddleCenter;
            heading.rectTransform.sizeDelta = new Vector2(220, 33);
            PlaceHeading(heading, true, .5f);
            return heading;
        }

        private static void PlaceHeading(Text heading, bool visible, float x)
        {
            heading.gameObject.SetActive(visible);
            var rect = heading.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(x, 1);
            rect.anchoredPosition = new Vector2(0, -27);
        }

        private Text Label(Transform parent, string text, int size, int height = 0, FontStyle style = FontStyle.Normal)
        {
            var child = Rect(text, parent);
            var label = child.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = TextColor;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            label.text = text;
            if (height > 0) child.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return label;
        }

        private static RectTransform Row(string name, Transform parent, int height)
        {
            var child = Rect(name, parent);
            var layout = child.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childForceExpandHeight = false;
            child.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return child;
        }

        private static void Vertical(RectTransform rect, float spacing)
        {
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childForceExpandHeight = false;
        }

        private static Image AddImage(RectTransform rect, Color color, bool raycast = true)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            child.SetParent(parent, false);
            return child;
        }

        private static void Anchor(RectTransform rect, Vector2 min, Vector2 max, Vector2 insetMin, Vector2 insetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = insetMin;
            rect.offsetMax = insetMax;
        }

        private static void Stretch(RectTransform rect, Vector2 insetMin, Vector2 insetMax) =>
            Anchor(rect, Vector2.zero, Vector2.one, insetMin, insetMax);
    }
}
