using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>新規アセットの作成と、Stage2への1組だけの配置。</summary>
public static class FallingPressSetup
{
    public const string Art = "Assets/Art/FallingPress/";
    public const string Folder = "Assets/Prefabs/Environment/Stage2/FallingPress";
    public const string PressPath = Folder + "/FallingPress.prefab";
    public const string StandPath = Folder + "/PressBallStand.prefab";

    [MenuItem("Tools/Falling Press/Create Assets And Stage2 Pair")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Stage2.unity" || scene.isDirty)
            throw new InvalidOperationException("Open saved Stage2 before installing the pair.");
        if (GameObject.Find("Stage2FallingPress") != null || AssetDatabase.LoadAssetAtPath<GameObject>(PressPath) != null)
            throw new InvalidOperationException("Falling press already exists; edit the existing pair instead.");
        System.IO.Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();
        ImportSprite("PressBody", 36f, new Vector2(0.5f, 0f));
        ImportSprite("BallStand", 35.26f, new Vector2(0.5f, 0f));
        ImportSprite("Piston", 24f, new Vector2(0.5f, 0.5f));
        ImportSprite("LightPixel", 1f, new Vector2(0.5f, 0.5f));

        GameObject stand = BuildStand();
        PrefabUtility.SaveAsPrefabAsset(stand, StandPath);
        UnityEngine.Object.DestroyImmediate(stand);
        GameObject press = BuildPress();
        PrefabUtility.SaveAsPrefabAsset(press, PressPath);
        UnityEngine.Object.DestroyImmediate(press);
        var group = new GameObject("Stage2FallingPress");
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PressPath), scene);
        instance.transform.SetParent(group.transform);
        instance.transform.position = new Vector3(88f, 1.23808f, 0f);
        var standInstance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StandPath), scene);
        standInstance.transform.SetParent(group.transform);
        standInstance.transform.position = instance.transform.position;
        var instanceController = instance.GetComponent<FallingPressController>();
        Set(instanceController, "ballStand", standInstance.GetComponent<PressBallStandController>());
        PrefabUtility.RecordPrefabInstancePropertyModifications(instanceController);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = instance;
        Debug.Log("[FallingPress] Saved two prefabs, pixel sprites, and one Stage2 pair at x=88.");
    }

    private static void ImportSprite(string name, float ppu, Vector2 pivot)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(Art + name + ".png");
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = ppu;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Custom; settings.spritePivot = pivot;
        importer.SetTextureSettings(settings); importer.SaveAndReimport();
    }

    private static GameObject Child(string name, Transform parent)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); return go;
    }
    private static SpriteRenderer Sprite(string name, string asset, Transform parent, int order)
    {
        var sr = Child(name, parent).AddComponent<SpriteRenderer>();
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Art + asset + ".png");
        sr.sortingOrder = order; return sr;
    }
    private static void Set(UnityEngine.Object target, string name, UnityEngine.Object value)
    {
        var so = new SerializedObject(target); so.FindProperty(name).objectReferenceValue = value; so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject BuildStand()
    {
        var root = new GameObject("PressBallStand");
        var visuals = Child("VisualRoot", root.transform);
        var body = Sprite("BaseWithBallMark", "BallStand", visuals.transform, 1);
        body.transform.localScale = new Vector3(1f, 1f, 1f);
        var detection = Child("DetectionRoot_BallOnly", root.transform); detection.layer = 2;
        var surface = detection.AddComponent<BoxCollider2D>();
        surface.size = new Vector2(3.7f, 1.9f); surface.offset = new Vector2(0f, 0.95f);
        // 鉄球とプレスが共有する上面。Player用は別レイヤーで接地判定に使う。
        int standLayers = (1 << 7) | (1 << 2);
        surface.includeLayers = standLayers; surface.excludeLayers = ~standLayers; surface.layerOverridePriority = 20;
        var controller = root.AddComponent<PressBallStandController>();
        Set(controller, "supportSurface", surface);
        ConfigureStandFeedback(root);
        return root;
    }

    private static void ConfigureStandFeedback(GameObject root)
    {
        var controller = root.GetComponent<PressBallStandController>();
        Transform visuals = root.transform.Find("VisualRoot");
        foreach (string name in new[] { "PlacementIndicator", "PlacementOutline", "ReadyCheck" })
        {
            Transform old = visuals.Find(name);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
        }
        ImportSprite("StandStones", 35.26f, new Vector2(0.5f, 0f));
        ImportSprite("StandStoneGlow", 35.26f, new Vector2(0.5f, 0f));
        var material = AssetDatabase.LoadAssetAtPath<Material>(Art + "StandStones.mat");
        if (material == null)
        {
            material = new Material(Shader.Find("IronBallGirl/Press Stand Stones"));
            AssetDatabase.CreateAsset(material, Art + "StandStones.mat");
        }
        var baseSprite = visuals.Find("BaseWithBallMark").GetComponent<SpriteRenderer>();
        var standSorting = visuals.GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (standSorting == null) standSorting = visuals.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
        standSorting.sortingLayerID = baseSprite.sortingLayerID;
        standSorting.sortingOrder = baseSprite.sortingOrder;
        SpriteRenderer lights = StoneSprite("StoneLights", "StandStones", visuals, baseSprite, material, 3);
        SpriteRenderer glow = StoneSprite("StoneGlow", "StandStoneGlow", visuals, baseSprite, material, 2);
        Color empty = new Color(1f, 0.12f, 0.08f, 1f), occupied = new Color(0.45f, 1f, 1f, 1f);
        lights.color = empty; glow.color = new Color(empty.r, empty.g, empty.b, 0.35f);
        Set(controller, "stoneLights", lights); Set(controller, "stoneGlow", glow);
        var settings = new SerializedObject(controller);
        settings.FindProperty("emptyColor").colorValue = empty;
        settings.FindProperty("occupiedColor").colorValue = occupied;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var audio = root.GetComponent<AudioSource>(); if (audio == null) audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false; audio.spatialBlend = 0.8f; audio.volume = 0.65f;
        audio.rolloffMode = AudioRolloffMode.Linear; audio.minDistance = 3f; audio.maxDistance = 22f;
        Set(controller, "audioSource", audio); Set(controller, "placedSound", AssetDatabase.LoadAssetAtPath<AudioClip>(Art + "BallClang.wav"));
        Transform playerRoot = root.transform.Find("CollisionRoot_Player");
        var playerObject = playerRoot != null ? playerRoot.gameObject : Child("CollisionRoot_Player", root.transform);
        playerObject.layer = 0;
        var surface = controller.SupportSurface;
        playerObject.transform.localPosition = surface.transform.localPosition;
        playerObject.transform.localRotation = surface.transform.localRotation;
        playerObject.transform.localScale = surface.transform.localScale;
        var playerCollider = playerObject.GetComponent<BoxCollider2D>();
        if (playerCollider == null) playerCollider = playerObject.AddComponent<BoxCollider2D>();
        playerCollider.size = surface.size; playerCollider.offset = surface.offset;
        playerCollider.includeLayers = 1 << 3; playerCollider.excludeLayers = ~(1 << 3);
        playerCollider.layerOverridePriority = 20;
        ConfigureStandTopSurface(surface);
        ConfigureStandTopSurface(playerCollider);
    }

    private static void ConfigureStandTopSurface(BoxCollider2D surface)
    {
        const float thickness = 0.12f;
        Vector2 size = surface.size;
        surface.offset += Vector2.up * ((size.y - thickness) * 0.5f);
        surface.size = new Vector2(size.x, thickness);
        if (!surface.TryGetComponent<OneWayPlatform>(out _))
            surface.gameObject.AddComponent<OneWayPlatform>();

        var effector = surface.GetComponent<PlatformEffector2D>();
        surface.usedByEffector = true;
        effector.useColliderMask = true;
        effector.colliderMask = surface.includeLayers;
        effector.useOneWay = true;
        effector.useOneWayGrouping = true;
        effector.surfaceArc = 160f;
        effector.useSideFriction = false;
        effector.useSideBounce = false;
    }

    private static SpriteRenderer StoneSprite(string name, string asset, Transform parent, SpriteRenderer source, Material material, int order)
    {
        var child = parent.Find(name);
        var sr = child != null ? child.GetComponent<SpriteRenderer>() : Sprite(name, asset, parent, order);
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Art + asset + ".png");
        sr.transform.localPosition = source.transform.localPosition;
        sr.transform.localRotation = source.transform.localRotation;
        sr.transform.localScale = source.transform.localScale;
        sr.sharedMaterial = material; sr.sortingLayerID = source.sortingLayerID; sr.sortingOrder = order;
        return sr;
    }

    public static void UpdateExistingPrefabs()
    {
        UpdatePressCollisionPrefab();
        var stand = PrefabUtility.LoadPrefabContents(StandPath);
        try
        {
            var surface = stand.GetComponent<PressBallStandController>().SupportSurface;
            int layers = (1 << 2) | (1 << 7);
            surface.includeLayers = layers; surface.excludeLayers = ~layers;
            ConfigureStandFeedback(stand);
            PrefabUtility.SaveAsPrefabAsset(stand, StandPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(stand); }
        AssetDatabase.SaveAssets();
    }

    public static void UpdatePressCollisionPrefab()
    {
        var press = PrefabUtility.LoadPrefabContents(PressPath);
        try
        {
            var head = press.transform.Find("MovingHead");
            head.GetComponent<Rigidbody2D>().useFullKinematicContacts = true;
            var solid = head.GetComponent<BoxCollider2D>();
            int layers = (1 << 0) | (1 << 2) | (1 << 3) | (1 << 6) | (1 << 7);
            solid.includeLayers = layers; solid.excludeLayers = ~layers;
            ConfigurePlayerTopSurface(press);
            ConfigurePressImpact(press);
            ConfigurePressAppearance(press);
            PrefabUtility.SaveAsPrefabAsset(press, PressPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(press); }
    }

    private static void ConfigurePlayerTopSurface(GameObject press)
    {
        var head = press.transform.Find("MovingHead");
        var existing = head.Find("PlayerTopSurface");
        var go = existing != null ? existing.gameObject : Child("PlayerTopSurface", head);
        go.layer = 0;
        var surface = go.GetComponent<BoxCollider2D>();
        if (surface == null) surface = go.AddComponent<BoxCollider2D>();
        surface.includeLayers = 1 << 3; surface.excludeLayers = ~(1 << 3); surface.layerOverridePriority = 30;
        var controller = press.GetComponent<FallingPressController>();
        Set(controller, "playerTopSurface", surface);
        controller.ApplyGeometry();
    }

    private static void ConfigurePressImpact(GameObject press)
    {
        var vfx = press.transform.Find("VFXRoot_ImpactSparks");
        var effect = vfx.GetComponent<MorningStarImpactSparks>();
        if (effect == null) effect = vfx.gameObject.AddComponent<MorningStarImpactSparks>();
        const string materials = "Assets/Generated/AtmosphereEffects/";
        Set(effect, "sparkMaterial", AssetDatabase.LoadAssetAtPath<Material>(materials + "ImpactSparks.mat"));
        Set(effect, "emberMaterial", AssetDatabase.LoadAssetAtPath<Material>(materials + "MetalEmbers.mat"));
        Set(effect, "sparkTrailMaterial", AssetDatabase.LoadAssetAtPath<Material>(materials + "MetalSparkTrail.mat"));
        Set(effect, "dustMaterial", AssetDatabase.LoadAssetAtPath<Material>(materials + "GroundDust.mat"));
        Set(effect, "impactFlashMaterial", AssetDatabase.LoadAssetAtPath<Material>(materials + "ImpactFlash.mat"));
        Set(effect, "ballRenderer", press.transform.Find("MovingHead/VisualRoot/PressBody").GetComponent<SpriteRenderer>());
        Set(press.GetComponent<FallingPressController>(), "impactSparks", effect);
    }

    private static void ConfigurePressAppearance(GameObject press)
    {
        // 鉄球マークや警告灯はそのまま、鋼板とシリンダーをStage2の緑青に寄せる。
        var steel = new Color(0.68f, 0.82f, 0.75f, 1f);
        press.transform.Find("MovingHead/VisualRoot/PressBody").GetComponent<SpriteRenderer>().color = steel;
        var supports = press.transform.Find("VisualRoot_FixedSupports");
        foreach (var sr in supports.GetComponentsInChildren<SpriteRenderer>(true)) sr.color = steel;
    }

    private static GameObject BuildPress()
    {
        var root = new GameObject("FallingPress");
        var anchor = Child("VisualRoot_FixedSupports", root.transform);
        var rods = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            var rod = Sprite("HydraulicPiston_" + i, "Piston", anchor.transform, 0);
            rod.transform.localPosition = new Vector3(i == 0 ? -2.1f : 2.1f, 8.6f, 0f);
            rod.transform.localScale = new Vector3(0.8f, 0.4f, 1f); rods[i] = rod.transform;
        }
        var moving = Child("MovingHead", root.transform); moving.layer = 2;
        moving.transform.localPosition = new Vector3(0f, 6.04f, 0f);
        var rb = moving.AddComponent<Rigidbody2D>(); rb.bodyType = RigidbodyType2D.Kinematic;
        rb.useFullKinematicContacts = true;
        rb.gravityScale = 0f; rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous; rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        var visual = Child("VisualRoot", moving.transform);
        var body = Sprite("PressBody", "PressBody", visual.transform, 3);
        var light = Sprite("WarningLight", "LightPixel", visual.transform, 4);
        light.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        var collider = moving.AddComponent<BoxCollider2D>();
        int pressLayers = (1 << 0) | (1 << 2) | (1 << 3) | (1 << 6) | (1 << 7);
        collider.includeLayers = pressLayers; collider.excludeLayers = ~pressLayers; collider.layerOverridePriority = 30;
        var detector = Child("DamageDetector", moving.transform); detector.layer = 2;
        var trigger = detector.AddComponent<BoxCollider2D>(); trigger.isTrigger = true;
        trigger.includeLayers = 1 << 3; trigger.excludeLayers = ~(1 << 3); trigger.layerOverridePriority = 30;
        var audio = root.AddComponent<AudioSource>(); audio.playOnAwake = false; audio.spatialBlend = 0.8f;
        audio.rolloffMode = AudioRolloffMode.Linear; audio.minDistance = 3f; audio.maxDistance = 22f; audio.volume = 0.65f;
        var vfx = Child("VFXRoot_ImpactSparks", root.transform);
        var particles = vfx.AddComponent<ParticleSystem>(); particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main; main.playOnAwake = false; main.loop = false; main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.3f); main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.12f); main.startColor = new Color(1f, 0.73f, 0.22f);
        main.gravityModifier = 1.2f; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = particles.emission; emission.enabled = false;
        var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.12f;
        var renderer = particles.GetComponent<ParticleSystemRenderer>(); renderer.sortingOrder = 5;
        var material = new Material(Shader.Find("Sprites/Default"));
        material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "LightPixel.png");
        AssetDatabase.CreateAsset(material, Art + "ImpactSparks.mat"); renderer.sharedMaterial = material;
        var controller = root.AddComponent<FallingPressController>();
        Set(controller, "head", rb); Set(controller, "pressCollider", collider); Set(controller, "damageDetector", trigger);
        Set(controller, "body", body); Set(controller, "warningLight", light); Set(controller, "audioSource", audio);
        Set(controller, "floorImpact", AssetDatabase.LoadAssetAtPath<AudioClip>(Art + "PressImpact.wav"));
        Set(controller, "ballImpact", AssetDatabase.LoadAssetAtPath<AudioClip>(Art + "BallClang.wav"));
        Set(controller, "sparks", particles);
        var so = new SerializedObject(controller); var array = so.FindProperty("pistons"); array.arraySize = rods.Length;
        for (int i = 0; i < rods.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = rods[i];
        so.ApplyModifiedPropertiesWithoutUndo(); ConfigurePlayerTopSurface(root); ConfigurePressImpact(root); ConfigurePressAppearance(root);
        return root;
    }

    [MenuItem("Tools/Falling Press/Validate Saved Assets")]
    public static void Validate()
    {
        var press = AssetDatabase.LoadAssetAtPath<GameObject>(PressPath);
        var stand = AssetDatabase.LoadAssetAtPath<GameObject>(StandPath);
        if (press == null || stand == null) throw new Exception("Missing prefabs.");
        var controller = press.GetComponent<FallingPressController>();
        if (controller == null || controller.BallStand != null || press.GetComponentInChildren<PressBallStandController>(true) != null)
            throw new Exception("Press prefab must be independent; assign the stand on the scene instance.");
        var impactEffect = new SerializedObject(controller).FindProperty("impactSparks").objectReferenceValue;
        if (impactEffect == null || new SerializedObject(impactEffect).FindProperty("sparkMaterial").objectReferenceValue == null)
            throw new Exception("Missing shared iron-ball impact effect or material.");
        if (stand.GetComponent<PressBallStandController>() == null) throw new Exception("Missing stand controller.");
        foreach (var c in press.GetComponentsInChildren<Collider2D>())
        {
            if (c.gameObject.layer == 0) continue; // Playerの接地用上面はPlayer専用。
            if (c.isTrigger ? (c.excludeLayers.value & (1 << 7)) == 0 :
                (c.excludeLayers.value & ((1 << 7) | (1 << 2))) != 0)
                throw new Exception("Incorrect actor collision filtering: " + c.name);
        }
        if (!press.GetComponentInChildren<Rigidbody2D>().useFullKinematicContacts) throw new Exception("Missing full kinematic contacts.");
        foreach (var c in stand.GetComponentsInChildren<Collider2D>())
            if (c.gameObject.layer == 0 ? (c.includeLayers.value & (1 << 3)) == 0 :
                (c.excludeLayers.value & (1 << 3)) == 0 || (c.excludeLayers.value & (1 << 2)) != 0)
                throw new Exception("Incorrect stand collision filtering: " + c.name);
        if (stand.transform.Find("CollisionRoot_Player") == null) throw new Exception("Missing Player stand collider.");
        var pressSolid = press.transform.Find("MovingHead").GetComponent<BoxCollider2D>();
        if (pressSolid.isTrigger || (pressSolid.excludeLayers.value & (1 << 3)) != 0 ||
            (pressSolid.includeLayers.value & (1 << 3)) == 0) throw new Exception("Press must always collide with Player.");
        var topSurface = press.transform.Find("MovingHead/PlayerTopSurface");
        if (topSurface == null || topSurface.gameObject.layer != 0 || topSurface.GetComponent<BoxCollider2D>().isTrigger ||
            topSurface.GetComponent<BoxCollider2D>().includeLayers.value != (1 << 3))
            throw new Exception("Missing Player grounding surface on press top.");
        var standSettings = new SerializedObject(stand.GetComponent<PressBallStandController>());
        if (standSettings.FindProperty("stoneLights").objectReferenceValue == null || standSettings.FindProperty("stoneGlow").objectReferenceValue == null)
            throw new Exception("Missing placement feedback.");
        foreach (var instance in UnityEngine.Object.FindObjectsByType<FallingPressController>(FindObjectsSortMode.None))
        {
            if (instance.gameObject.scene.path != "Assets/Scenes/Stage2.unity") continue;
            if (instance.GetComponentInChildren<PressBallStandController>(true) != null)
                throw new Exception("Keep the stand separate from the press prefab.");
        }
        foreach (string name in new[] { "PressBody", "BallStand", "Piston", "LightPixel", "StandStones", "StandStoneGlow" })
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(Art + name + ".png");
            if (ti.filterMode != FilterMode.Point || ti.mipmapEnabled || ti.textureCompression != TextureImporterCompression.Uncompressed)
                throw new Exception("Incorrect pixel import: " + name);
        }
        if (press.GetComponentsInChildren<Transform>(true).Any(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) != 0))
            throw new Exception("Missing scripts.");
        Debug.Log("[FallingPress] PASS: prefabs, pair, collision exclusions, sprites, and scripts.");
    }
}
