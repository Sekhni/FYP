using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// "Tools > Blade and Reflex > Build Arena": builds the duel arena (GDD
/// section 6) in its own scene, Assets/Scenes/Arena.unity, from the Poly
/// Haven models in Assets/Environment/PolyHaven (CC0).
///
/// The first run copies SampleScene (fighters, camera, HUD), removes the
/// test floor and the training dummy, and stands the player and the enemy
/// 8 m apart. Every run then rebuilds the "Arena" object and the lighting,
/// so change the values below and run it again. (Only the first run places
/// the fighters; afterwards move them by hand.) Anything placed by hand
/// under "Arena" is lost; put it somewhere else. Not undoable: it saves
/// the scene and writes meshes and materials to Assets/Environment/Arena.
///
/// From the middle outwards:
///   floor       flat cobblestones
///   low wall    ring at 10 m that keeps the fighters in; lower than the
///               camera, so the camera can sit behind it
///   props       braziers (the warm light) and statues, just further out
///               than the camera can reach (about 14 m)
///   castle      a ring of 14 wall pieces with two gates, a pillar over each
///               joint, and four towers
///
/// This file must stay inside a folder called "Editor".
/// </summary>
public static class ArenaSetup
{
    private const string ScenePath = "Assets/Scenes/Arena.unity";
    private const string TemplatePath = "Assets/Scenes/SampleScene.unity";
    private const string Models = "Assets/Environment/PolyHaven/";
    private const string Output = "Assets/Environment/Arena/";

    // ---- Sizes, in metres ----
    private const float ArenaRadius = 10f;        // GDD: about 20 m across
    private const float LowWallHeight = 1f;
    private const float LowWallThickness = 0.5f;
    private const float FloorRadius = 19f;        // reaches under the castle walls
    private const float FloorTile = 2.5f;         // size of one cobblestone texture tile
    private const float PropRadius = 15.2f;       // the camera reaches about 14 m
    private const float FighterDistance = 8f;     // GDD: fighters start about 8 m apart (first run only)

    // The castle ring. 14 pieces, each 7.41 m wide on the inside, meet at
    // their inner corners when the ring's inner radius is 16.2 m.
    private const int WallPieces = 14;
    private const float PieceWidth = 7.41f;
    private static readonly float CastleRadius = PieceWidth / (2f * Mathf.Tan(Mathf.PI / WallPieces));
    private const float TowerDistance = 8.5f;     // tower middle behind the wall face (its radius is 7.9 m)
    private const int GateNorth = 0, GateSouth = 7;
    private static readonly int[] TowerPieces = { 2, 5, 9, 12 };   // towers stand behind these, statues in front

    // Texture heights (v, bottom and top) in the fort's trim texture.
    private static readonly Vector2 Blocks = new Vector2(0.25f, 0.625f);       // three rows of stone blocks
    private static readonly Vector2 PlainStone = new Vector2(0.02f, 0.2f);     // smooth stone

    // Degrees round the ring: the same on all four quarters, leaving room for
    // the gates (0 and 180) and the statues (about 51, 129, 231 and 309).
    private static readonly float[] BrazierAngles = { 18f, 78f, 102f, 162f, 198f, 258f, 282f, 342f };

    [MenuItem("Tools/Blade and Reflex/Build Arena")]
    private static void BuildArena()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Build Arena: stop Play Mode first.");
            return;
        }
        GameObject fort = Load<GameObject>("modular_fort_01/modular_fort_01_2k.fbx");
        GameObject door = Load<GameObject>("large_castle_door/large_castle_door_2k.fbx");
        GameObject statue = Load<GameObject>("gothic_statue/gothic_statue_2k.fbx");
        if (fort == null || door == null || statue == null)
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Directory.CreateDirectory(Output);
        Scene scene = OpenArenaScene();

        // Look through the scene itself: GameObject.Find would miss a hidden one.
        foreach (GameObject old in scene.GetRootGameObjects())
            if (old.name == "Arena")
                Object.DestroyImmediate(old);
        Transform root = new GameObject("Arena").transform;

        // ---- Materials ----
        Material wall = TexturedMaterial("ArenaWall", "modular_fort_01/textures/modular_fort_01_wall_{0}_2k.png");
        Material trim = TexturedMaterial("ArenaTrim", "modular_fort_01/textures/modular_fort_01_trim_{0}_2k.png");
        Material floor = TexturedMaterial("ArenaFloor", "cobblestone_floor_001/textures/cobblestone_floor_001_{0}_2k.jpg");
        Material doorWood = TexturedMaterial("ArenaDoor", "large_castle_door/textures/large_castle_door_{0}_2k.jpg", ".exr");
        Material statueStone = TexturedMaterial("ArenaStatue", "gothic_statue/textures/gothic_statue_{0}_2k.jpg", ".exr");
        Material iron = LitMaterial("ArenaIron", new Color(0.09f, 0.08f, 0.08f), 0.35f);

        BuildFloorAndLowWall(root, floor, trim);
        BuildCastle(root, fort, door, wall, trim, doorWood);
        BuildStatues(root, statue, statueStone, trim);
        BuildBraziers(root, iron, FlameMaterial());

        foreach (Transform t in root.GetComponentsInChildren<Transform>())
            if (t.GetComponent<MeshRenderer>() != null)
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

        SetUpLighting();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Arena built and saved in " + ScenePath);
    }

    // Opens Arena.unity; the first time, makes it from SampleScene.
    private static Scene OpenArenaScene()
    {
        bool isNew = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null;
        if (isNew)
            AssetDatabase.CopyAsset(TemplatePath, ScenePath);
        Scene scene = EditorSceneManager.OpenScene(ScenePath);
        if (!isNew)
            return scene;

        GameObject plane = GameObject.Find("Plane");
        if (plane != null)
            Object.DestroyImmediate(plane);
        foreach (TrainingDummy dummy in Object.FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include))
            Object.DestroyImmediate(dummy.gameObject);

        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        EnemyController enemy = Object.FindAnyObjectByType<EnemyController>();
        if (player != null)
            PlaceFighter(player.transform, -FighterDistance / 2f, 0f);
        if (enemy != null)
            PlaceFighter(enemy.transform, FighterDistance / 2f, 180f);
        EditorSceneManager.SaveScene(scene);   // so a failed build can simply be run again
        return scene;
    }

    private static void PlaceFighter(Transform fighter, float z, float yaw)
    {
        fighter.SetPositionAndRotation(new Vector3(0f, fighter.position.y, z), Quaternion.Euler(0f, yaw, 0f));
    }

    // ---- Parts of the arena ----

    private static void BuildFloorAndLowWall(Transform root, Material floor, Material trim)
    {
        Mesh disc = Lathe(new[] { new Vector2(FloorRadius, 0f), new Vector2(0f, 0f) }, null, 64, 1f);
        // Lay the texture flat, as seen from above, instead of round the circle.
        Vector3[] points = disc.vertices;
        var uv = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++)
            uv[i] = new Vector2(points[i].x, points[i].z) / FloorTile;
        disc.uv = uv;
        disc.RecalculateTangents();
        AddMesh("Floor", root, SaveMesh(disc, "ArenaFloor"), floor, collider: true);

        // Up the outside, over the top, down the inside.
        float outside = ArenaRadius + LowWallThickness;
        Mesh ring = Lathe(
            new[]
            {
                new Vector2(outside, 0f), new Vector2(outside, LowWallHeight),
                new Vector2(ArenaRadius, LowWallHeight), new Vector2(ArenaRadius, 0f)
            },
            new[] { Blocks, PlainStone, new Vector2(Blocks.y, Blocks.x) }, 96, 24f);
        AddMesh("Low Wall", root, SaveMesh(ring, "ArenaLowWall"), trim, collider: true);
    }

    private static void BuildCastle(Transform root, GameObject fort, GameObject door, Material wall, Material trim, Material doorWood)
    {
        Transform castle = Group("Castle", root);
        for (int i = 0; i < WallPieces; i++)
        {
            bool gate = i == GateNorth || i == GateSouth;
            Transform holder = OnRing(gate ? "Gate" : "Wall", castle, i * 360f / WallPieces, CastleRadius);
            // A piece runs from x = -width to 0, with its inner face at z = 0.
            FortPiece(fort, gate ? "wall_thin_gate_01" : "wall_thin_straight_04", holder, new Vector3(PieceWidth / 2f, 0f, 0f), wall, trim);

            if (gate)
            {
                GameObject doors = Object.Instantiate(door, holder);
                doors.name = "Doors";
                doors.transform.localPosition = new Vector3(0f, 0f, -1.2f);   // half-way into the gate
                doors.transform.localRotation = Quaternion.identity;
                doors.transform.localScale = Vector3.one * 2.15f;   // from 2 x 2.9 m to fill the 4.3 x 6 m opening
                foreach (Transform leaf in doors.transform)
                    leaf.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // the model comes with its doors ajar
                Paint(doors, doorWood);
            }
        }

        // The walls lean back, so the joints open towards the top. Pillars hide
        // them: a base, a long shaft (the whole trim texture three times, which
        // gives it bands) and a wider top.
        const float pillarHeight = 8.9f;
        Mesh pillar = SaveMesh(Lathe(
            new[]
            {
                new Vector2(1.15f, 0f), new Vector2(1.15f, 0.8f), new Vector2(0.95f, 0.95f), new Vector2(0.85f, pillarHeight - 0.4f),
                new Vector2(1.05f, pillarHeight - 0.3f), new Vector2(1.05f, pillarHeight), new Vector2(0f, pillarHeight)
            },
            new[] { PlainStone, PlainStone, new Vector2(0.25f, 3.25f), PlainStone, PlainStone, PlainStone }, 8, 3f, smooth: false), "ArenaPillar");
        float cornerRadius = CastleRadius / Mathf.Cos(Mathf.PI / WallPieces) + 0.35f;   // the joints, and a little into the wall
        for (int i = 0; i < WallPieces; i++)
            AddMesh("Pillar", OnRing("Joint", castle, (i + 0.5f) * 360f / WallPieces, cornerRadius), pillar, trim, collider: true);

        foreach (int i in TowerPieces)
            FortPiece(fort, "tower_round", OnRing("Tower", castle, i * 360f / WallPieces, CastleRadius + TowerDistance), Vector3.zero, wall, trim);
    }

    private static void BuildStatues(Transform root, GameObject statue, Material stone, Material trim)
    {
        const float pedestalHeight = 0.9f, pedestalRadius = 1f, statueScale = 1.2f;
        Transform group = Group("Statues", root);
        Mesh pedestal = SaveMesh(Lathe(
            new[] { new Vector2(pedestalRadius, 0f), new Vector2(pedestalRadius, pedestalHeight), new Vector2(0f, pedestalHeight) },
            new[] { Blocks, PlainStone }, 8, 3f, smooth: false), "ArenaPedestal");

        foreach (int i in TowerPieces)
        {
            Transform holder = OnRing("Statue", group, i * 360f / WallPieces, PropRadius);
            AddMesh("Pedestal", holder, pedestal, trim, collider: false);
            GameObject figure = Object.Instantiate(statue, holder);
            figure.name = "Figure";
            figure.transform.localScale *= statueScale;
            Paint(figure, stone);

            // Stand it on the middle of the pedestal, wherever its own pivot is.
            Bounds bounds = figure.GetComponentInChildren<Renderer>().bounds;
            Vector3 foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            figure.transform.position += holder.position + Vector3.up * pedestalHeight - foot;
        }
    }

    private static void BuildBraziers(Transform root, Material iron, Material flame)
    {
        const float bowlHeight = 1.5f;
        Transform group = Group("Braziers", root);
        Mesh stand = SaveMesh(Lathe(
            new[]
            {
                new Vector2(0.4f, 0f), new Vector2(0.38f, 0.08f), new Vector2(0.07f, 0.16f), new Vector2(0.07f, 1.1f),
                new Vector2(0.42f, bowlHeight), new Vector2(0.36f, bowlHeight), new Vector2(0f, 1.3f)
            },
            null, 16, 1f), "ArenaBrazier");

        foreach (float angle in BrazierAngles)
        {
            Transform holder = OnRing("Brazier", group, angle, PropRadius);
            AddMesh("Stand", holder, stand, iron, collider: false);
            AddFlame(holder, bowlHeight - 0.1f, flame);

            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(holder, false);
            light.transform.localPosition = new Vector3(0f, bowlHeight + 0.7f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.58f, 0.26f);
            light.intensity = 38f;
            light.range = 16f;
            light.shadows = LightShadows.None;   // eight shadowed point lights would be expensive
            light.gameObject.AddComponent<TorchFlicker>();
        }
    }

    // Sizes, speeds and colours chosen by eye.
    private static void AddFlame(Transform holder, float height, Material material)
    {
        var fire = new GameObject("Fire").AddComponent<ParticleSystem>();
        fire.transform.SetParent(holder, false);
        fire.transform.localPosition = new Vector3(0f, height, 0f);
        fire.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // the cone points up

        ParticleSystem.MainModule main = fire.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 80;
        main.prewarm = true;
        ParticleSystem.EmissionModule emission = fire.emission;
        emission.rateOverTime = 55f;
        ParticleSystem.ShapeModule shape = fire.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 6f;
        shape.radius = 0.2f;

        ParticleSystem.ColorOverLifetimeModule colour = fire.colorOverLifetime;
        colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.75f, 0.35f), 0f),
                new GradientColorKey(new Color(1f, 0.3f, 0.06f), 0.6f),
                new GradientColorKey(new Color(0.4f, 0.05f, 0.02f), 1f)
            },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.15f), new GradientAlphaKey(0f, 1f) });
        colour.color = gradient;
        ParticleSystem.SizeOverLifetimeModule size = fire.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f));

        fire.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
    }

    // Dusk: a cool, weak sky so the warm braziers stand out (GDD section 8).
    // Values chosen by eye.
    private static void SetUpLighting()
    {
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (light.type != LightType.Directional)
                continue;
            light.color = new Color(0.62f, 0.72f, 1f);
            light.intensity = 1.5f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(48f, 35f, 0f);
        }

        Material sky = LoadOrCreateMaterial("ArenaSky", Shader.Find("Skybox/Procedural"));
        sky.SetFloat("_SunSize", 0f);
        sky.SetFloat("_AtmosphereThickness", 0.7f);
        sky.SetColor("_SkyTint", new Color(0.35f, 0.38f, 0.5f));
        sky.SetColor("_GroundColor", new Color(0.12f, 0.13f, 0.17f));
        sky.SetFloat("_Exposure", 0.45f);
        EditorUtility.SetDirty(sky);

        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.27f, 0.31f, 0.42f);
        RenderSettings.ambientEquatorColor = new Color(0.2f, 0.2f, 0.25f);
        RenderSettings.ambientGroundColor = new Color(0.12f, 0.1f, 0.09f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.012f;
        RenderSettings.fogColor = new Color(0.16f, 0.18f, 0.24f);
    }

    // ---- Helpers: objects ----

    private static Transform Group(string name, Transform parent)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    // An empty object on a circle round the middle, facing the middle.
    private static Transform OnRing(string name, Transform parent, float angle, float radius)
    {
        Transform t = Group(name, parent);
        Vector3 outwards = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        t.SetPositionAndRotation(outwards * radius, Quaternion.LookRotation(-outwards));
        return t;
    }

    private static void FortPiece(GameObject fort, string piece, Transform holder, Vector3 offset, Material wall, Material trim)
    {
        Transform source = fort.transform.Find("modular_fort_01_" + piece);
        if (source == null)
        {
            Debug.LogError("Build Arena: the fort model has no piece called " + piece);
            return;
        }
        GameObject copy = Object.Instantiate(source.gameObject, holder);
        copy.name = piece;
        copy.transform.localPosition = offset;
        copy.transform.localRotation = source.rotation;

        var renderer = copy.GetComponent<MeshRenderer>();
        Material[] materials = renderer.sharedMaterials;   // the order differs from piece to piece
        for (int i = 0; i < materials.Length; i++)
            materials[i] = materials[i] != null && materials[i].name.Contains("trim") ? trim : wall;
        renderer.sharedMaterials = materials;
        copy.AddComponent<MeshCollider>();
    }

    private static void AddMesh(string name, Transform parent, Mesh mesh, Material material, bool collider)
    {
        GameObject go = Group(name, parent).gameObject;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        if (collider)
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    private static void Paint(GameObject model, Material material)
    {
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
            r.sharedMaterial = material;
    }

    // ---- Helpers: meshes ----

    /// <summary>
    /// Spins a profile (x = distance from the middle, y = height) round the
    /// vertical axis. Draw it up the outside, inwards over the top and down
    /// the inside, so the faces point outwards. 'v' holds, for each segment of
    /// the profile, the texture height at its start and end (null = no
    /// texture); 'uRepeat' is how often the texture repeats round the circle.
    /// Every face has its own four points, so the edges stay sharp.
    /// </summary>
    private static Mesh Lathe(Vector2[] profile, Vector2[] v, int sides, float uRepeat, bool smooth = true)
    {
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        for (int s = 0; s < profile.Length - 1; s++)
        {
            Vector2 a = profile[s], b = profile[s + 1];
            Vector2 heights = v != null ? v[s] : Vector2.zero;
            Vector2 outwards = new Vector2(b.y - a.y, a.x - b.x).normalized;   // the segment turned by 90 degrees
            for (int i = 0; i < sides; i++)
            {
                int first = points.Count;
                for (int k = 0; k < 2; k++)
                {
                    float turn = (float)(i + k) / sides;
                    Quaternion around = Quaternion.Euler(0f, turn * 360f, 0f);
                    // Flat sides share the direction of their middle.
                    Quaternion facing = smooth ? around : Quaternion.Euler(0f, (i + 0.5f) / sides * 360f, 0f);
                    points.Add(around * new Vector3(0f, a.y, a.x));
                    points.Add(around * new Vector3(0f, b.y, b.x));
                    normals.Add(facing * new Vector3(0f, outwards.y, outwards.x));
                    normals.Add(facing * new Vector3(0f, outwards.y, outwards.x));
                    uv.Add(new Vector2(turn * uRepeat, heights.x));
                    uv.Add(new Vector2(turn * uRepeat, heights.y));
                }
                triangles.AddRange(new[] { first, first + 2, first + 3, first, first + 3, first + 1 });
            }
        }
        var mesh = new Mesh();
        mesh.SetVertices(points);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Write a mesh to disk, updating the existing file so its GUID stays the same.
    private static Mesh SaveMesh(Mesh mesh, string name)
    {
        string path = Output + name + ".asset";
        mesh.name = name;
        Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (saved == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        EditorUtility.CopySerialized(mesh, saved);
        Object.DestroyImmediate(mesh);
        return saved;
    }

    // ---- Helpers: materials ----

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(Models + path);
        if (asset == null)
            Debug.LogError("Build Arena: missing " + Models + path);
        return asset;
    }

    private static Material LoadOrCreateMaterial(string name, Shader shader)
    {
        string path = Output + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    private static Material LitMaterial(string name, Color colour, float smoothness)
    {
        Material material = LoadOrCreateMaterial(name, Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);
        return material;
    }

    // 'path' has {0} where the file name says diff (colour) or nor_gl (normal
    // map). Some normal maps are .exr files although the colour is a .jpg:
    // give 'normalExtension' then. Also imports the normal map as one.
    private static Material TexturedMaterial(string name, string path, string normalExtension = null)
    {
        string normalPath = string.Format(path, "nor_gl");
        if (normalExtension != null)
            normalPath = Path.ChangeExtension(normalPath, normalExtension);
        if (AssetImporter.GetAtPath(Models + normalPath) is TextureImporter importer && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }

        Material material = LitMaterial(name, Color.white, 0.12f);
        material.SetTexture("_BaseMap", Load<Texture2D>(string.Format(path, "diff")));
        material.SetTexture("_BumpMap", Load<Texture2D>(normalPath));
        material.EnableKeyword("_NORMALMAP");
        return material;
    }

    // Glowing particles that add their colour to what is behind them. The soft
    // round texture is only made once; delete ArenaFlame.png to remake it.
    private static Material FlameMaterial()
    {
        string path = Output + "ArenaFlame.png";
        if (!File.Exists(path))
        {
            const int size = 64;
            var blob = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * size / 2f) / (size / 2f);
                    float a = Mathf.SmoothStep(1f, 0f, d);
                    blob.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            File.WriteAllBytes(path, blob.EncodeToPNG());
            Object.DestroyImmediate(blob);
            AssetDatabase.ImportAsset(path);
        }

        Material material = LoadOrCreateMaterial("ArenaFlame", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        material.SetColor("_BaseColor", new Color(2f, 1.6f, 1.2f, 1f));
        material.SetFloat("_Surface", 1f);   // transparent
        material.SetFloat("_Blend", 2f);     // additive
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.One);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(material);
        return material;
    }
}
