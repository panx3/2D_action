using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace BossRobotHand
{
    // The vertex, animation and image encodings used by the project's embedded GLB.
    [ScriptedImporter(2, "glb")]
    public sealed class BossHandGlbImporter : ScriptedImporter
    {
        private const string ArmorShaderPath = "Assets/BossRobotHand/Shaders/BossHandArmor.shader";
        private const string EmissionShaderPath = "Assets/BossRobotHand/Shaders/BossHandEmission.shader";

        private static string[] GatherDependenciesFromSourceFile(string assetPath) =>
            new[] { ArmorShaderPath, EmissionShaderPath };

        [Serializable] private sealed class Document
        {
            public Node[] nodes;
            public MeshRecord[] meshes;
            public Accessor[] accessors;
            public View[] bufferViews;
            public Image[] images;
            public Motion[] animations;
            public Surface[] materials;
        }
        [Serializable] private sealed class Node
        {
            public string name;
            public float[] translation, rotation;
            public int mesh;
            public int[] children;
        }
        [Serializable] private sealed class MeshRecord { public Primitive[] primitives; }
        [Serializable] private sealed class Primitive
        {
            public Attributes attributes;
            public int indices, material;
        }
        [Serializable] private sealed class Attributes { public int POSITION, NORMAL, TEXCOORD_0; }
        [Serializable] private sealed class Accessor { public int bufferView, count, byteOffset, componentType; }
        [Serializable] private sealed class View { public int byteOffset, byteLength; }
        [Serializable] private sealed class Image { public string name; public int bufferView; }
        [Serializable] private sealed class Motion { public string name; public Sampler[] samplers; public Channel[] channels; }
        [Serializable] private sealed class Sampler { public int input, output; }
        [Serializable] private sealed class Channel { public int sampler; public Target target; }
        [Serializable] private sealed class Target { public int node; public string path; }
        [Serializable] private sealed class Surface { public float[] emissiveFactor; public Extensions extensions; }
        [Serializable] private sealed class Extensions { public Strength KHR_materials_emissive_strength; }
        [Serializable] private sealed class Strength { public float emissiveStrength; }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var input = new BinaryReader(File.OpenRead(ctx.assetPath));
            if (input.ReadUInt32() != 0x46546c67 || input.ReadUInt32() != 2 || input.ReadUInt32() != input.BaseStream.Length)
                throw new InvalidDataException("Expected a complete GLB 2.0 file.");
            int length = input.ReadInt32();
            if (input.ReadUInt32() != 0x4e4f534a)
                throw new InvalidDataException("Missing GLB JSON chunk.");
            var doc = JsonUtility.FromJson<Document>(Encoding.UTF8.GetString(input.ReadBytes(length)));
            length = input.ReadInt32();
            if (input.ReadUInt32() != 0x004e4942)
                throw new InvalidDataException("Missing GLB binary chunk.");
            using var bin = new BinaryReader(new MemoryStream(input.ReadBytes(length)));
            if (doc.nodes.Length != 17 || doc.images.Length != 2 || doc.animations.Length != 2)
                throw new InvalidDataException("Expected the BossRobotHand rig, two embedded textures and two clips.");

            var armor = MakeMaterial(ctx, bin, doc, 0, "Armor", ArmorShaderPath);
            var emission = MakeMaterial(ctx, bin, doc, 1, "Signal Emission", EmissionShaderPath);
            var signal = doc.materials[1].emissiveFactor;
            emission.SetColor("_SignalColor", new Color(signal[0], signal[1], signal[2]));
            emission.SetFloat("_Strength", doc.materials[1].extensions.KHR_materials_emissive_strength.emissiveStrength);
            Material[] surfaces = {armor, emission};
            var root = new GameObject("BossRobotHand");
            var parts = new Transform[doc.nodes.Length];

            for (int i = 0; i < parts.Length; i++)
            {
                Node node = doc.nodes[i];
                parts[i] = new GameObject(node.name).transform;
                parts[i].SetParent(root.transform, false);
                parts[i].localPosition = Reflect(node.translation[0], node.translation[1], node.translation[2]);
                parts[i].localRotation = ReflectRotation(node.rotation[0], node.rotation[1], node.rotation[2], node.rotation[3]);
                Mesh mesh = MakeMesh(bin, doc, node, out int[] materialIndices);
                ctx.AddObjectToAsset("mesh_" + node.name, mesh);
                parts[i].gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = parts[i].gameObject.AddComponent<MeshRenderer>();
                var materials = Array.ConvertAll(materialIndices, index => surfaces[index]);
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            for (int i = 0; i < parts.Length; i++)
                foreach (int child in doc.nodes[i].children ?? Array.Empty<int>())
                    parts[child].SetParent(parts[i], false);

            var rig = root.AddComponent<BossHandRig>();
            rig.animator = root.AddComponent<Animator>();
            rig.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            rig.joints = new BossHandRig.Joint[parts.Length - 2];
            for (int i = 2; i < parts.Length; i++)
                rig.joints[i - 2] = new BossHandRig.Joint { pivot = parts[i], open = parts[i].localRotation, grip = parts[i].localRotation };

            foreach (Motion motion in doc.animations)
            {
                AnimationClip clip = MakeClip(bin, doc, motion, root.transform, rig);
                ctx.AddObjectToAsset("clip_" + clip.name, clip);
                if (clip.name == "Open") rig.openClip = clip;
                if (clip.name == "Grip") rig.gripClip = clip;
            }

            if (!rig.openClip || !rig.gripClip)
                throw new InvalidDataException("Open and Grip clips must both be present.");
            ctx.AddObjectToAsset("Rig", root);
            ctx.SetMainObject(root);
        }

        private static Material MakeMaterial(AssetImportContext ctx, BinaryReader bin, Document doc, int index, string name, string shaderPath)
        {
            var shader = ctx.GetReferenceToAssetMainObject(shaderPath) as Shader;
            if (!shader)
                throw new InvalidDataException($"Boss Hand import could not load shader asset '{shaderPath}'.");

            Image image = doc.images[index];
            View view = doc.bufferViews[image.bufferView];
            bin.BaseStream.Position = view.byteOffset;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false)
            {
                name = image.name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            if (!texture.LoadImage(bin.ReadBytes(view.byteLength), true))
                throw new InvalidDataException("Invalid embedded texture.");
            var material = new Material(shader) { name = name, mainTexture = texture };
            ctx.AddObjectToAsset("texture_" + index, texture);
            ctx.AddObjectToAsset("material_" + index, material);
            return material;
        }

        private static Mesh MakeMesh(BinaryReader bin, Document doc, Node node, out int[] materialIndices)
        {
            Primitive[] primitives = doc.meshes[node.mesh].primitives;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new int[primitives.Length][];
            materialIndices = new int[primitives.Length];

            for (int i = 0; i < primitives.Length; i++)
            {
                Primitive p = primitives[i];
                int first = vertices.Count;
                int count = Seek(bin, doc, p.attributes.POSITION, 5126);
                for (int j = 0; j < count; j++)
                    vertices.Add(Reflect(bin.ReadSingle(), bin.ReadSingle(), bin.ReadSingle()));
                Seek(bin, doc, p.attributes.NORMAL, 5126);
                for (int j = 0; j < count; j++)
                    normals.Add(Reflect(bin.ReadSingle(), bin.ReadSingle(), bin.ReadSingle()));
                Seek(bin, doc, p.attributes.TEXCOORD_0, 5126);
                for (int j = 0; j < count; j++)
                    uv.Add(new Vector2(bin.ReadSingle(), 1f - bin.ReadSingle()));
                int size = Seek(bin, doc, p.indices, 5123);
                triangles[i] = new int[size];
                for (int j = 0; j < size; j += 3)
                {
                    triangles[i][j] = first + bin.ReadUInt16();
                    triangles[i][j + 2] = first + bin.ReadUInt16();
                    triangles[i][j + 1] = first + bin.ReadUInt16();
                }
                materialIndices[i] = p.material;
            }

            var mesh = new Mesh { name = node.name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = triangles.Length;
            for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static AnimationClip MakeClip(BinaryReader bin, Document doc, Motion motion, Transform root, BossHandRig rig)
        {
            var clip = new AnimationClip { name = motion.name, frameRate = 30f };
            foreach (Channel channel in motion.channels)
            {
                if (channel.target.path != "rotation" || channel.target.node < 2)
                    throw new InvalidDataException("Expected one rotation channel per finger joint.");
                Sampler sampler = motion.samplers[channel.sampler];
                int count = Seek(bin, doc, sampler.input, 5126);
                var times = new float[count];
                for (int i = 0; i < count; i++) times[i] = bin.ReadSingle();
                Seek(bin, doc, sampler.output, 5126);
                var poses = new Quaternion[count];
                for (int i = 0; i < count; i++)
                    poses[i] = ReflectRotation(bin.ReadSingle(), bin.ReadSingle(), bin.ReadSingle(), bin.ReadSingle());

                int index = channel.target.node - 2;
                string path = AnimationUtility.CalculateTransformPath(rig.joints[index].pivot, root);
                for (int axis = 0; axis < 4; axis++)
                {
                    var keys = new Keyframe[count];
                    for (int i = 0; i < count; i++) keys[i] = new Keyframe(times[i], poses[i][axis]);
                    var curve = new AnimationCurve(keys);
                    for (int i = 0; i < count; i++)
                    {
                        AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                        AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    }
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform),
                        "m_LocalRotation." + "xyzw"[axis]), curve);
                }

                if (motion.name == "Grip") rig.joints[index].grip = poses[count - 1];
            }

            clip.EnsureQuaternionContinuity();
            return clip;
        }

        private static int Seek(BinaryReader bin, Document doc, int index, int componentType)
        {
            Accessor a = doc.accessors[index];
            if (a.componentType != componentType)
                throw new InvalidDataException("Unsupported BossRobotHand accessor encoding.");
            bin.BaseStream.Position = doc.bufferViews[a.bufferView].byteOffset + a.byteOffset;
            return a.count;
        }

        private static Vector3 Reflect(float x, float y, float z) => new Vector3(x, y, -z);
        private static Quaternion ReflectRotation(float x, float y, float z, float w) => new Quaternion(-x, -y, z, w).normalized;
    }
}
