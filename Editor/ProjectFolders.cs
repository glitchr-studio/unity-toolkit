// ProjectFolders.cs
//
// Tools > Glitch Art Studio > Create Project Folders: the project's own folder under Assets/, named after Player >
// Product Name without spaces (My Game -> Assets/MyGame), with the folders every project uses. Folders
// that exist are left as they are; nothing is moved.

using System.Linq;
using UnityEditor;
using UnityEngine;

static class ProjectFolders
{
    static readonly string[] Folders = { "Art", "Audio", "Editor", "Prefabs", "Scenes", "Scripts", "Settings" };

    [MenuItem("Tools/Glitch Art Studio/Create Project Folders", false, 20)]
    static void Create()
    {
        string root = new string(PlayerSettings.productName.Where(char.IsLetterOrDigit).ToArray());
        if (root.Length == 0) root = "Game";
        if (!AssetDatabase.IsValidFolder("Assets/" + root)) AssetDatabase.CreateFolder("Assets", root);
        int made = 0;
        foreach (string f in Folders)
            if (!AssetDatabase.IsValidFolder($"Assets/{root}/{f}")) { AssetDatabase.CreateFolder("Assets/" + root, f); made++; }
        Debug.Log($"[Glitch Art Studio] Assets/{root}: {made} folder(s) created.");
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>("Assets/" + root));
    }
}
