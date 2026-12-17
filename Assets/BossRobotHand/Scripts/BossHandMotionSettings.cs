using System;
using UnityEngine;

namespace BossRobotHand
{
    /// <summary>Samples the procedural motions independently of the test scene. Times are in seconds.</summary>
    [Serializable]
    public sealed class BossHandMotionSettings
    {
        [Serializable]
        public sealed class Fingers
        {
            public Vector3 index, middle, ring, little, thumb;

            // Same order and Open-to-Grip degrees as the Pose panel.
            public float Degrees(int joint)
            {
                int digit = joint / 3;
                Vector3 angles = digit == 0 ? index : digit == 1 ? middle :
                                 digit == 2 ? ring : digit == 3 ? little : thumb;
                return angles[joint % 3];
            }
        }

        [Serializable]
        public sealed class IdleView
        {
            public Vector3 rotation = new Vector3(-39, -39, 0);
            [Min(.1f)] public float scale = .97f;
        }

        [Serializable]
        public sealed class IdleSettings
        {
            public IdleView right = new IdleView();
            public bool useSeparateLeftPose;
            public IdleView left = new IdleView();
            public float Duration => HoverDuration;
            public IdleView View(bool leftHand) => leftHand && useSeparateLeftPose ? left : right;
        }

        [Serializable]
        public sealed class SlamSettings
        {
            [Min(0)] public float liftHeight = 1.1f;
            [Min(.01f)] public float lift = .54f;
            [Min(.01f)] public float anticipation = .22f;
            [Min(.01f)] public float drop = .13f;
            public float ground = -2.05f;
            [Min(.01f)] public float impactHold = .16f;
            [Min(.01f)] public float recovery = .57f;
            public float ImpactTime => Seconds(lift) + Seconds(anticipation) + Seconds(drop);
            public float Duration => ImpactTime + Seconds(impactHold) + Seconds(recovery);
        }

        [Serializable]
        public sealed class SnapSettings
        {
            [Min(.01f)] public float approach = .35f;
            [Min(.01f)] public float anticipation = .25f;
            [Min(.01f)] public float flick = .08f;
            [Min(.01f)] public float afterHold = .20f;
            [Min(.01f)] public float recovery = .40f;
            public Vector3 windupRotation = new Vector3(-18, -26, -13);
            public Vector3 releaseRotation = new Vector3(-22, -21, -16);
            public Fingers windup = new Fingers
            {
                index = new Vector3(5.74f, 21.42f, 7.40f),
                middle = new Vector3(42.32f, 44.16f, 14.34f),
                ring = new Vector3(30.42f, 68.58f, 9.14f),
                little = new Vector3(26.94f, 72.18f, 7.30f),
                thumb = new Vector3(45.74f, 54.09f, 56.15f)
            };
            public Fingers release = new Fingers
            {
                index = new Vector3(7, 23, 8),
                middle = new Vector3(67, 84, 24),
                ring = new Vector3(35, 73, 10),
                little = new Vector3(31, 76, 8.4f),
                thumb = new Vector3(19, 39, 41)
            };
            [Tooltip("Local Z spread and Y twist of the finger base, in degrees.")]
            public Vector2 middleWindup = new Vector2(16.37f, 9.50f);
            public Vector2 thumbWindup = new Vector2(-13.09f, -4.83f);
            public Vector2 middleRelease = new Vector2(8, 5);
            public Vector2 thumbRelease;
            public float ReleaseTime => Seconds(approach) + Seconds(anticipation);
            public float Duration => ReleaseTime + Seconds(flick) + Seconds(afterHold) + Seconds(recovery);

            // Supply monotonically increasing time before wrapping. Pose sampling never emits events.
            public int ReleaseCrossings(float previous, float next, bool loop)
            {
                if (next <= previous) return 0;
                if (!loop) return previous < ReleaseTime && next >= ReleaseTime ? 1 : 0;
                return Mathf.FloorToInt((next - ReleaseTime) / Duration) -
                       Mathf.FloorToInt((previous - ReleaseTime) / Duration);
            }
        }

        public enum Clip { Idle, Slam, Snap }

        public static readonly Vector3 FixedIdleReferenceRotation = new Vector3(-40.82f, -69.5f, 0);
        public const float FixedIdleReferenceScale = .97f;
        private static readonly Fingers FixedIdleReference = new Fingers
        {
            index = new Vector3(0, 27.5f, 9.4f),
            middle = new Vector3(0, 25f, 20.3f),
            ring = new Vector3(0, 39.2f, 3.4f),
            little = new Vector3(0, 46.8f, 0),
            thumb = new Vector3(8.8f, 81.2f, 56.1f)
        };

        public static void SampleFixedIdleReference(BossHandRig rig, float[] flexion) =>
            WriteFlexion(rig, flexion, FixedIdleReference, FixedIdleReference, 0);

        public struct Frame
        {
            public Vector2 offset;
            public Vector3 rotation;
            public float scale;
            public Vector2 middle, thumb;
            internal float hoverWeight, hoverSample, thumbExtension;

            internal static Frame Blend(Frame a, Frame b, float amount) => new Frame
            {
                offset = Vector2.Lerp(a.offset, b.offset, amount),
                rotation = Vector3.Lerp(a.rotation, b.rotation, amount),
                scale = Mathf.Lerp(a.scale, b.scale, amount),
                middle = Vector2.Lerp(a.middle, b.middle, amount),
                thumb = Vector2.Lerp(a.thumb, b.thumb, amount),
                thumbExtension = Mathf.Lerp(a.thumbExtension, b.thumbExtension, amount),
                hoverWeight = Mathf.Lerp(a.hoverWeight, b.hoverWeight, amount),
                hoverSample = a.hoverWeight > 0 ? a.hoverSample : b.hoverSample
            };
        }

        public IdleSettings idle = new IdleSettings();
        public SlamSettings slam = new SlamSettings();
        public SnapSettings snap = new SnapSettings();

        // The face of the horizontal palm reaches 0.491 model units below the capture center.
        // displaySize maps the full 4.4-unit orthographic capture to the on-screen card.
        private const float PalmContactPerDisplayUnit = .491f / 4.4f;
        public const float HoverDuration = 2f;
        public static float HoverWave(float time) => Mathf.Sin(time * Mathf.PI);
        public static float HoverClipTime(float time) => .165f + .045f * HoverWave(time);
        private static float Seconds(float duration) => Mathf.Max(.01f, duration);
        private static float Ease(float t, float duration) => Mathf.SmoothStep(0, 1, t / Seconds(duration));

        public float Duration(Clip clip) =>
            clip == Clip.Slam ? slam.Duration : clip == Clip.Snap ? snap.Duration : idle.Duration;

        /// <summary>Samples card motion and fills the flexions used when blending into a joint pose.</summary>
        public Frame Evaluate(Clip clip, float time, bool left, bool mirrored, float viewSize,
            BossHandRig rig, float[] flexion, float startingIdleTime = 0f, IdleView viewOverride = null)
        {
            IdleView rest = viewOverride ?? idle.View(left);
            if (clip == Clip.Idle) return FloatPose(rest, time);

            Frame from = FloatPose(rest, startingIdleTime);
            Frame to = FloatPose(rest, 0);
            if (clip == Clip.Slam) return EvaluateSlam(time, mirrored, viewSize, rig, flexion, rest, from, to);
            return EvaluateSnap(time, mirrored, rig, flexion, rest, from, to);
        }

        public static void ApplyPose(BossHandRig rig, float[] flexion, Frame frame)
        {
            if (frame.hoverWeight >= 1)
            {
                rig.Sample(rig.gripClip, frame.hoverSample);
                return;
            }

            if (frame.hoverWeight > 0) rig.BlendGripPose(frame.hoverSample, flexion, frame.hoverWeight);
            else rig.Pose(flexion);
            ApplyBaseRotation(rig.joints[3].pivot, frame.middle);
            Transform thumbBase = rig.joints[12].pivot;
            ApplyBaseRotation(thumbBase, frame.thumb);
            if (frame.thumbExtension != 0)
                thumbBase.localRotation *= Quaternion.AngleAxis(frame.thumbExtension, Vector3.right);
        }

        private static void ApplyBaseRotation(Transform pivot, Vector2 angles)
        {
            if (angles == Vector2.zero) return;
            pivot.localRotation = pivot.localRotation * Quaternion.AngleAxis(angles.x, Vector3.forward) *
                                  Quaternion.AngleAxis(angles.y, Vector3.up);
        }

        private static Frame FloatPose(IdleView rest, float time)
        {
            float phase = Mathf.Repeat(time, HoverDuration);
            float wave = HoverWave(phase);
            return new Frame
            {
                offset = new Vector2(0, .16f * wave),
                rotation = rest.rotation + new Vector3(0, 0, 4f * wave),
                scale = rest.scale,
                hoverWeight = 1,
                hoverSample = HoverClipTime(phase)
            };
        }

        private Frame EvaluateSlam(float t, bool mirrored, float size, BossHandRig rig, float[] flexion,
            IdleView rest, Frame from, Frame to)
        {
            float liftTime = Seconds(slam.lift);
            float dropStarts = liftTime + Seconds(slam.anticipation);
            float recoverStarts = slam.ImpactTime + Seconds(slam.impactHold);
            float contactY = slam.ground + PalmContactPerDisplayUnit * size * rest.scale;
            float peakY = Mathf.Max(contactY, from.offset.y) + Mathf.Max(0, slam.liftHeight);
            float side = mirrored ? -1 : 1;

            // The palm normal is vertical. Extend the base of the open thumb so its tip clears the floor.
            Frame strike = new Frame { offset = new Vector2(0, contactY),
                rotation = new Vector3(-90, -28 * side, -90 * side), scale = rest.scale, thumbExtension = 18f };
            Frame raised = strike;
            raised.offset.y = peakY;

            WriteFlexion(rig, flexion, null, null, 0);
            if (t < liftTime)
            {
                float opening = Ease(t - liftTime * .10f, liftTime * .60f);
                float turning = Ease(t - liftTime * .24f, liftTime * .76f);
                Frame rise = Frame.Blend(from, raised, turning);
                rise.offset = Vector2.Lerp(from.offset, raised.offset, Ease(t, liftTime));
                rise.hoverWeight = 1 - opening;
                rise.thumbExtension = strike.thumbExtension * opening;
                return rise;
            }

            if (t < recoverStarts)
            {
                float fall = Mathf.Clamp01((t - dropStarts) / Seconds(slam.drop));
                return Frame.Blend(raised, strike, fall * fall);
            }

            float recover = (t - recoverStarts) / Seconds(slam.recovery);
            Frame clear = strike;
            clear.offset.y = Mathf.Max(contactY + Mathf.Max(.5f, slam.liftHeight * .6f), to.offset.y + .25f);
            if (recover < .38f)
                return Frame.Blend(strike, clear, Ease(recover, .38f));

            float settle = Ease(recover - .38f, .62f);
            return Frame.Blend(clear, to, settle);
        }

        private Frame EvaluateSnap(float t, bool mirrored, BossHandRig rig, float[] flexion, IdleView rest, Frame from, Frame to)
        {
            var mirror = mirrored ? new Vector3(1, -1, -1) : Vector3.one;
            Frame windup = new Frame { offset = new Vector2(0, .14f), rotation = Vector3.Scale(snap.windupRotation, mirror),
                scale = rest.scale, middle = snap.middleWindup, thumb = snap.thumbWindup };
            Frame release = new Frame { offset = new Vector2(0, .09f), rotation = Vector3.Scale(snap.releaseRotation, mirror),
                scale = rest.scale, middle = snap.middleRelease, thumb = snap.thumbRelease };

            if (t < snap.ReleaseTime)
            {
                float approach = Ease(t, snap.approach);
                WriteFlexion(rig, flexion, snap.windup, snap.windup, 0);
                return Frame.Blend(from, windup, approach);
            }

            float recoverStarts = snap.ReleaseTime + Seconds(snap.flick) + Seconds(snap.afterHold);
            if (t < recoverStarts)
            {
                float slip = Ease(t - snap.ReleaseTime, snap.flick);
                WriteFlexion(rig, flexion, snap.windup, snap.release, slip);
                return Frame.Blend(windup, release, slip);
            }

            float recover = Ease(t - recoverStarts, snap.recovery);
            WriteFlexion(rig, flexion, snap.release, snap.release, 0);
            return Frame.Blend(release, to, recover);
        }

        private static void WriteFlexion(BossHandRig rig, float[] result, Fingers a, Fingers b, float amount)
        {
            for (int i = 0; i < rig.joints.Length; i++)
            {
                float degrees = Mathf.Lerp(a == null ? 0 : a.Degrees(i), b == null ? 0 : b.Degrees(i), amount);
                float range = rig.FlexionDegrees(i);
                result[i] = range > 0 ? Mathf.Clamp01(degrees / range) : 0;
            }
        }
    }
}
