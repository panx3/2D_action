using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// プレイヤーの HP・被弾・無敵時間・死亡処理を管理する。
/// 被弾時のノックバックは Player.ApplyExternalImpulse へ委譲する。
/// </summary>
[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour
{
    [Header("HP 設定")]
    [SerializeField, Tooltip("プレイヤーの最大 HP。")]
    private int _maxHp = 14;
    [SerializeField, Min(0), Tooltip("奈落からの復帰時に失うHP。標準の敵の攻撃と同じ1ダメージ。無敵中も適用し、HP0でゲームオーバーになる。")]
    private int _fallRespawnDamage = 1;
    [SerializeField, Tooltip("被弾後の無敵時間（秒）。")]
    private float _invincibleDuration = 1.2f;

    [Header("デバッグ")]
    [SerializeField, Tooltip("H=1ダメージ / R=全回復（テスト用）")]
    private bool _enableDebugKeys;
    [SerializeField, Tooltip("Heal / ResetToFullHp 呼び出し時にログを出す")]
    private bool _debugLogHeal;

    [Header("点滅表示")]
    [SerializeField, Tooltip("無敵時間中に点滅させる SpriteRenderer。未設定なら GetComponentInChildren で自動取得。")]
    private SpriteRenderer _spriteRenderer;
    [SerializeField, Tooltip("点滅の切替間隔（秒）。")]
    private float _blinkInterval = 0.1f;
    [SerializeField, Range(0.1f, 1f), Tooltip("無敵点滅の薄い側の不透明度。完全には非表示にしません。")]
    private float _blinkOpacity = 0.4f;

    [Header("参照")]
    [SerializeField, Tooltip("ノックバック適用先の Player。未設定なら同 GameObject から自動取得。")]
    private Player _player;

    [Header("被弾効果音")]
    [SerializeField] private AudioSource _damageAudioSource;
    [SerializeField] private AudioClip _damageClip;
    [SerializeField, Range(0f, 1f)] private float _damageVolume = 0.8f;

    public int CurrentHp { get; private set; }
    public int MaxHp => _maxHp;
    public bool IsDead { get; private set; }
    private bool damageInvincible;
    public bool IsInvincible
    {
        get => damageInvincible || (_player != null && _player.IsItemDrinking);
        private set => damageInvincible = value;
    }
    public bool IsRespawning { get; private set; }
    public int DamageSoundPlayCount { get; private set; }
    /// <summary>遅延回復を死亡・復帰・無効化の前後で持ち越さないための世代番号。</summary>
    public int RecoveryVersion { get; private set; }

    public event Action OnDamaged;
    public event Action OnDead;
    /// <summary>現在 HP と最大 HP（UI 更新用）。</summary>
    public event Action<int, int> OnHealthChanged;

    /// <summary>OnHealthChanged の別名（SegmentHpBarUI 等向け）。</summary>
    public event Action<int, int> OnHpChanged
    {
        add => OnHealthChanged += value;
        remove => OnHealthChanged -= value;
    }

    private Coroutine _invincibleRoutine;
    private bool _initialized;
    private float _baseSpriteAlpha = 1f;

    private void Awake()
    {
        if (_player == null) _player = GetComponent<Player>();
        if (_spriteRenderer == null) _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (_spriteRenderer != null) _baseSpriteAlpha = _spriteRenderer.color.a;
        if (_damageAudioSource == null)
        {
            Transform sfxTransform = transform.Find("SfxAudioSource");
            if (sfxTransform != null)
                _damageAudioSource = sfxTransform.GetComponent<AudioSource>();
        }

        if (_initialized)
            return;

        _initialized = true;
        CurrentHp = _maxHp;
        IsDead = false;
        IsInvincible = false;
        NotifyHealthChanged();
    }

    private void Update()
    {
        if (!_enableDebugKeys) return;
        if (Input.GetKeyDown(KeyCode.H)) TakeDamage(1);
        if (Input.GetKeyDown(KeyCode.R)) ResetToFullHp();
    }

    private void OnDisable()
    {
        if (_player != null) _player.EndItemDrink();
        RecoveryVersion++;
        StopInvincible();
    }

    /// <summary>
    /// ダメージを受ける。無敵中・死亡中は無視。ノックバックは knockbackImpulse で指定。
    /// </summary>
    public void TakeDamage(int amount, Vector2 knockbackImpulse = default)
        => ApplyDamage(amount, knockbackImpulse, false);

    /// <summary>敵からの確定被弾にのみリアクションと入力硬直を付ける。</summary>
    public bool TakeEnemyDamage(int amount, Vector2 knockbackImpulse)
        => ApplyDamage(amount, knockbackImpulse, true);

    private bool ApplyDamage(int amount, Vector2 knockbackImpulse, bool enemyAttack)
    {
        if (IsDead || IsInvincible || IsRespawning || amount <= 0) return false;

        CurrentHp = Mathf.Max(0, CurrentHp - amount);

        if (_player != null && knockbackImpulse != Vector2.zero)
            _player.ApplyExternalImpulse(knockbackImpulse, ForceMode2D.Impulse);

        if (enemyAttack && CurrentHp > 0 && _player != null)
            _player.BeginEnemyHitReaction(knockbackImpulse);

        if (_damageAudioSource != null && _damageClip != null)
        {
            _damageAudioSource.PlayOneShot(_damageClip, _damageVolume);
            DamageSoundPlayCount++;
        }

        OnDamaged?.Invoke();
        NotifyHealthChanged();

        if (CurrentHp <= 0)
        {
            Die();
            return true;
        }

        StartInvincible(enemyAttack);
        return true;
    }

    /// <summary>
    /// 引数なし版：ノックバックを伴わない被弾。
    /// </summary>
    public void TakeDamage(int amount) => TakeDamage(amount, Vector2.zero);

    /// <summary>HP を回復する（最大値を超えない）。</summary>
    // Reserved for future heal items. Do not call this from enemy death rewards.
    public void Heal(int amount)
    {
        if (IsDead || IsRespawning || amount <= 0) return;
        int before = CurrentHp;
        CurrentHp = Mathf.Min(_maxHp, CurrentHp + amount);
        if (_debugLogHeal && CurrentHp != before)
            Debug.Log($"[PlayerHealth] Heal({amount}) {before} -> {CurrentHp} (caller: {GetHealCallerHint()})", this);
        NotifyHealthChanged();
    }

    /// <summary>
    /// ステージ開始・ゴール後・明示リトライ専用。通常戦闘・敵撃破では呼ばない。
    /// </summary>
    public void ResetToFullHp()
    {
        if (_player != null) _player.EndItemDrink();
        RecoveryVersion++;
        int before = CurrentHp;
        CurrentHp = _maxHp;
        IsDead = false;
        StopInvincible();
        if (_debugLogHeal && before != CurrentHp)
            Debug.Log($"[PlayerHealth] ResetToFullHp {before} -> {CurrentHp} (caller: {GetHealCallerHint()})", this);
        NotifyHealthChanged();
    }

    /// <summary>
    /// HP を変えずに死亡状態だけ解除（手動リスポーン等）。HP0 のリトライは ResetToFullHp を使う。
    /// </summary>
    public void ReviveKeepCurrentHp()
    {
        if (CurrentHp <= 0)
            return;

        if (_player != null) _player.EndItemDrink();
        RecoveryVersion++;
        IsDead = false;
        StopInvincible();
        NotifyHealthChanged();
    }

    /// <summary>奈落のHPペナルティ。被弾無敵・復帰保護とは独立し、HP0なら通常と同じ死亡を通知する。</summary>
    public void ApplyFallRespawnPenalty()
        => ApplyRespawnPenalty(_fallRespawnDamage);

    internal void ApplyRespawnPenalty(int amount)
    {
        if (IsDead || CurrentHp <= 0) return;
        int before = CurrentHp;
        CurrentHp = Mathf.Max(0, CurrentHp - Mathf.Max(0, amount));
        if (CurrentHp != before) NotifyHealthChanged();
        if (CurrentHp <= 0) Die();
    }

    /// <summary>互換用。新規コードは ResetToFullHp を使う。</summary>
    public void ResetHealth() => ResetToFullHp();

    private void NotifyHealthChanged()
    {
        OnHealthChanged?.Invoke(CurrentHp, _maxHp);
    }

    private static string GetHealCallerHint()
    {
        var trace = new System.Diagnostics.StackTrace(2, false);
        for (int i = 0; i < trace.FrameCount; i++)
        {
            var method = trace.GetFrame(i)?.GetMethod();
            if (method == null)
                continue;
            if (method.DeclaringType == typeof(PlayerHealth))
                continue;
            return $"{method.DeclaringType?.Name}.{method.Name}";
        }
        return "unknown";
    }

    private void Die()
    {
        if (_player != null) _player.EndItemDrink();
        RecoveryVersion++;
        IsDead = true;
        StopInvincible();
        OnDead?.Invoke();
    }

    private void StartInvincible(bool delayFirstBlink = false)
    {
        if (_invincibleDuration <= 0f) return;
        if (_invincibleRoutine != null) StopCoroutine(_invincibleRoutine);
        _invincibleRoutine = StartCoroutine(InvincibleRoutine(delayFirstBlink));
    }

    public void BeginRespawnProtection()
    {
        RecoveryVersion++;
        if (_player != null) _player.EndItemDrink();
        IsRespawning = true;
        if (_player != null) _player.CancelEnemyHitReaction();
        StopInvincible();
    }

    public void EndRespawnProtection()
    {
        IsRespawning = false;
        if (isActiveAndEnabled) StartInvincible();
    }

    private void StopInvincible()
    {
        if (_invincibleRoutine != null)
        {
            StopCoroutine(_invincibleRoutine);
            _invincibleRoutine = null;
        }
        IsInvincible = false;
        SetBlinkDimmed(false);
    }

    private void SetBlinkDimmed(bool dimmed)
    {
        float opacity = dimmed ? Mathf.Clamp(_blinkOpacity, 0.1f, 1f) : 1f;
        if (_player != null)
        {
            _player.SetDamageBlinkOpacity(opacity);
            return;
        }
        if (_spriteRenderer == null) return;
        Color color = _spriteRenderer.color;
        color.a = _baseSpriteAlpha * opacity;
        _spriteRenderer.color = color;
        _spriteRenderer.enabled = true;
    }

    private IEnumerator InvincibleRoutine(bool delayFirstBlink)
    {
        IsInvincible = true;
        float elapsed = 0f;
        float interval = Mathf.Max(0.01f, _blinkInterval);
        WaitForSeconds wait = new WaitForSeconds(interval);
        bool dimmed = false;

        // 敵被弾の最初のポーズを一瞬見せる。無敵自体は即時に開始する。
        if (delayFirstBlink)
        {
            SetBlinkDimmed(false);
            yield return wait;
            elapsed += interval;
        }

        while (elapsed < _invincibleDuration)
        {
            dimmed = !dimmed;
            SetBlinkDimmed(dimmed);
            yield return wait;
            elapsed += interval;
        }

        SetBlinkDimmed(false);
        IsInvincible = false;
        _invincibleRoutine = null;
    }
}
