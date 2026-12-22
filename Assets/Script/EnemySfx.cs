using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>敵の追加SE。短い音は撃破後も鳴らし、持続音は発音元と音の種類ごとに管理する。</summary>
[DefaultExecutionOrder(500)]
internal sealed class EnemySfx : MonoBehaviour
{
    private const string Folder = "Enemies/";
    private static EnemySfx instance;
    private static Camera listener;
    private static int cameraFrame = -1;
    private AudioSource shots;
    private readonly List<AudioSource> pitchedShots = new();
    private readonly List<LoopVoice> loops = new();

    private sealed class LoopVoice
    {
        internal Component owner;
        internal AudioSource source;
        internal float target;
    }

    private AudioMixerGroup output;

    private static EnemySfx Current
    {
        get
        {
            if (instance != null) return instance;
            var world = OneShotAudioUtility.FindWorldImpactSource();
            var host = new GameObject("EnemySfx");
            if (world != null) host.transform.SetParent(world.transform, false);
            instance = host.AddComponent<EnemySfx>();
            if (world != null) instance.output = world.outputAudioMixerGroup;
            return instance;
        }
    }

    // Ignore camera Z. Nearby transients survive at the edge of the screen, footsteps do not.
    internal static float Gain(Vector2 at, float range = 12f, float halfWidth = 0f, float fullDistance = -1f)
    {
        if (cameraFrame != Time.frameCount)
        {
            listener = Camera.main;
            cameraFrame = Time.frameCount;
        }
        if (listener == null) return 1f;
        Vector2 offset = at - (Vector2)listener.transform.position;
        offset.x = Mathf.Max(0f, Mathf.Abs(offset.x) - halfWidth);
        float distance = offset.magnitude;
        float near = fullDistance < 0f ? range * 0.28f : fullDistance;
        return Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(near, range, distance));
    }

    private AudioSource CreateVoice(bool loop)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        source.priority = loop ? 200 : 150;
        source.outputAudioMixerGroup = output;
        return source;
    }

    internal static void Play(string name, Vector2 at, float volume, float range = 12f, float duration = 0f)
    {
        if (!Application.isPlaying) return;
        float gain = volume * Gain(at, range);
        if (gain > 0f) PlayShot(GameplaySfx.Clip(Folder + name), gain, duration);
    }

    internal static void PlayClip(AudioClip clip, Vector2 at, float volume, float range = 12f, float fullDistance = -1f)
    {
        if (Application.isPlaying) PlayShot(clip, volume * Gain(at, range, fullDistance: fullDistance), 0f);
    }

    private static void PlayShot(AudioClip clip, float gain, float duration)
    {
        if (clip == null || gain <= 0f) return;
        var bus = Current;
        if (duration <= 0f)
        {
            // PlayOneShot overlaps even identical clips requested on the same frame.
            if (bus.shots == null) bus.shots = bus.CreateVoice(false);
            bus.shots.PlayOneShot(clip, gain);
            return;
        }

        // Pitch belongs to the source, so timed windups need independent voices.
        AudioSource source = null;
        foreach (var voice in bus.pitchedShots)
            if (!voice.isPlaying) { source = voice; break; }
        if (source == null)
        {
            source = bus.CreateVoice(false);
            bus.pitchedShots.Add(source);
        }
        source.clip = clip;
        source.volume = gain;
        source.pitch = Mathf.Clamp(clip.length / duration, 0.35f, 2f);
        source.Play();
    }

    // Renew each frame while active. One bomb can roll and burn its fuse at once.
    internal static void Loop(Component owner, string name, Vector2 at, float volume, float pitch = 1f)
    {
        if (!Application.isPlaying || Time.timeScale <= 0f) return;
        float gain = volume * Gain(at, 10f);
        if (gain <= 0f) return;
        var clip = GameplaySfx.Clip(Folder + name);
        if (clip == null) return;
        var bus = Current;
        LoopVoice free = null;
        foreach (var voice in bus.loops)
        {
            if (voice.source.clip == null) free = voice;
            else if (voice.owner == owner && voice.source.clip == clip)
            {
                voice.target = gain;
                voice.source.pitch = pitch;
                return;
            }
        }
        if (free == null)
        {
            free = new LoopVoice { source = bus.CreateVoice(true) };
            bus.loops.Add(free);
        }
        free.owner = owner;
        free.target = gain;
        free.source.clip = clip;
        free.source.pitch = pitch;
        free.source.volume = 0f;
        free.source.Play();
    }

    private void LateUpdate()
    {
        float step = Time.unscaledDeltaTime * 1.1f;
        foreach (var voice in loops)
        {
            var source = voice.source;
            if (source.clip == null) continue;
            float target = Time.timeScale > 0f ? voice.target : 0f;
            voice.target = 0f;
            source.volume = Mathf.MoveTowards(source.volume, target, step);
            if (target > 0f || source.volume > 0f) continue;
            source.Stop();
            source.clip = null;
            voice.owner = null;
        }
    }

    internal struct Stride
    {
        private float distance;
        private bool left;

        internal void Walk(Vector2 at, float speed, bool heavy = false)
        {
            distance += Mathf.Abs(speed) * Time.fixedDeltaTime;
            if (distance < (heavy ? 0.84f : 0.62f)) return;
            distance = 0f;
            left = !left;
            Play(heavy ? "StepHeavy" : left ? "StepA" : "StepB", at, heavy ? 0.077f : 0.056f, range: 6f);
        }
    }
}
