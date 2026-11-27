#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The toolkit's settings for a project, kept in ProjectSettings/GlitchArtToolkit.json (with the project, so
    /// everyone working on it shares them) and edited under Project Settings ▸ Forge Toolkit: the Scene camera a
    /// project opens with, and how narrow a Welcome page's buttons may get before they go one a row - for every
    /// plugin's Welcome page, all built on the toolkit's (<see cref="WelcomeWindow"/>). The same page shows Forge
    /// MCP: this editor connected or not, or how to get it.
    /// </summary>
    [Serializable]
    public class ToolkitSettings
    {
        public const string Path = "ProjectSettings/GlitchArtToolkit.json";
        public const float DefaultButtonWidth = 100f;

        [Tooltip("The Scene camera a project opens with until each person picks their own: Default, Scene or Orbital.")]
        public string sceneCamera = "";
        [Tooltip("The model a camera is drawn as in the Scene view (an asset's path); the toolkit's reflex camera while empty.")]
        public string sceneCameraModel = "";
        [Tooltip("The camera model's length on the screen, in handle sizes (a move handle's arrow is 1 long).")]
        public float sceneCameraSize = DefaultCameraSize;
        public const float DefaultCameraSize = 0.35f;
        [Tooltip("A Welcome page's buttons go two a row while each is at least this wide (points); one a row below.")]
        public float welcomeButtonMinWidth = DefaultButtonWidth;
        [Tooltip("The open scene's name over the Game view's shade (Not playing, Paused).")]
        public bool shadeShowsSceneName = true;

        static ToolkitSettings cached;
        static DateTime cachedAt;

        /// <summary>The project's settings, read again when the file changes (a pull, another editor).</summary>
        public static ToolkitSettings Current
        {
            get
            {
                var at = File.Exists(Path) ? File.GetLastWriteTimeUtc(Path) : DateTime.MinValue;
                if (cached != null && at == cachedAt) return cached;
                cachedAt = at;
                cached = new ToolkitSettings();
                try { if (File.Exists(Path)) JsonUtility.FromJsonOverwrite(File.ReadAllText(Path), cached); }
                catch (Exception) { cached = new ToolkitSettings(); }
                if (cached.welcomeButtonMinWidth <= 0f) cached.welcomeButtonMinWidth = DefaultButtonWidth;
                if (cached.sceneCameraSize <= 0f) cached.sceneCameraSize = DefaultCameraSize;
                return cached;
            }
        }

        public void Save()
        {
            File.WriteAllText(Path, JsonUtility.ToJson(this, true));
            cached = this; cachedAt = File.GetLastWriteTimeUtc(Path);
        }

        static readonly string[] Cameras = { "", "Default", "Scene", "Orbital" };
        static readonly GUIContent[] CameraNames = { new("Not set (Scene)"), new("Default (Unity's own)"), new("Scene"), new("Orbital") };

        [SettingsProvider]
        static SettingsProvider Provider() => new("Project/Forge Toolkit", SettingsScope.Project)
        {
            keywords = new[] { "Welcome", "buttons", "width", "Scene camera", "camera model", "Game view", "shade", "scene name", "Forge", "MCP", "port", "server" },
            guiHandler = _ =>
            {
                var s = Current;
                EditorGUI.BeginChangeCheck();
                EditorGUIUtility.labelWidth = 220f;
                GUILayout.Label("Welcome pages", EditorStyles.boldLabel);
                float width = EditorGUILayout.Slider(new GUIContent("Narrowest button (points)", "Every plugin's Welcome page puts its buttons two a row while each is at least this wide, one a row below. 100 by default."),
                    s.welcomeButtonMinWidth, 60f, 300f);
                GUILayout.Space(8f);
                GUILayout.Label("Game view", EditorStyles.boldLabel);
                bool sceneName = EditorGUILayout.Toggle(new GUIContent("Scene's name on the shade", "The open scene's name over the Game view's shade (Not playing, Paused)."), s.shadeShowsSceneName);
                GUILayout.Space(8f);
                GUILayout.Label("Scene camera", EditorStyles.boldLabel);
                int was = Mathf.Max(0, Array.FindIndex(Cameras, c => string.Equals(c, s.sceneCamera, StringComparison.OrdinalIgnoreCase)));
                int chosen = EditorGUILayout.Popup(new GUIContent("The project opens with", "Until each person picks their own in the Scene view's Cameras overlay"), was, CameraNames);
                var modelWas = string.IsNullOrEmpty(s.sceneCameraModel) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(s.sceneCameraModel);
                var model = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Cameras drawn as", "A model of the project, looking along +z, drawn for each camera in the Scene view and fitted to size. None: the toolkit's reflex camera."),
                    modelWas, typeof(GameObject), false);
                float modelSize = EditorGUILayout.Slider(new GUIContent("Camera model's size", "Its length on the screen, where a move handle's arrow is 1 long. 0.35 by default."), s.sceneCameraSize, 0.1f, 1.5f);
                if (EditorGUI.EndChangeCheck())
                {
                    s.sceneCameraSize = modelSize;
                    s.sceneCameraModel = model != null ? AssetDatabase.GetAssetPath(model) : "";
                    s.welcomeButtonMinWidth = Mathf.Round(width);
                    s.sceneCamera = Cameras[chosen];
                    s.shadeShowsSceneName = sceneName;
                    s.Save();
                    GameViewShade.Refresh();
                    SceneCameraView.Reload();
                    foreach (var w in Resources.FindObjectsOfTypeAll<WelcomeWindow>()) w.Repaint();
                }
                EditorGUILayout.LabelField($"Kept in {Path}, with the project.", EditorStyles.miniLabel);

                // Forge MCP (io.glitchr.mcp): this editor's connection; its own settings are in its window.
                GUILayout.Space(12f);
                GUILayout.Label("Forge MCP", EditorStyles.boldLabel);
                if (McpLink.Installed)
                {
                    bool serving = McpLink.Running;
                    bool serve = EditorGUILayout.Toggle(new GUIContent("This editor connected", "AI tools (Claude Code and the like) reach this editor through the MCP server. Disconnecting asks first; the shared server keeps running."), serving);
                    if (serve != serving) McpLink.Toggle();
                    EditorGUILayout.LabelField("Address", serving ? McpLink.Url : "-");
                    if (GUILayout.Button("Open Forge MCP", GUILayout.Width(160f))) McpLink.OpenWindow();
                }
                else
                {
                    EditorGUILayout.LabelField("Not in this project.", EditorStyles.miniLabel);
                    if (GUILayout.Button(McpLink.GetLabel, GUILayout.Width(160f))) McpLink.Get();
                }
            },
        };
    }
}
#endif
