using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Exporte l'application Windows sur le Bureau et cree un raccourci.
/// Menu : Tools > EST map > Exporter sur le Bureau
/// </summary>
public static class ESTDesktopBuild
{
    private const string MainScenePath = "Assets/EST model/MainScene.unity";
    private const string BuildFolder = @"C:\Users\PC\Desktop\EST Map App";
    private const string BuildExePath = BuildFolder + @"\EST map.exe";
    private const string DesktopShortcutPath = @"C:\Users\PC\Desktop\EST Map.lnk";

    [MenuItem("Tools/EST map/Exporter sur le Bureau")]
    public static void BuildDesktopApp()
    {
        if (!File.Exists(MainScenePath))
        {
            EditorUtility.DisplayDialog("EST map", "Scene introuvable : " + MainScenePath, "OK");
            return;
        }

        Directory.CreateDirectory(BuildFolder);

        var options = new BuildPlayerOptions
        {
            scenes = new[] { MainScenePath },
            locationPathName = BuildExePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            EditorUtility.DisplayDialog("EST map",
                "Echec du build.\nConsultez la Console Unity pour les details.", "OK");
            return;
        }

        CreateDesktopShortcut(BuildExePath, DesktopShortcutPath, "EST map");
        EditorUtility.RevealInFinder(BuildExePath);
        EditorUtility.DisplayDialog("EST map",
            "Application exportee avec succes.\n\n" +
            "Dossier : " + BuildFolder + "\n" +
            "Raccourci : " + DesktopShortcutPath, "OK");
    }

    private static void CreateDesktopShortcut(string targetPath, string shortcutPath, string shortcutName)
    {
        string scriptPath = Path.Combine(BuildFolder, "create_shortcut.ps1");
        string ps = $@"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut('{shortcutPath.Replace("'", "''")}')
$shortcut.TargetPath = '{targetPath.Replace("'", "''")}'
$shortcut.WorkingDirectory = '{Path.GetDirectoryName(targetPath).Replace("'", "''")}'
$shortcut.IconLocation = '{targetPath.Replace("'", "''")},0'
$shortcut.Description = '{shortcutName.Replace("'", "''")}'
$shortcut.Save()
";
        File.WriteAllText(scriptPath, ps);
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\"",
            UseShellExecute = false,
            CreateNoWindow = true
        })?.WaitForExit();
    }
}
