using System;
using UnityEngine;

namespace BossRobotHand
{
    public sealed class BossHandRenderPreset : ScriptableObject
    {
        [Serializable]
        public struct Settings
        {
            public BossHandView.Style style;
            public BossHandView.OutlineSettings outline;
            public BossHandView.Signal signal;
            [ColorUsage(false)] public Color customColor;
            [Range(0, 4)] public float intensity;
            [Range(0, 16)] public float blinkHz;
            public Vector3 emissions;
        }

        [SerializeField] private Settings settings;
        private static BossHandRenderPreset defaultPreset;

        // Returning a value copy keeps each hand's runtime edits independent.
        public Settings Values => settings;

        public static Settings LoadDefault()
        {
            if (!defaultPreset)
                defaultPreset = Resources.Load<BossHandRenderPreset>("BossHandDefaultRenderPreset");
            if (!defaultPreset)
                throw new InvalidOperationException("BossHandDefaultRenderPreset is missing from Resources.");
            return defaultPreset.Values;
        }
    }
}
