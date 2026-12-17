using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BossRobotHand
{
    public static class BossHandSetup
    {
        public const string Folder = "Assets/BossRobotHand";
        public const string ModelPath = Folder + "/Resources/BossRobotHand.glb";
        public const string PrefabPath = Folder + "/Prefabs/BossHandView.prefab";
        public const string ScenePath = Folder + "/Scenes/BossHandTest.unity";
        private const string BackgroundPath = "Assets/image_/Stage/Stage2/Verdigris/MachineCityEmeraldSkyline.png";

        [MenuItem("Tools/Boss Robot Hand/Create Test Assets")]
        public static void Create()
        {
            EnsureLayer();
            Directory.CreateDirectory(Folder + "/Prefabs");
            Directory.CreateDirectory(Folder + "/Scenes");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (!model || !model.TryGetComponent(out BossHandRig rig))
                throw new InvalidOperationException("The BossRobotHand GLB did not import.");

            var root = new GameObject("Boss Hand View");
            var view = root.AddComponent<BossHandView>();
            view.Configure(rig, Shader.Find("Hidden/BossHand/Stylize"), Shader.Find("Hidden/BossHand/Composite"));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath).GetComponent<BossHandView>();
            UnityEngine.Object.DestroyImmediate(root);

            Scene original = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var camera = new GameObject("Comparison Camera").AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.orthographic = true;
                camera.orthographicSize = 4.9f;
                camera.backgroundColor = new Color(.055f, .075f, .12f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.transform.position = new Vector3(0, 0, -12);
                camera.cullingMask &= ~(1 << LayerMask.NameToLayer(BossHandView.CaptureLayer));
                var bg = new GameObject("Stage Background").AddComponent<SpriteRenderer>();
                bg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);
                bg.color = new Color(.55f, .60f, .70f);
                bg.sortingOrder = -100;
                bg.enabled = false;

                var panel = new GameObject("Boss Hand Test").AddComponent<BossHandTestPanel>();
                panel.Configure(prefab, camera, bg);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException("Could not save BossHandTest.");
            }
            finally
            {
                if (original.IsValid()) SceneManager.SetActiveScene(original);
                EditorSceneManager.CloseScene(scene, true);
            }
            AssetDatabase.SaveAssets();
        }

        private static void EnsureLayer()
        {
            if (LayerMask.NameToLayer(BossHandView.CaptureLayer) >= 0) return;
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tags.FindProperty("layers");
            for (int i = 12; i < layers.arraySize; i++)
            {
                SerializedProperty layer = layers.GetArrayElementAtIndex(i);
                if (layer.stringValue != "") continue;
                layer.stringValue = BossHandView.CaptureLayer;
                tags.ApplyModifiedPropertiesWithoutUndo();
                return;
            }
            throw new InvalidOperationException("No available layer for the hand capture.");
        }
    }
}
