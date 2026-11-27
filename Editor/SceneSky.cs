#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The scene's sky, changed in one move: a sky material or a picture dropped on the Sky strip in the Cameras overlay, or on
    /// the Scene view's empty background, becomes the sky at once. A picture has no sky material of its own, so one
    /// is made beside it (a 360 degree picture: Skybox/Panoramic; a cube map: Skybox/Cubemap) and used again the next
    /// time. The strip shows the sky in use; a click on it opens Unity's picker, and the sky follows what is pointed
    /// at there, so skies can be tried one after the other.
    /// </summary>
    public static class SceneSky
    {
        /// <summary>The sky the open scene has (null: none).</summary>
        public static Material Current => RenderSettings.skybox;

        /// <summary>Whether a material draws a sky (its shader is one of Unity's Skybox shaders, or says it is a background).</summary>
        public static bool IsSky(Material material) =>
            material != null && material.shader != null
            && (material.shader.name.StartsWith("Skybox/") || material.GetTag("PreviewType", false, "") == "Skybox");

        /// <summary>Whether a dragged object can be made the sky: a sky material, a cube map, or a picture that is not a sprite.</summary>
        public static bool Accepts(Object dragged)
        {
            if (dragged is Material m) return IsSky(m);
            if (dragged is Cubemap) return true;
            if (dragged is Texture2D t)
            {
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
                return importer == null || importer.textureType != TextureImporterType.Sprite;
            }
            return false;
        }

        /// <summary>Where a picture's sky material is kept: beside the picture, or in Assets/Skies when the picture is not in Assets.</summary>
        public static string MaterialPath(string texturePath, string textureName)
        {
            string folder = !string.IsNullOrEmpty(texturePath) && texturePath.StartsWith("Assets/")
                ? Path.GetDirectoryName(texturePath).Replace('\\', '/') : "Assets/Skies";
            return folder + "/" + textureName + " Sky.mat";
        }

        /// <summary>The sky material of a picture: the one made for it before, else a new one beside it.</summary>
        public static Material For(Texture texture)
        {
            if (texture == null) return null;
            string path = MaterialPath(AssetDatabase.GetAssetPath(texture), texture.name);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool cube = texture is Cubemap;
            var shader = Shader.Find(cube ? "Skybox/Cubemap" : "Skybox/Panoramic");
            if (shader == null) return null;
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader) material.shader = shader;
            material.SetTexture(cube ? "_Tex" : "_MainTex", texture);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Makes a dragged object the sky (see <see cref="Accepts"/>); false when it cannot be one.</summary>
        public static bool Use(Object dragged)
        {
            if (!Accepts(dragged)) return false;
            var material = dragged as Material ?? For(dragged as Texture);
            if (material == null) return false;
            Set(material);
            return true;
        }

        /// <summary>Sets the open scene's sky (null: none), with undo, and shows it in the Scene views that have a horizon.</summary>
        public static void Set(Material material)
        {
            if (RenderSettings.skybox == material) return;
            var settings = Settings();
            if (settings != null) Undo.RecordObject(settings, "Sky");
            RenderSettings.skybox = material;
            DynamicGI.UpdateEnvironment();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.IsValid() && !Application.isPlaying) EditorSceneManager.MarkSceneDirty(scene);
            foreach (SceneView view in SceneView.sceneViews)
            {
                if (material != null && !view.orthographic && view.sceneViewState != null) view.sceneViewState.showSkybox = true;
                view.Repaint();
            }
        }

        // The scene's render settings as an object, for undo (Unity keeps the way to it to itself).
        static Object Settings()
        {
            try
            {
                var method = typeof(RenderSettings).GetMethod("GetRenderSettings", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                return method?.Invoke(null, null) as Object;
            }
            catch (System.Exception) { return null; }
        }

        /// <summary>The picture that stands for a sky in the strip: its panorama, else Unity's preview of the material.</summary>
        public static Texture Preview(Material material)
        {
            if (material == null) return null;
            if (material.HasProperty("_MainTex") && material.GetTexture("_MainTex") is Texture2D panorama) return panorama;
            return AssetPreview.GetAssetPreview(material);
        }

        // ---- Dropped on the Scene view's empty background ---------------------------------------------------------

        static double lookedAt;
        static bool overNothing;

        static Object Dragged()
        {
            var all = DragAndDrop.objectReferences;
            return all != null && all.Length == 1 && Accepts(all[0]) ? all[0] : null;
        }

        /// <summary>
        /// A picture or a cube map dragged over a Scene view: over nothing (no object under the pointer) it is taken as
        /// the sky; over an object it is left to Unity (which makes it the object's material). Sky materials are left
        /// to Unity too, which already takes them. True when the event was taken.
        /// </summary>
        public static bool Drag(SceneView view, Event e, System.Func<SceneView, Vector2, GameObject> pick)
        {
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return false;
            if (view == null || view.in2DMode) return false;
            var dragged = Dragged();
            if (dragged == null || dragged is Material) return false;
            // (Looking under the pointer draws the scene once: a few times a second while the drag moves, and at the drop.)
            if (e.type == EventType.DragPerform || EditorApplication.timeSinceStartup - lookedAt > 0.1)
            {
                lookedAt = EditorApplication.timeSinceStartup;
                overNothing = pick(view, e.mousePosition) == null;
            }
            if (!overNothing) return false;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Use(dragged);
            }
            e.Use();
            return true;
        }
    }
}
#endif
