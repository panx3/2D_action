using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>敵の追加SE。短い音は撃破後も鳴らし、持続音は毎フレーム最も近い同種の音だけを残す。</summary>
[DefaultExecutionOrder(500)]
internal sealed class EnemySfx : MonoBehaviour
{
    private const string Folder = "Enemies/";
    private static EnemySfx instance;
    private static Camera listener;
    private static int cameraFrame = -1;
    private readonly AudioSource[] shots = new AudioSource[6];
    private readonly AudioSource[] loops = new AudioSource[3];
    private readonly string[] loopNames = new string[3];
    private readonly Dictionary<string, float> nextPlay = new();
    private readonly Dictionary<string, (float gain, float pitch)> requests = new();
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
    internal static float Gain(Vector2 at, float range = 12f)
    {
        if (cameraFrame != Time.frameCount)
        {
            listener = Camera.main;
            cameraFrame = Time.frameCount;
        }
        if (listener == null) return 1f;
        float distance = Vector2.Distance(at, listener.transform.position);
        return Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(range * 0.28f, range, distance));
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

    internal static void Play(string name, Vector2 at, float volume, float gap = 0.08f, float range = 12f, float duration = 0f)
        => PlayShot(name, null, at, volume, gap, range, duration);

    internal static void PlayClip(AudioClip clip, Vector2 at, float volume, float gap = 0.08f)
    {
        if (clip != null) PlayShot(clip.name, clip, at, volume, gap, 12f, 0f);
    }

    private static void PlayShot(string name, AudioClip clip, Vector2 at, float volume, float gap, float range, float duration)
    {
        if (!Application.isPlaying) return;
        float gain = volume * Gain(at, range);
        if (gain < 0.004f) return;
        var bus = Current;
        if (bus.nextPlay.TryGetValue(name, out float until) && Time.unscaledTime < until) return;

        // Under load, prefer a warning / impact to another quiet step or piece of debris.
        int slot = -1;
        float quietest = gain * 0.65f;
        for (int i = 0; i < bus.shots.Length; i++)
        {
            var voice = bus.shots[i];
            if (voice == null || !voice.isPlaying) { slot = i; break; }
            if (voice.volume < quietest) { slot = i; quietest = voice.volume; }
        }
        if (slot < 0) return;
        if (clip == null) clip = GameplaySfx.Clip(Folder + name);
        if (clip == null) return;
        var source = bus.shots[slot] ??= bus.CreateVoice(false);
        source.clip = clip;
        source.volume = gain;
        source.pitch = duration > 0f ? Mathf.Clamp(clip.length / duration, 0.35f, 2f) : 1f;
        source.Play();
        bus.nextPlay[name] = Time.unscaledTime + gap;
    }

    // Call from Update or LateUpdate only while the sound is wanted. No per-missile source.
    internal static void Loop(string name, Vector2 at, float volume, float pitch = 1f)
    {
        if (!Application.isPlaying || Time.timeScale <= 0f) return;
        float gain = volume * Gain(at, 10f);
        if (gain < 0.003f) return;
        var wanted = Current.requests;
        if (!wanted.TryGetValue(name, out var old) || old.gain < gain)
            wanted[name] = (gain, pitch);
    }

    private void LateUpdate()
    {
        if (Time.timeScale <= 0f) requests.Clear();
        // Reserve the limited loop slots for the loudest different sounds.
        while (requests.Count > loops.Length)
        {
            string key = null;
            float lowest = float.MaxValue;
            foreach (var entry in requests)
                if (entry.Value.gain < lowest) { lowest = entry.Value.gain; key = entry.Key; }
            requests.Remove(key);
        }
        float step = Time.unscaledDeltaTime * 1.1f;
        for (int i = 0; i < loops.Length; i++)
        {
            var voice = loops[i];
            if (voice == null || voice.clip == null) continue;
            string key = loopNames[i];
            bool live = requests.TryGetValue(key, out var target);
            if (live)
            {
                requests.Remove(key);
                voice.pitch = target.pitch;
            }
            voice.volume = Mathf.MoveTowards(voice.volume, live ? target.gain : 0f, step);
            if (!live && voice.volume <= 0f)
            {
                voice.Stop();
                voice.clip = null;
                loopNames[i] = null;
            }
        }
        foreach (var entry in requests)
        {
            for (int i = 0; i < loops.Length; i++)
            {
                var voice = loops[i] ??= CreateVoice(true);
                if (voice.clip != null) continue;
                voice.clip = GameplaySfx.Clip(Folder + entry.Key);
                if (voice.clip == null) break;
                loopNames[i] = entry.Key;
                voice.volume = Mathf.Min(step, entry.Value.gain);
                voice.pitch = entry.Value.pitch;
                voice.Play();
                break;
            }
        }
        requests.Clear();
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
            Play(heavy ? "StepHeavy" : left ? "StepA" : "StepB", at, heavy ? 0.077f : 0.056f, 0.22f, 6f);
        }
    }
}
