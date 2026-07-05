using ESTMap.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Installe le cycle meteo / saisons dans MainScene.
/// Menu : Tools > EST map > Installer cycle saisons (2 min)
/// </summary>
public static class ESTEnvironmentSetup
{
    [MenuItem("Tools/EST map/Installer cycle saisons (2 min)")]
    public static void InstallSeasonCycle()
    {
        var existing = Object.FindAnyObjectByType<ESTSeasonWeatherCycle>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorUtility.DisplayDialog("EST map",
                "Le cycle saisons est deja installe sur 'EST_Environment'.", "OK");
            return;
        }

        var go = new GameObject("EST_Environment");
        go.AddComponent<ESTSeasonWeatherCycle>();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeGameObject = go;
        Debug.Log("[EST Environment] Cycle saisons installe (2 min : nuageux, soleil, automne, hiver).");
        EditorUtility.DisplayDialog("EST map",
            "Cycle saisons installe.\n\n" +
            "Toutes les 2 minutes :\n" +
            "1. Nuageux\n" +
            "2. Ensoleille\n" +
            "3. Automne\n" +
            "4. Hiver\n\n" +
            "Lancez Play pour voir le changement.", "OK");
    }
}
