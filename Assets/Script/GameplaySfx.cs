using System.Collections.Generic;
using UnityEngine;

internal static class GameplaySfx
{
    private static readonly Dictionary<string, AudioClip> Clips = new();

    internal static AudioClip Clip(string name)
    {
        if (!Clips.TryGetValue(name, out var clip) || clip == null)
            Clips[name] = clip = Resources.Load<AudioClip>("GameplaySfx/" + name);
        return clip;
    }

    internal static void Play(AudioSource source, string name, float volume)
    {
        if (source == null) source = OneShotAudioUtility.FindWorldImpactSource();
        OneShotAudioUtility.Play2D(source, Clip(name), volume, Vector3.zero);
    }

    // One source per moving object. Never change pitch or volume on a shared one-shot source.
    internal static void UpdateLoop(ref AudioSource loop, GameObject owner, string name, float volume, float pitch)
    {
        if (Time.timeScale <= 0f)
        {
            if (loop != null && loop.isPlaying)
            {
                loop.Stop();
                loop.volume = 0f;
            }
            return;
        }
        if (loop == null)
        {
            if (volume <= 0f) return;
            loop = owner.AddComponent<AudioSource>();
            loop.playOnAwake = false;
            loop.loop = true;
            loop.clip = Clip(name);
            loop.volume = 0f;
            var routing = OneShotAudioUtility.FindWorldImpactSource();
            if (routing != null) loop.outputAudioMixerGroup = routing.outputAudioMixerGroup;
        }
        if (volume <= 0f && !loop.isPlaying) return;
        loop.volume = Mathf.MoveTowards(loop.volume, volume, Time.deltaTime * 2.5f);
        loop.pitch = pitch;
        if (loop.volume > 0f)
        {
            if (!loop.isPlaying && loop.clip != null) loop.Play();
        }
        else if (loop.isPlaying) loop.Stop();
    }
}
