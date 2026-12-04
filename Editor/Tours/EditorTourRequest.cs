using System;
using System.IO;
using UnityEngine;

namespace Forge.Toolkit
{
    /// <summary>
    /// A tour asked for from outside the editor (Forge Hub's Learn page, a script): the file
    /// <c>UserSettings/ForgeTour.json</c> of the project, <c>{ "tour": "the tour's id" }</c>. The editor reads it when
    /// it loads and when it gets the focus back, starts that tour and deletes the file, so a request is answered once.
    /// </summary>
    public static class EditorTourRequest
    {
        public const string File = "UserSettings/ForgeTour.json";

        [Serializable] class Asked { public string tour; }

        public static string PathIn(string project) => Path.Combine(project, File);

        /// <summary>
        /// The id asked for in that project, its file deleted; null when nothing is asked. A file that cannot be
        /// read, or that names no tour, is deleted too and gives "" (asked, for nothing known).
        /// </summary>
        public static string Take(string project)
        {
            string path = PathIn(project);
            if (!System.IO.File.Exists(path)) return null;
            string id = "";
            try
            {
                var asked = JsonUtility.FromJson<Asked>(System.IO.File.ReadAllText(path));
                id = asked?.tour?.Trim() ?? "";
            }
            catch (Exception) { id = ""; }
            try { System.IO.File.Delete(path); } catch (Exception) { /* read again at the next focus */ }
            return id;
        }

        /// <summary>Asks that project's editor for a tour (what Forge Hub writes).</summary>
        public static void Ask(string project, string id)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathIn(project)));
            System.IO.File.WriteAllText(PathIn(project), JsonUtility.ToJson(new Asked { tour = id }));
        }
    }
}
