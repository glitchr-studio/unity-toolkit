using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Forge.Toolkit
{
    /// <summary>
    /// A picture of the scene as a Scene view shows it, saved as a PNG or an SVG to put into slides, a poster or
    /// a web page: on no background at all unless asked, so that it sits on whatever is behind it there, and with
    /// what is see-through in the view see-through in the file. Tools > Forge Toolkit > Scene Picture; the small
    /// camera on a camera's line in the Hierarchy takes it from that camera (<see cref="HierarchyCameras"/>).
    ///
    /// The view is drawn again by a camera of its own, placed where the view's is (or where a camera of the scene
    /// is). What the editor draws over a view is not in it: names, handles, gizmos, the toolbars, Unity's grid.
    ///
    /// How much of each pixel the scene covers is not read from the picture's alpha, which shaders blend for the
    /// screen and not for this: the view is drawn twice, on black and on white, and the difference between the two
    /// is what showed through. A pixel that comes out the same on both is solid; one that comes out as the
    /// background each time is empty. That is right for every way of blending there is, the additive ones included.
    ///
    /// Edges are smoothed by drawing at twice the size and averaging, where that fits.
    ///
    /// A project with drawing of its own to set for the picture (a grid of its own to leave out, widths that are
    /// in pixels, a smoothing that reads contrast) does it in <see cref="Taking"/> and undoes it in <see cref="Taken"/>.
    /// </summary>
    public static class ScenePicture
    {
        const string TransparentPref = "ForgeToolkit.Picture.Transparent", ScalePref = "ForgeToolkit.Picture.Scale", FolderPref = "ForgeToolkit.Picture.Folder";
        const string Root = "Tools/Forge Toolkit/Scene Picture/";
        const string PngItem = Root + "Save as PNG...", SvgItem = Root + "Save as SVG...", TransparentItem = Root + "Transparent Background";
        const string OnceItem = Root + "As Large As The View", TwiceItem = Root + "Twice As Large", FourItem = Root + "Four Times As Large";

        // No more than this many pixels are drawn at once (each is drawn twice and read back): past it, no drawing at twice the size.
        const long MostDrawn = 72L * 1000 * 1000;

        /// <summary>One taking of a picture, as a project's own drawing is told of it.</summary>
        public sealed class Shot
        {
            /// <summary>The Scene view the picture is of.</summary>
            public SceneView View;
            /// <summary>The camera that draws the picture: hidden, a Scene view's camera to all that asks its kind.</summary>
            public Camera Camera;
            /// <summary>The view's own camera, which <see cref="Camera"/> stands for.</summary>
            public Camera Seen;
            /// <summary>The camera of the scene the picture is taken from; null when from where the view looks.</summary>
            public Camera Through;
            /// <summary>How many times higher than the view what is drawn is: what is sized in pixels grows by it.</summary>
            public float Scale;
            /// <summary>Drawn at twice the size and averaged: a smoothing of the screen's own is not wanted over it.</summary>
            public bool Averaged;
        }

        /// <summary>Before a picture is drawn, and after (always, drawn or not): a project's own settings for it, and their undoing.</summary>
        public static event Action<Shot> Taking, Taken;

        /// <summary>No background behind the scene (else the view's own).</summary>
        public static bool Transparent
        {
            get => EditorPrefs.GetBool(TransparentPref, true);
            set => EditorPrefs.SetBool(TransparentPref, value);
        }

        /// <summary>How many times larger than the view the picture is, each way: 1, 2 or 4.</summary>
        public static int Scale
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(ScalePref, 2), 1, 4);
            set => EditorPrefs.SetInt(ScalePref, value >= 4 ? 4 : value >= 2 ? 2 : 1);
        }

        /// <summary>The Scene view a picture is taken of when none is said: the one last used.</summary>
        public static SceneView View
        {
            get
            {
                if (SceneView.lastActiveSceneView != null) return SceneView.lastActiveSceneView;
                foreach (SceneView view in SceneView.sceneViews) if (view != null) return view;
                return null;
            }
        }

        [MenuItem(PngItem, false, 250)] static void SavePng() => SaveAs(View, "png");
        [MenuItem(PngItem, true)] static bool SavePngValidate() => View != null;
        [MenuItem(SvgItem, false, 251)] static void SaveSvg() => SaveAs(View, "svg");
        [MenuItem(SvgItem, true)] static bool SaveSvgValidate() => View != null;
        [MenuItem(TransparentItem, false, 270)] static void ToggleTransparent() => Transparent = !Transparent;
        [MenuItem(TransparentItem, true)] static bool ToggleTransparentValidate() { Menu.SetChecked(TransparentItem, Transparent); return true; }
        [MenuItem(OnceItem, false, 290)] static void Once() => Scale = 1;
        [MenuItem(OnceItem, true)] static bool OnceValidate() { Menu.SetChecked(OnceItem, Scale == 1); return true; }
        [MenuItem(TwiceItem, false, 291)] static void Twice() => Scale = 2;
        [MenuItem(TwiceItem, true)] static bool TwiceValidate() { Menu.SetChecked(TwiceItem, Scale == 2); return true; }
        [MenuItem(FourItem, false, 292)] static void Four() => Scale = 4;
        [MenuItem(FourItem, true)] static bool FourValidate() { Menu.SetChecked(FourItem, Scale == 4); return true; }

        /// <summary>
        /// Asks where, and saves a picture of that Scene view there, as the menu's settings have it: a PNG ("png")
        /// or an SVG ("svg"). The SVG holds the same picture, pixels and all, in a file that drawing and layout
        /// programs place and scale as they do any SVG; it is not the scene redrawn as lines and shapes.
        /// With <paramref name="through"/>, the picture is taken from that camera of the scene instead of where
        /// the view looks from: the view's in size and in what it shows, from the camera's place with its lens.
        /// </summary>
        public static void SaveAs(SceneView view, string extension, Camera through = null)
        {
            if (view == null) return;
            string folder = EditorPrefs.GetString(FolderPref, string.Empty);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string scene = EditorSceneManager.GetActiveScene().name;
            string name = through != null ? through.name : string.IsNullOrEmpty(scene) ? "Scene" : scene;
            string path = EditorUtility.SaveFilePanel("Save a picture of the scene", folder, name + " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss"), extension);
            if (string.IsNullOrEmpty(path)) return;
            EditorPrefs.SetString(FolderPref, Path.GetDirectoryName(path));
            if (!Save(view, path, Scale, Transparent, out int width, out int height, out string problem, through))
            {
                EditorUtility.DisplayDialog("Scene Picture", problem, "OK");
                return;
            }
            Debug.Log($"[Forge Toolkit] Picture saved, {width} x {height}{(Transparent ? ", no background" : "")}: {path}");
            EditorUtility.RevealInFinder(path);
        }

        /// <summary>Saves a picture of a Scene view: an SVG if the path ends in .svg, else a PNG. False, and why, if it could not be.</summary>
        public static bool Save(SceneView view, string path, int scale, bool transparent, out int width, out int height, out string problem, Camera through = null)
        {
            Color32[] pixels = Render(view, scale, transparent, out width, out height, out problem, through);
            if (pixels == null) return false;
            var picture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                picture.SetPixels32(pixels);
                byte[] png = picture.EncodeToPNG();
                if (path.EndsWith(".svg", System.StringComparison.OrdinalIgnoreCase)) File.WriteAllText(path, Svg(png, width, height));
                else File.WriteAllBytes(path, png);
            }
            catch (IOException e)
            {
                problem = e.Message;
                return false;
            }
            finally
            {
                Object.DestroyImmediate(picture);
            }
            return true;
        }

        /// <summary>An SVG of that size holding a PNG: one image, at one unit a pixel.</summary>
        public static string Svg(byte[] png, int width, int height)
        {
            string data = "data:image/png;base64," + System.Convert.ToBase64String(png);
            return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                   $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">\n" +
                   $"  <image width=\"{width}\" height=\"{height}\" href=\"{data}\" xlink:href=\"{data}\"/>\n" +
                   "</svg>\n";
        }

        /// <summary>
        /// The picture itself: what a Scene view shows, <paramref name="scale"/> times as large each way, rows
        /// from the bottom up. With <paramref name="transparent"/>, each pixel's alpha is how much of it the
        /// scene covers and its colour is the scene's alone. Null, and why, if it could not be drawn.
        /// </summary>
        public static Color32[] Render(SceneView view, int scale, bool transparent, out int width, out int height, out string problem, Camera through = null)
        {
            width = height = 0;
            problem = null;
            Camera seen = view != null ? view.camera : null;
            if (seen == null || seen.pixelWidth < 2 || seen.pixelHeight < 2)
            {
                problem = "There is no Scene view to take the picture of.";
                return null;
            }
            scale = Mathf.Max(1, scale);
            width = seen.pixelWidth * scale;
            height = seen.pixelHeight * scale;
            int most = Mathf.Min(SystemInfo.maxTextureSize, 16384);
            if (Mathf.Max(width, height) > most)
            {
                problem = $"A picture of {width} x {height} is more than this graphics card draws at once ({most} across). Choose a smaller size in Tools > Forge Toolkit > Scene Picture.";
                return null;
            }
            // Twice the size and averaged, where that fits.
            int fine = Mathf.Max(width, height) * 2 <= most && 4L * width * height <= MostDrawn ? 2 : 1;
            int drawnWidth = width * fine, drawnHeight = height * fine;

            var target = new RenderTexture(drawnWidth, drawnHeight, 24, RenderTextureFormat.ARGB32) { name = "Scene picture", antiAliasing = 1, hideFlags = HideFlags.HideAndDontSave };
            var holder = new GameObject("Scene picture camera") { hideFlags = HideFlags.HideAndDontSave };
            Camera camera = holder.AddComponent<Camera>();
            camera.CopyFrom(seen); // where the view's camera is, seeing what it sees
            camera.enabled = false;
            // A Scene view's camera to everything that asks: what is drawn for the Scene view is drawn for it.
            camera.cameraType = CameraType.SceneView;
            camera.targetTexture = target;
            camera.rect = new Rect(0f, 0f, 1f, 1f);
            camera.aspect = (float)width / height;
            if (through != null)
            {
                // From a camera of the scene: its place and its lens, the view's size and way of drawing.
                holder.transform.SetPositionAndRotation(through.transform.position, through.transform.rotation);
                camera.orthographic = through.orthographic;
                camera.orthographicSize = through.orthographicSize;
                camera.fieldOfView = through.fieldOfView;
                camera.nearClipPlane = through.nearClipPlane;
                camera.farClipPlane = through.farClipPlane;
            }

            Color ground = Color.clear;
            // Added last, so called last: after anything that gives every Scene view camera its background.
            Action<ScriptableRenderContext, Camera> before = (context, drawing) =>
            {
                if (drawing != camera || !transparent) return;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = ground;
            };
            var shot = new Shot { View = view, Camera = camera, Seen = seen, Through = through, Scale = (float)drawnHeight / seen.pixelHeight, Averaged = fine > 1 };
            try
            {
                Taking?.Invoke(shot);
                RenderPipelineManager.beginCameraRendering += before;

                Color32[] onBlack, onWhite = null;
                ground = new Color(0f, 0f, 0f, 0f);
                camera.Render();
                onBlack = Read(target);
                if (transparent)
                {
                    ground = new Color(1f, 1f, 1f, 0f);
                    camera.Render();
                    onWhite = Read(target);
                }
                return Matte(onBlack, onWhite, drawnWidth, drawnHeight, fine, QualitySettings.activeColorSpace == ColorSpace.Linear);
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= before;
                try { Taken?.Invoke(shot); }
                finally
                {
                    camera.targetTexture = null;
                    Object.DestroyImmediate(holder);
                    target.Release();
                    Object.DestroyImmediate(target);
                    // The keywords and globals the picture's camera left are every view's: have them stated again.
                    SceneView.RepaintAll();
                }
            }
        }

        static Color32[] Read(RenderTexture target)
        {
            RenderTexture was = RenderTexture.active;
            var read = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return read.GetPixels32();
            }
            finally
            {
                RenderTexture.active = was;
                Object.DestroyImmediate(read);
            }
        }

        /// <summary>
        /// One picture from the same view drawn on black and on white (<paramref name="width"/> by
        /// <paramref name="height"/> each), made <paramref name="fine"/> times smaller each way by
        /// averaging. What differs between the two is background showing through: alpha is what
        /// does not, and the colour is the one on black with the black taken out. Without
        /// <paramref name="onWhite"/> the picture is solid: the first one, made smaller.
        /// <paramref name="linear"/>: the colours were blended as light (a linear-colour project),
        /// so that is how they are taken apart and averaged.
        /// </summary>
        public static Color32[] Matte(Color32[] onBlack, Color32[] onWhite, int width, int height, int fine, bool linear)
        {
            fine = Mathf.Max(1, fine);
            int w = width / fine, h = height / fine;
            var light = new float[256];
            for (int i = 0; i < 256; i++) light[i] = linear ? Mathf.GammaToLinearSpace(i / 255f) : i / 255f;
            const int Steps = 4096;
            var stored = new byte[Steps + 1];
            for (int i = 0; i <= Steps; i++)
            {
                float value = (float)i / Steps;
                stored[i] = (byte)Mathf.RoundToInt(255f * (linear ? Mathf.LinearToGammaSpace(value) : value));
            }
            var result = new Color32[w * h];
            float each = 1f / (fine * fine);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Summed as they are on black: colour times cover. Divided by the cover at the end.
                    float r = 0f, g = 0f, b = 0f, cover = 0f;
                    for (int sy = 0; sy < fine; sy++)
                    {
                        int row = (y * fine + sy) * width + x * fine;
                        for (int sx = 0; sx < fine; sx++)
                        {
                            Color32 dark = onBlack[row + sx];
                            float dr = light[dark.r], dg = light[dark.g], db = light[dark.b];
                            float covered = 1f;
                            if (onWhite != null)
                            {
                                Color32 pale = onWhite[row + sx];
                                covered = 1f - Mathf.Clamp01((light[pale.r] - dr + light[pale.g] - dg + light[pale.b] - db) / 3f);
                            }
                            r += dr;
                            g += dg;
                            b += db;
                            cover += covered;
                        }
                    }
                    byte alpha = (byte)Mathf.RoundToInt(255f * cover * each);
                    if (alpha == 0) continue; // nothing there: left clear
                    result[y * w + x] = new Color32(
                        stored[(int)(Mathf.Clamp01(r / cover) * Steps + 0.5f)],
                        stored[(int)(Mathf.Clamp01(g / cover) * Steps + 0.5f)],
                        stored[(int)(Mathf.Clamp01(b / cover) * Steps + 0.5f)],
                        alpha);
                }
            return result;
        }
    }
}
