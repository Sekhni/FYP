using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Adds five items to the Unity menu under "Tools > Blade and Reflex":
///
/// "Add Training Dummy" builds a dummy 3 m in front of the Player and makes
/// sure the Player has a Health component. The dummy gets a HitBody so the
/// blade can hit it, and stamina and poise.
///
/// "Add Enemy" copies the Player (rig, sword, body capsules and combat
/// values) and swaps its PlayerController for an EnemyController and an
/// EnemyBrain that fights as the Brawler, 8 m to the Player's right (further
/// enemies stand beside the first). Set the Player up first (the other
/// items), and add a new enemy after changing the Player's values.
///
/// "Set Up HUD" adds a "Combat HUD" object with a CombatHud (the health,
/// stamina and poise bars, the lock-on reticle and the guard indicator).
///
/// "Set Up Stamina and Poise" gives the Player and every Training Dummy a
/// StaminaComponent and a PoiseComponent if they lack one (GDD section 4).
/// Safe to run again.
///
/// "Set Up Hit Detection" gives the Player a HitBody (filled from its
/// humanoid rig) and a HitCalculator reading the blade from the sword bone,
/// and gives every Training Dummy without one a HitBody. Safe to run again:
/// it only adds what is missing.
///
/// This file must stay inside a folder called "Editor".
/// </summary>
public static class BladeReflexMenu
{
    private const string SwordBoneName = "Sword_joint";   // mixamorig:Sword_joint on the Paladin rig
    private const string EnemyMaterialPath = "Assets/Materials/Enemy.mat";
    private const string BrawlerPath = "Assets/Enemies/Brawler.asset";
    private const float EnemyDistance = 8f;   // metres; duels start about 8 m apart (GDD section 6)

    [MenuItem("Tools/Blade and Reflex/Add Training Dummy")]
    private static void AddTrainingDummy()
    {
        PlayerController player = Object.FindAnyObjectByType<PlayerController>();

        // ---- Player health ----
        if (player != null && player.GetComponent<Health>() == null)
        {
            Health ph = Undo.AddComponent<Health>(player.gameObject);
            SerializedObject so = new SerializedObject(ph);
            so.FindProperty("displayName").stringValue = "Player";
            so.ApplyModifiedProperties();
        }

        // ---- Dummy ----
        Vector3 position = Vector3.forward * 3f;
        Quaternion rotation = Quaternion.LookRotation(Vector3.back);
        if (player != null)
        {
            Transform p = player.transform;
            position = p.position + p.forward * 3f;
            rotation = Quaternion.LookRotation(-p.forward, Vector3.up);
        }

        GameObject root = new GameObject("Training Dummy");
        Undo.RegisterCreatedObjectUndo(root, "Add Training Dummy");
        root.transform.SetPositionAndRotation(position, rotation);

        // Body (pivot of the root stays at the feet).
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, 1f, 0f);
        body.transform.localScale = new Vector3(0.8f, 1f, 0.8f);

        // Arm pointing forward, so you can see which way it faces.
        GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        arm.name = "Arm";
        arm.transform.SetParent(root.transform, false);
        arm.transform.localPosition = new Vector3(0.35f, 1.3f, 0.55f);
        arm.transform.localScale = new Vector3(0.15f, 0.15f, 0.9f);
        Object.DestroyImmediate(arm.GetComponent<Collider>());

        Health health = root.AddComponent<Health>();
        SerializedObject hs = new SerializedObject(health);
        hs.FindProperty("displayName").stringValue = "Dummy";
        hs.ApplyModifiedProperties();

        root.AddComponent<StaminaComponent>();
        root.AddComponent<PoiseComponent>();
        root.AddComponent<TrainingDummy>();
        AddDummyHitBody(root, false);

        Selection.activeGameObject = root;
        EditorSceneManager.MarkSceneDirty(root.scene);

        Debug.Log(player != null
            ? "Training Dummy added 3 m in front of the Player. Save the scene to keep it."
            : "Training Dummy added at (0, 0, 3). No PlayerController found in the scene.");
        if (player != null && player.GetComponent<HitCalculator>() == null)
            Debug.Log("The Player can't hit the dummy yet: run Tools > Blade and Reflex > Set Up Hit Detection.");
    }

    [MenuItem("Tools/Blade and Reflex/Add Enemy")]
    private static void AddEnemy()
    {
        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        if (player == null || player.GetComponent<CombatStateMachine>() == null
            || player.GetComponent<Health>() == null || player.GetComponent<HitCalculator>() == null)
        {
            Debug.LogWarning("Add Enemy: it copies the Player, which must be in the scene and set up first " +
                             "(Health, CombatStateMachine, HitCalculator).");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Add Enemy");
        int undoGroup = Undo.GetCurrentGroup();

        // Duplicating keeps the link to the model and points the bones at the copy.
        GameObject enemy = GameObjectUtility.DuplicateGameObject(player.gameObject);
        enemy.name = GameObjectUtility.GetUniqueNameForSibling(null, "Enemy");
        enemy.tag = "Untagged";
        Transform p = player.transform;
        // 2 m further along for each enemy already there, so they don't overlap.
        int others = Object.FindObjectsByType<EnemyController>(FindObjectsInactive.Include).Length;
        enemy.transform.SetPositionAndRotation(p.position + p.right * EnemyDistance + p.forward * (2f * others),
                                               Quaternion.LookRotation(-p.right, Vector3.up));

        Undo.DestroyObjectImmediate(enemy.GetComponent<PlayerController>());
        CopySharedMovement(player, Undo.AddComponent<EnemyController>(enemy));
        var brain = new SerializedObject(Undo.AddComponent<EnemyBrain>(enemy));
        var brawler = AssetDatabase.LoadAssetAtPath<EnemyProfile>(BrawlerPath);
        if (brawler == null)
            Debug.LogWarning($"Add Enemy: {BrawlerPath} is missing. Set the enemy's Enemy Profile by hand, or it won't fight.");
        brain.FindProperty("profile").objectReferenceValue = brawler;
        brain.ApplyModifiedProperties();

        var health = new SerializedObject(enemy.GetComponent<Health>());
        health.FindProperty("displayName").stringValue = brawler != null ? brawler.name : "Enemy";
        health.ApplyModifiedProperties();

        // Its attacks run on Animation Events and its blade follows its bones,
        // so it must keep animating while the camera looks away.
        Animator animator = enemy.GetComponentInChildren<Animator>();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        Material material = EnemyMaterial(enemy);
        if (material != null)
            foreach (Renderer r in enemy.GetComponentsInChildren<Renderer>())
                r.sharedMaterial = material;

        Selection.activeGameObject = enemy;
        EditorSceneManager.MarkSceneDirty(enemy.scene);
        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log($"{enemy.name} added {EnemyDistance} m to the Player's right. Save the scene to keep it.");
    }

    // Copy the values both controllers have (the FighterController fields:
    // speeds, attack steps, idle variety), but not the Animator reference.
    private static void CopySharedMovement(PlayerController from, EnemyController to)
    {
        var source = new SerializedObject(from);
        var copy = new SerializedObject(to);
        SerializedProperty property = source.GetIterator();
        for (bool more = property.NextVisible(true); more; more = property.NextVisible(false))
        {
            if (property.name != "m_Script" && property.name != "animator" && copy.FindProperty(property.name) != null)
                copy.CopyFromSerializedProperty(property);
        }
        copy.ApplyModifiedProperties();
    }

    // The Paladin's material, tinted red so the enemy is easy to tell from
    // the player. Made once and then reused.
    private static Material EnemyMaterial(GameObject enemy)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(EnemyMaterialPath);
        if (material != null)
            return material;

        Renderer source = enemy.GetComponentInChildren<Renderer>();
        if (source == null || source.sharedMaterial == null)
            return null;
        material = new Material(source.sharedMaterial) { color = new Color(1f, 0.45f, 0.4f) };
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            AssetDatabase.CreateFolder("Assets", "Materials");
        AssetDatabase.CreateAsset(material, EnemyMaterialPath);
        return material;
    }

    [MenuItem("Tools/Blade and Reflex/Set Up Hit Detection")]
    private static void SetUpHitDetection()
    {
        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogWarning("Set Up Hit Detection: no PlayerController found in the scene.");
            return;
        }

        GameObject go = player.gameObject;
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Set Up Hit Detection");
        int undoGroup = Undo.GetCurrentGroup();

        // ---- Player body ----
        if (go.GetComponent<HitBody>() == null)
        {
            HitBody body = Undo.AddComponent<HitBody>(go);
            if (!body.FillFromHumanoid())
                Debug.LogWarning("Set Up Hit Detection: the Player has no humanoid Animator, so its HitBody has no parts.");
        }

        // ---- Player blade ----
        HitCalculator calculator = go.GetComponent<HitCalculator>();
        if (calculator == null)
            calculator = Undo.AddComponent<HitCalculator>(go);

        if (!calculator.HasBlade)
        {
            Transform sword = FindChildEndingWith(go.transform, SwordBoneName);
            if (sword != null)
            {
                SerializedObject so = new SerializedObject(calculator);
                so.FindProperty("bladeBone").objectReferenceValue = sword;
                so.ApplyModifiedProperties();
            }
            else
            {
                Debug.LogWarning($"Set Up Hit Detection: no bone named '*{SwordBoneName}' under the Player. " +
                                 "Set HitCalculator's Blade Bone by hand.");
            }
        }

        // ---- Dummies ----
        foreach (TrainingDummy dummy in Object.FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include))
            if (dummy.GetComponent<HitBody>() == null)
            {
                AddDummyHitBody(dummy.gameObject, true);
                EditorSceneManager.MarkSceneDirty(dummy.gameObject.scene);
            }

        EditorSceneManager.MarkSceneDirty(go.scene);
        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log("Hit detection set up. Save the scene to keep it.");
    }

    [MenuItem("Tools/Blade and Reflex/Set Up Stamina and Poise")]
    private static void SetUpStaminaAndPoise()
    {
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Set Up Stamina and Poise");
        int undoGroup = Undo.GetCurrentGroup();

        int count = 0;
        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        if (player != null)
            count += AddStaminaAndPoise(player.gameObject);
        else
            Debug.LogWarning("Set Up Stamina and Poise: no PlayerController found in the scene.");
        foreach (TrainingDummy dummy in Object.FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include))
            count += AddStaminaAndPoise(dummy.gameObject);

        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log($"Stamina and poise set up ({count} component(s) added). Save the scene to keep it.");
    }

    [MenuItem("Tools/Blade and Reflex/Set Up HUD")]
    private static void SetUpHud()
    {
        if (Object.FindAnyObjectByType<CombatHud>(FindObjectsInactive.Include) != null)
        {
            Debug.Log("Set Up HUD: the scene already has a Combat HUD.");
            return;
        }

        var go = new GameObject("Combat HUD");
        Undo.RegisterCreatedObjectUndo(go, "Set Up HUD");
        CombatHud hud = go.AddComponent<CombatHud>();
        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        if (player != null)
        {
            var so = new SerializedObject(hud);
            so.FindProperty("player").objectReferenceValue = player;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("Combat HUD added. Save the scene to keep it.");
    }

    // Adds whichever of StaminaComponent / PoiseComponent is missing; returns how many were added.
    private static int AddStaminaAndPoise(GameObject go)
    {
        int added = 0;
        if (go.GetComponent<StaminaComponent>() == null)
        {
            Undo.AddComponent<StaminaComponent>(go);
            added++;
        }
        if (go.GetComponent<PoiseComponent>() == null)
        {
            Undo.AddComponent<PoiseComponent>(go);
            added++;
        }
        if (added > 0)
            EditorSceneManager.MarkSceneDirty(go.scene);
        return added;
    }

    // Capsules matching the dummy's primitive body and arm (positions in the root's space).
    private static void AddDummyHitBody(GameObject root, bool undoable)
    {
        HitBody hitBody = undoable ? Undo.AddComponent<HitBody>(root) : root.AddComponent<HitBody>();
        // Body: Unity capsule (height 2, radius 0.5) scaled 0.8 wide, centred 1 m up.
        hitBody.AddPart("Body", root.transform, new Vector3(0f, 0.4f, 0f), new Vector3(0f, 1.6f, 0f), 0.4f);
        // Arm: 0.9 m long, 0.15 m thick cube centred at (0.35, 1.3, 0.55).
        hitBody.AddPart("Arm", root.transform, new Vector3(0.35f, 1.3f, 0.175f), new Vector3(0.35f, 1.3f, 0.925f), 0.075f);
        EditorUtility.SetDirty(hitBody);
    }

    private static Transform FindChildEndingWith(Transform root, string suffix)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.EndsWith(suffix, System.StringComparison.Ordinal))
                return t;
        return null;
    }
}
