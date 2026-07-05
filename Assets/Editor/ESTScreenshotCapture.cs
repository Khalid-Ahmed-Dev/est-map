using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Screenshots studio (fond sombre, objet isole, 1 par type) – style rapport PFE.
/// </summary>
public static class ESTScreenshotCapture
{
    private const string ScenePath = "Assets/EST model/MainScene.unity";
    private const int Width = 1920;
    private const int Height = 1080;
    private static readonly Color StudioBg = new Color(0.06f, 0.08f, 0.16f);
    private static Vector3 StudioPos => new Vector3(0f, -8000f, 0f);

    public static string BaseDir =>
        Path.Combine(Directory.GetParent(Application.dataPath).FullName, "screenshots_est");

    [MenuItem("Tools/EST map/Capturer tous les screenshots")]
    public static void CaptureAllMenu()
    {
        if (!EditorUtility.DisplayDialog("EST map – Screenshots",
                "1 screenshot studio par objet (pas de doublons).\n" +
                "Fontaine, banc, corbeille, korsi, PC salle, tableau, porte, fenetre...", "Capturer", "Annuler"))
            return;
        RunFullCapture();
        int n = Directory.GetFiles(BaseDir, "*.png").Length;
        EditorUtility.DisplayDialog("EST map – Screenshots", $"Termine : {n} images\n{BaseDir}", "OK");
    }

    public static void CaptureAllBatch()
    {
        RunFullCapture();
        EditorApplication.Exit(0);
    }

    private static void RunFullCapture()
    {
        EnsureSceneOpen();
        ClearOldPngs();
        ESTAssetInventory.ScanAndWrite();

        for (int i = 0; i < 30; i++)
            EditorApplication.QueuePlayerLoopUpdate();

        try
        {
            WayfindingSetup.EnsureZakariaHumanoidForCapture();

            // 1 screenshot studio par type (pas de doublons : 1 fenetre, 1 fleur, etc.)

            // Jardin / exterieur
            Shot("fontaine", CaptureFountain());
            Shot("banc", CaptureBestBench());
            Shot("corbeille", CaptureCorbeilleJardin());
            Shot("cloture", CaptureCloture());
            Shot("korsi", CaptureChaise("korsi.png"));
            Shot("arbre", CaptureBestTree("arbre.png"));
            Shot("palmier", CaptureSecondTree("palmier.png"));
            Shot("lampadaire", CaptureLampadaire());
            Shot("fleur", CaptureOneFlower());

            // Architecture (1 seul de chaque)
            Shot("porte", CaptureFirstByName(@"^salle", "porte.png"));
            Shot("fenetre", CaptureFirstByName(@"^Window", "fenetre.png"));
            Shot("escalier", CaptureFirstByName(@"^Stairs", "escalier.png") ||
                              CaptureFirstAssembly("Stairs", 4f, "escalier.png"));
            Shot("portail", CaptureBestGate());
            Shot("batiment_administration", CaptureSceneObject("Administration"));
            Shot("toilettes", CaptureSceneObject("Toilet"));
            Shot("securite", CaptureSceneObject("security"));
            Shot("zakaria", CaptureSceneObject("zakaria"));

            // Salle de cours (poste PC sur table + tableau)
            Shot("poste_informatique", CapturePosteInformatique());
            Shot("tableau", CaptureTableauSalle());

            CopyLogo();
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        WriteReadme();
        int n = Directory.GetFiles(BaseDir, "*.png").Length;
        Debug.Log($"[EST Screenshots] Termine : {n} images -> {BaseDir}");
    }

    private static void Shot(string name, bool ok)
    {
        if (!ok) Debug.LogWarning("[EST Screenshots] Manquant : " + name);
    }

    // --- Captures curatees ---

    private static bool CaptureFountain()
    {
        var clusters = AllClustersForMaterial("fountain_Texture 1", 10f);
        if (clusters.Count == 0) return false;
        return SaveRenderers(ChooseBestCluster(clusters), "fontaine.png");
    }

    private static bool CaptureBestBench()
    {
        var clusters = AllClustersForMaterial("Chairs_Mat", 1.2f)
            .Where(c => IsPlausibleProp(c, 15f))
            .Where(c => { var s = GetBoundsRenderers(c).size; return Mathf.Max(s.x, s.z) > 1.2f; })
            .OrderByDescending(c => GetBoundsRenderers(c).size.x * GetBoundsRenderers(c).size.z)
            .ToList();
        if (clusters.Count == 0) return false;
        return SaveRenderers(clusters.First(), "banc.png");
    }

    private static bool CaptureChaise(string fileName)
    {
        var clusters = AllClustersForMaterial("Chairs_Mat", 1f)
            .Where(c =>
            {
                var s = GetBoundsRenderers(c).size;
                return s.y >= 0.35f && s.y <= 1.2f &&
                       Mathf.Max(s.x, s.z) >= 0.25f && Mathf.Max(s.x, s.z) <= 1f;
            })
            .OrderBy(c => GetBoundsRenderers(c).size.magnitude)
            .ToList();
        if (clusters.Count > 0)
            return SaveRenderers(clusters.First(), fileName);
        return CaptureFirstByName(@"chair|chaise|stool|seat", fileName);
    }

    private static bool CaptureCorbeilleJardin()
    {
        var flowers = FindInScene("Flowers");
        Vector3 refPos = flowers != null ? flowers.transform.position : Vector3.zero;

        GameObject rack = null;
        float bestScore = float.MaxValue;
        var rackRx = new Regex(@"^Rack", RegexOptions.IgnoreCase);
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!rackRx.IsMatch(t.name)) continue;
                if (VisibleRenderers(t.gameObject).Count == 0) continue;

                bool hasHardware = HasCorbeilleHardware(t.gameObject);
                float score = flowers != null
                    ? Vector3.Distance(t.position, refPos) - (hasHardware ? 500f : 0f)
                    : -(VisibleRenderers(t.gameObject).Count + (hasHardware ? 20f : 0f));
                if (score < bestScore)
                {
                    bestScore = score;
                    rack = t.gameObject;
                }
            }
        }

        rack = FindInScene("Rack004") ?? rack ?? FindInScene("Rack 1") ?? FindBestRack();
        if (rack == null) return false;
        return CaptureCorbeilleFrom(rack);
    }

    private static bool HasCorbeilleHardware(GameObject rack) =>
        rack.GetComponentsInChildren<Transform>(true)
            .Any(t => t.name.StartsWith("Layer:Hardware", StringComparison.Ordinal) &&
                      VisibleRenderers(t.gameObject).Count > 0);

    private static bool CaptureCorbeilleFrom(GameObject rack)
    {
        if (rack == null) return false;

        var parts = new List<GameObject>();
        foreach (var t in rack.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith("Layer:Hardware", StringComparison.Ordinal) &&
                !t.name.StartsWith("Layer:Tubing", StringComparison.Ordinal)) continue;
            if (VisibleRenderers(t.gameObject).Count > 0)
                parts.Add(t.gameObject);
        }
        if (parts.Count == 0) return CaptureIsolated(rack, "corbeille.png");

        var asm = new GameObject("__EST_corbeille__");
        asm.transform.position = StudioPos + Vector3.up * 2f;
        asm.transform.rotation = Quaternion.Euler(22f, 20f, 0f);
        try
        {
            foreach (var p in parts)
            {
                var c = UnityEngine.Object.Instantiate(p, asm.transform);
                c.transform.localPosition = rack.transform.InverseTransformPoint(p.transform.position);
                c.transform.localRotation = Quaternion.Inverse(rack.transform.rotation) * p.transform.rotation;
                c.transform.localScale = p.transform.localScale;
            }

            var rs = VisibleRenderers(asm);
            if (rs.Count == 0) return false;

            var b = GetBoundsRenderers(rs);
            float maxDim = Mathf.Max(b.size.x, b.size.y, b.size.z, 0.05f);
            asm.transform.localScale = Vector3.one * (1.8f / maxDim);
            return SaveRenderersCloseUp(VisibleRenderers(asm), "corbeille.png");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(asm);
        }
    }

    private static bool CaptureCloture()
    {
        GameObject best = null;
        float bestLen = -1f;
        var rackRx = new Regex(@"^Rack", RegexOptions.IgnoreCase);

        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Layer:Tubing", StringComparison.Ordinal)) continue;
                if (t.parent != null && rackRx.IsMatch(t.parent.name)) continue;

                var rs = VisibleRenderers(t.gameObject);
                if (rs.Count == 0) continue;

                float len = Mathf.Max(GetBoundsRenderers(rs).size.x, GetBoundsRenderers(rs).size.z);
                if (len < 0.5f) continue;
                if (len > bestLen) { bestLen = len; best = t.gameObject; }
            }
        }

        if (best == null) return false;
        return CaptureIsolated(best, "cloture.png");
    }

    private static bool CaptureLampadaire()
    {
        GameObject best = null;
        float bestH = -1f;

        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Layer:Hardware", StringComparison.Ordinal)) continue;
                var rs = VisibleRenderers(t.gameObject);
                if (rs.Count == 0) continue;
                float h = GetBoundsRenderers(rs).size.y;
                if (h < 2f || h > 12f) continue;
                if (h > bestH) { bestH = h; best = t.gameObject; }
            }
        }

        if (best == null)
            return CaptureFirstByName(@"^Layer:Hardware", "lampadaire.png");
        return CaptureIsolated(best, "lampadaire.png");
    }

    private static bool CaptureBestTree(string fileName)
    {
        var clusters = AllClustersForMaterial("Tree_Mat 1", 6f);
        if (clusters.Count == 0) return false;
        return SaveRenderers(ChooseBestCluster(clusters), fileName);
    }

    private static bool CaptureSecondTree(string fileName)
    {
        var clusters = AllClustersForMaterial("Tree_Mat 1", 6f)
            .OrderByDescending(c => GetBoundsRenderers(c).size.y)
            .ToList();
        if (clusters.Count < 2) return CaptureBestTree(fileName);
        return SaveRenderers(clusters[1], fileName);
    }

    private static GameObject FindBestRack()
    {
        var rackRx = new Regex(@"^Rack", RegexOptions.IgnoreCase);
        GameObject best = null;
        float bestScore = -1f;

        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!rackRx.IsMatch(t.name)) continue;
                var rs = VisibleRenderers(t.gameObject);
                if (rs.Count == 0) continue;

                bool hasHardware = HasCorbeilleHardware(t.gameObject);
                float score = rs.Count + (hasHardware ? 50f : 0f);
                if (score > bestScore) { bestScore = score; best = t.gameObject; }
            }
        }
        return best;
    }

    private static bool CapturePosteInformatique()
    {
        Transform baseMon = FindFirstTransform(@"^Base_monitor");
        if (baseMon == null) return false;

        Transform screen = null;
        float bestD = float.MaxValue;
        var screenRx = new Regex(@"^Tela_monitor", RegexOptions.IgnoreCase);
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!screenRx.IsMatch(t.name)) continue;
                float d = Vector3.Distance(t.position, baseMon.position);
                if (d < bestD && d < 1.5f) { bestD = d; screen = t; }
            }
        }

        var rs = new List<Renderer>();
        rs.AddRange(VisibleRenderers(baseMon.gameObject));
        if (screen != null) rs.AddRange(VisibleRenderers(screen.gameObject));

        var all = GetAllRenderers();
        foreach (var r in all)
        {
            if (r == null || !r.enabled || rs.Contains(r)) continue;
            if (Vector3.Distance(r.bounds.ClosestPoint(baseMon.position), baseMon.position) > 1.2f) continue;
            var s = r.bounds.size;
            if (s.y > 0.05f && s.y < 1.1f && Mathf.Max(s.x, s.z) < 2f)
                rs.Add(r);
        }

        if (rs.Count == 0) return false;
        return SaveRenderers(rs, "poste_informatique.png");
    }

    private static bool CaptureTableauSalle()
    {
        foreach (var mat in new[] { "Salle_Collore", "tri9", "tri9 2", "tri9 3", "tri9 4", "tri9 5", "7it5" })
        {
            var clusters = AllClustersForMaterial(mat, 5f)
                .Where(c =>
                {
                    var s = GetBoundsRenderers(c).size;
                    return s.y > 0.8f && s.y >= Mathf.Max(s.x, s.z) * 0.5f;
                })
                .OrderByDescending(c => GetBoundsRenderers(c).size.y * GetBoundsRenderers(c).size.x)
                .ToList();
            if (clusters.Count > 0)
                return SaveRenderers(clusters.First(), "tableau.png");
        }

        var baseMon = FindFirstTransform(@"^Base_monitor");
        if (baseMon == null) return false;
        var wall = GetAllRenderers()
            .Where(r => r != null && r.enabled &&
                        Vector3.Distance(r.bounds.ClosestPoint(baseMon.position), baseMon.position) <= 8f &&
                        r.bounds.size.y > 1.5f && r.bounds.size.y > r.bounds.size.x)
            .OrderByDescending(r => r.bounds.size.y * r.bounds.size.x)
            .FirstOrDefault();
        return wall != null && SaveRenderers(new List<Renderer> { wall }, "tableau.png");
    }

    private static Transform FindFirstTransform(string pattern)
    {
        var rx = new Regex(pattern, RegexOptions.IgnoreCase);
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (rx.IsMatch(t.name)) return t;
            }
        }
        return null;
    }

    private static bool CaptureOneFlower()
    {
        var root = FindInScene("Flowers");
        if (root == null) return false;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r.sharedMaterial == null) continue;
            return SaveRenderers(new List<Renderer> { r }, "fleur.png");
        }
        return false;
    }

    private static bool CaptureIsolated(GameObject source, string fileName)
    {
        var clone = UnityEngine.Object.Instantiate(source);
        clone.name = "__EST_iso__";
        var pivot = GetBoundsRenderers(VisibleRenderers(source)).center;
        clone.transform.position = StudioPos + Vector3.up * 2f - (pivot - source.transform.position);
        clone.transform.rotation = source.transform.rotation;
        try
        {
            var rs = VisibleRenderers(clone);
            if (rs.Count == 0) return false;
            return SaveRenderers(rs, fileName);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(clone);
        }
    }

    [MenuItem("Tools/EST map/Capturer corbeille seule")]
    public static void CaptureCorbeilleOnlyMenu()
    {
        EnsureSceneOpen();
        Directory.CreateDirectory(BaseDir);
        if (CaptureCorbeilleJardin())
            EditorUtility.DisplayDialog("EST map", "corbeille.png cree dans screenshots_est", "OK");
        else
            EditorUtility.DisplayDialog("EST map", "Corbeille introuvable dans la scene", "OK");
    }

    public static void CaptureCorbeilleOnlyBatch()
    {
        try
        {
            EnsureSceneOpen();
            Directory.CreateDirectory(BaseDir);
            bool ok = CaptureCorbeilleJardin();
            string resultPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "capture_result.txt");
            File.WriteAllText(resultPath, ok ? "corbeille OK" : "corbeille FAILED", Encoding.UTF8);
        }
        catch (Exception ex)
        {
            string resultPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "capture_result.txt");
            File.WriteAllText(resultPath, "corbeille ERR: " + ex.Message, Encoding.UTF8);
        }
        EditorApplication.Exit(0);
    }

    private static bool CaptureBestGate()
    {
        var regex = new Regex(@"^(Ancient_Gate|gate_main)", RegexOptions.IgnoreCase);
        var all = GetAllRenderers();
        List<Renderer> best = null;
        float bestSize = -1f;

        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!regex.IsMatch(t.name)) continue;
                var nearby = all
                    .Where(r => r != null && r.enabled && r.bounds.size.sqrMagnitude > 0.0001f &&
                                Vector3.Distance(r.bounds.ClosestPoint(t.position), t.position) <= 15f)
                    .ToList();
                if (nearby.Count == 0) continue;
                float sz = GetBoundsRenderers(nearby).size.magnitude;
                if (sz > bestSize) { bestSize = sz; best = nearby; }
            }
        }

        return best != null && SaveRenderers(best, "portail.png");
    }

    private static List<Renderer> ChooseBestCluster(List<List<Renderer>> clusters) =>
        clusters.OrderByDescending(c => GetBoundsRenderers(c).size.magnitude).First();

    private static bool CaptureFirstAssembly(string material, float clusterDist, string fileName)
    {
        var c = AllClustersForMaterial(material, clusterDist).FirstOrDefault();
        return c != null && SaveRenderers(c, fileName);
    }

    private static bool CaptureFirstByName(string pattern, string fileName)
    {
        var regex = new Regex(pattern, RegexOptions.IgnoreCase);
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!regex.IsMatch(t.name)) continue;
                if (!HasMesh(t.gameObject)) continue;
                return RenderStudio(t.gameObject, Path.Combine(BaseDir, fileName));
            }
        }
        return false;
    }

    private static bool CaptureSceneObject(string name)
    {
        var go = FindInScene(name);
        if (go == null) return false;
        string file = name == "Administration" ? "batiment_administration.png" :
                      name == "security" ? "securite.png" :
                      name == "Toilet" ? "toilettes.png" : name.ToLowerInvariant() + ".png";
        return RenderStudio(go, Path.Combine(BaseDir, file));
    }

    private static bool CaptureFirstFromPrefab(string prefabPath, string fileName)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (asset == null) return false;
        var inst = PrefabUtility.InstantiatePrefab(asset) as GameObject;
        if (inst == null) return false;
        inst.transform.position = StudioPos;
        try
        {
            var rs = VisibleRenderers(inst);
            if (rs.Count == 0) return false;
            return SaveRenderers(rs, fileName);
        }
        finally { UnityEngine.Object.DestroyImmediate(inst); }
    }


    // --- Render studio (style references) ---

    private static bool SaveRenderers(List<Renderer> keep, string fileName) =>
        RenderStudioRenderers(keep, Path.Combine(BaseDir, fileName));

    private static bool SaveRenderersCloseUp(IList<Renderer> keep, string fileName)
    {
        if (keep == null || keep.Count == 0) return false;

        var keepSet = new HashSet<Renderer>(keep);
        var hidden = HideExcept(keepSet);
        var hiddenLights = HideSceneLights();
        var b = GetBoundsRenderers(keep);
        var lights = CreateStudioLights(b.center);
        string path = Path.Combine(BaseDir, fileName);

        try
        {
            var cam = CreateCamera();
            try
            {
                Vector3 ext = b.extents;
                float radius = Mathf.Max(Mathf.Max(ext.x, ext.y, ext.z), 0.2f);
                const float fov = 18f;
                float dist = radius / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad) * 1.05f;
                cam.fieldOfView = fov;
                cam.transform.position = b.center + new Vector3(dist * 0.55f, dist * 0.3f, -dist * 0.78f);
                cam.transform.LookAt(b.center);
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = Mathf.Max(dist * 30f, 500f);
                SaveCamera(cam, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(cam.gameObject); }
            return true;
        }
        finally
        {
            RestoreRenderers(hidden);
            RestoreLights(hiddenLights, lights);
        }
    }

    private static bool RenderStudio(GameObject target, string path)
    {
        var rs = VisibleRenderers(target);
        if (rs.Count == 0) return false;
        return RenderStudioRenderers(rs, path);
    }

    private static bool RenderStudioRenderers(IList<Renderer> keep, string path)
    {
        if (keep == null || keep.Count == 0) return false;

        var keepSet = new HashSet<Renderer>(keep);
        var hidden = HideExcept(keepSet);
        var hiddenLights = HideSceneLights();
        var b = GetBoundsRenderers(keep);
        if (b.size.sqrMagnitude < 0.0001f)
            b = new Bounds(keep[0].transform.position, Vector3.one * 2f);
        var lights = CreateStudioLights(b.center);

        try
        {
            var cam = CreateCamera();
            try
            {
                FrameCamera(cam, b);
                SaveCamera(cam, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(cam.gameObject); }
            return true;
        }
        finally
        {
            RestoreRenderers(hidden);
            RestoreLights(hiddenLights, lights);
        }
    }

    private static void FrameCamera(Camera cam, Bounds b)
    {
        Vector3 size = b.size;
        Vector3 ext = b.extents;
        float radius = Mathf.Max(ext.magnitude, 0.4f);
        const float fov = 24f;
        float dist = radius / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad) * 1.22f;

        Vector3 offset;
        if (size.x >= size.y && size.x >= size.z * 1.2f)
            offset = new Vector3(dist * 0.9f, dist * 0.34f, dist * 0.2f);
        else if (size.z >= size.x && size.z >= size.y * 1.2f)
            offset = new Vector3(dist * 0.2f, dist * 0.34f, dist * 0.9f);
        else
            offset = new Vector3(dist * 0.5f, dist * 0.36f, -dist * 0.82f);

        cam.fieldOfView = fov;
        cam.transform.position = b.center + offset;
        cam.transform.LookAt(b.center + Vector3.up * ext.y * 0.08f);
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = Mathf.Max(dist * 30f, 500f);
    }

    private static List<List<Renderer>> AllClustersForMaterial(string material, float maxDist)
    {
        var all = GetAllRenderers();
        var candidates = all
            .Where(r => r?.sharedMaterial != null &&
                        r.sharedMaterial.name.Replace(" (Instance)", "") == material &&
                        r.bounds.size.sqrMagnitude > 0.0001f)
            .ToList();

        var clusters = new List<List<Renderer>>();
        var used = new HashSet<Renderer>();

        foreach (var start in candidates)
        {
            if (used.Contains(start)) continue;
            var cluster = new List<Renderer>();
            var q = new Queue<Renderer>();
            q.Enqueue(start);
            used.Add(start);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                cluster.Add(cur);
                foreach (var o in candidates)
                {
                    if (used.Contains(o)) continue;
                    if (BoundsDistance(cur.bounds, o.bounds) <= maxDist)
                    {
                        used.Add(o);
                        q.Enqueue(o);
                    }
                }
            }
            clusters.Add(cluster);
        }
        return clusters;
    }

    private static bool IsPlausibleProp(List<Renderer> c, float maxSize)
    {
        var s = GetBoundsRenderers(c).size;
        return s.y >= 0.12f && Mathf.Max(s.x, s.z) >= 0.12f &&
               s.y < maxSize && Mathf.Max(s.x, s.z) < maxSize;
    }

    private static List<Renderer> VisibleRenderers(GameObject go) =>
        go.GetComponentsInChildren<Renderer>(true)
            .Where(r => r != null && r.enabled && r.bounds.size.sqrMagnitude > 0.0001f)
            .ToList();

    private static bool HasMesh(GameObject go) => VisibleRenderers(go).Count > 0;

    private static float BoundsDistance(Bounds a, Bounds b) =>
        Vector3.Distance(a.ClosestPoint(b.center), b.ClosestPoint(a.center));

    private static Renderer[] GetAllRenderers()
    {
#if UNITY_2022_2_OR_NEWER
        return UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
        return UnityEngine.Object.FindObjectsOfType<Renderer>(true);
#endif
    }

    private static Camera CreateCamera()
    {
        var go = new GameObject("__EST_Cam__");
        go.hideFlags = HideFlags.HideAndDontSave;
        var cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = StudioBg;
        cam.aspect = (float)Width / Height;
        var t = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
        if (t != null && cam.GetComponent(t) == null) cam.gameObject.AddComponent(t);
        return cam;
    }

    private static void SaveCamera(Camera cam, string path)
    {
        var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
        var prev = RenderTexture.active;
        try
        {
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req))
                RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }

            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    private static List<Renderer> HideExcept(HashSet<Renderer> keep)
    {
        var hidden = new List<Renderer>();
        foreach (var r in GetAllRenderers())
        {
            if (keep.Contains(r) || !r.enabled) continue;
            r.enabled = false;
            hidden.Add(r);
        }
        return hidden;
    }

    private static void RestoreRenderers(List<Renderer> list)
    {
        foreach (var r in list)
            if (r != null) r.enabled = true;
    }

    private static List<Light> HideSceneLights()
    {
        var hidden = new List<Light>();
#if UNITY_2022_2_OR_NEWER
        foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
#else
        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>(true))
#endif
        {
            if (!l.enabled) continue;
            l.enabled = false;
            hidden.Add(l);
        }
        return hidden;
    }

    private static Light[] CreateStudioLights(Vector3 center)
    {
        var key = new GameObject("__K__").AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.35f;
        key.transform.rotation = Quaternion.Euler(38f, -32f, 0f);

        var fill = new GameObject("__F__").AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.5f;
        fill.transform.rotation = Quaternion.Euler(18f, 128f, 0f);

        var rim = new GameObject("__R__").AddComponent<Light>();
        rim.type = LightType.Directional;
        rim.intensity = 0.3f;
        rim.transform.rotation = Quaternion.Euler(12f, 200f, 0f);

        return new[] { key, fill, rim };
    }

    private static void RestoreLights(List<Light> scene, Light[] studio)
    {
        foreach (var l in scene) if (l != null) l.enabled = true;
        foreach (var l in studio) if (l != null) UnityEngine.Object.DestroyImmediate(l.gameObject);
    }

    private static Bounds GetBoundsRenderers(IList<Renderer> rs)
    {
        if (rs == null || rs.Count == 0) return new Bounds(Vector3.zero, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Count; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    private static void ClearOldPngs()
    {
        Directory.CreateDirectory(BaseDir);
        foreach (var f in Directory.GetFiles(BaseDir, "*.png"))
        {
            try { File.Delete(f); } catch { }
        }
    }

    private static void CopyLogo()
    {
        string src = Path.Combine(Application.dataPath, "ESTM_Texture/Texture/est.png");
        string dst = Path.Combine(BaseDir, "logo_est.png");
        if (File.Exists(src)) File.Copy(src, dst, true);
    }

    private static void WriteReadme()
    {
        var sb = new StringBuilder();
        sb.AppendLine("EST MAP – Screenshots studio (fond sombre, 1 objet par type)");
        sb.AppendLine($"Genere : {DateTime.Now:dd/MM/yyyy HH:mm}");
        sb.AppendLine("1 objet = 1 PNG : fontaine, banc, corbeille, korsi, arbre, palmier,");
        sb.AppendLine("porte, fenetre, fleur, poste_informatique, tableau, portail, zakaria...");
        File.WriteAllText(Path.Combine(BaseDir, "README.txt"), sb.ToString(), Encoding.UTF8);
    }

    private static void EnsureSceneOpen()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }

    private static GameObject FindInScene(string name)
    {
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t.gameObject;
        return null;
    }

    private static string Sanitize(string n)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        return n.Replace(' ', '_');
    }
}
