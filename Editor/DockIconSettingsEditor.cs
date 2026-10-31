#if UNITY_EDITOR_OSX
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector for DockIconSettings, a Project Settings page for the same
/// data, and a Project-window shortcut:
///   - Reset clears the icon, returning to the Standalone player icon.
///   - Right-click a texture in the Project window and choose
///     "Set as Editor Dock Icon" to skip opening this asset entirely.
/// Both apply immediately (same as Tools > Refresh Editor Dock Icon), so
/// there is no separate "now apply it" step after editing.
/// </summary>
[CustomEditor(typeof(DockIconSettings))]
internal sealed class DockIconSettingsEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        if (DrawFields(serializedObject)) EditorDockIcon.Refresh();
    }

    /// <summary>Draws the icon fields and Reset. Shared by the asset's own
    /// Inspector and the Project Settings page below so both stay in sync
    /// with one implementation.</summary>
    internal static bool DrawFields(SerializedObject serializedObject)
    {
        SerializedProperty iconProp = serializedObject.FindProperty(nameof(DockIconSettings.icon));
        SerializedProperty pathProp = serializedObject.FindProperty(nameof(DockIconSettings.iconFilePath));

        EditorGUILayout.PropertyField(iconProp);
        EditorGUILayout.PropertyField(pathProp, new GUIContent("Icon File Path (.icns / .ico)"));
        bool changed = serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space();
        if (GUILayout.Button("Reset to Default"))
        {
            iconProp.objectReferenceValue = null;
            pathProp.stringValue = "";
            serializedObject.ApplyModifiedProperties();
            changed = true;
        }

        return changed;
    }

    /// <summary>Right-click shortcut on a texture in the Project window: set
    /// it as the Dock icon without opening the settings asset.</summary>
    [MenuItem("Assets/Set as Editor Dock Icon", false, 20)]
    static void SetAsDockIcon()
    {
        DockIconSettings settings = EditorDockIcon.LoadSettings() ?? EditorDockIcon.CreateSettings();
        settings.icon = Selection.activeObject as Texture2D;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Selection.activeObject = settings;
        EditorGUIUtility.PingObject(settings);
        EditorDockIcon.Refresh();
    }

    [MenuItem("Assets/Set as Editor Dock Icon", true)]
    static bool ValidateSetAsDockIcon() => Selection.activeObject is Texture2D;
}

/// <summary>Project Settings page (Edit > Project Settings > Dock Icon) for
/// DockIconSettings, so it sits alongside Player/Graphics/etc. instead of
/// being a loose asset only reachable through the Tools menu.</summary>
internal static class DockIconSettingsProvider
{
    static SerializedObject _serializedObject;

    [SettingsProvider]
    static SettingsProvider CreateSettingsProvider()
    {
        return new SettingsProvider("Project/Dock Icon", SettingsScope.Project)
        {
            label = "Dock Icon",
            guiHandler = _ =>
            {
                DockIconSettings settings = EditorDockIcon.LoadSettings() ?? EditorDockIcon.CreateSettings();
                if (_serializedObject == null || _serializedObject.targetObject != settings)
                    _serializedObject = new SerializedObject(settings);

                EditorGUILayout.HelpBox(
                    "The macOS Dock tile icon for this project's editor, so several open " +
                    "editors can be told apart at a glance. Leave both empty to use the " +
                    "Standalone player icon. Icon File Path takes priority over Icon.",
                    MessageType.None);
                EditorGUILayout.Space();

                _serializedObject.Update();
                if (DockIconSettingsEditor.DrawFields(_serializedObject))
                    EditorDockIcon.Refresh();
            },
            keywords = new[] { "Dock", "Icon", "Editor", "Application" },
        };
    }
}
#endif
