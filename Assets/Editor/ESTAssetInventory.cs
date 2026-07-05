using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Scans MainScene + EST prefabs and writes INVENTORY.txt before screenshots.</summary>
public static class ESTAssetInventory
{
    private const string MainScene = "Assets/EST model/MainScene.unity";

    private static readonly string[] EstPrefabs =
    {
        "Assets/EST model/Doors.prefab",
        "Assets/EST model/Windows.prefab",
        "Assets/EST model/Garden.prefab",
        "Assets/EST model/Walkway.prefab",
    };

    private static readonly (string label, string pattern)[] NamePatterns =
    {
        ("Doors (salle/service)", @"^(salle|service|Door)"),
        ("Windows", @"^Window"),
        ("Stairs", @"^Stairs"),
        ("Iron gates", @"^(Ancient_Gate|gate_main)"),
        ("Computers (desk base)", @"^Base_monitor"),
        ("Monitors (screens)", @"^Tela_monitor"),
        ("Trash / urban (Layer:Tubing)", @"^Layer:Tubing"),
        ("Hardware / lamps", @"^Layer:Hardware"),
        ("Urban boxes", @"^Box\d+"),
        ("Flowers", @"^Flower_"),
        ("Navigation markers", @"^Loc_"),
    };

    public static string InventoryPath =>
        Path.Combine(ESTScreenshotCapture.BaseDir, "INVENTORY.txt");

    [MenuItem("Tools/EST map/Scan project inventory")]
    public static void ScanMenu()
    {
        EnsureScene();
        WriteInventory();
        EditorUtility.DisplayDialog("EST map – Inventory", "Inventaire ecrit :\n" + InventoryPath, "OK");
    }

    public static void ScanAndWrite()
    {
        EnsureScene();
        WriteInventory();
    }

    private static void EnsureScene()
    {
        if (SceneManager.GetActiveScene().path != MainScene)
            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
    }

    private static void WriteInventory()
    {
        Directory.CreateDirectory(ESTScreenshotCapture.BaseDir);
        var sb = new StringBuilder();
        sb.AppendLine("EST MAP – PROJECT ASSET INVENTORY");
        sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"Scene: {MainScene}");
        sb.AppendLine();

        sb.AppendLine("=== SCENES (project) ===");
        foreach (string g in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/EST model", "Assets/01_AssetStore" }))
            sb.AppendLine("  " + AssetDatabase.GUIDToAssetPath(g));
        sb.AppendLine();

        sb.AppendLine("=== PREFABS (EST + doors pack) ===");
        foreach (string p in EstPrefabs)
            sb.AppendLine($"  {p} ({CountPrefabMeshes(p)} mesh children)");
        foreach (string g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/01_AssetStore/DoorPackFree/Prefab" }))
            sb.AppendLine("  " + AssetDatabase.GUIDToAssetPath(g));
        sb.AppendLine();

        sb.AppendLine("=== ROOT OBJECTS (MainScene) ===");
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects().OrderBy(r => r.name))
            sb.AppendLine($"  {root.name}");
        sb.AppendLine();

        sb.AppendLine("=== MATERIALS IN SCENE ===");
        var mats = new Dictionary<string, int>();
        foreach (var r in GetRenderers())
        {
            if (r.sharedMaterial == null) continue;
            string n = r.sharedMaterial.name.Replace(" (Instance)", "");
            mats[n] = mats.GetValueOrDefault(n) + 1;
        }
        foreach (var kv in mats.OrderByDescending(k => k.Value))
            sb.AppendLine($"  {kv.Key}: {kv.Value} renderers");
        sb.AppendLine();

        sb.AppendLine("=== OBJECT NAME PATTERNS (MainScene) ===");
        var allNames = new List<string>();
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                allNames.Add(t.name);

        foreach (var (label, pattern) in NamePatterns)
        {
            var rx = new Regex(pattern, RegexOptions.IgnoreCase);
            int n = allNames.Count(nm => rx.IsMatch(nm));
            sb.AppendLine($"  {label}: {n}");
        }
        sb.AppendLine();

        sb.AppendLine("=== CATEGORIES FOR SCREENSHOTS ===");
        sb.AppendLine("  Trees, Flowers, Benches, Trash bins, Fountain, Stairs");
        sb.AppendLine("  Doors, Windows, Gates, Computers, Monitors, Buildings");
        sb.AppendLine("  Roads, Walls, Classrooms (nav), Garden, Walkway, NPC, Security");
        sb.AppendLine("  Note: blackboards/lamps have no explicit names; captured via materials / Layer:Hardware");
        sb.AppendLine();

        File.WriteAllText(InventoryPath, sb.ToString(), Encoding.UTF8);
        Debug.Log("[EST Inventory] " + InventoryPath);
    }

    private static Renderer[] GetRenderers()
    {
#if UNITY_2022_2_OR_NEWER
        return UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
        return UnityEngine.Object.FindObjectsOfType<Renderer>(true);
#endif
    }

    private static int CountPrefabMeshes(string path)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            return root.GetComponentsInChildren<Transform>(true)
                .Count(t => t.GetComponent<Renderer>() != null);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
