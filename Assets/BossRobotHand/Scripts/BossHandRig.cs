using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BossRobotHand
{
    public sealed class BossHandRig : MonoBehaviour
    {
        [Serializable]
        public struct Joint
        {
            public Transform pivot;
            public Quaternion open;
            public Quaternion grip;
        }

        public AnimationClip openClip;
        public AnimationClip gripClip;
        public Joint[] joints;
        public Animator animator;
        private PlayableGraph graph;
        private AnimationClipPlayable playable;
        private AnimationClip current;

        public void Sample(AnimationClip clip, float seconds)
        {
            if (clip != current || !graph.IsValid())
            {
                ReleaseGraph();
                graph = PlayableGraph.Create("Boss Hand Pose");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                playable.SetSpeed(0);
                AnimationPlayableOutput.Create(graph, "Hand", animator).SetSourcePlayable(playable);
                graph.Play();
                current = clip;
            }

            playable.SetTime(Mathf.Clamp(seconds, 0, clip.length));
            graph.Evaluate(0f);
        }

        public void Pose(float[] flexion)
        {
            // The graph relinquishes all joint transforms before manual writes.
            ReleaseGraph();
            for (int i = 0; i < joints.Length; i++)
            {
                Joint joint = joints[i];
                joint.pivot.localRotation = Quaternion.Slerp(joint.open, joint.grip, Mathf.Clamp01(flexion[i]));
            }
        }

        internal void BlendGripPose(float seconds, float[] flexion, float gripSampleWeight)
        {
            ReleaseGraph();
            gripClip.SampleAnimation(gameObject, Mathf.Clamp(seconds, 0, gripClip.length));
            for (int i = 0; i < joints.Length; i++)
            {
                Joint joint = joints[i];
                Quaternion target = Quaternion.Slerp(joint.open, joint.grip, Mathf.Clamp01(flexion[i]));
                joint.pivot.localRotation = Quaternion.Slerp(target, joint.pivot.localRotation, gripSampleWeight);
            }
        }

        public float FlexionDegrees(int index) => Quaternion.Angle(joints[index].open, joints[index].grip);

        private void ReleaseGraph()
        {
            if (graph.IsValid())
                graph.Destroy();
            current = null;
        }

        private void OnDestroy() => ReleaseGraph();
    }
}
