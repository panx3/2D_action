using System.Collections;
using UnityEngine;

/// <summary>
/// シーン内のBGM用AudioSourceを一元管理し、同じSource上で曲を切り替える。
/// Sceneロード時に作り直すため、DontDestroyOnLoadによる重複を持ち越さない。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class GameBgmController : MonoBehaviour
{
    public enum BgmState
    {
        None,
        Title,
        Stage,
        Goal,
        MantisBattle
    }

    [Header("Source")]
    [SerializeField] private AudioSource bgmSource;
    [SerializeField] private BgmState initialState = BgmState.Stage;
    [SerializeField, Tooltip("指定した扉が初めて全開になった時にステージBGMを開始します。未指定なら通常どおり開始します。")]
    private ElectricDoor stageStartDoor;

    [Header("Clips")]
    [SerializeField] private AudioClip titleClip;
    [SerializeField] private AudioClip stageClip;
    [SerializeField] private AudioClip goalClip;

    [Header("Stage Ambience")]
    [SerializeField] private AudioClip stageAmbienceClip;
    [SerializeField, Range(0f, 1f), Tooltip("道中BGMの現在の音量に対する環境音の倍率。")]
    private float stageAmbienceRatio = 0.28f;

    [Header("Volumes")]
    [SerializeField, Range(0f, 1f)] private float titleVolume = 0.2f;
    [SerializeField, Range(0f, 1f)] private float stageVolume = 0.15f;
    [SerializeField, Range(0f, 1f)] private float goalVolume = 0.15f;
    [SerializeField, Min(0f)] private float switchFadeDuration = 0.5f;

    [Header("Goal Approach")]
    [SerializeField, Range(0f, 1f), Tooltip("ゴールが見えてきたときのステージBGM音量倍率。クリア後の曲には適用しません。")]
    private float goalApproachVolumeMultiplier = 0.3f;
    [SerializeField, Min(0.01f)] private float goalApproachSmoothTime = 0.7f;

    [Header("Pause Tone")]
    [SerializeField, Range(10f, 22000f)] private float pauseCutoffFrequency = 2200f;
    [SerializeField, Min(0f)] private float pauseToneFadeDuration = 0.18f;

    private Coroutine _transitionRoutine;
    private AudioSource stageAmbience;
    private AudioLowPassFilter pauseFilter;
    private bool ownsPauseTone;
    private bool pauseToneRequested;
    private bool previousFilterEnabled;
    private float previousCutoff;
    private float pauseToneBlend;
    private float goalApproachAmount;
    private float goalApproachVolumeVelocity;
    private Object presentationDuckOwner;
    private bool silentPresentation;
    private AudioClip battleClip;

    public static GameBgmController Instance { get; private set; }
    public BgmState CurrentState { get; private set; } = BgmState.None;
    public AudioSource Source => bgmSource;

    private void Awake()
    {
        // 同一Sceneに誤って複数置かれた場合は、後から起動したSourceを確実に止める。
        if (Instance != null && Instance != this && Instance.gameObject.scene == gameObject.scene)
        {
            AudioSource duplicateSource = bgmSource != null ? bgmSource : GetComponent<AudioSource>();
            duplicateSource.playOnAwake = false;
            duplicateSource.Stop();
            enabled = false;
            return;
        }

        Instance = this;
        if (bgmSource == null)
            bgmSource = GetComponent<AudioSource>();

        bgmSource.playOnAwake = false;
        bgmSource.loop = true;
        if (stageAmbienceClip != null)
        {
            stageAmbience = bgmSource.gameObject.AddComponent<AudioSource>();
            stageAmbience.playOnAwake = false;
            stageAmbience.loop = true;
            stageAmbience.outputAudioMixerGroup = bgmSource.outputAudioMixerGroup;
            stageAmbience.clip = stageAmbienceClip;
        }
        if (initialState == BgmState.Stage && stageStartDoor != null && !stageStartDoor.IsFullyOpen)
        {
            bgmSource.Stop();
            stageStartDoor.FullyOpened += OnStageDoorOpened;
            return;
        }
        Play(initialState, true);
    }

    private void OnStageDoorOpened()
    {
        stageStartDoor.FullyOpened -= OnStageDoorOpened;
        if (CurrentState == BgmState.None)
            PlayStage();
    }

    private void OnDestroy()
    {
        if (stageStartDoor != null)
            stageStartDoor.FullyOpened -= OnStageDoorOpened;
        if (Instance == this)
            Instance = null;
    }

    /// <summary>Pause alone owns the muffled tone. Clip playback, pitch and volume stay with the existing BGM flow.</summary>
    public void SetPauseMuffled(bool muffled)
    {
        if (!muffled)
        {
            pauseToneRequested = false;
            return;
        }
        if (CurrentState == BgmState.Goal || bgmSource == null)
            return;
        if (!ownsPauseTone)
        {
            if (pauseFilter == null)
            {
                pauseFilter = bgmSource.GetComponent<AudioLowPassFilter>();
                if (pauseFilter == null)
                {
                    pauseFilter = bgmSource.gameObject.AddComponent<AudioLowPassFilter>();
                    pauseFilter.enabled = false;
                }
            }
            previousFilterEnabled = pauseFilter.enabled;
            previousCutoff = pauseFilter.cutoffFrequency;
            pauseToneBlend = 0f;
            ownsPauseTone = true;
        }
        pauseToneRequested = true;
    }

    private void Update()
    {
        // Track fades retain sole volume ownership while switching or stopping a clip.
        if (CurrentState == BgmState.Stage && _transitionRoutine == null && bgmSource != null)
        {
            float volume = stageVolume * Mathf.Lerp(1f, goalApproachVolumeMultiplier, goalApproachAmount);
            bool silent = presentationDuckOwner != null && silentPresentation;
            if (presentationDuckOwner != null) volume *= silent ? 0f : 0.28f;
            bgmSource.volume = Mathf.SmoothDamp(bgmSource.volume, volume, ref goalApproachVolumeVelocity,
                silent ? 0.09f : Mathf.Max(0.01f, goalApproachSmoothTime), Mathf.Infinity, Time.unscaledDeltaTime);
        }
        if (!ownsPauseTone || pauseFilter == null)
            return;
        float target = pauseToneRequested ? 1f : 0f;
        pauseToneBlend = pauseToneFadeDuration > 0f
            ? Mathf.MoveTowards(pauseToneBlend, target, Time.unscaledDeltaTime / pauseToneFadeDuration)
            : target;
        float openCutoff = previousFilterEnabled ? previousCutoff : 22000f;
        float closedCutoff = Mathf.Min(openCutoff, pauseCutoffFrequency);
        pauseFilter.enabled = true;
        pauseFilter.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(openCutoff), Mathf.Log(closedCutoff), pauseToneBlend));
        if (!pauseToneRequested && pauseToneBlend <= 0f)
            RestorePauseTone();
    }

    private void LateUpdate()
    {
        if (stageAmbience == null) return;

        // CurrentState changes before the outgoing clip has finished fading.
        if (bgmSource.clip != stageClip || !bgmSource.isPlaying)
        {
            if (stageAmbience.isPlaying) stageAmbience.Stop();
            return;
        }

        stageAmbience.volume = bgmSource.volume * stageAmbienceRatio;
        if (!stageAmbience.isPlaying) stageAmbience.Play();
    }

    private void RestorePauseTone()
    {
        if (ownsPauseTone && pauseFilter != null)
        {
            pauseFilter.cutoffFrequency = previousCutoff;
            pauseFilter.enabled = previousFilterEnabled;
        }
        ownsPauseTone = false;
        pauseToneRequested = false;
        pauseToneBlend = 0f;
    }

    /// <summary>CameraFollowから近接演出の強さだけを受け取り、音量はBGM側で滑らかに変える。</summary>
    public void SetGoalApproach(float amount)
    {
        goalApproachAmount = CurrentState == BgmState.Stage ? Mathf.Clamp01(amount) : 0f;
    }

    internal void BeginPresentationDuck(Object owner, bool silence = false)
    {
        if (presentationDuckOwner != null) return;
        presentationDuckOwner = owner;
        silentPresentation = silence;
    }

    internal void EndPresentationDuck(Object owner)
    {
        if (presentationDuckOwner == owner) presentationDuckOwner = null;
    }

    private void OnDisable()
    {
        if (stageAmbience != null) stageAmbience.Stop();
        RestorePauseTone();
        presentationDuckOwner = null;
        goalApproachAmount = goalApproachVolumeVelocity = 0f;
        if (CurrentState == BgmState.Stage && _transitionRoutine == null && bgmSource != null)
            bgmSource.volume = stageVolume;
    }

    internal void PlayMantisBattle(AudioClip music)
    {
        if (music == null || CurrentState == BgmState.Goal) return;
        battleClip = music;
        Play(BgmState.MantisBattle, true);
    }

    public void PlayTitle() => Play(BgmState.Title);
    public void PlayStage() => Play(BgmState.Stage);
    public void PlayGoal() => Play(BgmState.Goal);

    /// <summary>同じ状態への要求では曲を先頭から再生し直さない。</summary>
    public void Play(BgmState state, bool immediate = false)
    {
        if (state == BgmState.None || bgmSource == null)
            return;

        AudioClip nextClip = GetClip(state);
        if (nextClip == null)
        {
            Debug.LogWarning($"[GameBgm] {state} BGMが未設定です。", this);
            return;
        }

        if (state == BgmState.Goal)
            RestorePauseTone();
        if (CurrentState == state)
            return;

        bool afterBattle = CurrentState == BgmState.MantisBattle && state == BgmState.Stage;
        CurrentState = state;
        goalApproachAmount = goalApproachVolumeVelocity = 0f;
        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }

        float targetVolume = GetVolume(state);
        if (state == BgmState.Stage && TitleStageTransition.IsTransitioning)
        {
            _transitionRoutine = StartCoroutine(EnterStageAfterTitle(nextClip, targetVolume));
            return;
        }
        if (immediate || !bgmSource.isPlaying || switchFadeDuration <= 0f)
        {
            StartClip(nextClip, targetVolume);
            return;
        }

        _transitionRoutine = StartCoroutine(SwitchRoutine(nextClip, targetVolume, afterBattle));
    }

    public void FadeOut(float duration)
    {
        if (bgmSource == null || CurrentState == BgmState.None)
            return;

        CurrentState = BgmState.None;
        goalApproachAmount = goalApproachVolumeVelocity = 0f;
        if (_transitionRoutine != null)
            StopCoroutine(_transitionRoutine);
        _transitionRoutine = StartCoroutine(FadeOutRoutine(Mathf.Max(0f, duration)));
    }

    private IEnumerator EnterStageAfterTitle(AudioClip clip, float volume)
    {
        // The existing intro starts when the veil clears. Bring its music in on that same gate.
        while (TitleStageTransition.IsTransitioning) yield return null;
        StartClip(clip, 0);
        yield return FadeVolume(0, volume, Mathf.Max(.1f, switchFadeDuration));
        _transitionRoutine = null;
    }

    private IEnumerator SwitchRoutine(AudioClip nextClip, float targetVolume, bool afterBattle)
    {
        float halfDuration = switchFadeDuration * 0.5f;
        yield return FadeVolume(bgmSource.volume, 0f, afterBattle ? 0.09f : halfDuration);
        // Let the defeat stinger ring out before the stage theme returns.
        if (afterBattle) yield return new WaitForSecondsRealtime(1.1f);
        StartClip(nextClip, 0f);
        yield return FadeVolume(0f, targetVolume, halfDuration);
        bgmSource.volume = targetVolume;
        _transitionRoutine = null;
    }

    private IEnumerator FadeOutRoutine(float duration)
    {
        yield return FadeVolume(bgmSource.volume, 0f, duration);
        bgmSource.Stop();
        _transitionRoutine = null;
    }

    private IEnumerator FadeVolume(float from, float to, float duration)
    {
        if (duration <= 0f)
        {
            bgmSource.volume = to;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            bgmSource.volume = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        bgmSource.volume = to;
    }

    private void StartClip(AudioClip clip, float volume)
    {
        bgmSource.Stop();
        bgmSource.clip = clip;
        bgmSource.loop = true;
        bgmSource.volume = volume;
        bgmSource.Play();
    }

    private AudioClip GetClip(BgmState state)
    {
        return state switch
        {
            BgmState.Title => titleClip,
            BgmState.Stage => stageClip,
            BgmState.Goal => goalClip,
            BgmState.MantisBattle => battleClip,
            _ => null
        };
    }

    private float GetVolume(BgmState state)
    {
        return state switch
        {
            BgmState.Title => titleVolume,
            BgmState.Stage => stageVolume,
            BgmState.Goal => goalVolume,
            BgmState.MantisBattle => stageVolume * 0.58f,
            _ => 0f
        };
    }
}
