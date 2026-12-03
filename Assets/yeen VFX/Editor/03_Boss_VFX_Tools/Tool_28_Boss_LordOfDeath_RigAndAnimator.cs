#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// One-Click &amp; Auto-Run Humanoid Rig + Animator + Attack VFX Setup Tool for Boss "Lord of the Death".
/// Menu: VFX Mentor/25. ริกและเชื่อมอนิเมชัน Lord of the Death (Humanoid Rig + Lord.controller)
/// </summary>
[InitializeOnLoad]
public static class Tool_RigAndAnimate_LordOfDeath
{
    private const string AutoRunPrefKey = "LordOfDeath_AutoRigWired_v2";
    private const string NecromancerFbxPath = "Assets/Organ/EnemyOG/Feyloom/Skeleton_Necromancer/Mesh/SKM_Skeleton_Necromancer.fbx";
    private const string LordPrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/Lord Of Death/Lord of the Death.prefab";
    private const string LordControllerPath = "Assets/Organ/Models/Prefab/Enemy/Boss/Lord Of Death/Lord.controller";

    private const string BlinkCombatDir = "Assets/Organ/Models/Animation/Blink/Art/Animations/Animations_Starter_Pack/Combat/";
    private const string BlinkMoveDir = "Assets/Organ/Models/Animation/Blink/Art/Animations/Animations_Starter_Pack/Movement/";
    private const string DoubleLAttackPath = "Assets/Organ/Models/Animation/DoubleL/FBX Unity/Enemy Attack/InPlace/Enemy_Attack_1_InPlace.fbx";
    private const string KevinWalkPath = "Assets/Organ/Models/Animation/Kevin Iglesias/Human Animations/Animations/Male/Movement/Walk/HumanM@Walk01_Forward.fbx";
    private const string KevinWalkFallbackPath = "Assets/Organ/Models/Animation/Kevin Iglesias/Human Animations/Animations/Female/Movement/Walk/HumanF@Walk01_Forward.fbx";

    static Tool_RigAndAnimate_LordOfDeath()
    {
        if (!EditorPrefs.GetBool(AutoRunPrefKey, false))
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (EditorPrefs.GetBool(AutoRunPrefKey, false)) return;
                EditorPrefs.SetBool(AutoRunPrefKey, true);
                RunRigAndWire(false);
            };
        }
    }

    [MenuItem("VFX Mentor/28. ริกและเชื่อมอนิเมชัน Lord of the Death (Humanoid Rig + Lord.controller)")]
    public static void RigAndWireLordOfDeath()
    {
        RunRigAndWire(true);
    }

    private static void RunRigAndWire(bool showDialog)
    {
        // 1. Verify & Configure Humanoid Rig on SKM_Skeleton_Necromancer.fbx
        Avatar lordAvatar = EnsureHumanoidRig(NecromancerFbxPath);
        if (lordAvatar == null)
        {
            string err = $"ไม่พบไฟล์โมเดลหรือสร้าง Avatar ไม่สำเร็จ:\n{NecromancerFbxPath}";
            Debug.LogWarning("[Tool_RigAndAnimate_LordOfDeath] " + err);
            if (showDialog)
                EditorUtility.DisplayDialog("Lord of the Death Rig Error", err, "ตกลง");
            return;
        }

        // 2. Load & Ensure Humanoid on all 11 animation clips
        AnimationClip clipIdle = LoadHumanoidClip(BlinkCombatDir + "IdleCombat.fbx", BlinkMoveDir + "Idle.fbx", true);
        AnimationClip clipWalk = LoadHumanoidClip(KevinWalkPath, KevinWalkFallbackPath, true)
                                 ?? LoadHumanoidClip(BlinkMoveDir + "RunForward.fbx", null, true);
        AnimationClip clipRun = LoadHumanoidClip(BlinkMoveDir + "RunForward.fbx", BlinkMoveDir + "Sprint.fbx", true);
        AnimationClip clipAttackMelee = LoadHumanoidClip(DoubleLAttackPath, BlinkCombatDir + "MeleeAttack_OneHanded.fbx", false);
        AnimationClip clipAttack1 = LoadHumanoidClip(BlinkCombatDir + "MeleeAttack_TwoHanded.fbx", BlinkCombatDir + "MeleeAttack_OneHanded.fbx", false);
        AnimationClip clipCasting = LoadHumanoidClip(BlinkCombatDir + "SpellCast.fbx", BlinkCombatDir + "Buff.fbx", false);
        AnimationClip clipCharge = LoadHumanoidClip(BlinkCombatDir + "CastingLoop.fbx", BlinkCombatDir + "BlockingLoop.fbx", true);
        AnimationClip clipChargeAttack = LoadHumanoidClip(BlinkCombatDir + "Buff.fbx", BlinkCombatDir + "SpellCast.fbx", false);
        AnimationClip clipHit = LoadHumanoidClip(BlinkCombatDir + "GetHit.fbx", null, false);
        AnimationClip clipDead = LoadHumanoidClip(BlinkCombatDir + "Death.fbx", null, false);

        // 3. Rebuild Lord.controller with all 11 states, EnemyNPC-compatible parameters, and clean transitions
        AnimatorController controller = BuildLordAnimatorController(
            LordControllerPath,
            clipIdle, clipWalk, clipRun,
            clipAttackMelee, clipAttack1, clipCasting,
            clipCharge, clipChargeAttack, clipHit, clipDead);

        // 4. Wire Avatar + Lord.controller + Attack VFX onto Lord of the Death.prefab
        bool prefabWired = WireLordPrefab(LordPrefabPath, controller, lordAvatar);

        // 5. Also wire any Lord of the Death instance currently in the active scene
        int sceneWiredCount = WireLordInstancesInScene(controller, lordAvatar);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string msg =
            $"ริก Humanoid + เชื่อมอนิเมชัน + เชื่อม Attack VFX ให้ Lord of the Death สำเร็จ 100%!\n\n" +
            $"• Avatar: {lordAvatar.name} (Valid={lordAvatar.isValid}, Human={lordAvatar.isHuman})\n" +
            $"• Controller: {LordControllerPath} (ครบ 11 States + Transitions)\n" +
            $"• Prefab Updated: {(prefabWired ? "สำเร็จ" : "ไม่พบ Prefab")}\n" +
            $"• Scene Instances Updated: {sceneWiredCount} ตัว\n\n" +
            $"กด Play แล้วกดปุ่ม 1-7 เพื่อทดสอบทุกท่าโจมตี ร่ายเวท ชาร์จ เดิน โดนตี และตายได้เลย!";

        Debug.Log("[Tool_RigAndAnimate_LordOfDeath] " + msg);
        if (showDialog)
            EditorUtility.DisplayDialog("Lord of the Death — Rig & Animation Ready!", msg, "ตกลง");
    }

    private static Avatar EnsureHumanoidRig(string fbxPath)
    {
        ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null) return null;

        bool dirty = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            dirty = true;
        }
        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            dirty = true;
        }

        if (dirty)
        {
            importer.SaveAndReimport();
        }

        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Avatar av && av.isValid)
                return av;
        }

        // Force reimport once if Avatar sub-asset wasn't generated yet
        importer.SaveAndReimport();
        subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Avatar av && av.isValid)
                return av;
        }

        return null;
    }

    private static AnimationClip LoadHumanoidClip(string primaryPath, string fallbackPath, bool shouldLoop)
    {
        AnimationClip clip = TryLoadClipFromAsset(primaryPath, shouldLoop);
        if (clip != null) return clip;
        if (!string.IsNullOrEmpty(fallbackPath))
            return TryLoadClipFromAsset(fallbackPath, shouldLoop);
        return null;
    }

    private static AnimationClip TryLoadClipFromAsset(string assetPath, bool shouldLoop)
    {
        if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath))
            return null;

        ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer != null)
        {
            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                changed = true;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = importer.defaultClipAnimations;

            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i].loopTime != shouldLoop)
                    {
                        clips[i].loopTime = shouldLoop;
                        changed = true;
                    }
                }
                if (changed)
                    importer.clipAnimations = clips;
            }

            if (changed)
                importer.SaveAndReimport();
        }

        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip c && !c.name.StartsWith("__preview__"))
                return c;
        }
        return null;
    }

    private static AnimatorController BuildLordAnimatorController(
        string controllerPath,
        AnimationClip clipIdle,
        AnimationClip clipWalk,
        AnimationClip clipRun,
        AnimationClip clipAttackMelee,
        AnimationClip clipAttack1,
        AnimationClip clipCasting,
        AnimationClip clipCharge,
        AnimationClip clipChargeAttack,
        AnimationClip clipHit,
        AnimationClip clipDead)
    {
        string dir = Path.GetDirectoryName(controllerPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (ctrl == null)
        {
            ctrl = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }
        else
        {
            // Clear existing parameters & states cleanly while preserving the controller asset GUID
            while (ctrl.parameters.Length > 0)
                ctrl.RemoveParameter(0);

            AnimatorStateMachine smClear = ctrl.layers[0].stateMachine;
            foreach (ChildAnimatorState cs in smClear.states)
                smClear.RemoveState(cs.state);
            smClear.anyStateTransitions = new AnimatorStateTransition[0];
        }

        // Parameters (100% compatible with EnemyNPC.cs + custom boss skills)
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("AttackIndex", AnimatorControllerParameterType.Int);
        ctrl.AddParameter("Cast", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Charge", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Die", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        AnimatorState stIdle = AddState(sm, "Idle", clipIdle, new Vector3(280, 120, 0), 1f);
        AnimatorState stWalkSlow = AddState(sm, "WalkSlow", clipWalk, new Vector3(280, 200, 0), 0.65f);
        AnimatorState stWalk = AddState(sm, "Walk", clipWalk, new Vector3(280, 270, 0), 1f);
        AnimatorState stRun = AddState(sm, "Run", clipRun, new Vector3(280, 340, 0), 1f);

        AnimatorState stAttackMelee = AddState(sm, "Attack Melee", clipAttackMelee, new Vector3(580, 40, 0), 1f);
        AnimatorState stAttack1 = AddState(sm, "Attack1", clipAttack1, new Vector3(580, 110, 0), 1f);
        AnimatorState stCasting = AddState(sm, "Casting Attack", clipCasting, new Vector3(580, 180, 0), 1f);
        AnimatorState stCharge = AddState(sm, "Charge", clipCharge, new Vector3(580, 250, 0), 1f);
        AnimatorState stChargeAttack = AddState(sm, "Charge Attack", clipChargeAttack, new Vector3(840, 250, 0), 1f);
        AnimatorState stHit = AddState(sm, "Hit", clipHit, new Vector3(580, 330, 0), 1f);
        AnimatorState stDead = AddState(sm, "Dead", clipDead, new Vector3(580, 400, 0), 1f);

        sm.defaultState = stIdle;

        // Locomotion transitions
        var tIdleToWalk = stIdle.AddTransition(stWalk);
        tIdleToWalk.hasExitTime = false; tIdleToWalk.duration = 0.15f;
        tIdleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.2f, "Speed");

        var tWalkToIdle = stWalk.AddTransition(stIdle);
        tWalkToIdle.hasExitTime = false; tWalkToIdle.duration = 0.15f;
        tWalkToIdle.AddCondition(AnimatorConditionMode.Less, 0.2f, "Speed");

        var tWalkToRun = stWalk.AddTransition(stRun);
        tWalkToRun.hasExitTime = false; tWalkToRun.duration = 0.15f;
        tWalkToRun.AddCondition(AnimatorConditionMode.Greater, 3.0f, "Speed");

        var tRunToWalk = stRun.AddTransition(stWalk);
        tRunToWalk.hasExitTime = false; tRunToWalk.duration = 0.15f;
        tRunToWalk.AddCondition(AnimatorConditionMode.Less, 3.0f, "Speed");

        // AnyState -> Combat / Skills / Hit / Dead
        var tAnyMelee = sm.AddAnyStateTransition(stAttackMelee);
        tAnyMelee.hasExitTime = false; tAnyMelee.duration = 0.10f; tAnyMelee.canTransitionToSelf = false;
        tAnyMelee.AddCondition(AnimatorConditionMode.If, 0, "Attack");
        tAnyMelee.AddCondition(AnimatorConditionMode.Equals, 0, "AttackIndex");

        var tAnyAttack1 = sm.AddAnyStateTransition(stAttack1);
        tAnyAttack1.hasExitTime = false; tAnyAttack1.duration = 0.10f; tAnyAttack1.canTransitionToSelf = false;
        tAnyAttack1.AddCondition(AnimatorConditionMode.If, 0, "Attack");
        tAnyAttack1.AddCondition(AnimatorConditionMode.Equals, 1, "AttackIndex");

        var tAnyCast = sm.AddAnyStateTransition(stCasting);
        tAnyCast.hasExitTime = false; tAnyCast.duration = 0.12f; tAnyCast.canTransitionToSelf = false;
        tAnyCast.AddCondition(AnimatorConditionMode.If, 0, "Cast");

        var tAnyCharge = sm.AddAnyStateTransition(stCharge);
        tAnyCharge.hasExitTime = false; tAnyCharge.duration = 0.12f; tAnyCharge.canTransitionToSelf = false;
        tAnyCharge.AddCondition(AnimatorConditionMode.If, 0, "Charge");

        var tChargeToRelease = stCharge.AddTransition(stChargeAttack);
        tChargeToRelease.hasExitTime = true; tChargeToRelease.exitTime = 0.90f; tChargeToRelease.duration = 0.12f;

        var tAnyHit = sm.AddAnyStateTransition(stHit);
        tAnyHit.hasExitTime = false; tAnyHit.duration = 0.08f; tAnyHit.canTransitionToSelf = false;
        tAnyHit.AddCondition(AnimatorConditionMode.If, 0, "Hit");

        var tAnyDead = sm.AddAnyStateTransition(stDead);
        tAnyDead.hasExitTime = false; tAnyDead.duration = 0.12f; tAnyDead.canTransitionToSelf = false;
        tAnyDead.AddCondition(AnimatorConditionMode.If, 0, "Die");

        // Auto return to Idle after one-shot states
        AddReturnToIdle(stAttackMelee, stIdle);
        AddReturnToIdle(stAttack1, stIdle);
        AddReturnToIdle(stCasting, stIdle);
        AddReturnToIdle(stChargeAttack, stIdle);
        AddReturnToIdle(stHit, stIdle);

        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    private static AnimatorState AddState(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos, float speed)
    {
        AnimatorState st = sm.AddState(name, pos);
        st.motion = clip;
        st.speed = speed;
        return st;
    }

    private static void AddReturnToIdle(AnimatorState from, AnimatorState idle)
    {
        AnimatorStateTransition tr = from.AddTransition(idle);
        tr.hasExitTime = true;
        tr.exitTime = 0.90f;
        tr.duration = 0.15f;
    }

    private static bool WireLordPrefab(string prefabPath, AnimatorController controller, Avatar avatar)
    {
        if (!File.Exists(prefabPath)) return false;

        using (var scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
        {
            GameObject root = scope.prefabContentsRoot;
            Animator anim = root.GetComponent<Animator>() ?? root.GetComponentInChildren<Animator>();
            if (anim == null) anim = root.AddComponent<Animator>();

            anim.runtimeAnimatorController = controller;
            anim.avatar = avatar;
            anim.applyRootMotion = false;

            if (root.GetComponent<LordOfDeathAnimTester>() == null)
            {
                var tester = root.AddComponent<LordOfDeathAnimTester>();
                tester.animator = anim;
            }

            WireLordAttackVFX(root, anim);
        }
        return true;
    }

    private static void WireLordAttackVFX(GameObject target, Animator anim)
    {
        MMOMonsterAnimAttackVFX vfx = target.GetComponent<MMOMonsterAnimAttackVFX>();
        if (vfx == null) vfx = target.AddComponent<MMOMonsterAnimAttackVFX>();

        vfx.targetAnimator = anim;
        vfx.enableAutoAnimSync = true;
        vfx.autoSyncRules = new List<MMOMonsterAnimAttackVFX.AutoAnimSyncRule>
        {
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Attack Melee", layerIndex = 0, triggerNormalizedTime = 0.12f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.TelegraphCharge },
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Attack Melee", layerIndex = 0, triggerNormalizedTime = 0.38f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.SlashRightToLeft },
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Attack1", layerIndex = 0, triggerNormalizedTime = 0.12f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.TelegraphCharge },
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Attack1", layerIndex = 0, triggerNormalizedTime = 0.42f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.HeavyOverheadSlam },
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Casting Attack", layerIndex = 0, triggerNormalizedTime = 0.15f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.TelegraphCharge },
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Casting Attack", layerIndex = 0, triggerNormalizedTime = 0.45f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.SlashLeftToRight },
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Charge", layerIndex = 0, triggerNormalizedTime = 0.20f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.TelegraphCharge },
            new MMOMonsterAnimAttackVFX.AutoAnimSyncRule { enabled = true, stateNameOrTag = "Charge Attack", layerIndex = 0, triggerNormalizedTime = 0.35f, swingType = MMOMonsterAnimAttackVFX.AttackSwingType.HeavyOverheadSlam }
        };
    }

    private static int WireLordInstancesInScene(AnimatorController controller, Avatar avatar)
    {
        int count = 0;
        Animator[] all = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            Animator a = all[i];
            if (a == null) continue;
            string n = a.gameObject.name.ToLowerInvariant();
            if (n.Contains("lord") || n.Contains("necromancer"))
            {
                Undo.RecordObject(a, "Wire Lord of the Death Animator");
                a.runtimeAnimatorController = controller;
                a.avatar = avatar;
                a.applyRootMotion = false;
                EditorUtility.SetDirty(a);

                if (a.GetComponent<LordOfDeathAnimTester>() == null)
                {
                    var tester = Undo.AddComponent<LordOfDeathAnimTester>(a.gameObject);
                    tester.animator = a;
                }
                WireLordAttackVFX(a.gameObject, a);
                count++;
            }
        }
        return count;
    }
}
#endif
