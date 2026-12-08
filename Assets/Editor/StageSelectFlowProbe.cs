using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

/// <summary>One bounded smoke pass through real scenes and Input System events; preserves the editor scene setup.</summary>
[InitializeOnLoad]
public static class StageSelectFlowProbe
{
    private const string Key = "StageSelectFlowProbe.";
    private static double started, changedAt;
    private static int step, errors, warnings;
    private static bool capturing, sawOpening, sawZoom, sawLoading, sawReveal, sawIntro;
    private static Gamepad gamepad;
    private static Keyboard keyboard;
    private static InputSettings originalInputSettings, probeInputSettings;
    private static string output;
    private static double openingVisibleAt;
    private static bool capturedBirth;
    private static bool capturedInsert, capturedGrowth, capturedForeground, sawFusionLight;
    private static bool capturedBurst, capturedSettle, sawStage3Unlock;
    static StageSelectFlowProbe() { if (SessionState.GetBool(Key + "Running", false)) Subscribe(); }

    public static string Run(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.scriptCompilationFailed)
            throw new InvalidOperationException("Run in Edit Mode with a clean compilation.");
        SessionState.SetString(Key+"Glass",VerifyGlassRendering());
        SessionState.SetString(Key + "PreviousStart", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetString(Key + "PreviousScene", SceneManager.GetActiveScene().path);
        SessionState.SetBool(Key + "PreviousDirty", SceneManager.GetActiveScene().isDirty);
        SessionState.SetString(Key + "Output", outputDirectory);
        SessionState.SetString(Key + "Result", "RUNNING"); SessionState.SetBool(Key + "Running", true);
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/TitleScene.unity");
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        Subscribe(); EditorApplication.isPlaying = true;
        return "Started bounded Title → Stage1 → Stage2 → Stage3 → demo ending and replay probe; edit scenes are not saved.";
    }
    public static string Result() => SessionState.GetString(Key + "Result", "NOT RUN");
    private static void Subscribe()
    { EditorApplication.playModeStateChanged -= State; EditorApplication.playModeStateChanged += State; }
    private static void State(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            output = SessionState.GetString(Key + "Output", ""); Directory.CreateDirectory(output);
            started = changedAt = EditorApplication.timeSinceStartup; step = errors = warnings = 0;
            sawOpening = sawZoom = sawLoading = sawReveal = sawIntro = capturing = false;
            openingVisibleAt = -1; capturedBirth = false;
            capturedInsert = capturedGrowth = false;
            capturedForeground=sawFusionLight=false;
            capturedBurst = capturedSettle = sawStage3Unlock = false;
            StageSelectProgress.TestNamespace = "FlowProbe.";
            StageSelectProgress.ClearTestData("Stage1");
            StageSelectProgress.ClearTestData("Stage2");
            StageSelectProgress.ClearTestData("Stage3");
            // Emulate player input routing even when automated captures or tool calls move Game View focus.
            originalInputSettings = InputSystem.settings;
            probeInputSettings = UnityEngine.Object.Instantiate(originalInputSettings);
            probeInputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            probeInputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings = probeInputSettings;
            gamepad = InputSystem.AddDevice<Gamepad>(); keyboard = InputSystem.AddDevice<Keyboard>();
            Application.logMessageReceived += Log; EditorApplication.update += Tick;
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            EditorApplication.update -= Tick; Application.logMessageReceived -= Log;
            if (gamepad != null && gamepad.added) InputSystem.RemoveDevice(gamepad);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (probeInputSettings != null)
            {
                InputSystem.settings = originalInputSettings;
                UnityEngine.Object.DestroyImmediate(probeInputSettings);
                probeInputSettings = null;
            }
            StageSelectProgress.ClearTestData("Stage1");
            StageSelectProgress.ClearTestData("Stage2");
            StageSelectProgress.ClearTestData("Stage3");
            StageSelectProgress.TestNamespace = null;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SessionState.GetString(Key + "PreviousStart", ""));
            SessionState.SetBool(Key + "Running", false); EditorApplication.playModeStateChanged -= State;
            bool preserved = SceneManager.GetActiveScene().path == SessionState.GetString(Key + "PreviousScene", "")
                && SceneManager.GetActiveScene().isDirty == SessionState.GetBool(Key + "PreviousDirty", false);
            string result = Result() + "; original edit scene/dirty state preserved=" + preserved;
            if (!preserved) result = "FAIL: " + result;
            SessionState.SetString(Key + "Result", result); Debug.Log("[StageSelectProbe] " + result);
        }
    }
    private static void Log(string message, string stack, LogType type)
    {
        if (stack != null && stack.Contains("UnityEditor.Search.SearchDatabase")) return;
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        if (type == LogType.Warning) warnings++;
    }
    private static void Next() { step++; changedAt = EditorApplication.timeSinceStartup; }
    private static double Elapsed => EditorApplication.timeSinceStartup - changedAt;
    private static void Tick()
    {
        EditorApplication.QueuePlayerLoopUpdate();
        try
        {
            Require(EditorApplication.timeSinceStartup - started < 145, "flow timed out at step " + step);
            Require(errors == 0, "runtime Error/Exception detected");
            if (capturing) return;
            var title = UnityEngine.Object.FindAnyObjectByType<TitleScreenController>();
            var select = UnityEngine.Object.FindAnyObjectByType<StageSelectController>();
            if (select != null)
            {
                var view=new SerializedObject(select);
                if(StageSelectController.IsEnteringStage)
                    Require(((UnityEngine.UI.Image)view.FindProperty("flash").objectReferenceValue).color.a==0,
                        "no diamond sprite flash during cartridge entry / CRT boot");
                var light=view.FindProperty("fusionLight").objectReferenceValue as UnityEngine.UI.Image;
                sawFusionLight |= light!=null && light.color.a>.05f;
                var cardRect=(RectTransform)view.FindProperty("cartridge").objectReferenceValue;
                var front=(RectTransform)view.FindProperty("console").objectReferenceValue;
                var deck=front.parent.Find("ConsoleBackDeck");
                Require(deck.GetSiblingIndex()<cardRect.GetSiblingIndex() && cardRect.GetSiblingIndex()<front.GetSiblingIndex(),"back deck / cartridge / front lip draw order");
                sawOpening |= select.Phase == StageSelectController.SelectPhase.Opening;
                sawZoom |= select.Phase == StageSelectController.SelectPhase.Zooming;
                sawLoading |= select.Phase == StageSelectController.SelectPhase.Loading;
                sawReveal |= select.Phase == StageSelectController.SelectPhase.Revealing;
                if (step == 1 && select.Phase == StageSelectController.SelectPhase.Opening && !TitleStageTransition.IsTransitioning)
                {
                    if (openingVisibleAt < 0) openingVisibleAt = EditorApplication.timeSinceStartup;
                    if (!capturedBirth && EditorApplication.timeSinceStartup - openingVisibleAt > .64)
                    { capturedBirth = true; Capture(select, "00-crystal-birth"); return; }
                }
            }
            switch (step)
            {
                case 0:
                    if (title == null || !title.InputReady) return;
                    Require(title.StageSceneName == "StageSelectScene", "title route");
                    title.OnStartPressed(); title.OnStartPressed(); Next(); break;
                case 1:
                    if (select == null || !select.InputReady) return;
                    var artwork = select.GetComponentInChildren<Canvas>().transform.Find("Theatre/Cartridge/PrintedStageArtwork").GetComponent<UnityEngine.UI.RawImage>();
                    Require(artwork.texture != null && !artwork.raycastTarget, "printed stage artwork is connected without intercepting input");
                    var reflection = select.GetComponentInChildren<Canvas>().transform.Find("Theatre/CRTGlassReflection").GetComponent<UnityEngine.UI.RawImage>();
                    Require(reflection.texture == select.GetComponent<StageSelectPreview>().Output && !reflection.raycastTarget, "CRT reflection follows the live render target");
                    int pilePieces=0;
                    var shardVariants=new System.Collections.Generic.HashSet<Sprite>();
                    foreach(var image in select.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                        if(image.name.StartsWith("Shard_") && image.sprite!=null
                            && image.GetComponent<StageSelectCrystalFragment>()==null)
                        { pilePieces++; shardVariants.Add(image.sprite); }
                    Require(pilePieces>=96 && shardVariants.Count==8,"dimensional pixel-art shards accumulate into a cassette-shaped pile");
                    Require(select.SelectedStage.sceneName == "Stage1" && select.SelectedStage.CanLaunch && !select.SelectedStage.NeedsReveal, "Stage1 initially available without reveal");
                    Require(UnityEngine.Object.FindObjectsByType<CRTFilterController>(FindObjectsSortMode.None).Length == 0, "selection must not have fullscreen CRT");
                    Capture(select, "01-select-ready"); Next(); break;
                case 2:
                    InputSystem.QueueStateEvent(gamepad, new GamepadState { leftStick = Vector2.right }); Next(); break;
                case 3:
                    if (!MoveStarted(select, 1, gamepad.leftStick.x.ReadValue() > .55f, "left stick")) return;
                    InputSystem.QueueStateEvent(gamepad, new GamepadState()); Next(); break;
                case 4:
                    if (!select.InputReady || gamepad.leftStick.ReadValue().sqrMagnitude > .01f) return;
                    Require(select.SelectedIndex == 1 && !select.SelectedStage.CanLaunch, "stick/unavailable cartridge");
                    Require(select.GetComponent<StageSelectPreview>().SignalLost, "locked preview is only static");
                    var lockedView = new SerializedObject(select);
                    Require(((CanvasGroup)lockedView.FindProperty("cartridgeGroup").objectReferenceValue).alpha == 0
                        && ((CanvasGroup)lockedView.FindProperty("crystalGroup").objectReferenceValue).alpha == 0, "locked stage has no cartridge or crystal mass");
                    select.Confirm(); select.Confirm(); Require(select.InputReady, "unavailable confirm guard");
                    Capture(select, "02-machine-city"); Next(); break;
                case 5:
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.LeftArrow)); Next(); break;
                case 6:
                    if (!MoveStarted(select, 0, keyboard.leftArrowKey.isPressed, "keyboard left")) return;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState()); Next(); break;
                case 7:
                    if (!select.InputReady || keyboard.leftArrowKey.isPressed) return;
                    Require(select.SelectedIndex == 0, "keyboard left");
                    InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.DpadLeft)); Next(); break;
                case 8:
                    if (!MoveStarted(select, 2, gamepad.dpad.left.isPressed, "D-pad left")) return;
                    InputSystem.QueueStateEvent(gamepad, new GamepadState()); Next(); break;
                case 9:
                    if (!select.InputReady || gamepad.dpad.left.isPressed) return;
                    Require(select.SelectedIndex == 2 && select.SelectedStage.sceneName == "Stage3"
                        && !select.SelectedStage.IsUnlocked && !select.SelectedStage.CanLaunch,
                        "D-pad wraps left to locked Stage3");
                    select.Confirm();
                    Require(select.InputReady && !StageSelectController.IsEnteringStage, "locked Stage3 cannot launch");
                    select.Move(-1); select.Move(1); select.Move(-1); Next(); break;
                case 10:
                    if (!select.InputReady) return;
                    Require(select.SelectedIndex == 0, "bounded last-direction queue across three cartridges");
                    select.Move(1); select.Back(); select.Back(); Next(); break;
                case 11:
                    if (title == null || !title.InputReady) return;
                    title.OnStartPressed(); Next(); break;
                case 12:
                    if (select == null || !select.InputReady) return;
                    if (select.SelectedIndex != 0) { select.Move(-1); return; }
                    select.Confirm(); select.Confirm();
                    Require(StageSelectController.IsEnteringStage && TitleStageTransition.IsTransitioning, "single entry/shared intro gate");
                    Next(); break;
                case 13:
                    if (!capturedInsert && select.Phase == StageSelectController.SelectPhase.Inserting && Elapsed > .65)
                    {
                        var seated = new SerializedObject(select);
                        Require(((CanvasGroup)seated.FindProperty("cartridgeGroup").objectReferenceValue).alpha > .99f, "seated cartridge stays visible");
                        var card = (RectTransform)seated.FindProperty("cartridge").objectReferenceValue;
                        // Frame scheduling can stretch a coroutine past its nominal time; observe the actual seated pose.
                        if (Mathf.Abs(card.anchoredPosition.y - seated.FindProperty("insertPosition").vector2Value.y) >= 3) return;
                        capturedInsert = true; Capture(select, "03a-cartridge-seated"); return;
                    }
                    if (select.Phase != StageSelectController.SelectPhase.Zooming) return;
                    Require(capturedInsert, "seated cartridge observation");
                    if (select.GetComponentInChildren<Canvas>().transform.Find("Theatre").localScale.x < 1.25f) return;
                    Capture(select, "03-crt-zoom"); Next(); break;
                case 14:
                    if (SceneManager.GetActiveScene().name != "Stage1" || TitleStageTransition.IsTransitioning) return;
                    Require(sawZoom && sawLoading && sawReveal, "CRT zoom/load/reveal phases");
                    Require(!StageSelectController.IsEnteringStage && Mathf.Approximately(Time.timeScale, 1), "gate/time cleanup");
                    Require(UnityEngine.Object.FindObjectsByType<StageSelectController>(FindObjectsSortMode.None).Length == 0, "persistent theatre cleanup");
                    Next(); break;
                case 15:
                    var intro = UnityEngine.Object.FindAnyObjectByType<PlayerStartIntro>();
                    if (intro == null || intro.Phase != PlayerStartIntro.IntroPhase.Complete) return;
                    sawIntro = true;
                    Require(GameBgmController.Instance != null && GameBgmController.Instance.CurrentState == GameBgmController.BgmState.Stage, "stage BGM");
                    Require(UnityEngine.Object.FindObjectsByType<CRTFilterController>(FindObjectsSortMode.None).Length == 1, "one original gameplay CRT");
                    capturing = true; intro.StartCoroutine(Snapshot("04-stage1-start")); Next(); break;
                case 16:
                    Require(PinkJewelCollection.Current == null || PinkJewelCollection.Current.CollectedMask == 0, "clear test must not require collection pickups");
                    var goalPoint = UnityEngine.Object.FindAnyObjectByType<GoalPoint>();
                    Require(goalPoint != null, "stage goal crystal");
                    typeof(GoalPoint).GetMethod("ReachGoal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(goalPoint, null);
                    Require(StageSelectProgress.IsCleared("Stage1"), "actual goal callback persists clear milestone");
                    Next(); break;
                case 17:
                    if (select != null) { capturedBirth = false; Next(); break; }
                    UnityEngine.Object.FindAnyObjectByType<GoalMenuController>()?.LoadNextScene(); break;
                case 18:
                    Require(select.SelectedIndex == 1 && select.SelectedStage.IsUnlocked, "clear selects newly unlocked Stage2");
                    if(!capturedForeground && select.UnlockAssemblyProgress>.12f && select.UnlockAssemblyProgress<.4f)
                    {
                        int moving=0, below=0;
                        float centerY=((RectTransform)new SerializedObject(select).FindProperty("cartridge").objectReferenceValue).anchoredPosition.y;
                        foreach(var r in select.GetComponentsInChildren<RectTransform>())
                            if(r.name.StartsWith("Shard_") && r.localScale.x>1.1f)
                            { moving++; if(r.anchoredPosition.y<centerY) below++; }
                        Require(moving>=3 && below==moving,"crystal fragments rise from the lower foreground");
                        capturedForeground=true;Capture(select,"05b-foreground-fragments");return;
                    }
                    var growthView = new SerializedObject(select);
                    if (!capturedGrowth && select.UnlockAssemblyProgress > .97f)
                    {
                        Require(((CanvasGroup)growthView.FindProperty("crystalGroup").objectReferenceValue).alpha==0,
                            "the rectangular silhouette is formed by chips before the final image is shown");
                        capturedGrowth = true; Capture(select, "05a-crystal-growing"); return;
                    }
                    var fracture = new SerializedObject(select).FindProperty("cracks").objectReferenceValue as CanvasGroup;
                    if (select.Phase == StageSelectController.SelectPhase.Opening && fracture.alpha > .2f)
                    {
                        Require(select.SelectedStage.NeedsReveal, "reveal not acknowledged early");
                        Require(capturedGrowth, "progressive crystal growth observed");
                        Require(capturedForeground && sawFusionLight,"foreground fusion and white light observed");
                        Capture(select, "05-stage2-crystal-unlock"); Next();
                    }
                    break;
                case 19:
                    Require(select.SelectedStage.NeedsReveal, "interrupted reveal must remain pending");
                    select.Back(); Next(); break;
                case 20:
                    if (title == null || !title.InputReady) return;
                    title.OnStartPressed(); Next(); break;
                case 21:
                    if (select == null) return;
                    if(!capturedBurst && select.UnlockRelease>.18f && select.UnlockRelease<.7f)
                    { capturedBurst=true; Capture(select,"05c-crystal-release"); return; }
                    if(!capturedSettle && select.UnlockRelease>=1 && select.UnlockFocus>.2f && select.UnlockFocus<.8f)
                    { capturedSettle=true; Capture(select,"05d-unlock-afterglow"); return; }
                    if(!select.InputReady) return;
                    Require(capturedBurst && capturedSettle, "release and afterglow are visible before input resumes");
                    Require(select.SelectedIndex == 1 && !select.SelectedStage.NeedsReveal, "interrupted unlock replays and completes");
                    Capture(select, "06-stage2-unlocked"); Next(); break;
                case 22:
                    if (select != null) { select.Back(); return; }
                    if (title == null || !title.InputReady) return;
                    title.OnStartPressed(); Next(); break;
                case 23:
                    if (select == null || !select.InputReady) return;
                    Require(select.SelectedStage.IsUnlocked && !select.SelectedStage.NeedsReveal, "unlock persists / completed animation never replays");
                    Require(StageSelectProgress.CanonicalSceneName(select.SelectedStage.sceneName) == "Stage2"
                        && select.SelectedStage.CanLaunch, "unlocked cartridge launches the real Stage2 scene");
                    capturedInsert=false;
                    select.Confirm(); select.Confirm(); Next(); break;
                case 24:
                    if (select == null) return;
                    if (!capturedInsert && select.Phase == StageSelectController.SelectPhase.Inserting)
                    {
                        var seated = new SerializedObject(select);
                        var card = (RectTransform)seated.FindProperty("cartridge").objectReferenceValue;
                        if (Mathf.Abs(card.anchoredPosition.y-seated.FindProperty("insertPosition").vector2Value.y)>=3) return;
                        Require(((CanvasGroup)seated.FindProperty("cartridgeGroup").objectReferenceValue).alpha>.99f,"Stage2 cartridge remains seated and visible");
                        capturedInsert=true; Capture(select,"07-stage2-cartridge-seated"); return;
                    }
                    if (select.Phase != StageSelectController.SelectPhase.Zooming) return;
                    Require(capturedInsert,"Stage2 cartridge insertion before CRT zoom");
                    Next(); break;
                case 25:
                    if (StageSelectProgress.CanonicalSceneName(SceneManager.GetActiveScene().name) != "Stage2"
                        || TitleStageTransition.IsTransitioning) return;
                    var stage2Intro=UnityEngine.Object.FindAnyObjectByType<PlayerStartIntro>();
                    if (stage2Intro==null || stage2Intro.Phase!=PlayerStartIntro.IntroPhase.Complete) return;
                    Require(!StageSelectController.IsEnteringStage && Mathf.Approximately(Time.timeScale,1),"Stage2 transition/time cleanup");
                    Require(UnityEngine.Object.FindObjectsByType<StageSelectController>(FindObjectsSortMode.None).Length==0,"Stage2 theatre cleanup");
                    Require(UnityEngine.Object.FindAnyObjectByType<Player>().InputEnabled,"Stage2 player input restored");
                    Require(GameBgmController.Instance!=null && GameBgmController.Instance.CurrentState==GameBgmController.BgmState.Stage,"Stage2 stage BGM");
                    Require(UnityEngine.Object.FindObjectsByType<CRTFilterController>(FindObjectsSortMode.None).Length==1,"one Stage2 gameplay CRT");
                    capturing=true; stage2Intro.StartCoroutine(Snapshot("08-stage2-start")); Next(); break;
                case 26:
                    Require(!StageSelectProgress.IsCleared("Stage2"), "Stage2 starts uncleared");
                    var stage2Goal = UnityEngine.Object.FindAnyObjectByType<GoalPoint>();
                    Require(stage2Goal != null, "Stage2 goal crystal");
                    typeof(GoalPoint).GetMethod("ReachGoal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                        .Invoke(stage2Goal, null);
                    Require(StageSelectProgress.IsCleared("Stage2") && StageSelectProgress.IsCleared("Stage2 Comp"),
                        "the actual Stage2 goal writes the canonical clear milestone");
                    Next(); break;
                case 27:
                    if (select != null) { Next(); break; }
                    var stage2Result = UnityEngine.Object.FindAnyObjectByType<GoalMenuController>();
                    Require(stage2Result != null && stage2Result.IsGoalReached, "Stage2 shows its normal result");
                    var stage2View = new SerializedObject(stage2Result);
                    Require(!stage2View.FindProperty("showDemoEnding").boolValue
                        && ((StageSelectStage)stage2View.FindProperty("nextStage").objectReferenceValue)?.sceneName == "Stage3",
                        "Stage2 result leads to Stage3 with the demo ending disabled");
                    stage2Result.LoadNextScene(); break;
                case 28:
                    Require(select != null && select.SelectedStage.sceneName == "Stage3"
                        && select.SelectedStage.IsUnlocked, "Stage2 result selects the newly unlocked Stage3");
                    sawStage3Unlock |= select.IsUnlockPresentation;
                    if (!select.InputReady) return;
                    Require(sawStage3Unlock && StageSelectProgress.RevealCompleted("Stage3"),
                        "Stage3 runs and persists the existing cartridge reveal");
                    Require(select.SelectedStage.CanLaunch, "Stage3 is registered and launchable");
                    var stage3Number = (TMPro.TMP_Text)new SerializedObject(select).FindProperty("stageNumber").objectReferenceValue;
                    Require(stage3Number.text.StartsWith("STAGE 3"), "three-stage selection labels Stage3 explicitly");
                    Capture(select, "09-stage3-cartridge"); Next(); break;
                case 29:
                    select.Confirm(); select.Confirm(); Next(); break;
                case 30:
                    if (SceneManager.GetActiveScene().name != "Stage3" || TitleStageTransition.IsTransitioning) return;
                    var stage3Intro = UnityEngine.Object.FindAnyObjectByType<PlayerStartIntro>();
                    var stage3Title = UnityEngine.Object.FindAnyObjectByType<StageTitleUI>();
                    if (stage3Intro == null || stage3Intro.Phase != PlayerStartIntro.IntroPhase.Complete
                        || stage3Title == null || !stage3Title.IsShowing) return;
                    Require(UnityEngine.Object.FindAnyObjectByType<Player>().InputEnabled, "Stage3 player input restored");
                    Require(UnityEngine.Object.FindObjectsByType<CRTFilterController>().Length == 1,
                        "one Stage3 gameplay CRT");
                    Require(GameBgmController.Instance != null && GameBgmController.Instance.CurrentState == GameBgmController.BgmState.Stage,
                        "Stage3 stage BGM");
                    capturing = true; stage3Intro.StartCoroutine(Snapshot("10-stage3-start")); Next(); break;
                case 31:
                    if (Elapsed < .2) return;
                    var stage3Goal = UnityEngine.Object.FindAnyObjectByType<GoalPoint>();
                    Require(stage3Goal != null, "Stage3 has a goal crystal");
                    if (!stage3Goal.IsBroken)
                    {
                        stage3Goal.OnMorningStarHit(new MorningStarHitContext(
                            1, Vector2.zero, 0f, stage3Goal.transform.position, Vector2.right, 12f, 1f));
                        changedAt = EditorApplication.timeSinceStartup;
                        return;
                    }
                    Next(); break;
                case 32:
                    var stage3Result = UnityEngine.Object.FindAnyObjectByType<GoalMenuController>();
                    if (stage3Result == null || !stage3Result.IsGoalReached) return;
                    Require(StageSelectProgress.IsCleared("Stage3"), "Stage3 crystal writes the clear milestone");
                    var stage3View = new SerializedObject(stage3Result);
                    var demo = (GameObject)stage3View.FindProperty("demoEndingContent").objectReferenceValue;
                    Require(demo != null, "Stage3 reuses the demo ending content");
                    var returnButton = (UnityEngine.UI.Button)stage3View.FindProperty("titleButton").objectReferenceValue;
                    if (!demo.activeInHierarchy || !returnButton.gameObject.activeInHierarchy) return;
                    Require(Mathf.Approximately(Time.timeScale, 0f), "demo ending runs with gameplay paused");
                    capturing = true; stage3Result.StartCoroutine(Snapshot("11-stage3-demo-ending")); Next(); break;
                case 33:
                    if (title != null) { Next(); break; }
                    UnityEngine.Object.FindAnyObjectByType<GoalMenuController>()?.ReturnToTitle(); break;
                case 34:
                    if (title == null || !title.InputReady) return;
                    title.OnStartPressed(); Next(); break;
                case 35:
                    if (select == null || !select.InputReady) return;
                    Require(select.SelectedStage.sceneName == "Stage3" && select.SelectedStage.CanLaunch
                        && !select.SelectedStage.NeedsReveal && StageSelectProgress.IsCleared("Stage3"),
                        "after leaving and reopening select, the cleared Stage3 remains launchable without replaying the reveal");
                    var replayStatus = (TMPro.TMP_Text)new SerializedObject(select).FindProperty("status").objectReferenceValue;
                    Require(replayStatus.text == select.SelectedStage.clearedMessage, "cleared cartridge displays its replay status");
                    select.Confirm(); Next(); break;
                case 36:
                    if (SceneManager.GetActiveScene().name != "Stage3" || TitleStageTransition.IsTransitioning) return;
                    Require(StageSelectProgress.IsCleared("Stage3"), "replay preserves the Stage3 clear milestone");
                    SessionState.SetString(Key + "Result", "PASS: Stage1→Stage2→Stage3, locks and clears, all scene intros, Stage3 ending and replay; "
                        + SessionState.GetString(Key + "Glass", "") + "; errors=" + errors + "; warnings=" + warnings);
                    EditorApplication.isPlaying = false; break;
            }
        }
        catch (Exception exception)
        {
            SessionState.SetString(Key + "Result", "FAIL step " + step + ": " + exception.Message);
            Debug.LogException(exception); EditorApplication.isPlaying = false;
        }
    }
    private static bool MoveStarted(StageSelectController select, int destination, bool controlPressed, string control)
    {
        Require(Elapsed < 3, $"{control} did not start a switch (pressed={controlPressed}, phase={select.Phase}, index={select.SelectedIndex})");
        return select.Phase == StageSelectController.SelectPhase.Switching || select.SelectedIndex == destination;
    }

    private static void Capture(StageSelectController owner, string name)
    { capturing = true; owner.StartCoroutine(Snapshot(name)); }
    private static IEnumerator Snapshot(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
        UnityEngine.Object.Destroy(texture); capturing = false;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private static string VerifyGlassRendering()
    {
        var shader=Shader.Find("Hidden/IronBallGirl/StageSelectGlass");
        Require(shader!=null && !Array.Exists(ShaderUtil.GetShaderMessages(shader),message=>message.severity.ToString()=="Error"),"CRT glass shader compiles");
        var surface=Shader.Find("UI/IronBallGirl/StageSelectSurface");
        Require(surface!=null && !Array.Exists(ShaderUtil.GetShaderMessages(surface),message=>message.severity.ToString()=="Error"),"CRT housing shader compiles");
        var atmosphere=Shader.Find("UI/IronBallGirl/StageSelectAtmosphere");
        Require(atmosphere!=null && !Array.Exists(ShaderUtil.GetShaderMessages(atmosphere),message=>message.severity.ToString()=="Error"),"reflection/energy shader compiles");
        var material=new Material(shader);
        var source=new Texture2D(320,200,TextureFormat.RGBA32,false);
        var pixels=new Color[320*200];
        for(int y=0;y<200;y++) for(int x=0;x<320;x++) pixels[y*320+x]=x>=228&&x<=231?Color.white:Color.black;
        source.SetPixels(pixels);source.Apply();source.filterMode=FilterMode.Bilinear;
        var target=new RenderTexture(600,400,0,RenderTextureFormat.ARGB32);target.Create();
        var readback=new Texture2D(600,400,TextureFormat.RGBA32,false);
        var old=RenderTexture.active;
        try
        {
            material.SetFloat("_Curvature",.12f);material.SetFloat("_Brightness",1);
            material.SetVector("_FaceShape",new Vector4(.06f,30,0,0));
            material.SetVector("_GlassSize",new Vector4(620,400,30,0));
            Graphics.Blit(source,target,material);RenderTexture.active=target;
            readback.ReadPixels(new Rect(0,0,600,400),0,0);readback.Apply();
            float Center(int row)
            {
                float sum=0,weight=0;
                for(int x=300;x<565;x++){var pixel=readback.GetPixel(x,row);float w=pixel.r*pixel.a;sum+=x*w;weight+=w;}
                Require(weight>.2f,"CRT calibration stripe is rendered");return sum/weight;
            }
            float displacement=Mathf.Abs(Center(200)-Center(340));
            Require(displacement>4,"GPU radial barrel distortion is visible");
            int Top(int x) { for(int y=399;y>=200;y--) if(readback.GetPixel(x,y).a>.5f) return y; return 200; }
            int Right(int y) { for(int x=599;x>=300;x--) if(readback.GetPixel(x,y).a>.5f) return x; return 300; }
            int topBow=Top(300)-Top(540), sideBow=Right(200)-Right(340);
            Require(topBow>=4 && topBow<=15 && sideBow>=4 && sideBow<=18,"reference CRT has gently bowed edges rather than an oval outline");
            material.SetFloat("_Scanlines",.32f);material.SetFloat("_ScanlineCount",240);
            Graphics.Blit(Texture2D.grayTexture,target,material);
            readback.ReadPixels(new Rect(0,0,600,400),0,0);readback.Apply();
            float low=1,high=0;
            for(int y=40;y<360;y++){float v=readback.GetPixel(300,y).r;low=Mathf.Min(low,v);high=Mathf.Max(high,v);}
            Require(high-low>.035f,"GPU scanline contrast is visible");
            material.SetFloat("_Clear",.6f);Graphics.Blit(Texture2D.grayTexture,target,material);
            readback.ReadPixels(new Rect(0,0,600,400),0,0);readback.Apply();
            Require(readback.GetPixel(563,362).a>.99f,"CRT fills viewport corners at the end of the entry zoom");
            return "GPU glass: bowed edges="+topBow+"/"+sideBow+"px, warp="+displacement.ToString("F1")+"px, scanline contrast="+(high-low).ToString("F3");
        }
        finally
        {
            RenderTexture.active=old;target.Release();UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(source);UnityEngine.Object.DestroyImmediate(readback);UnityEngine.Object.DestroyImmediate(material);
        }
    }
}
