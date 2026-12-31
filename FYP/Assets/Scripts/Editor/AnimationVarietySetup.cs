using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// "Tools > Blade and Reflex > Set Up Animation Variety" gives the Player
/// several clips for idles, attacks and hit reactions. Safe to run again:
/// each step is skipped if already done. These are asset changes saved
/// straight to disk; Ctrl+Z does not undo them (use version control).
///
/// 1. Idle: the idle point of the Locomotion 2D blend tree becomes a 1D
///    "Idle Variants" tree on IdleVariant (four idle clips);
///    FighterController drifts between them while standing still. Each idle
///    bakes its root movement into the pose so the feet don't slide.
/// 2. Attacks: one light swing per guard direction, states
///    Attack_Light_Left / _Right / _Top (AttackLight trigger + AttackIndex
///    0-2, the GuardDirection value; Top currently reuses the Right clip),
///    and the old attack state becomes Attack_Heavy (AttackHeavy trigger).
///    Each light clip gets the
///    ActiveStart / ActiveEnd / AttackEnd Animation Events, placed where the
///    sword tip moves fastest (measured: tip speed above ~15 m/s).
/// 3. Hit reactions: HitReact plays one of two clips (HitVariant) and
///    BlockImpact one of two (BlockHitVariant); CombatStateMachine picks.
/// 4. Feints: every attack state can be left early on the Feint trigger, to
///    BlockRaise if Blocking is set, else to Locomotion.
///
/// This file must stay inside a folder called "Editor".
/// </summary>
public static class AnimationVarietySetup
{
    private const string ControllerPath = "Assets/Animation/Player/PlayerAnimator.controller";
    private const string Anim = "Assets/Animation/";

    private static readonly string[] IdleClips =
    {
        Anim + "Player/Idle.anim",
        Anim + "Player/Idle 1.anim",
        Anim + "sword and shield idle (2).fbx",
        Anim + "sword and shield idle (3).fbx",
    };

    // One light swing per guard direction, in GuardDirection order (the
    // AttackIndex value): Left, Right, Top. The direction is the side the
    // swing starts on, from the attacker's point of view, measured by
    // sampling each clip on the Paladin and tracking the blade tip
    // (mixamorig:Sword_joint + HitCalculator's tipLocal) in the player's
    // local space during its fastest part:
    //   slash (3): tip moves left to right and rises   -> Left
    //   slash:     tip moves right to left and falls   -> Right
    // (slash (5) is the same swing as slash, so it was dropped; the heavy
    // attack's clip swings from the left.)
    // Top has no good overhead clip yet: slash (4) and "sword and shield
    // attack" both fall from above the head but looked wrong in play, so Top
    // reuses slash as a stand-in (the game still treats it as a top attack).
    // Event times are fractions of the clip: ActiveStart, ActiveEnd,
    // AttackEnd. ActiveStart/ActiveEnd bracket the 2% steps where the tip
    // moves faster than ~15 m/s (clip played at 1x); AttackEnd is where the
    // swing has settled, chosen by eye (about 0.70).
    private static readonly (string state, string path, float start, float end, float done)[] LightAttacks =
    {
        ("Attack_Light_Left",  Anim + "sword and shield slash (3).fbx", 0.43f, 0.54f, 0.72f),
        ("Attack_Light_Right", Anim + "sword and shield slash.fbx",     0.35f, 0.48f, 0.70f),
        // Stand-in: same clip as Right. The Animation Events are written to
        // the clip, which both states share, so these timings must equal Right's.
        ("Attack_Light_Top",   Anim + "sword and shield slash.fbx",     0.35f, 0.48f, 0.70f),
    };
    private const float LightAttackSpeed = 1.5f;   // playback speed of the light swing states
    private const float FeintBlend = 0.15f;        // seconds from a cancelled wind-up to the block or idle; keep below CombatStateMachine's feintRecovery
    private const float HeavyAttackSpeed = 1.2f;   // the heavy swing plays slower than before (1.5)

    private static readonly string[] HitClips =
    {
        Anim + "sword and shield impact (2).fbx",
        Anim + "sword and shield impact (3).fbx",
    };
    private static readonly string[] BlockHitClips =
    {
        Anim + "sword and shield impact.fbx",
        Anim + "sword and shield block (2).fbx",
    };

    [MenuItem("Tools/Blade and Reflex/Set Up Animation Variety")]
    private static void SetUp()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogWarning($"Set Up Animation Variety: no Animator Controller at {ControllerPath}.");
            return;
        }

        // Clip import settings first (reimports must finish before clips are used).
        // The .anim idles already loop; the FBX idles have to be told to.
        // Every idle bakes its root movement into the pose: root motion is off
        // in this project, so an idle that sways or turns its root would
        // otherwise drag the planted feet across the floor.
        foreach (string idle in IdleClips)
        {
            if (idle.EndsWith(".fbx"))
                MakeFbxClipLoop(idle);
            BakeRootIntoPose(idle);
        }
        foreach (var a in LightAttacks)
            AddAttackEvents(a.path, a.start, a.end, a.done);

        AddParameter(controller, "IdleVariant", AnimatorControllerParameterType.Float);
        AddParameter(controller, "HitVariant", AnimatorControllerParameterType.Float);
        AddParameter(controller, "BlockHitVariant", AnimatorControllerParameterType.Float);
        AddParameter(controller, "AttackIndex", AnimatorControllerParameterType.Int);
        AddParameter(controller, "AttackHeavy", AnimatorControllerParameterType.Trigger);
        AddParameter(controller, "Feint", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        SetUpIdle(controller, sm);
        SetUpAttacks(controller, sm);
        SetUpFeints(sm);
        SetUpVariants(controller, FindState(sm, "HitReact"), "Hit Variants", "HitVariant", HitClips);
        SetUpVariants(controller, FindState(sm, "BlockImpact"), "Block Hit Variants", "BlockHitVariant", BlockHitClips);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Undo.ClearUndo(controller);
        Debug.Log("Animation variety set up (see any warnings above): idles, light swings Left / Right / Top + heavy (hold attack), feints, hit and block reactions. " +
                  "(Asset changes are saved to disk and can't be undone with Ctrl+Z.)");
    }

    // ------------------------------------------------------------ Idle

    private static void SetUpIdle(AnimatorController controller, AnimatorStateMachine sm)
    {
        AnimatorState locomotion = FindState(sm, "Locomotion");
        if (!(locomotion?.motion is BlendTree tree))
        {
            Debug.LogWarning("Set Up Animation Variety: Locomotion has no blend tree. Run Set Up Lock-On first.");
            return;
        }

        ChildMotion[] children = tree.children;
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].position != Vector2.zero)
                continue;   // the idle sits at zero velocity
            if (children[i].motion is BlendTree existing && existing.name == "Idle Variants")
                return;     // already done

            children[i].motion = CreateTree(controller, "Idle Variants", "IdleVariant", IdleClips);
            tree.children = children;
            EditorUtility.SetDirty(tree);
            return;
        }
        Debug.LogWarning("Set Up Animation Variety: no idle (0, 0) point in the Locomotion blend tree.");
    }

    // ------------------------------------------------------------ Attacks

    private static void SetUpAttacks(AnimatorController controller, AnimatorStateMachine sm)
    {
        // Each step below is safe to repeat: the rename and trigger swap give
        // the same result again, and existing light states are skipped.
        AnimatorState heavy = FindState(sm, "Attack_Light") ?? FindState(sm, "Attack_Heavy");
        AnimatorState locomotion = FindState(sm, "Locomotion");
        if (heavy == null || locomotion == null)
        {
            Debug.LogWarning("Set Up Animation Variety: expected 'Attack_Light' and 'Locomotion' states.");
            return;
        }

        // The old attack becomes the heavy attack.
        heavy.name = "Attack_Heavy";
        heavy.speed = HeavyAttackSpeed;
        foreach (AnimatorStateTransition t in sm.anyStateTransitions)
        {
            if (t.destinationState != heavy)
                continue;
            foreach (AnimatorCondition c in t.conditions)
                t.RemoveCondition(c);
            t.AddCondition(AnimatorConditionMode.If, 0f, "AttackHeavy");
        }

        // Exit timing copied from the heavy state's transition back to Locomotion.
        float exitDuration = 0.2f;
        foreach (AnimatorStateTransition t in heavy.transitions)
            if (t.destinationState == locomotion && t.hasExitTime)   // not the feint transition
                exitDuration = t.duration;

        for (int i = 0; i < LightAttacks.Length; i++)
        {
            AnimationClip clip = LoadClip(LightAttacks[i].path);
            if (clip == null)
            {
                Debug.LogWarning($"Set Up Animation Variety: no clip in {LightAttacks[i].path}.");
                continue;
            }

            // An earlier version numbered the swings (Attack_Light_1..3, a
            // chain); the state for AttackIndex i is renamed and re-pointed
            // at its direction's clip, keeping its transitions.
            AnimatorState existing = FindState(sm, LightAttacks[i].state) ?? FindState(sm, $"Attack_Light_{i + 1}");
            if (existing != null)
            {
                existing.name = LightAttacks[i].state;
                existing.motion = clip;
                foreach (AnimatorStateTransition t in existing.transitions)
                    if (t.destinationState == locomotion && t.hasExitTime)
                        t.exitTime = LightAttacks[i].done;
                continue;
            }

            AnimatorState state = sm.AddState(LightAttacks[i].state, StatePosition(sm, heavy) + new Vector3(220f, (i - 1) * 60f, 0f));
            state.motion = clip;
            state.tag = "Attack";
            state.speed = LightAttackSpeed;

            AnimatorStateTransition enter = sm.AddAnyStateTransition(state);
            enter.AddCondition(AnimatorConditionMode.If, 0f, "AttackLight");
            enter.AddCondition(AnimatorConditionMode.Equals, i, "AttackIndex");
            enter.hasExitTime = false;
            enter.duration = 0.05f;
            enter.canTransitionToSelf = false;

            AnimatorStateTransition exit = state.AddTransition(locomotion);
            exit.hasExitTime = true;
            exit.exitTime = LightAttacks[i].done;
            exit.duration = exitDuration;
        }
    }

    // Feint transitions out of every attack state. The one to BlockRaise comes
    // first, so it wins while block is held. (A roll needs none: Dodge is an
    // Any State transition.)
    private static void SetUpFeints(AnimatorStateMachine sm)
    {
        AnimatorState locomotion = FindState(sm, "Locomotion");
        AnimatorState blockRaise = FindState(sm, "BlockRaise");
        if (locomotion == null || blockRaise == null)
        {
            Debug.LogWarning("Set Up Animation Variety: expected 'Locomotion' and 'BlockRaise' states for feints.");
            return;
        }

        foreach (ChildAnimatorState child in sm.states)
        {
            if (child.state.tag != "Attack" || RefreshFeint(child.state))
                continue;
            AddFeint(child.state, blockRaise).AddCondition(AnimatorConditionMode.If, 0f, "Blocking");
            AddFeint(child.state, locomotion);
        }
    }

    // Sets the blend time of feint transitions that are already there. Returns false if there are none.
    private static bool RefreshFeint(AnimatorState state)
    {
        bool found = false;
        foreach (AnimatorStateTransition t in state.transitions)
            foreach (AnimatorCondition c in t.conditions)
                if (c.parameter == "Feint")
                {
                    t.duration = FeintBlend;
                    found = true;
                }
        return found;
    }

    private static AnimatorStateTransition AddFeint(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.AddCondition(AnimatorConditionMode.If, 0f, "Feint");
        t.hasExitTime = false;
        t.hasFixedDuration = true;
        t.duration = FeintBlend;
        return t;
    }

    private static void AddAttackEvents(string path, float start, float end, float done)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
            return;

        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0)
            clips = importer.defaultClipAnimations;
        if (clips.Length == 0)
            return;
        foreach (AnimationEvent e in clips[0].events)
            if (e.functionName == "ActiveStart")
                return;   // already done

        var events = new List<AnimationEvent>(clips[0].events)
        {
            new AnimationEvent { functionName = "ActiveStart", time = start },
            new AnimationEvent { functionName = "ActiveEnd", time = end },
            new AnimationEvent { functionName = "AttackEnd", time = done },
        };
        clips[0].events = events.ToArray();   // ModelImporter event times are fractions of the clip
        importer.clipAnimations = clips;
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------ Reactions

    private static void SetUpVariants(AnimatorController controller, AnimatorState state, string treeName,
                                      string parameter, string[] clipPaths)
    {
        if (state == null)
        {
            Debug.LogWarning($"Set Up Animation Variety: no state for '{treeName}'.");
            return;
        }
        if (state.motion is BlendTree existing && existing.name == treeName)
            return;   // already done

        state.motion = CreateTree(controller, treeName, parameter, clipPaths);
    }

    // ------------------------------------------------------------ Helpers

    // A 1D blend tree on 'parameter' with one clip at each whole number 0, 1, 2...
    private static BlendTree CreateTree(AnimatorController controller, string treeName, string parameter, string[] clipPaths)
    {
        var tree = new BlendTree
        {
            name = treeName,
            blendType = BlendTreeType.Simple1D,
            blendParameter = parameter,
            useAutomaticThresholds = false,
            hideFlags = HideFlags.HideInHierarchy
        };
        AssetDatabase.AddObjectToAsset(tree, controller);
        float threshold = 0f;
        foreach (string path in clipPaths)
        {
            AnimationClip clip = LoadClip(path);
            if (clip == null)
            {
                Debug.LogWarning($"Set Up Animation Variety: no clip in {path}; left out of {treeName}.");
                continue;
            }
            tree.AddChild(clip, threshold);
            threshold += 1f;
        }
        return tree;
    }

    // "Bake Into Pose" for root rotation, height and XZ position, so the clip's
    // root movement stays in the pose instead of being thrown away. Unity
    // stores this in two places with different names: .anim clips keep it on
    // the clip (loopBlend*), FBX clips on the importer (lockRoot*).
    private static void BakeRootIntoPose(string path)
    {
        if (path.EndsWith(".anim"))
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
                return;
            AnimationClipSettings s = AnimationUtility.GetAnimationClipSettings(clip);
            if (s.loopBlendOrientation && s.loopBlendPositionY && s.loopBlendPositionXZ)
                return;
            s.loopBlendOrientation = true;
            s.loopBlendPositionY = true;
            s.loopBlendPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, s);
            EditorUtility.SetDirty(clip);
            return;
        }

        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
            return;
        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0)
            clips = importer.defaultClipAnimations;
        if (clips.Length == 0 || (clips[0].lockRootRotation && clips[0].lockRootHeightY && clips[0].lockRootPositionXZ))
            return;
        clips[0].lockRootRotation = true;
        clips[0].lockRootHeightY = true;
        clips[0].lockRootPositionXZ = true;
        importer.clipAnimations = clips;
        importer.SaveAndReimport();
    }

    private static void MakeFbxClipLoop(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
            return;
        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0)
            clips = importer.defaultClipAnimations;
        if (clips.Length == 0 || clips[0].loopTime)
            return;
        clips[0].loopTime = true;
        importer.clipAnimations = clips;
        importer.SaveAndReimport();
    }

    private static AnimationClip LoadClip(string path)
    {
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        return null;
    }

    // Where a state sits in the Animator window (stored on the state machine, not the state).
    private static Vector3 StatePosition(AnimatorStateMachine machine, AnimatorState state)
    {
        foreach (ChildAnimatorState child in machine.states)
            if (child.state == state)
                return child.position;
        return Vector3.zero;
    }

    private static AnimatorState FindState(AnimatorStateMachine machine, string stateName)
    {
        foreach (ChildAnimatorState child in machine.states)
            if (child.state.name == stateName)
                return child.state;
        foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
        {
            AnimatorState found = FindState(sub.stateMachine, stateName);
            if (found != null)
                return found;
        }
        return null;
    }

    private static void AddParameter(AnimatorController controller, string paramName, AnimatorControllerParameterType type)
    {
        foreach (AnimatorControllerParameter p in controller.parameters)
            if (p.name == paramName)
                return;
        controller.AddParameter(paramName, type);
    }
}
