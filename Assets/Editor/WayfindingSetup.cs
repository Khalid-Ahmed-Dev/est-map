using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using TMPro;
using ESTMap.Wayfinding;

/// <summary>
/// Outil Editor : installe le systeme de navigation (wayfinding) pour zakaria.
///  - Cree les marqueurs de lieux a partir des etiquettes de "Doors" + "security".
///  - Ajoute un NavMeshSurface sur la scene et le bake.
///  - Configure zakaria : NavMeshAgent + NPCNavigator + Animator (controller Mixamo).
///  - Configure la camera de suivi + le menu (Canvas) + l'EventSystem.
/// Menu : Tools > EST map > Wayfinding Setup
/// Screenshots : Tools > EST map > Capturer tous les screenshots
/// </summary>
public static class WayfindingSetup
{
    private const string CtrlPath = "Assets/EST model/NPC/zakaria_Locomotion.controller";
    private const string PackPath = "Assets/Locomotion Pack";
    private const string ZakariaFbxPath = "Assets/EST model/NPC/zakaria.fbx";
    private const string XBotPath = "Assets/Locomotion Pack/X Bot.fbx";

    // Echelle FBX zakaria legacy ; X Bot Mixamo utilise ~1.1 (taille humaine ~1,75 m).
    private static readonly Vector3 ZakariaScale = new Vector3(2f, 2.1f, 2f);
    private static readonly Vector3 XBotHumanScale = new Vector3(1.12f, 1.12f, 1.12f);

    [MenuItem("Tools/EST map/Wayfinding Setup (tout installer)")]
    public static void SetupAll()
    {
        GameObject zakaria = GameObject.Find("zakaria");
        GameObject doors = GameObject.Find("Doors");
        GameObject security = GameObject.Find("security");

        if (zakaria == null)
        {
            EditorUtility.DisplayDialog("Wayfinding", "Objet 'zakaria' introuvable dans la scene.", "OK");
            return;
        }

        int markerCount = BuildLocationMarkers(doors, security);
        SetupZakaria(zakaria);
        SetupCamera(zakaria);
        EnsureEventSystem();
        SetupUI();

        RebakeWalkwayNavMesh(showDialog: false);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Wayfinding] Installation terminee. {markerCount} lieux crees.");
        EditorUtility.DisplayDialog("Wayfinding",
            $"Installation terminee.\n\n{markerCount} lieux crees.\n\n" +
            "Etapes restantes :\n" +
            "1) Importer des animations Mixamo (Idle / Walk / Run) en Humanoid.\n" +
            "2) Les glisser dans le BlendTree de 'zakaria_Locomotion'.\n" +
            "3) Appuyer sur Play et utiliser le menu en haut a gauche.", "OK");
    }

    /// <summary>Remplace zakaria par X Bot sans boite de dialogue (batch / captures).</summary>
    public static bool EnsureZakariaHumanoidForCapture()
    {
        GameObject z = GameObject.Find("zakaria");
        if (z != null && z.GetComponentInChildren<SkinnedMeshRenderer>() != null)
        {
            z.transform.localScale = XBotHumanScale;
            return true;
        }
        return ReplaceWithXBotCore(showDialogs: false);
    }

    [MenuItem("Tools/EST map/Remplacer zakaria par X Bot (perso anime)")]
    public static void ReplaceWithXBot() => ReplaceWithXBotCore(showDialogs: true);

    private static bool ReplaceWithXBotCore(bool showDialogs)
    {
        var xbotAsset = AssetDatabase.LoadMainAssetAtPath(XBotPath) as GameObject;
        if (xbotAsset == null)
        {
            if (showDialogs)
                EditorUtility.DisplayDialog("Wayfinding", $"'{XBotPath}' introuvable.", "OK");
            return false;
        }

        // 1) X Bot -> Humanoid + son avatar.
        SetModelHumanoid(XBotPath);
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(XBotPath).OfType<Avatar>().FirstOrDefault();

        // 2) Controller avec les clips (idle/walk/run + turn).
        AnimatorController controller = EnsureClipController();

        // 3) Recupere la pose de l'ancien zakaria, puis le supprime.
        GameObject old = GameObject.Find("zakaria");
        Vector3 pos = old != null ? old.transform.position : Vector3.zero;
        Quaternion rot = old != null ? old.transform.rotation : Quaternion.identity;
        Transform parent = old != null ? old.transform.parent : null;
        if (old != null) Undo.DestroyObjectImmediate(old);

        // 4) Instancie X Bot, renomme "zakaria".
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(xbotAsset);
        inst.name = "zakaria";
        inst.transform.SetParent(parent, true);
        inst.transform.position = pos;
        inst.transform.rotation = rot;
        inst.transform.localScale = XBotHumanScale;
        if (showDialogs)
            Undo.RegisterCreatedObjectUndo(inst, "Replace with X Bot");

        // 5) Composants.
        var agent = GetOrAdd<NavMeshAgent>(inst);
        agent.radius = NavAgentSettings.Radius;
        agent.height = NavAgentSettings.Height;
        agent.baseOffset = NavAgentSettings.BaseOffset;
        agent.updateRotation = true;
        agent.updateUpAxis = true;
        agent.autoBraking = true;
        agent.stoppingDistance = 0.55f;

        var animator = GetOrAdd<Animator>(inst);
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (avatar != null) animator.avatar = avatar;
        if (controller != null) animator.runtimeAnimatorController = controller;

        var nav = GetOrAdd<NPCNavigator>(inst);
        nav.animator = animator;
        nav.speedParam = "Speed";
        nav.sampleRadius = 60f;

        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            smr.updateWhenOffscreen = true;

        // 6) Camera (echelle zakaria : regle manuellement le Scale, ex. 2 / 2.1 / 2).
        SetupCamera(inst);

        EditorUtility.SetDirty(inst);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        bool human = avatar != null && avatar.isHuman;
        int skinned = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length;
        Debug.Log($"[Wayfinding] zakaria remplace par X Bot. Avatar human={human}, SkinnedMesh={skinned}.");
        if (showDialogs)
            EditorUtility.DisplayDialog("Wayfinding",
                "zakaria remplace par X Bot (perso Mixamo anime).\n" +
                $"- Avatar humain : {(human ? "OK" : "NON")}\n- SkinnedMesh : {skinned}\n\n" +
                "Appuie sur Play et teste Aller. Il marchera/courra correctement.", "OK");
        return true;
    }

    /// <summary>Construit (ou reconstruit) le controller avec les clips du pack.</summary>
    private static AnimatorController EnsureClipController()
    {
        string[] looped = { "idle", "walking", "running" };
        foreach (var f in looped) { SetModelHumanoid(ClipPath(f)); SetClipLoop(ClipPath(f), true); }
        SetModelHumanoid(ClipPath("left turn")); SetClipLoop(ClipPath("left turn"), false);
        SetModelHumanoid(ClipPath("right turn")); SetClipLoop(ClipPath("right turn"), false);

        AnimationClip idle = GetClip("idle");
        AnimationClip walk = GetClip("walking");
        AnimationClip run = GetClip("running");

        if (idle == null || walk == null || run == null)
            return AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlPath);

        return BuildLocomotionController(idle, walk, run,
            GetClip("left turn"), GetClip("right turn"), 1.5f, 4.5f);
    }

    [MenuItem("Tools/EST map/Reparer zakaria (agent + anim + rendu)")]
    public static void RepairZakaria()
    {
        GameObject z = GameObject.Find("zakaria");
        if (z == null)
        {
            EditorUtility.DisplayDialog("Wayfinding", "Objet 'zakaria' introuvable.", "OK");
            return;
        }

        RepairZakariaCore();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        var an = z.GetComponent<Animator>();
        bool human = an != null && an.avatar != null && an.avatar.isHuman;
        string ctrl = an != null && an.runtimeAnimatorController != null ? "OK" : "MANQUANT";
        var nav = z.GetComponent<NPCNavigator>();
        Debug.Log($"[Wayfinding] Repair zakaria : Controller={ctrl}, Avatar humain={human}, sampleRadius={nav?.sampleRadius}.");
        EditorUtility.DisplayDialog("Wayfinding",
            $"Reparation faite.\n- Controller : {ctrl}\n- Avatar humain : {(human ? "OK" : "NON")}\n" +
            $"- Scale : {z.transform.localScale}\n- Radius agent : {NavAgentSettings.Radius}\n\nAppuie sur Play et teste Aller.",
            "OK");
    }

    [MenuItem("Tools/EST map/Installer animations (Locomotion Pack)")]
    public static void InstallAnimations()
    {
        GameObject zakaria = GameObject.Find("zakaria");
        if (zakaria == null)
        {
            EditorUtility.DisplayDialog("Wayfinding", "Objet 'zakaria' introuvable dans la scene.", "OK");
            return;
        }

        // 1) zakaria -> Humanoid (cree son avatar pour le retargeting Mixamo).
        SetModelHumanoid(ZakariaFbxPath);
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(ZakariaFbxPath).OfType<Avatar>().FirstOrDefault();

        // 2) Clips -> Humanoid (+ boucle pour idle/walk/run).
        string[] looped = { "idle", "walking", "running" };
        string[] oneShot = { "left turn", "right turn", "left turn 90", "right turn 90", "jump",
                             "left strafe", "right strafe", "left strafe walking", "right strafe walking" };
        foreach (var f in looped) { SetModelHumanoid(ClipPath(f)); SetClipLoop(ClipPath(f), true); }
        foreach (var f in oneShot) { SetModelHumanoid(ClipPath(f)); SetClipLoop(ClipPath(f), false); }

        AnimationClip idle = GetClip("idle");
        AnimationClip walk = GetClip("walking");
        AnimationClip run = GetClip("running");
        AnimationClip leftTurn = GetClip("left turn");
        AnimationClip rightTurn = GetClip("right turn");

        if (idle == null || walk == null || run == null)
        {
            EditorUtility.DisplayDialog("Wayfinding",
                "Clips idle/walking/running introuvables dans 'Locomotion Pack'.", "OK");
            return;
        }

        var nav = zakaria.GetComponent<NPCNavigator>();
        float walkThr = nav != null ? nav.walkSpeed : 1.5f;
        float runThr = nav != null ? nav.runSpeed : 4.5f;

        AnimatorController controller = BuildLocomotionController(
            idle, walk, run, leftTurn, rightTurn, walkThr, runThr);

        var animator = zakaria.GetComponent<Animator>();
        if (animator == null) animator = zakaria.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        if (avatar != null) animator.avatar = avatar;
        animator.applyRootMotion = false;
        if (nav != null) nav.animator = animator;

        EditorUtility.SetDirty(zakaria);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        bool avatarOk = avatar != null && avatar.isValid && avatar.isHuman;
        Debug.Log($"[Wayfinding] Animations installees. Avatar zakaria valide={avatarOk}.");
        EditorUtility.DisplayDialog("Wayfinding",
            "Animations installees (idle / walk / run + turn gauche/droite).\n\n" +
            (avatarOk
                ? "Avatar zakaria OK. Appuie sur Play."
                : "ATTENTION : l'avatar Humanoid de zakaria n'a pas pu etre mappe automatiquement.\n" +
                  "Ouvre zakaria.fbx > Rig > Configure... pour corriger le squelette, puis relance."),
            "OK");
    }

    private static string ClipPath(string fileName) => $"{PackPath}/{fileName}.fbx";

    // GetComponent puis AddComponent si absent. On utilise un test explicite (== null)
    // car l'operateur ?? ne respecte pas le "fake null" d'UnityEngine.Object.
    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c == null) c = go.AddComponent<T>();
        return c;
    }

    private static void SetModelHumanoid(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp == null) return;
        if (imp.animationType != ModelImporterAnimationType.Human ||
            imp.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.SaveAndReimport();
        }
    }

    private static void SetClipLoop(string path, bool loop)
    {
        var imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp == null) return;
        var clips = imp.defaultClipAnimations;
        if (clips == null || clips.Length == 0) return;
        bool changed = false;
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i].loopTime != loop) { clips[i].loopTime = loop; changed = true; }
        }
        if (changed) { imp.clipAnimations = clips; imp.SaveAndReimport(); }
    }

    private static AnimationClip GetClip(string fileName)
    {
        return AssetDatabase.LoadAllAssetsAtPath(ClipPath(fileName))
            .OfType<AnimationClip>()
            .FirstOrDefault(c => c != null && !c.name.StartsWith("__preview"));
    }

    private static AnimatorController BuildLocomotionController(
        AnimationClip idle, AnimationClip walk, AnimationClip run,
        AnimationClip leftTurn, AnimationClip rightTurn, float walkThr, float runThr)
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlPath) != null)
            AssetDatabase.DeleteAsset(CtrlPath);

        var c = AnimatorController.CreateAnimatorControllerAtPath(CtrlPath);
        c.AddParameter("Speed", AnimatorControllerParameterType.Float);
        c.AddParameter("TurnLeft", AnimatorControllerParameterType.Trigger);
        c.AddParameter("TurnRight", AnimatorControllerParameterType.Trigger);

        var sm = c.layers[0].stateMachine;

        var blend = new BlendTree
        {
            name = "Locomotion",
            blendType = BlendTreeType.Simple1D,
            blendParameter = "Speed",
            useAutomaticThresholds = false
        };
        AssetDatabase.AddObjectToAsset(blend, c);
        blend.children = new[]
        {
            new ChildMotion { motion = idle, threshold = 0f, timeScale = 1f },
            new ChildMotion { motion = walk, threshold = Mathf.Max(0.1f, walkThr), timeScale = 1f },
            new ChildMotion { motion = run,  threshold = Mathf.Max(walkThr + 0.1f, runThr), timeScale = 1f },
        };

        var loco = sm.AddState("Locomotion");
        loco.motion = blend;
        sm.defaultState = loco;

        AddTurnState(sm, loco, leftTurn, "TurnLeft");
        AddTurnState(sm, loco, rightTurn, "TurnRight");

        EditorUtility.SetDirty(c);
        AssetDatabase.SaveAssets();
        return c;
    }

    private static void AddTurnState(UnityEditor.Animations.AnimatorStateMachine sm,
        UnityEditor.Animations.AnimatorState loco, AnimationClip clip, string trigger)
    {
        if (clip == null) return;

        var state = sm.AddState(trigger);
        state.motion = clip;

        var toTurn = loco.AddTransition(state);
        toTurn.hasExitTime = false;
        toTurn.duration = 0.08f;
        toTurn.AddCondition(AnimatorConditionMode.If, 0f, trigger);
        toTurn.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

        var back = state.AddTransition(loco);
        back.hasExitTime = true;
        back.exitTime = 0.85f;
        back.duration = 0.1f;
    }

    [MenuItem("Tools/EST map/Corriger warnings colliders (scale negatif)")]
    public static void FixNegativeScaleColliders()
    {
        var colliders = UnityEngine.Object.FindObjectsByType<BoxCollider>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        int disabled = 0;
        foreach (var bc in colliders)
        {
            Vector3 ls = bc.transform.lossyScale;
            if (ls.x < 0f || ls.y < 0f || ls.z < 0f)
            {
                Undo.RecordObject(bc, "Disable negative-scale collider");
                bc.enabled = false;
                EditorUtility.SetDirty(bc);
                disabled++;
            }
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Wayfinding] {disabled} BoxCollider(s) a scale negatif desactive(s).");
        EditorUtility.DisplayDialog("Wayfinding",
            $"{disabled} BoxCollider(s) a scale negatif desactive(s).\n" +
            "Les warnings devraient disparaitre. La navigation n'est pas affectee.", "OK");
    }

    [MenuItem("Tools/EST map/Rebake NavMesh seulement")]
    public static void RebakeOnly()
    {
        RebakeWalkwayNavMesh(showDialog: true);
    }

    /// <summary>
    /// Bake la navmesh sur TOUT le Walkway avec un rayon petit pour garder les Main_aisle.
    /// </summary>
    [MenuItem("Tools/EST map/Reparer NavMesh Walkway (Main_aisle + tous les couloirs)")]
    public static void RepairWalkwayNavMeshMenu()
    {
        RebakeWalkwayNavMesh(showDialog: true);
    }

    public static void RebakeNavMeshBatch()
    {
        EditorSceneManager.OpenScene("Assets/EST model/MainScene.unity");
        RebakeWalkwayNavMesh(showDialog: false);
        EditorSceneManager.SaveOpenScenes();
        EditorApplication.Exit(0);
    }

    [MenuItem("Tools/EST map/Reparer TOUT (wayfinding complet)")]
    public static void RepairAllWayfindingMenu()
    {
        RepairAllWayfindingBatchCore(showDialog: true);
    }

    static void RepairAllWayfindingBatchCore(bool showDialog)
    {
        Debug.Log("[Wayfinding] === Reparation complete demarree ===");

        int markers = FixMarkersFromDoorsTmpCore();
        RepairZakariaCore();
        GameObject zakaria = GameObject.Find("zakaria");
        if (zakaria != null)
            SetupCamera(zakaria);
        RebakeWalkwayNavMesh(showDialog: false);
        PlaceZakariaOnNavMesh();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        var tri = NavMesh.CalculateTriangulation();
        string msg = $"Marqueurs : {markers}\nNavMesh : {tri.indices.Length / 3} triangles\n" +
                     $"zakaria scale : {GameObject.Find("zakaria")?.transform.localScale}\n\nSave MainScene puis Play.";
        Debug.Log($"[Wayfinding] === Termine === {msg}");
        if (showDialog)
            EditorUtility.DisplayDialog("Wayfinding — Reparation complete", msg, "OK");
    }

    /// <summary>Reparation complete wayfinding (batch / CI).</summary>
    public static void RepairAllWayfindingBatch()
    {
        EditorSceneManager.OpenScene("Assets/EST model/MainScene.unity");
        RepairAllWayfindingBatchCore(showDialog: false);
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[Wayfinding] Scene sauvegardee.");
        EditorApplication.Exit(0);
    }

    static int FixMarkersFromDoorsTmpCore()
    {
        var locs = UnityEngine.Object.FindObjectsByType<NavLocation>(FindObjectsSortMode.None);
        int moved = 0;
        foreach (var loc in locs)
        {
            Vector3 door = DoorPositionResolver.Resolve(loc.displayName, loc.transform.position);
            if (Vector3.Distance(loc.transform.position, door) < 0.1f)
                continue;
            loc.transform.position = door;
            EditorUtility.SetDirty(loc);
            moved++;
        }
        return moved;
    }

    static void RepairZakariaCore()
    {
        GameObject z = GameObject.Find("zakaria");
        if (z == null)
        {
            Debug.LogWarning("[Wayfinding] zakaria introuvable.");
            return;
        }

        if (z.GetComponentInChildren<SkinnedMeshRenderer>() != null)
            z.transform.localScale = XBotHumanScale;

        var agent = z.GetComponent<NavMeshAgent>();
        if (agent == null) agent = z.AddComponent<NavMeshAgent>();
        agent.radius = NavAgentSettings.Radius;
        agent.height = NavAgentSettings.Height;
        agent.baseOffset = NavAgentSettings.BaseOffset;
        agent.stoppingDistance = 0.55f;
        agent.speed = 1.6f;
        agent.angularSpeed = 300f;
        agent.acceleration = 12f;
        agent.updateRotation = true;
        agent.updateUpAxis = true;
        agent.autoBraking = true;
        agent.autoTraverseOffMeshLink = true;

        var nav = z.GetComponent<NPCNavigator>();
        if (nav == null) nav = z.AddComponent<NPCNavigator>();
        nav.sampleRadius = 60f;
        nav.stoppingDistance = 0.55f;
        nav.walkSpeed = 1.6f;
        nav.runSpeed = 4.5f;

        var an = z.GetComponent<Animator>();
        if (an != null)
        {
            an.applyRootMotion = false;
            an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (an.runtimeAnimatorController == null)
            {
                var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlPath);
                if (c != null) an.runtimeAnimatorController = c;
            }
            nav.animator = an;
        }

        foreach (var smr in z.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            smr.updateWhenOffscreen = true;

        EditorUtility.SetDirty(z);
        Debug.Log($"[Wayfinding] zakaria repare : scale={z.transform.localScale}, radius={agent.radius}");
    }

    static void PlaceZakariaOnNavMesh()
    {
        GameObject z = GameObject.Find("zakaria");
        if (z == null) return;

        Vector3 probe = z.transform.position;
        var sec = GameObject.Find("security");
        if (sec != null) probe = sec.transform.position;

        var locSec = UnityEngine.Object.FindObjectsByType<NavLocation>(FindObjectsSortMode.None)
            .FirstOrDefault(l => l.displayName != null &&
                                 l.displayName.IndexOf("security", StringComparison.OrdinalIgnoreCase) >= 0);
        if (locSec != null) probe = locSec.DoorPosition;

        if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 200f, NavMesh.AllAreas))
        {
            var tri = NavMesh.CalculateTriangulation();
            if (tri.vertices == null || tri.vertices.Length == 0)
            {
                Debug.LogWarning("[Wayfinding] Impossible de placer zakaria sur NavMesh — verifie le rebake.");
                return;
            }

            Vector3 nearest = tri.vertices[0];
            float best = Vector3.Distance(probe, nearest);
            for (int i = 1; i < tri.vertices.Length; i++)
            {
                float d = Vector3.Distance(probe, tri.vertices[i]);
                if (d < best) { best = d; nearest = tri.vertices[i]; }
            }
            hit.position = nearest;
        }

        z.transform.position = hit.position;
        var agent = z.GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.enabled = true;
            agent.Warp(hit.position);
        }
        EditorUtility.SetDirty(z);
        Debug.Log($"[Wayfinding] zakaria place sur NavMesh : {hit.position}");
    }

    private static void RebakeWalkwayNavMesh(bool showDialog)
    {
        GameObject walkway = NavMeshBootstrap.FindWalkway();
        if (walkway == null)
        {
            EditorUtility.DisplayDialog("Wayfinding", "'Walkway' introuvable.", "OK");
            return;
        }

        CleanupOrphanNavMeshHosts(walkway);

        foreach (var s in UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None))
            s.RemoveData();

        GameObject navHost = WalkwayNavMeshBuilder.EnsureNavMeshHost();
        EditorUtility.SetDirty(navHost);
        var surface = navHost.GetComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
        surface.layerMask = ~0;

        float bakeRadius = NavAgentSettings.Radius;

        if (!WalkwayNavMeshBuilder.TryBake(walkway, bakeRadius, out WalkwayNavMeshBuilder.NavMeshPlacement placement))
        {
            Debug.LogWarning("[Wayfinding] TryBake echoue. Fallback NavMeshSurface.BuildNavMesh sur Walkway...");
            var tempSurface = walkway.GetComponent<NavMeshSurface>();
            if (tempSurface == null) tempSurface = walkway.AddComponent<NavMeshSurface>();
            tempSurface.collectObjects = CollectObjects.Children;
            tempSurface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            tempSurface.layerMask = ~0;
            tempSurface.BuildNavMesh();
            if (tempSurface.navMeshData == null || NavMesh.CalculateTriangulation().vertices.Length == 0)
            {
                string msg = "Echec du bake NavMesh.\nVerifie Walkway/Main_aisle.";
                Debug.LogError($"[Wayfinding] {msg}");
                if (showDialog && !UnityEngine.Application.isBatchMode)
                    EditorUtility.DisplayDialog("Wayfinding", msg, "OK");
                return;
            }
            placement.Data = tempSurface.navMeshData;
            placement.Position = Vector3.zero;
            placement.Rotation = Quaternion.identity;
            placement.SourceCount = CountWalkwayChildrenNamed(walkway.transform, "Main_aisle");
            UnityEngine.Object.DestroyImmediate(tempSurface);
        }

        surface.RemoveData();
        PersistNavMesh(surface, placement.Data);
        if (!WalkwayNavMeshBuilder.InstallOnHost(navHost, placement))
        {
            string msg = "NavMesh bakee mais vide apres installation.\nVerifie Main_aisle / Stairs.";
            Debug.LogError($"[Wayfinding] {msg}");
            if (showDialog && !UnityEngine.Application.isBatchMode)
                EditorUtility.DisplayDialog("Wayfinding", msg, "OK");
            return;
        }

        int mainCount = CountWalkwayChildrenNamed(walkway.transform, "Main_aisle");
        int adminCount = CountWalkwayChildrenNamed(walkway.transform, "admin_way");
        int stairCount = CountWalkwayChildrenNamed(walkway.transform, "Stairs")
                         + CountWalkwayChildrenNamed(walkway.transform, "Plane_stair");
        var tri = NavMesh.CalculateTriangulation();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        LogNavMeshStats("Reparer Walkway");
        Debug.Log($"[Wayfinding] Walkway : {mainCount} Main_aisle, {adminCount} admin_way, {stairCount} Stairs, rayon {bakeRadius:0.00}.");

        if (showDialog)
        {
            string warn = tri.vertices.Length == 0
                ? "\n\nNavMesh VIDE — verifie que Main_aisle ont un MeshRenderer actif."
                : "";
            EditorUtility.DisplayDialog("Wayfinding",
                $"NavMesh rebake sur tout le Walkway.\n" +
                $"- Main_aisle : {mainCount}\n- admin_way : {adminCount}\n- Escaliers : {stairCount}\n" +
                $"- Triangles : {tri.indices.Length / 3}\n" +
                $"- Rayon agent : {bakeRadius:0.00}{warn}\n\n" +
                "Ensuite : Regenerer lieux (les marqueurs restent aux portes).", "OK");
        }
    }

    /// <summary>Supprime NavMeshSurface sur Walkway (la NavMesh vit sur EST_NavMesh a l'origine).</summary>
    private static void CleanupOrphanNavMeshHosts(GameObject walkway)
    {
        if (walkway != null)
        {
            var onWalkway = walkway.GetComponent<NavMeshSurface>();
            if (onWalkway != null)
            {
                onWalkway.RemoveData();
                UnityEngine.Object.DestroyImmediate(onWalkway);
            }
        }

        foreach (var s in UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None))
        {
            if (s == null) continue;
            if (s.gameObject.name == WalkwayNavMeshBuilder.NavMeshHostName) continue;
            s.RemoveData();
            UnityEngine.Object.DestroyImmediate(s);
        }
    }

    private static int CountWalkwayChildrenNamed(Transform walkway, string prefix)
    {
        int n = 0;
        foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && t.GetComponent<Renderer>() != null)
                n++;
        return n;
    }

    [MenuItem("Tools/EST map/Diagnostic NavMesh + lieux")]
    public static void Diagnose()
    {
        var tri = NavMesh.CalculateTriangulation();
        Debug.Log($"[Diag] NavMesh : {tri.vertices.Length} sommets, {tri.indices.Length / 3} triangles.");
        if (tri.vertices.Length == 0)
        {
            Debug.LogWarning("[Diag] NavMesh VIDE -> lance 'Wayfinding Setup' ou 'Rebake NavMesh'. " +
                             "Si toujours vide : le sol n'a peut-etre pas de mesh, ou l'agent (Radius) est trop grand.");
            return;
        }

        var locs = UnityEngine.Object.FindObjectsByType<NavLocation>(FindObjectsSortMode.None);
        int bad = 0, far = 0;
        foreach (var l in locs)
        {
            if (NavMesh.SamplePosition(l.Position, out NavMeshHit hit, 200f, NavMesh.AllAreas))
            {
                float d = Vector3.Distance(l.Position, hit.position);
                if (d > 5f) { far++; Debug.Log($"[Diag] '{l.displayName}' : navmesh a {d:0.0} u (loin)."); }
            }
            else
            {
                bad++;
                Debug.LogWarning($"[Diag] '{l.displayName}' : AUCUN navmesh trouve a 200 u.");
            }
        }
        Debug.Log($"[Diag] {locs.Length} lieux | sans navmesh : {bad} | eloignes (>5u) : {far}.");

        // --- Etat de l'animation de zakaria ---
        GameObject z = GameObject.Find("zakaria");
        if (z == null) { Debug.LogWarning("[Diag] 'zakaria' introuvable."); return; }

        var an = z.GetComponent<Animator>();
        if (an == null)
        {
            Debug.LogWarning("[Diag] zakaria : pas d'Animator. Lance 'Installer animations'.");
            return;
        }
        string ctrl = an.runtimeAnimatorController != null ? an.runtimeAnimatorController.name : "NULL";
        bool human = an.avatar != null && an.avatar.isHuman;
        bool valid = an.avatar != null && an.avatar.isValid;
        Debug.Log($"[Diag] Animator zakaria : Controller={ctrl} | Avatar={(an.avatar != null ? an.avatar.name : "NULL")} " +
                  $"| isHuman={human} | isValid={valid} | applyRootMotion={an.applyRootMotion}");

        if (an.avatar == null || !human || !valid)
            Debug.LogWarning("[Diag] AVATAR Humanoid INVALIDE -> c'est pour ca que zakaria reste fige. " +
                             "Ouvre zakaria.fbx > Rig > Humanoid > Configure... et corrige le mapping des os.");
        else if (ctrl == "NULL")
            Debug.LogWarning("[Diag] Pas de Controller -> lance 'Installer animations'.");
        else
            Debug.Log("[Diag] Animation OK cote config. Si zakaria reste fige, verifie que le SkinnedMeshRenderer " +
                      "et son squelette viennent bien de zakaria.fbx.");
    }

    private static void LogNavMeshStats(string tag)
    {
        var tri = NavMesh.CalculateTriangulation();
        Debug.Log($"[Wayfinding] {tag} : NavMesh {tri.vertices.Length} sommets, {tri.indices.Length / 3} triangles.");
        if (tri.vertices.Length == 0)
            Debug.LogWarning("[Wayfinding] NavMesh VIDE ! Le sol n'a pas genere de surface marchable. " +
                             "Verifie que Walkway/sol ont des MeshRenderer, et reduis le Radius de l'agent " +
                             "(fenetre Window > AI > Navigation > Agents) puis relance le Rebake.");
    }

    private static void PersistNavMesh(NavMeshSurface surface, NavMeshData bakedData)
    {
        if (bakedData == null || surface == null) return;

        const string assetPath = "Assets/EST model/MainScene_NavMesh.asset";
        var existing = AssetDatabase.LoadAssetAtPath<NavMeshData>(assetPath);
        if (existing != null)
            AssetDatabase.DeleteAsset(assetPath);

        AssetDatabase.CreateAsset(bakedData, assetPath);
        AssetDatabase.SaveAssets();

        var saved = AssetDatabase.LoadAssetAtPath<NavMeshData>(assetPath);
        surface.navMeshData = saved;
        EditorUtility.SetDirty(surface);
        Debug.Log($"[Wayfinding] NavMesh sauvegarde : {assetPath}");
    }

    // --------------------------------------------------------- Marqueurs
    [MenuItem("Tools/EST map/Corriger positions marqueurs depuis Doors (TMP)")]
    public static void FixMarkersFromDoorsTmp()
    {
        var locs = UnityEngine.Object.FindObjectsByType<NavLocation>(FindObjectsSortMode.None);
        if (locs.Length == 0)
        {
            EditorUtility.DisplayDialog("Wayfinding", "Aucun NavLocation. Lance Wayfinding Setup.", "OK");
            return;
        }

        int moved = 0;
        foreach (var loc in locs)
        {
            Vector3 door = DoorPositionResolver.Resolve(loc.displayName, loc.transform.position);
            if (Vector3.Distance(loc.transform.position, door) < 0.1f)
                continue;
            Undo.RecordObject(loc.transform, "Fix marker from Doors");
            loc.transform.position = door;
            moved++;
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog("Wayfinding",
            $"{moved} marqueur(s) repositionne(s) sur les etiquettes TMP des portes.\n" +
            "Ensuite : Reparer NavMesh Walkway + Save MainScene.", "OK");
    }

    [MenuItem("Tools/EST map/Regenerer lieux (salles Doors + TMP)")]
    public static void RegenerateLocationMarkers()
    {
        GameObject doors = GameObject.Find("Doors");
        GameObject security = GameObject.Find("security");
        int n = BuildLocationMarkers(doors, security);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog("Wayfinding",
            $"{n} lieu(x) recree(s) depuis les cubes 'salle (...)' + textes TMP dans Doors.\n\n" +
            "Ensuite lance 'Aligner marqueurs sur Walkway' pour placer chaque porte sur l'allee.", "OK");
    }

    /// <summary>
    /// Cree un marqueur par porte de salle : position = cube "salle (...)" dans Doors,
    /// nom affiche = texte du "Text (TMP)" voisin (ex: Salle 2, Administration, Cafeteria).
    /// </summary>
    private static int BuildLocationMarkers(GameObject doors, GameObject security)
    {
        Transform existing = GameObject.Find("NavLocations")?.transform;
        if (existing != null)
            Undo.DestroyObjectImmediate(existing.gameObject);

        var root = new GameObject("NavLocations");
        Undo.RegisterCreatedObjectUndo(root, "Wayfinding Setup");

        int count = 0;
        var usedNames = new HashSet<string>();

        if (doors != null)
        {
            count += BuildMarkersFromSalleCubes(root.transform, doors.transform, usedNames);
            if (count == 0)
            {
                Debug.LogWarning("[Wayfinding] Aucun cube 'salle (...)' trouve — repli sur les TMP seuls.");
                count += BuildMarkersFromTmpOnly(root.transform, doors.transform, usedNames);
            }
        }
        else
        {
            Debug.LogWarning("[Wayfinding] Objet 'Doors' introuvable : aucun lieu de salle cree.");
        }

        if (security != null)
        {
            string secName = UniqueName("Security", usedNames);
            CreateMarker(root.transform, secName, security.transform.position);
            count++;
        }

        return count;
    }

    private static int BuildMarkersFromSalleCubes(Transform root, Transform doors, HashSet<string> usedNames)
    {
        int count = 0;
        foreach (Transform t in doors.GetComponentsInChildren<Transform>(true))
        {
            if (!IsSalleCubeName(t.name)) continue;
            if (t.GetComponent<Renderer>() == null && t.GetComponent<Collider>() == null)
                continue;

            string label = FindTmpLabelNearSalle(t, doors);
            if (string.IsNullOrWhiteSpace(label))
                label = LabelFromSalleObjectName(t.name);

            string unique = UniqueName(label, usedNames);
            Vector3 pos = GetDoorReferencePosition(t, doors);
            CreateMarker(root, unique, pos);
            count++;
        }
        return count;
    }

    private static int BuildMarkersFromTmpOnly(Transform root, Transform doors, HashSet<string> usedNames)
    {
        int count = 0;
        foreach (TMP_Text tmp in doors.GetComponentsInChildren<TMP_Text>(true))
        {
            string label = CleanLabel(tmp.text);
            if (string.IsNullOrWhiteSpace(label)) continue;
            string unique = UniqueName(label, usedNames);
            CreateMarker(root, unique, tmp.transform.position);
            count++;
        }
        return count;
    }

    private static bool IsSalleCubeName(string name) =>
        name.StartsWith("salle", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Salle", StringComparison.OrdinalIgnoreCase);

    private static string FindTmpLabelNearSalle(Transform salle, Transform doorsRoot)
    {
        TMP_Text best = null;
        float bestDist = 12f;

        // 1) TMP frere/sous le meme groupe que le cube salle.
        if (salle.parent != null)
        {
            foreach (TMP_Text tmp in salle.parent.GetComponentsInChildren<TMP_Text>(true))
            {
                string text = CleanLabel(tmp.text);
                if (string.IsNullOrWhiteSpace(text)) continue;
                float d = Vector3.Distance(salle.position, tmp.transform.position);
                if (d < bestDist) { bestDist = d; best = tmp; }
            }
        }

        if (best != null) return CleanLabel(best.text);

        // 2) TMP le plus proche dans tout Doors (secours).
        bestDist = 20f;
        foreach (TMP_Text tmp in doorsRoot.GetComponentsInChildren<TMP_Text>(true))
        {
            string text = CleanLabel(tmp.text);
            if (string.IsNullOrWhiteSpace(text)) continue;
            float d = Vector3.Distance(salle.position, tmp.transform.position);
            if (d < bestDist) { bestDist = d; best = tmp; }
        }
        return best != null ? CleanLabel(best.text) : null;
    }

    private static string LabelFromSalleObjectName(string objectName)
    {
        // "salle (21)" -> "Salle 21"
        int i = objectName.IndexOf('(');
        int j = objectName.IndexOf(')');
        if (i >= 0 && j > i)
            return "Salle " + objectName.Substring(i + 1, j - i - 1).Trim();
        return objectName;
    }

    private static Vector3 GetDoorReferencePosition(Transform salle, Transform doorsRoot)
    {
        TMP_Text tmp = null;
        float bestDist = 12f;
        if (salle.parent != null)
        {
            foreach (TMP_Text t in salle.parent.GetComponentsInChildren<TMP_Text>(true))
            {
                if (string.IsNullOrWhiteSpace(CleanLabel(t.text))) continue;
                float d = Vector3.Distance(salle.position, t.transform.position);
                if (d < bestDist) { bestDist = d; tmp = t; }
            }
        }
        if (tmp != null)
            return tmp.transform.position;

        var rend = salle.GetComponent<Renderer>();
        if (rend != null) return rend.bounds.center;
        return salle.position;
    }

    private static string UniqueName(string label, HashSet<string> usedNames)
    {
        string unique = label;
        int n = 2;
        while (usedNames.Contains(unique))
            unique = $"{label} ({n++})";
        usedNames.Add(unique);
        return unique;
    }

    private static void CreateMarker(Transform parent, string displayName, Vector3 pos)
    {
        var go = new GameObject("Loc_" + displayName);
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        var loc = go.AddComponent<NavLocation>();
        loc.displayName = displayName;
    }

    private static string CleanLabel(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        foreach (string line in raw.Split('\n'))
        {
            string s = line.Trim().Trim('\'', '"').Trim();
            if (!string.IsNullOrWhiteSpace(s))
                return s;
        }
        return null;
    }

    // --------------------------------------------------------- NavMesh
    private static NavMeshSurface SetupNavMeshSurface()
    {
        // Respecte un NavMeshSurface deja present (ex: celui ajoute sur 'Walkway').
        var existing = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
        if (existing != null)
        {
            // Si pose sur 'Walkway', limite la navmesh a Walkway (zakaria ne sort pas).
            if (existing.gameObject.name == "Walkway")
            {
                existing.collectObjects = CollectObjects.Children;
                existing.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            }
            return existing;
        }

        // Sinon, l'ajoute sur 'Walkway' avec collecte limitee a ses enfants.
        GameObject walkway = GameObject.Find("Walkway");
        GameObject host = walkway != null ? walkway : new GameObject("NavMeshSurface");
        var surface = host.AddComponent<NavMeshSurface>();
        surface.collectObjects = walkway != null ? CollectObjects.Children : CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
        surface.layerMask = ~0;
        return surface;
    }

    /// <summary>
    /// Re-bake la navmesh UNIQUEMENT sur Walkway avec un rayon d'agent elargi.
    /// Resultat : la zone marchable se retracte loin des murs, donc zakaria
    /// marche au centre des allees et n'entre plus dans les murs (ex: Security).
    /// </summary>
    [MenuItem("Tools/EST map/Walkway : marcher au centre (rebake anti-mur)")]
    public static void RebakeWalkwayCentered()
    {
        // Ancien bake (rayon large) ne gardait que admin_way -> on utilise le rebake complet.
        RebakeWalkwayNavMesh(showDialog: true);
    }

    /// <summary>Ajuste les marqueurs sur le NavMesh au bon etage (sans les envoyer au RDC).</summary>
    [MenuItem("Tools/EST map/Aligner marqueurs sur Walkway")]
    public static void AlignMarkersOnWalkway()
    {
        var locs = UnityEngine.Object.FindObjectsByType<NavLocation>(FindObjectsSortMode.None);
        if (locs.Length == 0)
        {
            EditorUtility.DisplayDialog("Wayfinding",
                "Aucun marqueur NavLocation. Lance d'abord Wayfinding Setup.", "OK");
            return;
        }

        if (GameObject.Find("Walkway") == null)
        {
            EditorUtility.DisplayDialog("Wayfinding", "'Walkway' introuvable dans la scene.", "OK");
            return;
        }

        EnsureEditorNavMeshLoaded();

        int moved = 0, skipped = 0, failed = 0;
        foreach (var loc in locs)
        {
            Vector3 door = loc.transform.position;
            if (!WalkwayRouter.SnapNearDoor(door, out Vector3 onNav))
            {
                failed++;
                Debug.LogWarning($"[Wayfinding] Marqueur '{loc.displayName}' : aucun NavMesh proche (etage ?).");
                continue;
            }

            // Garde la porte comme cible finale : on ne descend pas au couloir du bas.
            if (Mathf.Abs(onNav.y - door.y) > 3f)
            {
                failed++;
                Debug.LogWarning($"[Wayfinding] '{loc.displayName}' : mauvais etage detecte (rebake NavMesh + escaliers).");
                continue;
            }

            Vector3 adjusted = new Vector3(onNav.x, door.y, onNav.z);
            if (Vector3.Distance(door, adjusted) < 0.15f)
            {
                skipped++;
                continue;
            }
            Undo.RecordObject(loc.transform, "Align marker");
            loc.transform.position = adjusted;
            moved++;
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        string msg = $"{moved} marqueur(s) ajuste(s) (XZ sur couloir, hauteur porte conservee).";
        if (skipped > 0) msg += $"\n{skipped} deja corrects.";
        if (failed > 0) msg += $"\n{failed} echec(s) — lance Rebake NavMesh Walkway.";
        EditorUtility.DisplayDialog("Wayfinding", msg, "OK");
    }

    /// <summary>Charge la NavMesh en mode Edition (sinon SamplePosition echoue).</summary>
    private static void EnsureEditorNavMeshLoaded()
    {
        if (NavMesh.CalculateTriangulation().vertices.Length > 0)
            return;
        foreach (var s in UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None))
        {
            if (s.navMeshData != null)
                s.AddData();
        }
    }

    /// <summary>NavMesh si dispo, sinon projection sur les allees Main_aisle / admin_way.</summary>
    private static bool TrySnapMarkerToWalkway(Vector3 from, out Vector3 to)
    {
        EnsureEditorNavMeshLoaded();
        return WalkwayRouter.SnapOnNavMesh(from, out to);
    }

    // --------------------------------------------------------- zakaria
    [MenuItem("Tools/EST map/Ajuster la taille de zakaria aux portes")]
    public static void ResizeZakaria()
    {
        GameObject zakaria = GameObject.Find("zakaria");
        GameObject doors = GameObject.Find("Doors");
        if (zakaria == null)
        {
            EditorUtility.DisplayDialog("Wayfinding", "Objet 'zakaria' introuvable dans la scene.", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Wayfinding",
            "Cet outil REDUIT automatiquement zakaria selon la hauteur des portes.\n\n" +
            "Si tu preferes garder Scale 2 / 2.1 / 2, annule et regle le Scale a la main\n" +
            "(plus besoin de cet outil).", "Redimensionner", "Annuler"))
            return;
        FitZakariaToDoors(zakaria, doors);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    /// <summary>
    /// Met zakaria a une taille "humaine" coherente avec l'ecole, en se basant
    /// sur la hauteur reelle (bounds) des portes (salles). Ajuste aussi le
    /// NavMeshAgent et l'offset de la camera de suivi.
    /// </summary>
    private static void FitZakariaToDoors(GameObject zakaria, GameObject doors)
    {
        Undo.RecordObject(zakaria.transform, "Ajuster taille zakaria");

        float doorHeight = MeasureDoorHeight(doors);
        float targetHeight = doorHeight > 0.01f ? doorHeight * 0.88f : 0f;

        if (targetHeight > 0.01f && TryGetWorldBounds(zakaria, out Bounds zb) && zb.size.y > 0.001f)
        {
            float factor = targetHeight / zb.size.y;
            Vector3 s = zakaria.transform.localScale * factor;
            zakaria.transform.localScale = s;
            Debug.Log($"[Wayfinding] Porte ~{doorHeight:0.00}u -> zakaria cible ~{targetHeight:0.00}u " +
                      $"(facteur x{factor:0.00}, scale {s.x:0.00}).");
        }
        else
        {
            zakaria.transform.localScale = ZakariaScale;
            Debug.LogWarning("[Wayfinding] Mesure des portes impossible : echelle par defaut appliquee. " +
                             "Ajuste le Scale de zakaria a la main si besoin.");
        }

        // Recalcule la hauteur finale reelle pour caler l'agent et la camera.
        float finalHeight = TryGetWorldBounds(zakaria, out Bounds fb) ? fb.size.y : 2f;

        var agent = zakaria.GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.height = Mathf.Max(0.5f, finalHeight);
            agent.radius = Mathf.Max(0.2f, finalHeight * 0.18f);
            agent.baseOffset = 0f;
            agent.stoppingDistance = Mathf.Max(0.5f, finalHeight * 0.4f);
            agent.acceleration = Mathf.Max(8f, finalHeight * 4f);
            agent.angularSpeed = Mathf.Max(240f, agent.angularSpeed);
        }

        var nav = zakaria.GetComponent<NPCNavigator>();
        if (nav != null)
        {
            nav.walkSpeed = finalHeight * 1.6f;
            nav.runSpeed = finalHeight * 3.8f;
            nav.sampleRadius = Mathf.Max(25f, finalHeight * 6f);
        }

        var follow = Camera.main != null ? Camera.main.GetComponent<FollowCamera>() : null;
        if (follow != null)
        {
            follow.behindDistance = finalHeight * 2f;
            follow.height = finalHeight * 1.1f;
            follow.lookHeight = finalHeight * 0.6f;
        }

        EditorUtility.SetDirty(zakaria);
    }

    private static float MeasureDoorHeight(GameObject doors)
    {
        if (doors == null) return 0f;

        var heights = new List<float>();
        foreach (Transform t in doors.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith("salle", StringComparison.OrdinalIgnoreCase))
                continue;
            var rend = t.GetComponent<Renderer>();
            if (rend != null && rend.bounds.size.y > 0.001f)
                heights.Add(rend.bounds.size.y);
        }
        if (heights.Count == 0)
            return 0f;

        heights.Sort();
        return heights[heights.Count / 2]; // mediane (robuste aux portes atypiques)
    }

    private static bool TryGetWorldBounds(GameObject go, out Bounds bounds)
    {
        bounds = new Bounds();
        bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (!any) { bounds = r.bounds; any = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return any;
    }

    private static void SetupZakaria(GameObject zakaria)
    {
        var agent = zakaria.GetComponent<NavMeshAgent>();
        if (agent == null)
            agent = zakaria.AddComponent<NavMeshAgent>();
        agent.radius = NavAgentSettings.Radius;
        agent.height = NavAgentSettings.Height;
        agent.baseOffset = NavAgentSettings.BaseOffset;
        agent.speed = 1.6f;
        agent.angularSpeed = 300f;
        agent.acceleration = 12f;
        agent.stoppingDistance = 0.55f;
        agent.autoBraking = true;
        agent.updateRotation = true;
        agent.updateUpAxis = true;

        var animator = zakaria.GetComponent<Animator>();
        if (animator == null)
            animator = zakaria.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.runtimeAnimatorController = GetOrCreateController();

        var nav = zakaria.GetComponent<NPCNavigator>();
        if (nav == null)
            nav = zakaria.AddComponent<NPCNavigator>();
        nav.animator = animator;
        nav.speedParam = "Speed";
        nav.sampleRadius = Mathf.Max(nav.sampleRadius, 60f);

        foreach (var smr in zakaria.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            smr.updateWhenOffscreen = true;

        EditorUtility.SetDirty(zakaria);
    }

    private static AnimatorController GetOrCreateController()
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlPath);
        if (existing != null)
            return existing;

        var controller = AnimatorController.CreateAnimatorControllerAtPath(CtrlPath);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

        var blend = new BlendTree
        {
            name = "Locomotion",
            blendType = BlendTreeType.Simple1D,
            blendParameter = "Speed",
            useAutomaticThresholds = false
        };
        AssetDatabase.AddObjectToAsset(blend, controller);
        blend.children = new[]
        {
            new ChildMotion { motion = null, threshold = 0f,   timeScale = 1f }, // Idle
            new ChildMotion { motion = null, threshold = 1.6f, timeScale = 1f }, // Walk
            new ChildMotion { motion = null, threshold = 4.5f, timeScale = 1f }, // Run
        };

        var sm = controller.layers[0].stateMachine;
        var state = sm.AddState("Locomotion");
        state.motion = blend;
        sm.defaultState = state;

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Wayfinding] AnimatorController cree : {CtrlPath} " +
                  "(glisser les clips Mixamo Idle/Walk/Run dans le BlendTree).");
        return controller;
    }

    // --------------------------------------------------------- Camera
    private static void SetupCamera(GameObject zakaria)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            GameObject camGo = GameObject.Find("Main Camera");
            if (camGo != null) cam = camGo.GetComponent<Camera>();
        }
        if (cam == null)
        {
            Debug.LogWarning("[Wayfinding] Main Camera introuvable : camera de suivi non configuree.");
            return;
        }
        var follow = cam.GetComponent<FollowCamera>();
        if (follow == null)
            follow = cam.gameObject.AddComponent<FollowCamera>();
        follow.SetTarget(zakaria.transform);
        follow.behindDistance = 5.5f;
        follow.height = 2.8f;
        follow.lookHeight = 1.35f;
        follow.active = true;
        follow.followOnPlay = true;
        EditorUtility.SetDirty(cam.gameObject);
    }

    // --------------------------------------------------------- UI / EventSystem
    private static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null)
            return;
        var es = new GameObject("EventSystem", typeof(EventSystem));
        es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        Undo.RegisterCreatedObjectUndo(es, "Wayfinding Setup");
    }

    private static void SetupUI()
    {
        GameObject canvasGo = GameObject.Find("WayfindingCanvas");
        if (canvasGo == null)
        {
            canvasGo = new GameObject("WayfindingCanvas");
            Undo.RegisterCreatedObjectUndo(canvasGo, "Wayfinding Setup");
        }
        if (canvasGo.GetComponent<LocationRegistry>() == null)
            canvasGo.AddComponent<LocationRegistry>();
        if (canvasGo.GetComponent<WayfindingUI>() == null)
            canvasGo.AddComponent<WayfindingUI>();
    }

}
