using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Outil Editor : plante des fleurs 3D (billboards en quads croises) au-dessus
/// des cubes "soil" de l'objet "Garden", en utilisant TOUTES les textures de
/// Assets/ALP_Assets/GrassFlowersFREE/Textures/GrassFlowers.
///
/// Ouvrir via le menu : Tools > Garden > Flower Planter
/// </summary>
public class GardenFlowerPlanter : EditorWindow
{
    private const string FlowerTexFolder =
        "Assets/ALP_Assets/GrassFlowersFREE/Textures/GrassFlowers";
    private const string GeneratedFolder = "Assets/EST model/FlowerAssets";
    private const string MaterialsFolder = GeneratedFolder + "/Materials";
    private const string MeshPath = GeneratedFolder + "/FlowerCrossQuad.asset";
    private const string FlowersContainerName = "Flowers";

    private string gardenName = "Garden";
    private int flowersPerBed = 80;
    private float flowerHeight = 0.6f;
    private float scaleMin = 0.7f;
    private float scaleMax = 1.4f;
    private float surfaceInset = 0.1f; // marge sur les bords du lit (0..0.49)
    private int randomSeed = 12345;

    [MenuItem("Tools/Garden/Flower Planter")]
    public static void ShowWindow()
    {
        GetWindow<GardenFlowerPlanter>("Flower Planter");
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Garden Flower Planter", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Plante des fleurs 3D sur les cubes de l'objet Garden en utilisant " +
            "toutes les textures de GrassFlowers.", MessageType.Info);

        gardenName = EditorGUILayout.TextField("Nom du Garden", gardenName);
        flowersPerBed = EditorGUILayout.IntSlider("Fleurs / lit", flowersPerBed, 5, 4000);
        flowerHeight = EditorGUILayout.Slider("Hauteur fleur", flowerHeight, 0.1f, 5f);
        EditorGUILayout.BeginHorizontal();
        scaleMin = EditorGUILayout.FloatField("Echelle min", scaleMin);
        scaleMax = EditorGUILayout.FloatField("Echelle max", scaleMax);
        EditorGUILayout.EndHorizontal();
        surfaceInset = EditorGUILayout.Slider("Marge bords", surfaceInset, 0f, 0.45f);
        randomSeed = EditorGUILayout.IntField("Seed aleatoire", randomSeed);

        EditorGUILayout.Space();
        if (GUILayout.Button("Planter les fleurs", GUILayout.Height(34)))
            PlantFlowers();

        if (GUILayout.Button("Effacer les fleurs"))
            ClearFlowers();
    }

    private void PlantFlowers()
    {
        GameObject garden = FindInActiveScene(gardenName);
        if (garden == null)
        {
            EditorUtility.DisplayDialog("Flower Planter",
                $"Objet '{gardenName}' introuvable dans la scene ouverte.", "OK");
            return;
        }

        List<Material> mats = GetOrCreateFlowerMaterials();
        if (mats.Count == 0)
        {
            EditorUtility.DisplayDialog("Flower Planter",
                $"Aucune texture trouvee dans {FlowerTexFolder}.", "OK");
            return;
        }

        Mesh crossMesh = GetOrCreateCrossQuadMesh();

        // Conteneur "Flowers" (on repart propre).
        Transform existing = garden.transform.Find(FlowersContainerName);
        if (existing != null)
            Undo.DestroyObjectImmediate(existing.gameObject);

        var container = new GameObject(FlowersContainerName);
        Undo.RegisterCreatedObjectUndo(container, "Plant Flowers");
        container.transform.SetParent(garden.transform, false);

        // Les cubes = MeshRenderers enfants directs du Garden (hors conteneur).
        var beds = new List<Renderer>();
        foreach (Transform child in garden.transform)
        {
            if (child == container.transform)
                continue;
            var r = child.GetComponent<MeshRenderer>();
            if (r != null)
                beds.Add(r);
        }

        if (beds.Count == 0)
        {
            EditorUtility.DisplayDialog("Flower Planter",
                "Aucun cube (MeshRenderer) trouve sous le Garden.", "OK");
            return;
        }

        Random.InitState(randomSeed);
        int planted = 0;

        foreach (Renderer bed in beds)
        {
            Bounds b = bed.bounds; // AABB monde
            float topY = b.max.y;
            float insetX = b.size.x * surfaceInset;
            float insetZ = b.size.z * surfaceInset;
            float minX = b.min.x + insetX;
            float maxX = b.max.x - insetX;
            float minZ = b.min.z + insetZ;
            float maxZ = b.max.z - insetZ;

            float areaW = Mathf.Max(0.0001f, maxX - minX);
            float areaD = Mathf.Max(0.0001f, maxZ - minZ);

            // Grille jitter : couverture uniforme, sans trous.
            int cols = Mathf.Max(1, Mathf.RoundToInt(Mathf.Sqrt(flowersPerBed * areaW / areaD)));
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)flowersPerBed / cols));
            float cellW = areaW / cols;
            float cellD = areaD / rows;

            int placedInBed = 0;
            for (int gy = 0; gy < rows && placedInBed < flowersPerBed; gy++)
            for (int gx = 0; gx < cols && placedInBed < flowersPerBed; gx++)
            {
                // Centre de la cellule + jitter aleatoire a l'interieur.
                float x = minX + (gx + 0.5f) * cellW + Random.Range(-0.5f, 0.5f) * cellW;
                float z = minZ + (gy + 0.5f) * cellD + Random.Range(-0.5f, 0.5f) * cellD;
                x = Mathf.Clamp(x, minX, maxX);
                z = Mathf.Clamp(z, minZ, maxZ);
                placedInBed++;
                Vector3 pos = new Vector3(x, topY, z);

                Material mat = mats[Random.Range(0, mats.Count)];
                GameObject flower = new GameObject("Flower_" + planted);
                Undo.RegisterCreatedObjectUndo(flower, "Plant Flowers");

                var mf = flower.AddComponent<MeshFilter>();
                mf.sharedMesh = crossMesh;
                var mr = flower.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                flower.transform.SetParent(container.transform, true);
                flower.transform.position = pos;
                flower.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                float s = Random.Range(scaleMin, scaleMax) * flowerHeight;
                flower.transform.localScale = new Vector3(s, s, s);
                planted++;
            }
        }

        EditorSceneMarkDirty();
        Debug.Log($"[FlowerPlanter] {planted} fleurs plantees sur {beds.Count} lit(s).");
    }

    private void ClearFlowers()
    {
        GameObject garden = FindInActiveScene(gardenName);
        if (garden == null)
            return;

        Transform existing = garden.transform.Find(FlowersContainerName);
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing.gameObject);
            EditorSceneMarkDirty();
            Debug.Log("[FlowerPlanter] Fleurs effacees.");
        }
    }

    // --- Materiaux : un par texture, URP Lit avec alpha clip + double face ---
    private List<Material> GetOrCreateFlowerMaterials()
    {
        EnsureFolder(GeneratedFolder);
        EnsureFolder(MaterialsFolder);

        var result = new List<Material>();
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
            urpLit = Shader.Find("Standard");

        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { FlowerTexFolder });
        foreach (string guid in texGuids)
        {
            string texPath = AssetDatabase.GUIDToAssetPath(guid);
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
                continue;

            string matPath = $"{MaterialsFolder}/{tex.name}_Flower.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = tex.name + "_Flower" };
                ConfigureCutoutMaterial(mat, tex);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                ConfigureCutoutMaterial(mat, tex);
                EditorUtility.SetDirty(mat);
            }
            result.Add(mat);
        }

        AssetDatabase.SaveAssets();
        return result;
    }

    private void ConfigureCutoutMaterial(Material mat, Texture2D tex)
    {
        // Proprietes URP Lit
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);

        // Alpha clip (cutout) -> evite les soucis de tri en transparence.
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f); // Opaque
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
        if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.5f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // double face
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0f);

        mat.EnableKeyword("_ALPHATEST_ON");
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
    }

    // --- Mesh : deux quads croises, pivot en bas, hauteur 1 ---
    private Mesh GetOrCreateCrossQuadMesh()
    {
        EnsureFolder(GeneratedFolder);
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (existing != null)
            return existing;

        var mesh = new Mesh { name = "FlowerCrossQuad" };
        var verts = new Vector3[]
        {
            // Quad A (plan XY)
            new Vector3(-0.5f, 0f, 0f),
            new Vector3( 0.5f, 0f, 0f),
            new Vector3( 0.5f, 1f, 0f),
            new Vector3(-0.5f, 1f, 0f),
            // Quad B (plan ZY)
            new Vector3(0f, 0f, -0.5f),
            new Vector3(0f, 0f,  0.5f),
            new Vector3(0f, 1f,  0.5f),
            new Vector3(0f, 1f, -0.5f),
        };
        var uvs = new Vector2[]
        {
            new Vector2(0,0), new Vector2(1,0), new Vector2(1,1), new Vector2(0,1),
            new Vector2(0,0), new Vector2(1,0), new Vector2(1,1), new Vector2(0,1),
        };
        var tris = new int[]
        {
            0,2,1, 0,3,2,   // Quad A
            4,6,5, 4,7,6,   // Quad B
        };
        var normals = new Vector3[]
        {
            Vector3.up, Vector3.up, Vector3.up, Vector3.up,
            Vector3.up, Vector3.up, Vector3.up, Vector3.up,
        };

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.normals = normals;
        mesh.RecalculateBounds();

        AssetDatabase.CreateAsset(mesh, MeshPath);
        AssetDatabase.SaveAssets();
        return mesh;
    }

    // --- Helpers ---
    private static GameObject FindInActiveScene(string name)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == name)
                return root;
            Transform t = FindChildRecursive(root.transform, name);
            if (t != null)
                return t.gameObject;
        }
        return null;
    }

    private static Transform FindChildRecursive(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name)
                return child;
            Transform found = FindChildRecursive(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder))
            return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        string leaf = Path.GetFileName(folder);
        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static void EditorSceneMarkDirty()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
    }
}
