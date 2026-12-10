using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>ロケネズミ専用素材の取り込みとPrefab生成。Sceneは変更しない。</summary>
public static class RokenezumiSetup
{
    private const string Art = "Assets/Art/Enemies/Rokenezumi";
    private const string Prefab = "Assets/Prefabs/Enemies/Rokenezumi.prefab";
    private const string ImpactPrefab = "Assets/Prefabs/Enemies/RokenezumiImpact.prefab";

    [MenuItem("Tools/Rokenezumi/Apply Size And Impact")]
    public static void ApplySizeAndImpact()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before changing the prefab.");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ImpactPrefab) != null)
            throw new InvalidOperationException("Impact prefab already exists; no changes were made.");

        var effect = new GameObject("RokenezumiImpact");
        try
        {
            ConfigureImpact(effect);
            if (PrefabUtility.SaveAsPrefabAsset(effect, ImpactPrefab) == null)
                throw new InvalidOperationException("Could not create impact prefab.");
        }
        finally { UnityEngine.Object.DestroyImmediate(effect); }

        var sceneInstances = new System.Collections.Generic.Dictionary<Transform, Vector3>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (var sceneRoot in scene.GetRootGameObjects())
            foreach (var enemy in sceneRoot.GetComponentsInChildren<Rokenezumi>(true))
                if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(enemy.gameObject) == Prefab)
                    sceneInstances[enemy.transform] = enemy.transform.localScale;
        }

        var root = PrefabUtility.LoadPrefabContents(Prefab);
        try
        {
            root.transform.localScale *= 0.9f;
            var enemy = new SerializedObject(root.GetComponent<Rokenezumi>());
            enemy.FindProperty("explosionEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactPrefab);
            enemy.ApplyModifiedPropertiesWithoutUndo();
            if (PrefabUtility.SaveAsPrefabAsset(root, Prefab) == null)
                throw new InvalidOperationException("Could not save Rokenezumi prefab.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        foreach (var pair in sceneInstances)
        {
            Vector3 desired = pair.Value * 0.9f;
            if (pair.Key.localScale == desired) continue;
            Undo.RecordObject(pair.Key, "Resize Rokenezumi");
            pair.Key.localScale = desired;
            PrefabUtility.RecordPrefabInstancePropertyModifications(pair.Key);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Rokenezumi] Updated scale and needle impact; loaded instances: " + sceneInstances.Count);
    }

    [MenuItem("Tools/Rokenezumi/Update Impact Effect")]
    public static void UpdateImpactEffect()
    {
        var root = PrefabUtility.LoadPrefabContents(ImpactPrefab);
        try
        {
            ConfigureImpact(root);
            if (PrefabUtility.SaveAsPrefabAsset(root, ImpactPrefab) == null)
                throw new InvalidOperationException("Could not save needle impact prefab.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static void ConfigureImpact(GameObject root)
    {
        var particles = root.GetComponent<ParticleSystem>();
        if (particles != null) UnityEngine.Object.DestroyImmediate(particles);
        var particleRenderer = root.GetComponent<ParticleSystemRenderer>();
        if (particleRenderer != null) UnityEngine.Object.DestroyImmediate(particleRenderer);
        if (!root.TryGetComponent<SpriteRenderer>(out var visual))
            visual = root.AddComponent<SpriteRenderer>();
        if (!root.TryGetComponent<EnemySpriteEffect>(out var animation))
            animation = root.AddComponent<EnemySpriteEffect>();

        visual.sprite = SpriteAt("Assets/Art/Enemies/Funkorogashi/ExplosionFrames/Explosion_0.png");
        visual.sortingOrder = 8;
        root.transform.localScale = Vector3.one * (1.2f / visual.sprite.bounds.size.x);
        var effect = new SerializedObject(animation);
        effect.FindProperty("visual").objectReferenceValue = visual;
        effect.FindProperty("framesPerSecond").floatValue = 14f;
        var frames = effect.FindProperty("frames");
        frames.arraySize = 6;
        for (int i = 0; i < frames.arraySize; i++)
            frames.GetArrayElementAtIndex(i).objectReferenceValue =
                SpriteAt($"Assets/Art/Enemies/Funkorogashi/ExplosionFrames/Explosion_{i}.png");
        effect.ApplyModifiedPropertiesWithoutUndo();
    }

    [MenuItem("Tools/Rokenezumi/Create Prefab")]
    public static void Create()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(Prefab) != null)
            throw new InvalidOperationException("Prefab already exists; existing settings were not overwritten: " + Prefab);
        string[] paths = AssetDatabase.FindAssets("t:Texture2D", new[] { Art })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (string path in paths)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            bool character = path.Contains("/Idle/") || path.Contains("/Walk/") || path.Contains("/Windup/") || path.Contains("/Launch/") || path.Contains("/Reload/");
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 150f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            if (character || path.EndsWith("/Missile.png", StringComparison.OrdinalIgnoreCase))
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = character ? new Vector2(0.5f, 25f / 320f) : new Vector2(0.5f, 0f);
                importer.SetTextureSettings(settings);
            }
            importer.SaveAndReimport();
        }
        var root = new GameObject("Rokenezumi");
        try
        {
            int layer = LayerMask.NameToLayer("Enemy");
            if (layer >= 0) root.layer = layer;
            var body = root.AddComponent<Rigidbody2D>();
            body.gravityScale = 1f;
            body.freezeRotation = true;
            var collider = root.AddComponent<BoxCollider2D>();
            collider.size = new Vector2(1.45f, 0.72f);
            collider.offset = new Vector2(0f, 0.36f);
            root.AddComponent<EnemyHealth>();
            var visualObject = new GameObject("Visual");
            visualObject.transform.SetParent(root.transform, false);
            var renderer = visualObject.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = 5;
            var enemy = root.AddComponent<Rokenezumi>();
            var serialized = new SerializedObject(enemy);
            serialized.FindProperty("visual").objectReferenceValue = renderer;
            SetSprites(serialized, "idleFrames", "Idle", 8);
            SetSprites(serialized, "walkFrames", "Walk", 12);
            SetSprites(serialized, "windupFrames", "Windup", 14);
            SetSprites(serialized, "launchFrames", "Launch", 7);
            SetSprites(serialized, "reloadFrames", "Reload", 27);
            serialized.FindProperty("missileSprite").objectReferenceValue = SpriteAt(Art + "/Missile.png");
            serialized.FindProperty("flameSprite").objectReferenceValue = SpriteAt(Art + "/Flame.png");
            serialized.FindProperty("explosionEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/RokenezumiImpact.prefab");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            renderer.sprite = SpriteAt(Art + "/Idle/Idle_00.png");
            ConfigurePresentation(root, renderer);
            if (PrefabUtility.SaveAsPrefabAsset(root, Prefab) == null) throw new InvalidOperationException("Could not save prefab.");
            AssetDatabase.SaveAssets();
            Debug.Log("[RokenezumiSetup] Created " + Prefab);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [MenuItem("Tools/Rokenezumi/Apply Presentation")]
    public static void ApplyPresentation()
    {
        var root = PrefabUtility.LoadPrefabContents(Prefab);
        try
        {
            ConfigurePresentation(root, root.transform.Find("Visual").GetComponent<SpriteRenderer>());
            if (PrefabUtility.SaveAsPrefabAsset(root, Prefab) == null)
                throw new InvalidOperationException("Could not save " + Prefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ConfigurePresentation(GameObject root, SpriteRenderer renderer)
    {
        // The normal sprite material lets ScreenVisualController apply its scene lighting.
        renderer.color = new Color(0.97f, 0.90f, 0.86f, 1f);

        var health = new SerializedObject(root.GetComponent<EnemyHealth>());
        health.FindProperty("hitFlashRenderer").objectReferenceValue = renderer;
        health.FindProperty("fragmentPrefab").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/EnemyFragment.prefab");
        health.ApplyModifiedPropertiesWithoutUndo();

        if (!root.TryGetComponent<EnemyDamageFeedback>(out var feedback))
            feedback = root.AddComponent<EnemyDamageFeedback>();
        var damageFeedback = new SerializedObject(feedback);
        damageFeedback.FindProperty("defeatEffectPrefab").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/DamageFeedback/Defeat.prefab");
        damageFeedback.FindProperty("defeatOffset").vector3Value = new Vector3(0f, 0.65f, 0f);
        damageFeedback.ApplyModifiedPropertiesWithoutUndo();

        if (!root.TryGetComponent<GroundProjectedShadow>(out var shadow))
            shadow = root.AddComponent<GroundProjectedShadow>();
        Transform shadowChild = root.transform.Find("GroundShadow");
        if (shadowChild == null)
        {
            shadowChild = new GameObject("GroundShadow").transform;
            shadowChild.SetParent(root.transform, false);
        }
        if (!shadowChild.TryGetComponent<SpriteRenderer>(out var shadowRenderer))
            shadowRenderer = shadowChild.gameObject.AddComponent<SpriteRenderer>();
        shadowRenderer.sprite = SpriteAt("Assets/Generated/Tapioca/GroundShadow.png");
        shadowRenderer.enabled = false;
        var projection = new SerializedObject(shadow);
        projection.FindProperty("body").objectReferenceValue = root.GetComponent<BoxCollider2D>();
        projection.FindProperty("groundShadow").objectReferenceValue = shadowRenderer;
        projection.FindProperty("width").floatValue = 1.58f;
        projection.FindProperty("scaleWithOwner").boolValue = true;
        projection.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Sprite SpriteAt(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) throw new InvalidOperationException("Missing sprite: " + path);
        return sprite;
    }

    private static void SetSprites(SerializedObject obj, string property, string folder, int count)
    {
        var list = obj.FindProperty(property);
        list.arraySize = count;
        for (int i = 0; i < count; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = SpriteAt($"{Art}/{folder}/{folder}_{i:00}.png");
    }
}
