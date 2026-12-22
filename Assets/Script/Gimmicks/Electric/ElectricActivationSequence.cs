using UnityEngine;

/// <summary>受電の接続から仕掛けが開くまでの感電演出。受電判定と仕掛けの進捗は各コンポーネントが所有する。</summary>
[DefaultExecutionOrder(50), DisallowMultipleComponent]
public sealed class ElectricActivationSequence : MonoBehaviour
{
    [SerializeField] private ElectricReceiverCable receiver;
    [SerializeField] private ElectricDoor door;
    [SerializeField] private Player player;
    [SerializeField] private Sprite skeletonSprite;
    [SerializeField] private Sprite shockPoseSprite;
    [SerializeField] private Sprite receiverClampSprite;
    [SerializeField] private Material receiverClampMaterial;
    [SerializeField, Min(0.02f)] private float blinkInterval = 0.08f;
    [Header("Grand gate reveal (Stage2 only)")]
    [SerializeField] private bool showDoorReveal;
    [SerializeField] private CameraFollow revealCamera;
    [SerializeField, Min(0.01f)] private float focusDuration = 0.5f;
    [SerializeField, Min(0f)] private float fullOpenHold = 0.2f;
    [SerializeField, Min(0.01f)] private float returnDuration = 0.45f;
    [SerializeField, Min(0f)] private float framingMargin = 1f;
    private enum RevealPhase { Focus, Opening, Hold, Return }
    private RevealPhase phase;
    private bool revealing, focusFromClosed, finishing;
    private bool previousPauseBlocked, previousTimerPaused;
    private float phaseTime, previousTimeScale, returnLens, focusLens;
    private Vector3 returnPosition, focusPosition;
    private Camera lens;
    private PauseMenuController pause;
    private GoalMenuController timer;
    private GameOverMenuController gameOver;
    private PlayerHealth health;
    private SpriteRenderer body, shockVisual;
    private ElectricArcEffect shockArc;
    private AudioSource shockLoop;
    private bool active, committed, previousForceRenderingOff;
    private float elapsed;
    public bool IsPresenting => active;
    public bool IsRevealingDoor => revealing;
    internal bool UsesConnectionLeadIn => showDoorReveal && door != null && door.IsGrandGate;
    private bool MechanismAvailable => door != null && door.isActiveAndEnabled;
    private bool MechanismOpen => door != null && door.IsFullyOpen;
    public SpriteRenderer EffectSprite => shockVisual != null && shockVisual.enabled ? shockVisual : player != null ? player.BodySprite : null;

    private bool CanShowSkeleton => !UsesConnectionLeadIn
        || (receiver != null && receiver.ChargeProgress >= ElectricReceiverCable.ChainArrivalProgress);

    private void OnEnable()
    {
        if (receiver == null) receiver = GetComponent<ElectricReceiverCable>();
        if (receiver != null)
        {
            receiver.ConductionStarted += OnConductionStarted;
            receiver.ConductionEnded += OnConductionEnded;
            receiver.PowerStarted += OnPowerStarted;
        }
        if (door != null) door.FullyOpened += OnDoorFullyOpened;
        BindPlayer();
    }

    private void Start()
    {
        // Auto-resolved launchers are assigned by the receiver's Awake.
        if (player == null) BindPlayer();
        if (receiver != null && receiverClampSprite != null && receiverClampMaterial != null)
            receiver.ApplyClampAppearance(receiverClampSprite, receiverClampMaterial);
    }

    private void BindPlayer()
    {
        if (player == null && receiver != null && receiver.Launcher != null) player = receiver.Launcher.GetComponent<Player>();
        if (player != null)
        {
            player.ElectricStunEnded += Finish;
            health = player.GetComponent<PlayerHealth>();
            if (health != null) health.OnDead += Finish;
        }
    }

    private void Begin()
    {
        if (active || receiver == null || receiver.IsPowered || !MechanismAvailable
            || MechanismOpen || player == null || skeletonSprite == null || !player.TryBeginElectricStun(this)) return;
        body = player.BodySprite;
        if (body == null) { player.EndElectricStun(this); return; }
        if (shockVisual == null)
        {
            var visual = new GameObject("ElectricShockPose");
            // The body owns the stage filter; this runtime copy follows its material directly.
            visual.hideFlags = HideFlags.DontSave;
            visual.layer = body.gameObject.layer;
            visual.transform.SetParent(body.transform, false);
            shockVisual = visual.AddComponent<SpriteRenderer>();
            shockVisual.sprite = skeletonSprite;
            shockVisual.enabled = false;
            shockArc = gameObject.AddComponent<ElectricArcEffect>();
            shockLoop = visual.AddComponent<AudioSource>();
            shockLoop.playOnAwake = false;
            shockLoop.loop = true;
            shockLoop.volume = 0.26f;
            shockLoop.clip = GameplaySfx.Clip("ElectricStunLoop");
            var routing = OneShotAudioUtility.FindWorldImpactSource();
            if (routing != null) shockLoop.outputAudioMixerGroup = routing.outputAudioMixerGroup;
        }
        previousForceRenderingOff = body.forceRenderingOff;
        elapsed = 0f;
        committed = false;
        active = true;
    }

    private void OnConductionStarted()
    {
        focusFromClosed = MechanismAvailable && door.IsFullyClosed;
        Begin();
    }

    private void Update()
    {
        if (!active)
        {
            if (receiver != null && receiver.IsConducting && !receiver.IsPowered) Begin();
            return;
        }
        if (player == null || !player.IsElectricStunned || !player.isActiveAndEnabled || receiver == null || !receiver.isActiveAndEnabled
            || !MechanismAvailable || (health != null && (health.IsDead || health.IsRespawning)))
        { Finish(); return; }
        if (CanShowSkeleton)
            elapsed += revealing ? Time.unscaledDeltaTime : Time.deltaTime;
        if (revealing)
        {
            if (revealCamera == null || !revealCamera.isActiveAndEnabled || !revealCamera.IsEventControlledBy(this)
                || !Mathf.Approximately(Time.timeScale, 0f) || (pause != null && pause.IsPaused)
                || player.IsGoalInputBlocked || (timer != null && timer.IsGoalReached))
            { Finish(); return; }
            TickDoorReveal(Time.unscaledDeltaTime);
        }
        else if (committed && MechanismOpen) Finish();
    }

    internal bool TryGetShockAnchor(out Vector2 anchor)
    {
        anchor = default;
        if (!active || shockVisual == null || !shockVisual.enabled || shockPoseSprite == null) return false;
        // Both 128px frames put the chain eyelet at (21.5, 44.5) from bottom left.
        anchor = shockVisual.transform.TransformPoint(new Vector3(shockVisual.flipX ? 42.5f : -42.5f,
            shockVisual.flipY ? 19.5f : -19.5f) / shockVisual.sprite.pixelsPerUnit);
        return true;
    }

    private void LateUpdate()
    {
        if (!active || body == null || shockVisual == null) return;
        // The grand gate animates on unscaled time. Keep the loop through pose changes, not the lead-in.
        bool jolting = CanShowSkeleton && (revealing || Time.timeScale > 0f);
        if (jolting && !shockLoop.isPlaying && shockLoop.clip != null) shockLoop.Play();
        else if (!jolting && shockLoop.isPlaying) shockLoop.Stop();
        // Two quick jolts on contact, then leave room for the gate reveal.
        float beat = elapsed / Mathf.Max(0.02f, blinkInterval);
        float cycle = beat < 4f ? beat % 2f : (beat - 4f) % 5f;
        const float boneStart = 0.6f;
        bool showBones = cycle >= boneStart && cycle < 2.15f;
        shockVisual.sprite = showBones ? skeletonSprite : shockPoseSprite;
        bool visible = CanShowSkeleton && shockVisual.sprite != null;
        body.forceRenderingOff = previousForceRenderingOff || visible;
        shockVisual.enabled = visible && !previousForceRenderingOff;
        var ball = receiver.Launcher != null ? receiver.Launcher.BallBody : null;
        shockVisual.flipX = ball != null && shockPoseSprite != null
            ? body.transform.InverseTransformPoint(ball.transform.position).x > 0f : body.flipX;
        shockVisual.flipY = body.flipY;
        shockVisual.sharedMaterial = body.sharedMaterial;
        shockVisual.sortingLayerID = body.sortingLayerID;
        shockVisual.sortingOrder = body.sortingOrder + 2;
        shockVisual.color = body.color;
        float pixel = 1f / skeletonSprite.pixelsPerUnit;
        int pulse = beat < 4f ? (int)(beat / 2f) : 2 + (int)((beat - 4f) / 5f);
        float kick = beat < 2f ? 3f : 1f;
        float jolt = cycle < boneStart ? 1f : showBones ? -0.5f : 0f;
        shockVisual.transform.localPosition = new Vector3(Mathf.Round((pulse % 2 == 0 ? -1 : 1) * kick * jolt) * pixel,
            Mathf.Round(kick * Mathf.Max(0f, 1f - cycle / 2f)) * pixel, -0.01f);
        if (shockVisual.enabled)
            shockArc.DrawPlayerShock(shockVisual, pulse, cycle, receiver.EffectIntensity);
        else
            shockArc.Hide();
    }

    private void OnPowerStarted()
    {
        if (!active) return;
        committed = true;
        TryBeginDoorReveal();
        if (!revealing && door != null && door.ClosesAutomatically) Finish();
    }
    private void OnConductionEnded() { if (!committed) Finish(); }

    private void OnDoorFullyOpened()
    {
        if (revealing)
        {
            phase = RevealPhase.Hold;
            phaseTime = 0f;
        }
        else Finish();
    }

    private void TryBeginDoorReveal()
    {
        if (!showDoorReveal || !focusFromClosed || revealing || door == null || !door.IsGrandGate || !door.IsFullyClosed
            || player == null || player.IsGoalInputBlocked || Time.timeScale <= 0f) return;
        if (revealCamera == null && Camera.main != null) revealCamera = Camera.main.GetComponent<CameraFollow>();
        if (revealCamera == null || !revealCamera.isActiveAndEnabled) return;
        lens = revealCamera.GetComponent<Camera>();
        if (lens == null || !lens.orthographic) return;
        pause = FindInScene<PauseMenuController>();
        timer = FindInScene<GoalMenuController>();
        gameOver = FindInScene<GameOverMenuController>();
        if ((pause != null && pause.IsPaused) || (timer != null && timer.IsGoalReached)) return;
        if (!revealCamera.BeginEventControl(this)) return;
        if (!door.BeginPresentation(this)) { revealCamera.EndEventControl(this); return; }
        returnPosition = revealCamera.transform.position;
        returnLens = lens.orthographicSize;
        Bounds bounds = door.RevealBounds;
        var playerCollider = player.GetComponent<Collider2D>();
        if (playerCollider != null) bounds.Encapsulate(playerCollider.bounds);
        focusPosition = bounds.center;
        focusPosition.z = returnPosition.z;
        focusLens = Mathf.Max(returnLens, bounds.extents.y + framingMargin,
            (bounds.extents.x + framingMargin) / Mathf.Max(0.1f, lens.aspect));
        previousTimeScale = Time.timeScale;
        previousPauseBlocked = pause != null && pause.IsExternallyBlocked;
        previousTimerPaused = timer != null && timer.IsGimmickPresentationPaused;
        if (pause != null) pause.SetExternalPauseBlocked(true);
        if (timer != null) timer.SetGimmickPresentationPaused(true);
        phase = RevealPhase.Focus;
        phaseTime = 0f;
        revealing = true;
        Time.timeScale = 0f;
    }

    private void TickDoorReveal(float deltaTime)
    {
        phaseTime += Mathf.Max(0f, deltaTime);
        if (phase == RevealPhase.Focus)
        {
            float t = Ease(phaseTime / Mathf.Max(0.01f, focusDuration));
            revealCamera.SetEventFraming(this, Vector3.LerpUnclamped(returnPosition, focusPosition, t), Mathf.Lerp(returnLens, focusLens, t));
            if (phaseTime >= focusDuration) { phase = RevealPhase.Opening; phaseTime = 0f; }
        }
        else if (phase == RevealPhase.Opening)
        {
            revealCamera.SetEventFraming(this, focusPosition, focusLens);
            door.AdvancePresentation(this, deltaTime);
        }
        else if (phase == RevealPhase.Hold)
        {
            revealCamera.SetEventFraming(this, focusPosition, focusLens);
            if (phaseTime >= fullOpenHold) { phase = RevealPhase.Return; phaseTime = 0f; }
        }
        else
        {
            float t = Ease(phaseTime / Mathf.Max(0.01f, returnDuration));
            revealCamera.SetEventFraming(this, Vector3.LerpUnclamped(focusPosition, returnPosition, t), Mathf.Lerp(focusLens, returnLens, t));
            if (phaseTime >= returnDuration) Finish();
        }
    }

    private static float Ease(float value)
    {
        float t = Mathf.Clamp01(value);
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }

    private T FindInScene<T>() where T : Component
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            var component = root.GetComponentInChildren<T>(true);
            if (component != null) return component;
        }
        return null;
    }

    private void EndDoorReveal()
    {
        if (!revealing) return;
        bool terminalPresentation = (player != null && player.IsGoalInputBlocked)
            || (timer != null && timer.IsGoalReached)
            || (gameOver != null && gameOver.IsGameOver);
        bool keepClockStopped = terminalPresentation || (pause != null && pause.IsPaused);
        bool keepFraming = keepClockStopped
            || (health != null && (health.IsDead || health.IsRespawning))
            || (revealCamera != null && revealCamera.IsRespawnCameraHeld);
        if (door != null) door.EndPresentation(this);
        if (revealCamera != null && revealCamera.IsEventControlledBy(this))
        {
            if (!keepFraming) revealCamera.SetEventFraming(this, returnPosition, returnLens);
            revealCamera.EndEventControl(this);
        }
        if (timer != null) timer.SetGimmickPresentationPaused(previousTimerPaused);
        if (pause != null && !terminalPresentation) pause.SetExternalPauseBlocked(previousPauseBlocked);
        // Death/fall dissolve runs on scaled time; only an actual menu/goal owns a stopped clock.
        if (!keepClockStopped && Mathf.Approximately(Time.timeScale, 0f)) Time.timeScale = previousTimeScale;
        revealing = false;
    }

    private void Finish()
    {
        if (finishing || (!active && !revealing)) return;
        finishing = true;
        try
        {
            EndDoorReveal();
            active = false;
            if (shockLoop != null) shockLoop.Stop();
            if (body != null) body.forceRenderingOff = previousForceRenderingOff;
            if (shockVisual != null) shockVisual.enabled = false;
            if (shockArc != null) shockArc.Hide();
            if (player != null) player.EndElectricStun(this);
        }
        finally { finishing = false; }
    }

    private void OnDisable()
    {
        Finish();
        if (receiver != null)
        {
            receiver.ConductionStarted -= OnConductionStarted;
            receiver.ConductionEnded -= OnConductionEnded;
            receiver.PowerStarted -= OnPowerStarted;
        }
        if (door != null) door.FullyOpened -= OnDoorFullyOpened;
        if (player != null) player.ElectricStunEnded -= Finish;
        if (health != null) health.OnDead -= Finish;
    }

    private void OnDestroy() { if (shockVisual != null) Destroy(shockVisual.gameObject); }
}
