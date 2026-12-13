using UnityEngine;
using UnityEditor;
using System.IO;
using System.Text;

public class ExportScriptsForAI
{
    [MenuItem("Tools/Export My Scripts for AI")]
    public static void ExportScripts()
    {
        // Only grabs scripts inside Assets/Scripts (change if your scripts are elsewhere)
        string targetFolder = Path.Combine(Application.dataPath, "Scripts");
        if (!Directory.Exists(targetFolder))
            targetFolder = Application.dataPath;

        string[] files = Directory.GetFiles(targetFolder, "*.cs", SearchOption.AllDirectories);
        StringBuilder sb = new StringBuilder();
        int count = 0;

        foreach (string file in files)
        {
            // Skip Editor scripts and common third-party asset folders
            if (file.Contains("TextMesh Pro") || file.Contains("Plugins") || file.Contains("Editor"))
                continue;

            string relativePath = file.Replace(Application.dataPath, "Assets");
            sb.AppendLine($"// === FILE: {relativePath} ===");
            sb.AppendLine(File.ReadAllText(file));
            sb.AppendLine();
            count++;
        }

        string outputPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "AllMyScripts.txt");
        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);

        EditorUtility.RevealInFinder(outputPath);
        Debug.Log($"Exported {count} scripts to {outputPath}");
    }
}
