using System.Collections;

using UnityEngine;

using UnityEngine.InputSystem;

using UnityEngine.Serialization;



/// <summary>

/// 移動入力は Update で集約し、物理は FixedUpdate で適用。武器状態では横移動を止めない。

/// </summary>

public partial class Player : MonoBehaviour

{

    [Header("歩行（地上）")]

    [SerializeField, Tooltip("地上の横方向加速力")]

    private float _groundMoveForce = 70f;

    [SerializeField, Tooltip("地上の横減速（速度に比例）")]

    private float _groundLinearDragX = 8f;

    [SerializeField, Range(0.1f, 1f), Tooltip("鉄球のチャージ中だけ横移動へ掛ける倍率。0.9で通常より10%遅くなります")]
    private float _chargeMoveSpeedMultiplier = 0.9f;



    [Header("歩行（空中）")]

    [SerializeField, Range(0f, 1f), Tooltip("空中の加速力＝地上×この値")]

    private float _airMoveFactor = 0.1f;

    [SerializeField, Tooltip("空中の横減速")]

    private float _airLinearDragX = 1.5f;



    [Header("ジャンプ（Impulse）")]

    [SerializeField] private float _jumpSpeed = 8f;

    [SerializeField, Tooltip("コヨーテタイム（秒）")]

    private float _coyoteTime = 0.1f;

    [SerializeField, Tooltip("ジャンプバッファ（秒）")]

    private float _jumpBufferTime = 0.15f;



    [Header("ジャンプ物理")]

    [SerializeField] private float _fallGravityMultiplier = 4f;

    [SerializeField] private float _jumpCutMultiplier = 2f;

    [SerializeField, Tooltip("最大落下速度（負の値）")]

    private float _maxFallSpeed = -50f;



    [Header("接地判定")]

    [SerializeField, Tooltip("接地判定の基準にするPlayer本体Collider。未設定なら同じGameObjectから取得")]

    private Collider2D _groundCheckCollider;

    private CapsuleCollider2D _chargeContactCollider;

    [SerializeField, Tooltip("床として判定するLayer（現在のStage床はDefault / Walls）")]

    private LayerMask _groundLayers = (1 << 0) | (1 << 6);

    [SerializeField, Range(0.6f, 0.8f), Tooltip("本体Collider幅に対するGroundCheck幅")]

    private float _groundCheckWidthRatio = 0.72f;

    [SerializeField, Range(0.08f, 0.15f), Tooltip("GroundCheckの高さ（World Unit）")]

    private float _groundCheckHeight = 0.12f;

    [SerializeField, Range(0f, 0.05f), Tooltip("Collider最下端へ重ねるGroundCheckの厚み")]

    private float _groundCheckVerticalOverlap = 0.02f;

    [SerializeField, Min(0f), Tooltip("Tile境界などの瞬間的な判定抜けを吸収する時間。Coyote Timeとは別管理")]

    private float _groundedGraceTime = 0.05f;



    [Header("見た目")]

    [FormerlySerializedAs("_spriteRenderer")]
    [SerializeField, Tooltip("体の SpriteRenderer。未設定なら子の SpriteRenderer を使用")]
    private SpriteRenderer _bodySprite;
    [SerializeField, Range(0.1f, 1f), Tooltip("空中射出点滅の薄い側の不透明度。0にして完全には消しません。")]
    private float _airLaunchBlinkOpacity = 0.4f;
    private float _damageBlinkOpacity = 1f;
    private float _airBlinkOpacity = 1f;
    private float _bodyBaseAlpha = 1f;
    private SpriteRenderer _opacityRenderer;

    [SerializeField, Tooltip("flipX が使えない場合のみ Visual の localScale.x を反転")]
    private Transform _visualRoot;

    private Transform _weaponHandAnchor;
    private Vector3 _rightFacingHandAnchorLocalPosition;
    private bool _handAnchorFacingInitialized;
    private bool _weaponHandAnchorOverrideActive;
    private Vector3 _weaponHandAnchorOverrideRightLocalPosition;



    [Header("空中発射")]

    [SerializeField] private float _airLaunchBlinkDuration = 0.22f;

    [SerializeField] private float _airLaunchBlinkInterval = 0.05f;



    [Header("効果音")]

    [SerializeField] private AudioSource _sfxAudioSource;

    [SerializeField] private AudioSource _footstepAudioSource;

    [SerializeField] private AudioClip _jumpClip;

    [SerializeField] private AudioClip _footstepGrassClip;

    [SerializeField] private AudioClip[] _jumpVoiceClips;

    [SerializeField] private AudioClip _landingClip;

    [SerializeField, Range(0f, 1f)] private float _jumpVolume = 1f;

    [SerializeField, Range(0f, 1f)] private float _footstepVolume = 0.39f;

    [SerializeField, Range(0f, 1f)] private float _jumpVoiceVolume = 1f;

    [SerializeField, Range(0f, 1f)] private float _landingVolume = 0.55f;

    [SerializeField, Min(0f)] private float _footstepMinHorizontalSpeed = 0.1f;

    [SerializeField] private PlayerHealth _playerHealth;



    private Vector2 _moveInput;
    private Vector2 _actionMoveInput;
    private bool _goalInputBlocked;
    private bool _gimmickInputBlocked;

    private Rigidbody2D _rigid;
    private MorningStarLauncher _morningStarLauncher;
    private bool _bjump;

    private Animator _anim;

    private bool _wasGrounded;

    private bool _groundStateInitialized;

    private readonly Collider2D[] _groundCheckResults = new Collider2D[8];

    private readonly ContactPoint2D[] _enemySupportContacts = new ContactPoint2D[16];

    private bool _isGrounded;

    private bool _rawGrounded;

    private float _groundedGraceTimer;

    private float _coyoteTimer;

    private float _jumpBufferTimer;
    private float _trampolineJumpUntil = float.NegativeInfinity;
    private float _lastJumpPressedAt = float.NegativeInfinity;

    private bool _jumpHeld;

    private bool _backwardAim;

    private bool _hasAimTarget;

    private float _aimFacingWorldX;

    private Coroutine _airLaunchBlinkRoutine;

    private bool _facingRight = true;



    public float MoveInputX => _moveInput.x;

    public bool InputEnabled { get; private set; } = true;
    private bool _startIntroControlled;
    private bool _introGrounded;
    private Vector2 _introVelocity;

    /// <summary>入力だけを禁止する。演出中の物理所有権はSetStartIntroControlで切り替える。</summary>
    public void SetInputEnabled(bool enabled)
    {
        if (!enabled) EndLadderClimb();
        if (!enabled) EndItemDrink();
        if (!enabled) { EndElectricStun(); CancelEnemyHitReaction(); }
        InputEnabled = enabled;
        _actionMoveInput = Vector2.zero;
        _moveInput = Vector2.zero;
        _jumpHeld = false;
        _jumpBufferTimer = 0f;
        _trampolineJumpUntil = _lastJumpPressedAt = float.NegativeInfinity;
        _coyoteTimer = 0f;
    }

    public void SetStartIntroControl(bool active)
    {
        if (active) EndLadderClimb();
        if (active) EndItemDrink();
        _startIntroControlled = active;
        _bjump = false;
        _moveInput = Vector2.zero;
        if (!active)
        {
            RefreshGroundedState();
            _wasGrounded = IsGrounded;
            _groundStateInitialized = true;
            StopFootstepAudio();
        }
    }

    /// <summary>既存Animator・着地音・足音に演出の移動状態を渡す。</summary>
    public void SetStartIntroMotion(bool grounded, Vector2 velocity)
    {
        _introGrounded = grounded;
        _introVelocity = velocity;
    }

    public float MoveInputY => _moveInput.y;

    public bool FacingRight => _facingRight;
    public bool IsGoalInputBlocked => _goalInputBlocked;
    public bool IsGimmickInputBlocked => _gimmickInputBlocked;

    public void SetGimmickInputBlocked(bool blocked)
    {
        if (_gimmickInputBlocked == blocked) return;
        if (blocked) EndLadderClimb();
        if (blocked) EndItemDrink();
        _gimmickInputBlocked = blocked;
        if (_morningStarLauncher == null) _morningStarLauncher = GetComponent<MorningStarLauncher>();
        if (_morningStarLauncher != null) _morningStarLauncher.SetGimmickInputBlocked(blocked);
        if (!blocked) return;
        CancelEnemyHitReaction();
        _moveInput = _actionMoveInput = Vector2.zero;
        _jumpBufferTimer = 0f;
        _trampolineJumpUntil = _lastJumpPressedAt = float.NegativeInfinity;
        _jumpHeld = false;
        StopFootstepAudio();
    }

    public void SetGoalInputBlocked(bool blocked)
    {
        if (_goalInputBlocked == blocked)
            return;
        if (blocked) EndLadderClimb();
        if (blocked) EndItemDrink();
        _goalInputBlocked = blocked;
        if (_morningStarLauncher == null)
            _morningStarLauncher = GetComponent<MorningStarLauncher>();
        if (_morningStarLauncher != null)
            _morningStarLauncher.SetGoalInputBlocked(blocked);
        if (!blocked)
            return;
        CancelEnemyHitReaction();
        _moveInput = Vector2.zero;
        _actionMoveInput = Vector2.zero;
        _jumpBufferTimer = 0f;
        _trampolineJumpUntil = _lastJumpPressedAt = float.NegativeInfinity;
        _jumpHeld = false;
        StopFootstepAudio();
    }

    public Rigidbody2D Rigidbody2D => _rigid;
    public LayerMask GroundLayers => _groundLayers;

    internal void SetChargeContactActive(bool active)
    {
        if (!active)
        {
            if (_chargeContactCollider != null)
                _chargeContactCollider.enabled = false;
            return;
        }

        ResolveGroundCheckCollider();
        if (!(_groundCheckCollider is CapsuleCollider2D body) || !body.enabled)
            return;

        if (_chargeContactCollider == null)
        {
            var contactObject = new GameObject("Charge Contact");
            contactObject.layer = LayerMask.NameToLayer(PlayerColliderUtility.ChargeContactLayer);
            contactObject.transform.SetParent(body.transform, false);

            _chargeContactCollider = contactObject.AddComponent<CapsuleCollider2D>();
            _chargeContactCollider.excludeLayers = ~(_groundLayers.value | LayerMask.GetMask("Ignore Raycast"));
            // 押し返しだけを使い、追加判定からはトリガーや衝突イベントを送らない。
            _chargeContactCollider.contactCaptureLayers = 0;
        }

        _chargeContactCollider.sharedMaterial = body.sharedMaterial;
        _chargeContactCollider.direction = body.direction;
        _chargeContactCollider.offset = body.offset;
        // 接地や頭上のすき間を保つため、胴まわりだけ横に張り出す。
        _chargeContactCollider.size = Vector2.Scale(body.size, new Vector2(1.60f, 0.85f));
        _chargeContactCollider.enabled = true;
    }

    public bool IsGrounded => _startIntroControlled ? _introGrounded : _isGrounded;

    // 現在のジャンプ入力と重力から、指定の床に足が届くまでの目安を返す。
    internal float EstimateLandingTime(float feetAboveGround)
    {
        if (_rigid == null) return 0f;

        float gravity = -Physics2D.gravity.y;
        float risingGravity = gravity * (_rigid.gravityScale + (_jumpHeld ? 0f : _jumpCutMultiplier - 1f));
        float fallingGravity = gravity * (_rigid.gravityScale + _fallGravityMultiplier - 1f);
        if (risingGravity <= 0f || fallingGravity <= 0f) return 0f;

        float verticalSpeed = _rigid.linearVelocity.y;
        float upSpeed = Mathf.Max(0f, verticalSpeed);
        float downSpeed = Mathf.Min(0f, verticalSpeed);
        float riseTime = upSpeed / risingGravity;
        float drop = Mathf.Max(0f, feetAboveGround) + 0.5f * upSpeed * riseTime;
        float fallTime = (downSpeed + Mathf.Sqrt(downSpeed * downSpeed + 2f * fallingGravity * drop)) / fallingGravity;
        return riseTime + fallTime;
    }

    public event System.Action Landed;

    public event System.Action Jumped;

    public bool IsBackwardAim => _backwardAim;

    public Transform WeaponHandAnchor => _weaponHandAnchor;

    public Vector3 RightFacingHandAnchorLocalPosition => _rightFacingHandAnchorLocalPosition;

    /// <summary>
    /// Launch Poseなど、現在のSpriteだけに必要な手元位置を一時的に使用する。
    /// 右向き座標を受け取り、既存flipX方式と同じく左向きではXだけ反転する。
    /// </summary>
    public void SetWeaponHandAnchorPose(Vector2 rightFacingLocalPosition)
    {
        _weaponHandAnchorOverrideActive = true;
        _weaponHandAnchorOverrideRightLocalPosition = new Vector3(
            rightFacingLocalPosition.x,
            rightFacingLocalPosition.y,
            _rightFacingHandAnchorLocalPosition.z);
        ApplyWeaponHandAnchorFacing();
    }

    public void ClearWeaponHandAnchorPose()
    {
        _weaponHandAnchorOverrideActive = false;
        ApplyWeaponHandAnchorFacing();
    }

    /// <summary>
    /// 実射出方向へ体を向ける。SpriteRenderer.flipXと既存HandAnchor反転だけを更新し、
    /// Player Root / Visualのscaleは変更しない。ほぼ垂直なら現在方向を維持する。
    /// </summary>
    public bool SetLaunchFacing(float launchDirectionX, float horizontalThreshold = 0.1f)
    {
        if (Mathf.Abs(launchDirectionX) < Mathf.Max(0f, horizontalThreshold))
            return false;

        _facingRight = launchDirectionX > 0f;
        _backwardAim = false;

        SpriteRenderer sprite = ResolveBodySprite();
        if (sprite != null)
            sprite.flipX = !_facingRight;

        if (_anim != null && HasAnimatorParam("BackwardAim", AnimatorControllerParameterType.Bool))
            _anim.SetBool("BackwardAim", false);

        ApplyWeaponHandAnchorFacing();
        return true;
    }

    public AudioClip LastJumpVoiceClip { get; private set; }

    public int JumpVoicePlayCount { get; private set; }

    public int LandingSoundPlayCount { get; private set; }



    private void Awake()

    {

        _morningStarLauncher = GetComponent<MorningStarLauncher>();

        _rigid = GetComponent<Rigidbody2D>();

        // Fast chain travel must not tunnel through a thin barrier's center plane.
        if (_rigid != null) _rigid.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        ResolveGroundCheckCollider();

        if (_playerHealth == null)

            _playerHealth = GetComponent<PlayerHealth>();

    }



    private void OnEnable()

    {

        if (_playerHealth != null)
        {
            _playerHealth.OnDead += HandlePlayerDead;
            _playerHealth.OnDamaged += HandleLadderDamage;
        }

    }



    private void OnDisable()

    {
        EndLadderClimb();
        EndItemDrink();
        EndElectricStun();
        CancelEnemyHitReaction();
        _trampolineJumpUntil = _lastJumpPressedAt = float.NegativeInfinity;
        if (_airLaunchBlinkRoutine != null)
        {
            StopCoroutine(_airLaunchBlinkRoutine);
            _airLaunchBlinkRoutine = null;
        }
        _airBlinkOpacity = 1f;
        ApplyBlinkOpacity();

        if (_playerHealth != null)
        {
            _playerHealth.OnDead -= HandlePlayerDead;
            _playerHealth.OnDamaged -= HandleLadderDamage;
        }



        StopFootstepAudio();

    }



    private void Start()

    {

        if (_rigid == null)

            _rigid = GetComponent<Rigidbody2D>();

        _anim = GetComponent<Animator>();

        if (_bodySprite == null)

            _bodySprite = GetComponentInChildren<SpriteRenderer>();

        ResolveWeaponHandAnchor();

        _bjump = false;

        RefreshGroundedState();

        ConfigureAudioSources();

        ApplyMovementFacingVisual();

    }



    private void Update()

    {
        UpdateItemDrink();

        if (_startIntroControlled)
            _moveInput = _introGrounded ? new Vector2(Mathf.Clamp(_introVelocity.x, -1f, 1f), 0f) : Vector2.zero;
        else
            PollMovementInput();



        bool grounded = _startIntroControlled ? _introGrounded : IsGrounded;

        bool landedThisFrame = _groundStateInitialized
            && !_wasGrounded
            && grounded;

        if (_anim != null)
        {
            _anim.SetBool("Walk", !IsLadderClimbing && Mathf.Abs(_moveInput.x) > 0.01f);
            _anim.SetBool("Jump", !grounded);
            _anim.SetFloat("VerticalSpeed", _startIntroControlled ? _introVelocity.y : (_rigid != null ? _rigid.linearVelocity.y : 0f));

            if (landedThisFrame)
                _anim.SetTrigger("Land");
        }

        if (landedThisFrame)
        {
            PlayLandingSound();

            Landed?.Invoke();
        }

        _groundStateInitialized = true;
        _wasGrounded = grounded;



        UpdateFootstepAudio(grounded);



        RefreshBackwardAimFromMoveInput();

        UpdateMovementFacing();



        _coyoteTimer = Mathf.Max(0f, _coyoteTimer - Time.deltaTime);

        _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - Time.deltaTime);

    }



    private void FixedUpdate()

    {

        if (UpdateLadderMovement() || _startIntroControlled || IsElectricStunned || IsItemDrinking)
            return;

        RefreshGroundedState();

        bool grounded = IsGrounded;

        bool canJump = grounded || _coyoteTimer > 0f;



        bool trampolineInput = Time.time <= _trampolineJumpUntil && _rigid.linearVelocity.y > 0f;
        if (_jumpBufferTimer > 0f && ((canJump && !_bjump) || trampolineInput))

        {

            PerformJump(false);

        }



        ApplyHorizontalMovement(grounded);

        ApplyJumpGravity();

    }



    /// <summary>Input System コールバック＋キーボード直読み。武器中も毎フレーム更新。</summary>

    private void PollMovementInput()

    {
        if (_goalInputBlocked || _gimmickInputBlocked || IsElectricStunned || IsEnemyHitStunned || IsItemDrinking)
        {
            _moveInput = Vector2.zero;
            return;
        }

        if (!InputEnabled)
        {
            _moveInput = Vector2.zero;
            return;
        }

        float x = _actionMoveInput.x;
        float y = _actionMoveInput.y;



        Keyboard kb = Keyboard.current;

        if (kb != null)

        {

            float kx = 0f;

            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) kx -= 1f;

            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) kx += 1f;

            float ky = 0f;

            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) ky -= 1f;

            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) ky += 1f;

            if (Mathf.Abs(kx) > Mathf.Abs(x))

                x = kx;

            if (Mathf.Abs(ky) > Mathf.Abs(y))

                y = ky;

        }



        Gamepad pad = Gamepad.current;

        if (pad != null)

        {

            Vector2 stick = pad.leftStick.ReadValue();

            if (Mathf.Abs(stick.x) > Mathf.Abs(x))

                x = stick.x;

            if (Mathf.Abs(stick.y) > Mathf.Abs(y))

                y = stick.y;

        }



        x = Mathf.Clamp(x, -1f, 1f);
        y = Mathf.Clamp(y, -1f, 1f);
        _moveInput = new Vector2(x, y);

    }



    private void ApplyHorizontalMovement(bool grounded)

    {

        float h = _moveInput.x;

        float moveF = grounded ? _groundMoveForce : _groundMoveForce * _airMoveFactor;

        if (_morningStarLauncher != null && _morningStarLauncher.isActiveAndEnabled
            && _morningStarLauncher.State == MorningStarLauncher.MorningStarState.SpinCharging)
            moveF *= Mathf.Clamp01(_chargeMoveSpeedMultiplier);

        float baseDrag = grounded ? _groundLinearDragX : _airLinearDragX;

        if (Mathf.Abs(h) > 0.01f)

            _rigid.AddForce(
                new Vector2(h * moveF, 0f),
                ForceMode2D.Force);



        _rigid.AddForce(new Vector2(-_rigid.linearVelocity.x * baseDrag, 0f), ForceMode2D.Force);

    }



    private void ApplyJumpGravity()

    {

        float vy = _rigid.linearVelocity.y;

        if (vy < 0f)

        {

            float extra = Physics2D.gravity.y * (_fallGravityMultiplier - 1f);

            _rigid.AddForce(new Vector2(0f, extra * _rigid.mass), ForceMode2D.Force);

        }

        else if (vy > 0f && !_jumpHeld)

        {

            float extra = Physics2D.gravity.y * (_jumpCutMultiplier - 1f);

            _rigid.AddForce(new Vector2(0f, extra * _rigid.mass), ForceMode2D.Force);

        }



        if (_rigid.linearVelocity.y < _maxFallSpeed)

            _rigid.linearVelocity = new Vector2(_rigid.linearVelocity.x, _maxFallSpeed);

    }



    private void ConfigureAudioSources()

    {

        if (_footstepAudioSource == null)

            return;



        _footstepAudioSource.clip = _footstepGrassClip;

        _footstepAudioSource.loop = true;

        _footstepAudioSource.playOnAwake = false;

        _footstepAudioSource.volume = _footstepVolume;

    }



    private void UpdateFootstepAudio(bool grounded)

    {

        if (_footstepAudioSource == null || _rigid == null)

            return;



        bool isAlive = _playerHealth == null || !_playerHealth.IsDead;

        bool shouldPlay = grounded
            && !_goalInputBlocked && !_gimmickInputBlocked && !IsItemDrinking

            && !_bjump

            && isAlive

            && Mathf.Abs(_startIntroControlled ? _introVelocity.x : _rigid.linearVelocity.x) > _footstepMinHorizontalSpeed;



        if (shouldPlay)

        {

            if (!_footstepAudioSource.isPlaying && _footstepAudioSource.clip != null)

                _footstepAudioSource.Play();

        }

        else

        {

            StopFootstepAudio();

        }

    }



    private void StopFootstepAudio()

    {

        if (_footstepAudioSource != null && _footstepAudioSource.isPlaying)

            _footstepAudioSource.Stop();

    }



    private void PlayJumpSound()

    {

        if (_sfxAudioSource != null && _jumpClip != null)

            _sfxAudioSource.PlayOneShot(_jumpClip, _jumpVolume);

        AudioClip voiceClip = GetRandomJumpVoiceClip();
        if (_sfxAudioSource == null || voiceClip == null)
            return;

        _sfxAudioSource.PlayOneShot(voiceClip, _jumpVoiceVolume);
        LastJumpVoiceClip = voiceClip;
        JumpVoicePlayCount++;

    }



    private AudioClip GetRandomJumpVoiceClip()

    {

        if (_jumpVoiceClips == null || _jumpVoiceClips.Length == 0)
            return null;

        int validClipCount = 0;
        foreach (AudioClip clip in _jumpVoiceClips)
        {
            if (clip != null)
                validClipCount++;
        }

        if (validClipCount == 0)
            return null;

        int selectedIndex = Random.Range(0, validClipCount);
        foreach (AudioClip clip in _jumpVoiceClips)
        {
            if (clip == null)
                continue;
            if (selectedIndex-- == 0)
                return clip;
        }

        return null;

    }



    private void PlayLandingSound()

    {

        if (_sfxAudioSource == null || _landingClip == null)
            return;

        _sfxAudioSource.PlayOneShot(_landingClip, _landingVolume);
        LandingSoundPlayCount++;

    }



    private void HandlePlayerDead()

    {
        EndLadderClimb();
        EndItemDrink();
        EndElectricStun();
        CancelEnemyHitReaction();
        _trampolineJumpUntil = _lastJumpPressedAt = float.NegativeInfinity;

        StopFootstepAudio();

    }



    private void ResolveGroundCheckCollider()

    {

        if (_groundCheckCollider == null)

            _groundCheckCollider = GetComponent<Collider2D>();

    }



    private void RefreshGroundedState()

    {

        ResolveGroundCheckCollider();

        bool wasRawGrounded = _rawGrounded;

        bool risingFromJump = _bjump

            && _rigid != null

            && _rigid.linearVelocity.y > 0.05f;

        _rawGrounded = !risingFromJump && (CheckGroundOverlap() || CheckEnemySupport());



        if (_rawGrounded)

        {

            _groundedGraceTimer = _groundedGraceTime;

            _isGrounded = true;

            _coyoteTimer = 0f;

            if (_rigid == null || _rigid.linearVelocity.y <= 0.05f)

                _bjump = false;

            return;

        }



        if (wasRawGrounded && !_bjump)

            _coyoteTimer = Mathf.Max(_coyoteTimer, _coyoteTime);



        if (risingFromJump)

        {

            _groundedGraceTimer = 0f;

            _isGrounded = false;

            return;

        }



        _groundedGraceTimer = Mathf.Max(0f, _groundedGraceTimer - Time.fixedDeltaTime);

        _isGrounded = _groundedGraceTimer > 0f;

    }



    private bool CheckGroundOverlap()

    {

        if (_groundCheckCollider == null || !_groundCheckCollider.enabled)

            return false;



        GetGroundCheckBox(_groundCheckCollider.bounds, out Vector2 center, out Vector2 size);

        ContactFilter2D filter = new ContactFilter2D();

        filter.SetLayerMask(_groundLayers);

        filter.useTriggers = false;

        int hitCount = Physics2D.OverlapBox(center, size, 0f, filter, _groundCheckResults);



        for (int i = 0; i < hitCount; i++)

        {

            Collider2D hit = _groundCheckResults[i];

            _groundCheckResults[i] = null;

            if (hit != null && hit != _groundCheckCollider && !hit.transform.IsChildOf(transform))
            {
                OneWayPlatform oneWay = hit.GetComponentInParent<OneWayPlatform>();
                if (oneWay != null && !oneWay.SupportsPlayer(hit, _groundCheckCollider))
                    continue;

                return true;
            }

        }



        return false;

    }



    private bool CheckEnemySupport()
    {
        if (_groundCheckCollider == null || !_groundCheckCollider.enabled)
            return false;

        int contactCount = _groundCheckCollider.GetContacts(_enemySupportContacts);
        for (int contactIndex = 0; contactIndex < contactCount; contactIndex++)
        {
            ContactPoint2D contact = _enemySupportContacts[contactIndex];
            if (contact.normal.y <= 0.5f)
                continue;

            Collider2D other = contact.collider == _groundCheckCollider ? contact.otherCollider : contact.collider;
            if (other == null || other.isTrigger || other.transform.IsChildOf(transform))
                continue;

            EnemyHealth enemyHealth = other.GetComponentInParent<EnemyHealth>();
            if (enemyHealth != null && !enemyHealth.IsDeathHandled)
                return true;
        }

        return false;
    }

    private void GetGroundCheckBox(Bounds colliderBounds, out Vector2 center, out Vector2 size)

    {

        float width = Mathf.Max(0.01f, colliderBounds.size.x * _groundCheckWidthRatio);

        float height = Mathf.Max(0.01f, _groundCheckHeight);

        center = new Vector2(

            colliderBounds.center.x,

            colliderBounds.min.y - height * 0.5f + _groundCheckVerticalOverlap);

        size = new Vector2(width, height);

    }



    private void ClearGroundedStateForJump()

    {

        _rawGrounded = false;

        _isGrounded = false;

        _groundedGraceTimer = 0f;

    }



    private void OnValidate()

    {

        if (_groundLayers.value == 0)

            _groundLayers = LayerMask.GetMask("Default", "Walls");

        _groundCheckWidthRatio = Mathf.Clamp(_groundCheckWidthRatio, 0.6f, 0.8f);

        _groundCheckHeight = Mathf.Clamp(_groundCheckHeight, 0.08f, 0.15f);

        _groundCheckVerticalOverlap = Mathf.Clamp(_groundCheckVerticalOverlap, 0f, 0.05f);

        _groundedGraceTime = Mathf.Max(0f, _groundedGraceTime);

        ResolveGroundCheckCollider();

    }



    private void OnDrawGizmosSelected()

    {

        ResolveGroundCheckCollider();

        if (_groundCheckCollider == null)

            return;



        GetGroundCheckBox(_groundCheckCollider.bounds, out Vector2 center, out Vector2 size);

        Gizmos.color = Application.isPlaying && _isGrounded ? Color.green : Color.red;

        Gizmos.DrawWireCube(center, size);

    }



    public void _OnMove(InputAction.CallbackContext context)

    {
        if (_goalInputBlocked || _gimmickInputBlocked || IsElectricStunned || IsEnemyHitStunned || IsItemDrinking)
            return;

        if (!InputEnabled)
            return;

        Vector2 v = context.ReadValue<Vector2>();

        _actionMoveInput = v;

    }



    public void _OnJump(InputAction.CallbackContext context)

    {
        if (_goalInputBlocked || _gimmickInputBlocked || IsElectricStunned || IsEnemyHitStunned || IsItemDrinking)
            return;

        if (!InputEnabled)
            return;

        if (context.performed)

        {

            _jumpHeld = true;
            _lastJumpPressedAt = Time.time;

            if (IsLadderClimbing)
            {
                EndLadderClimb();
                PerformJump(true);
                return;
            }
            if (_morningStarLauncher != null && _morningStarLauncher.TryReleaseMagnetForJump())
            {
                PerformMagnetJump();
                return;
            }

            _jumpBufferTimer = _jumpBufferTime;

        }

        else if (context.canceled)

        {

            _jumpHeld = false;

        }

    }

    private void PerformJump(bool clearExistingVelocity)
    {
        if (_rigid == null)
            return;

        if (clearExistingVelocity)
            _rigid.linearVelocity = Vector2.zero;

        ApplyJumpImpulse(_jumpSpeed);
    }

    private void PerformMagnetJump()
    {
        if (_rigid == null)
            return;

        if (IsGrounded)
        {
            PerformJump(true);
            return;
        }

        // 横の勢いを引き継ぐ。振り上がり中は通常の半分を足し、
        // 静止・下降中でも通常ジャンプと同じ初速まで持ち上げる。
        float impulseToReachJumpSpeed = _jumpSpeed - _rigid.linearVelocity.y * _rigid.mass;
        float upwardImpulse = Mathf.Max(_jumpSpeed * 0.5f, impulseToReachJumpSpeed);
        ApplyJumpImpulse(upwardImpulse);
    }

    private void ApplyJumpImpulse(float upwardImpulse)
    {
        _rigid.AddForce(Vector2.up * upwardImpulse, ForceMode2D.Impulse);
        StopFootstepAudio();
        PlayJumpSound();
        Jumped?.Invoke();
        _bjump = true;
        ClearGroundedStateForJump();
        _jumpBufferTimer = 0f;
        _trampolineJumpUntil = float.NegativeInfinity;
        _coyoteTimer = 0f;
    }

    /// <summary>トランポリン接触の前後だけ追加ジャンプを受け付ける。速度の適用はPlayerが所有する。</summary>
    public void BeginTrampolineJumpInput(float window)
    {
        if (!InputEnabled || _goalInputBlocked || _gimmickInputBlocked || _startIntroControlled || IsElectricStunned || IsEnemyHitStunned || IsItemDrinking || IsLadderClimbing) return;
        _trampolineJumpUntil = Time.time + Mathf.Max(0f, window);
        if (Time.time - _lastJumpPressedAt <= window)
            _jumpBufferTimer = Mathf.Max(_jumpBufferTimer, Time.fixedDeltaTime * 2f);
    }



    public void ApplyExternalImpulse(Vector2 worldImpulse, ForceMode2D mode = ForceMode2D.Impulse)

    {

        if (_rigid == null || IsElectricStunned || IsItemDrinking) return;

        EndLadderClimb();
        _rigid.AddForce(worldImpulse, mode);

    }



    public void ApplyMorningStarBounce(float upwardImpulse)

    {

        if (_rigid == null || IsElectricStunned) return;

        EndLadderClimb();
        _rigid.AddForce(Vector2.up * upwardImpulse, ForceMode2D.Impulse);

    }



    public void SetAimFacing(float aimWorldX, bool backwardAim)

    {

        _hasAimTarget = true;

        _aimFacingWorldX = aimWorldX;

        _backwardAim = backwardAim;

        if (_anim != null && HasAnimatorParam("BackwardAim", AnimatorControllerParameterType.Bool))

            _anim.SetBool("BackwardAim", backwardAim);

        UpdateMovementFacing();

    }



    public void ClearAimFacing()

    {

        _hasAimTarget = false;

        _backwardAim = false;

        if (_anim != null && HasAnimatorParam("BackwardAim", AnimatorControllerParameterType.Bool))

            _anim.SetBool("BackwardAim", false);

        UpdateMovementFacing();

    }



    public void PlayAirLaunchBlink()

    {

        if (ResolveBodySprite() == null) return;

        if (_airLaunchBlinkRoutine != null)

            StopCoroutine(_airLaunchBlinkRoutine);

        _airLaunchBlinkRoutine = StartCoroutine(AirLaunchBlinkRoutine());

    }



    private void RefreshBackwardAimFromMoveInput()

    {

        if (!_hasAimTarget) return;



        float moveX = _moveInput.x;

        if (Mathf.Abs(moveX) < 0.01f) return;



        float aimDirX = _aimFacingWorldX - transform.position.x;

        if (Mathf.Abs(aimDirX) < 0.01f) return;



        bool backward = Mathf.Sign(moveX) != Mathf.Sign(aimDirX);

        if (backward == _backwardAim) return;



        _backwardAim = backward;

        if (_anim != null && HasAnimatorParam("BackwardAim", AnimatorControllerParameterType.Bool))

            _anim.SetBool("BackwardAim", backward);

    }



    private void UpdateMovementFacing()

    {

        // 通常のHook/SwingとLaunch Poseでは向きを保持。敵磁力中は移動方向へ向き直れる。
        if (_morningStarLauncher != null
            && !_morningStarLauncher.IsEnemyMagnetPulling
            && (_morningStarLauncher.IsHookedState || _morningStarLauncher.IsLaunchPoseActive))
        {
            ApplyMovementFacingVisual();
            return;
        }

        float moveX = _moveInput.x;

        if (moveX > 0.01f)

            _facingRight = true;

        else if (moveX < -0.01f)

            _facingRight = false;



        ApplyMovementFacingVisual();

    }



    private SpriteRenderer ResolveBodySprite()

    {

        if (_bodySprite != null)

            return _bodySprite;

        return GetComponentInChildren<SpriteRenderer>();

    }

    public SpriteRenderer BodySprite => ResolveBodySprite();

    /// <summary>被弾と空中射出が重なっても、同じ表示所有者が薄い側の不透明度を採用する。</summary>
    public void SetDamageBlinkOpacity(float opacity)
    {
        _damageBlinkOpacity = Mathf.Clamp(opacity, 0.1f, 1f);
        ApplyBlinkOpacity();
    }

    private void ApplyBlinkOpacity()
    {
        SpriteRenderer sprite = ResolveBodySprite();
        if (sprite == null) return;
        if (_opacityRenderer != sprite)
        {
            _opacityRenderer = sprite;
            _bodyBaseAlpha = sprite.color.a;
        }
        Color color = sprite.color;
        color.a = _bodyBaseAlpha * Mathf.Min(_damageBlinkOpacity, _airBlinkOpacity);
        sprite.color = color;
        sprite.enabled = true;
    }



    private void ApplyMovementFacingVisual()

    {

        SpriteRenderer sprite = ResolveBodySprite();

        if (sprite != null)

        {

            sprite.flipX = !_facingRight;

        }

        else if (_visualRoot != null)

        {

            Vector3 scale = _visualRoot.localScale;

            float absX = Mathf.Abs(scale.x);

            if (absX < 1e-4f)

                absX = 1f;

            scale.x = _facingRight ? absX : -absX;

            _visualRoot.localScale = scale;

        }



        ApplyWeaponHandAnchorFacing();

    }



    private void ResolveWeaponHandAnchor()

    {

        MorningStarLauncher launcher = GetComponent<MorningStarLauncher>();
        Transform resolvedAnchor = launcher != null ? launcher.HandAnchor : null;

        if (resolvedAnchor == null || resolvedAnchor == transform)
            resolvedAnchor = transform.Find("HandAnchor");

        if (resolvedAnchor == null || resolvedAnchor == transform)
            return;

        _weaponHandAnchor = resolvedAnchor;
        _rightFacingHandAnchorLocalPosition = resolvedAnchor.localPosition;
        _handAnchorFacingInitialized = true;

    }



    private void ApplyWeaponHandAnchorFacing()

    {

        if (!_handAnchorFacingInitialized || _weaponHandAnchor == null)
            return;

        Vector3 localPosition = _weaponHandAnchorOverrideActive
            ? _weaponHandAnchorOverrideRightLocalPosition
            : _rightFacingHandAnchorLocalPosition;
        localPosition.x = _facingRight
            ? localPosition.x
            : -localPosition.x;
        _weaponHandAnchor.localPosition = localPosition;

    }



    private IEnumerator AirLaunchBlinkRoutine()

    {

        SpriteRenderer sprite = ResolveBodySprite();

        if (sprite == null)

        {

            _airLaunchBlinkRoutine = null;

            yield break;

        }



        float elapsed = 0f;

        float interval = Mathf.Max(0.01f, _airLaunchBlinkInterval);
        var wait = new WaitForSeconds(interval);
        bool dimmed = false;

        while (elapsed < _airLaunchBlinkDuration)

        {

            dimmed = !dimmed;
            _airBlinkOpacity = dimmed ? Mathf.Clamp(_airLaunchBlinkOpacity, 0.1f, 1f) : 1f;
            ApplyBlinkOpacity();

            yield return wait;

            elapsed += interval;

        }



        _airBlinkOpacity = 1f;
        ApplyBlinkOpacity();

        _airLaunchBlinkRoutine = null;

    }



    private static bool HasAnimatorParam(Animator anim, string name, AnimatorControllerParameterType type)

    {

        if (anim == null || anim.runtimeAnimatorController == null) return false;

        foreach (AnimatorControllerParameter p in anim.parameters)

        {

            if (p.name == name && p.type == type) return true;

        }

        return false;

    }



    private bool HasAnimatorParam(string name, AnimatorControllerParameterType type)

        => HasAnimatorParam(_anim, name, type);

}


