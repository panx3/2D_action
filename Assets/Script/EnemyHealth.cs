using System.Collections;
using System;
using UnityEngine;

/// <summary>
/// 敵のHP、モーニングスター被弾、物理ギミックによる圧殺を管理する。
/// </summary>
[DisallowMultipleComponent]
public class EnemyHealth : MonoBehaviour, IMorningStarHitReceiver
{
    [SerializeField, Min(1)] private int maxHp = 3;
    [SerializeField, Min(0), Tooltip("0は従来どおり。1なら強い鉄球でも確定被弾1回につきHPを1だけ減らす。")]
    private int maxDamagePerHit;
    [SerializeField, Min(0.01f)] private float knockbackResistance = 1f;
    [SerializeField, Tooltip("鉄球の確定被弾で物理ノックバックを加えない。")]
    private bool suppressMorningStarKnockback;
    [SerializeField] private bool destroyOnDeath = true;
    [SerializeField] private float hitStunDuration = 0.18f;
    [SerializeField] private float maxKnockbackSpeed = 8f;
    [SerializeField] private bool freezeRotationOnHit = true;
    [SerializeField] private bool stopAngularVelocityOnHit = true;
    [SerializeField] private bool debugLog;

    [Header("Hit Feedback (Optional)")]
    [SerializeField, Min(0f), Tooltip("受信側の連続被弾防止。最大HPが2以上の敵は、未設定の0でも0.5秒を使用します。")]
    private float hitInvincibleDuration = 0.5f;
    [SerializeField, Min(0f), Tooltip("鉄球が命中した時の最短ヒットストップ秒数。0は鉄球側の設定を使う。")]
    private float minimumMorningStarHitStop;
    [SerializeField, Min(0f)] private float hitFlashDuration;
    [SerializeField, Min(0.01f)] private float hitFlashInterval = 0.06f;
    [SerializeField] private SpriteRenderer hitFlashRenderer;

    [Header("Death Behaviour")]
    [SerializeField, Tooltip("撃破時に停止する巡回などのComponent。Enemyは従来どおり自動停止。")]
    private Behaviour[] disableOnDeath;

    [Header("Hit SFX")]
    [SerializeField] private AudioSource hitAudioSource;
    [SerializeField] private AudioClip morningStarHitClip;
    [SerializeField, Range(0f, 1f)] private float morningStarHitVolume = 0.9f;
    [SerializeField] private AudioClip defeatClip;
    [SerializeField, Range(0f, 1f)] private float defeatVolume = 0.9f;
    // Keep combat impacts close to the scrap break level across the play area.
    private const float ImpactFullDistance = 9f;
    private const float ImpactRange = 16f;

    [Header("Death Fragment")]
    [SerializeField] private GameObject fragmentPrefab;
    [SerializeField, Min(0)] private int fragmentCount = 10;
    [SerializeField, Min(0f)] private float fragmentSpread = 0.3f;
    [SerializeField, Min(0f)] private float minFragmentForce = 1.5f;
    [SerializeField, Min(0f)] private float maxFragmentForce = 3f;
    [SerializeField, Min(0f)] private float fragmentLifeTime = 2f;
    [SerializeField, Min(0f), Tooltip("敵破片の初期位置と飛ぶ強さの共通倍率。壁の破片には影響しない。")]
    private float fragmentScatterScale = 1.15f;
    [SerializeField, Range(0f, 2f), Tooltip("命中方向からの散り幅。従来は0.8。")]
    private float fragmentDirectionSpread = 1.1f;

    private int _currentHp;
    private Rigidbody2D _rigidbody2D;
    private float _hitStunTimer;
    private bool _deathHandled;
    private Vector2 _lastImpactDirection = Vector2.right;
    private float _lastDamageTime = float.NegativeInfinity;
    private MorningStarLauncher _lastDamageThrowSource;
    private uint _lastDamageThrowSequence;
    private Coroutine _hitFlashRoutine;
    private bool _rendererWasEnabled;
    private IEnemyDeathGuard _deathGuard;
    private IEnemyMorningStarHitGuard _morningStarHitGuard;
    private IEnemyMorningStarDamageModifier _morningStarDamageModifier;
    private MorningStarHitContext _pendingDeathHit;
    public bool IsDeathPending { get; private set; }

    public int CurrentHp => _currentHp;
    public int MaxHp => maxHp;
    public float HitInvincibleDuration => hitInvincibleDuration > 0f ? hitInvincibleDuration : maxHp >= 2 ? 0.5f : 0f;
    public bool IsHitStunned => _hitStunTimer > 0f;
    public bool IsDeathHandled => _deathHandled;
    public int HitSoundPlayCount { get; private set; }
    // 確定した被弾だけをAI/表示へ通知する。HP・ノックバックの所有者はこのComponent。
    public event Action<MorningStarHitContext, bool> HitConfirmed;
    public event Action HealthReset;

    private void Awake()
    {
        _currentHp = maxHp;
        _rigidbody2D = GetComponent<Rigidbody2D>();
        _deathGuard = GetComponent<IEnemyDeathGuard>();
        _morningStarHitGuard = GetComponent<IEnemyMorningStarHitGuard>();
        _morningStarDamageModifier = GetComponent<IEnemyMorningStarDamageModifier>();
        if (hitFlashRenderer == null && hitFlashDuration > 0f)
            hitFlashRenderer = GetComponentInChildren<SpriteRenderer>();
        if (hitAudioSource == null)
            hitAudioSource = OneShotAudioUtility.FindWorldImpactSource();
        if (_rigidbody2D != null)
        {
            _rigidbody2D.freezeRotation = true;
            _rigidbody2D.angularVelocity = 0f;
        }
        // 旧配置や実行時生成の敵にも、既定のゲージ表示を補う。
        if (maxHp >= 2 && !TryGetComponent<EnemyDamageFeedback>(out _))
            EnemyDamageFeedback.AddWithAutomaticGaugePosition(gameObject);
    }

    private void FixedUpdate()
    {
        if (_hitStunTimer > 0f)
        {
            ClampKnockbackSpeed();
            _hitStunTimer = Mathf.Max(0f, _hitStunTimer - Time.fixedDeltaTime);
        }

        if (_rigidbody2D != null && stopAngularVelocityOnHit)
            _rigidbody2D.angularVelocity = 0f;
    }

    public void OnMorningStarHit(MorningStarHitContext context) => ReceiveMorningStarHit(context);

    internal bool ReceiveMorningStarHit(MorningStarHitContext context)
    {
        if (!isActiveAndEnabled) return false;

        // 敵磁力に支配されている鉄球はマグトムシ自身への攻撃にならない。
        if (context.Source != null && context.Source.IsEnemyMagnetPulling
            && GetComponent<Magutomushi>() != null) return false;

        // ガードは確定被弾とは別に処理し、正面を弾いた直後でも背後からは攻撃できる。
        if (_morningStarHitGuard != null && _currentHp > 0 && !IsDeathPending
            && context.Damage > 0 && _morningStarHitGuard.TryGuardMorningStarHit(context))
            return true;

        ApplyHit(context, false, true);
        return false;
    }

    /// <summary>圧殺は通常攻撃のダメージ上限・被弾無敵と別に、既存の撃破経路へ流す。</summary>
    public bool TryCrush(Vector2 impactPoint, Vector2 impactVelocity)
    {
        if (!isActiveAndEnabled || _currentHp <= 0 || _deathHandled)
            return false;
        ApplyHit(new MorningStarHitContext(_currentHp, Vector2.zero, 0f, impactPoint,
            impactVelocity.normalized, impactVelocity.magnitude, 1f), true);
        return _deathHandled;
    }

    public void TakeExplosionDamage(int damage, Vector2 impulse, Vector2 impactPoint)
        => TakeExplosionDamage(damage, impulse, impactPoint, false);

    internal void TakeExplosionDamage(int damage, Vector2 impulse, Vector2 impactPoint, bool lethal)
    {
        if (!isActiveAndEnabled) return;
        ApplyHit(new MorningStarHitContext(damage, impulse, 0f, impactPoint,
            impulse.normalized, impulse.magnitude, 1f), false, false, lethal);
    }

    private void ApplyHit(MorningStarHitContext context, bool crushing, bool morningStar = false, bool lethalExplosion = false)
    {
        bool guardDeath = _deathGuard != null && _deathGuard.DeferDeath;
        MorningStarLauncher source = morningStar ? context.Source : null;
        uint throwSequence = source != null ? source.ActiveThrowSequence : 0u;
        // 同じ鉄球の別の投擲は独立した攻撃として扱う。
        bool newThrow = throwSequence != 0 && _lastDamageThrowSequence != 0
            && source == _lastDamageThrowSource && throwSequence != _lastDamageThrowSequence;
        bool bypassInvincibility = lethalExplosion || (crushing && !guardDeath) || newThrow;
        if (_currentHp <= 0 || IsDeathPending || context.Damage <= 0
            || (!bypassInvincibility && Time.time - _lastDamageTime < HitInvincibleDuration))
            return;

        _lastDamageTime = Time.time;
        _lastDamageThrowSource = throwSequence != 0 ? source : null;
        _lastDamageThrowSequence = throwSequence;
        int damage = crushing || lethalExplosion ? _currentHp
            : maxDamagePerHit > 0 ? Mathf.Min(context.Damage, maxDamagePerHit) : context.Damage;
        if (morningStar && _morningStarDamageModifier != null)
            damage = Mathf.Max(0, _morningStarDamageModifier.ModifyMorningStarDamage(context, damage, _currentHp));
        _currentHp = Mathf.Max(0, _currentHp - damage);
        IsDeathPending = _currentHp == 0 && guardDeath;
        if (IsDeathPending) _pendingDeathHit = context;
        // 無敵・撃破済みの接触では止めず、実際にダメージを受けた時だけ通知する。
        if (context.Source != null)
        {
            float hitStop = morningStar ? Mathf.Max(context.HitStopSeconds, minimumMorningStarHitStop)
                : context.HitStopSeconds;
            context.Source.PlayEnemyHitStop(hitStop, _currentHp <= 0);
        }
        // Leave room for the shattering sound when the same strike kills the enemy.
        float hitGain = morningStarHitVolume * EnemySfx.Gain(transform.position, ImpactRange, fullDistance: ImpactFullDistance);
        if (_currentHp <= 0 && !IsDeathPending && defeatClip != null) hitGain *= 0.65f;
        if ((morningStar || crushing) && OneShotAudioUtility.Play2D(hitAudioSource, morningStarHitClip,
            hitGain, transform.position))
            HitSoundPlayCount++;

        if (debugLog)
            Debug.Log($"Enemy hit damage={context.Damage}");

        if (context.ImpactDirection.sqrMagnitude > 0.0001f)
            _lastImpactDirection = context.ImpactDirection.normalized;
        else if (context.KnockbackImpulse.sqrMagnitude > 0.0001f)
            _lastImpactDirection = context.KnockbackImpulse.normalized;

        // 移動AIが自分の駆動速度を解除してから、既存の被弾Impulseを適用する。
        HitConfirmed?.Invoke(context, _currentHp <= 0 && !IsDeathPending);
        if (_rigidbody2D != null)
        {
            if (freezeRotationOnHit)
                _rigidbody2D.freezeRotation = true;
            if (stopAngularVelocityOnHit)
                _rigidbody2D.angularVelocity = 0f;

            if ((!morningStar || !suppressMorningStarKnockback) && context.KnockbackImpulse.sqrMagnitude > 0.0001f)
            {
                _rigidbody2D.AddForce(context.KnockbackImpulse / knockbackResistance, ForceMode2D.Impulse);
                ClampKnockbackSpeed();
            }

            if (stopAngularVelocityOnHit)
                _rigidbody2D.angularVelocity = 0f;
        }

        _hitStunTimer = hitStunDuration;

        if (_currentHp <= 0 && !IsDeathPending)
            HandleDeath();
        else if (hitFlashDuration > 0f && hitFlashRenderer != null)
        {
            StopHitFlash();
            _rendererWasEnabled = hitFlashRenderer.enabled;
            _hitFlashRoutine = StartCoroutine(HitFlash());
        }
    }

    private IEnumerator HitFlash()
    {
        float elapsed = 0f;
        float interval = Mathf.Max(0.01f, hitFlashInterval);
        while (elapsed < hitFlashDuration)
        {
            hitFlashRenderer.enabled = !hitFlashRenderer.enabled;
            yield return new WaitForSeconds(interval);
            elapsed += interval;
        }
        hitFlashRenderer.enabled = _rendererWasEnabled;
        _hitFlashRoutine = null;
    }

    public void CompleteDeferredDeath()
    {
        if (!IsDeathPending || _deathHandled) return;
        IsDeathPending = false;
        HitConfirmed?.Invoke(_pendingDeathHit, true);
        HandleDeath();
    }

    private void StopHitFlash()
    {
        if (_hitFlashRoutine == null)
            return;
        StopCoroutine(_hitFlashRoutine);
        _hitFlashRoutine = null;
        if (hitFlashRenderer != null)
            hitFlashRenderer.enabled = _rendererWasEnabled;
    }

    private void OnDisable()
    {
        StopHitFlash();
    }

    private void ClampKnockbackSpeed()
    {
        if (_rigidbody2D == null || maxKnockbackSpeed <= 0f)
            return;

        Vector2 velocity = _rigidbody2D.linearVelocity;
        if (velocity.sqrMagnitude > maxKnockbackSpeed * maxKnockbackSpeed)
            _rigidbody2D.linearVelocity = velocity.normalized * maxKnockbackSpeed;
    }

    private void HandleDeath()
    {
        if (_deathHandled)
            return;

        _deathHandled = true;
        StopHitFlash();

        if (defeatClip != null)
            EnemySfx.PlayClip(defeatClip, transform.position, defeatVolume, ImpactRange, ImpactFullDistance);

        if (debugLog)
            Debug.Log($"[EnemyHealth] HandleDeath on {name}", this);

        // 配置用Rootと表示用の子の原点は一致するとは限らない。
        Vector3 fragmentOrigin = hitFlashRenderer != null
            ? hitFlashRenderer.bounds.center : transform.position;
        DisableAfterDeath();
        FragmentBurst2D.Spawn(
            fragmentPrefab,
            fragmentOrigin,
            _lastImpactDirection,
            fragmentCount,
            fragmentSpread * fragmentScatterScale,
            minFragmentForce * fragmentScatterScale,
            maxFragmentForce * fragmentScatterScale,
            fragmentLifeTime,
            fragmentDirectionSpread, playDebrisSound: true);

        if (destroyOnDeath)
        {
            Destroy(gameObject);
            return;
        }

        gameObject.SetActive(false);
    }

    private void DisableAfterDeath()
    {
        Enemy movement = GetComponent<Enemy>();
        if (movement != null)
            movement.enabled = false;

        SetDeathBehavioursEnabled(false);

        foreach (Collider2D col in GetComponentsInChildren<Collider2D>(true))
        {
            if (col != null)
                col.enabled = false;
        }

        foreach (SpriteRenderer renderer in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (renderer != null)
                renderer.enabled = false;
        }

        if (_rigidbody2D != null)
        {
            _rigidbody2D.linearVelocity = Vector2.zero;
            _rigidbody2D.angularVelocity = 0f;
            _rigidbody2D.simulated = false;
        }
    }

    public void ResetHealth()
    {
        StopHitFlash();
        _currentHp = maxHp;
        _hitStunTimer = 0f;
        _deathHandled = false;
        IsDeathPending = false;
        _lastImpactDirection = Vector2.right;
        _lastDamageTime = float.NegativeInfinity;
        _lastDamageThrowSource = null;
        _lastDamageThrowSequence = 0u;

        Enemy movement = GetComponent<Enemy>();
        if (movement != null)
            movement.enabled = true;

        SetDeathBehavioursEnabled(true);

        foreach (Collider2D col in GetComponentsInChildren<Collider2D>(true))
        {
            if (col != null)
                col.enabled = true;
        }

        foreach (SpriteRenderer renderer in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (renderer != null)
                renderer.enabled = true;
        }

        if (_rigidbody2D != null)
        {
            _rigidbody2D.simulated = true;
            _rigidbody2D.freezeRotation = true;
            _rigidbody2D.angularVelocity = 0f;
        }
        HealthReset?.Invoke();
    }

    private void SetDeathBehavioursEnabled(bool value)
    {
        if (disableOnDeath == null)
            return;
        foreach (Behaviour behaviour in disableOnDeath)
        {
            if (behaviour != null && behaviour != this)
                behaviour.enabled = value;
        }
    }
}

public interface IEnemyDeathGuard
{
    bool DeferDeath { get; }
}

public interface IEnemyMorningStarHitGuard
{
    bool TryGuardMorningStarHit(MorningStarHitContext context);
}

/// <summary>Changes damage only after EnemyHealth accepts a Morning Star hit.</summary>
public interface IEnemyMorningStarDamageModifier
{
    int ModifyMorningStarDamage(MorningStarHitContext context, int damage, int currentHp);
}
