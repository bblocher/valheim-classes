using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Logging;
using ValheimClasses.Catalog;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Startup check for the standing rule that ability icons are unique within each class.
    /// Two abilities count as sharing an icon when they use the same file, when their files hold the same bytes,
    /// or when both files are missing and both fall back to the plain disc. Cross-class sharing is allowed and is not reported.
    /// testing/check_icons.py runs the same check outside the game and also compares decoded pixels.
    /// </summary>
    internal static class IconCheck
    {
        /// <summary>
        /// Logs a warning for every pair of abilities in the same class that show the same icon.
        /// </summary>
        /// <param name="log">The plugin log that receives the warnings.</param>
        internal static void WarnDuplicates(ManualLogSource log)
        {
            if (log == null)
            {
                return;
            }

            try
            {
                Dictionary<string, string> motifs = ReadMotifs();
                string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                Dictionary<string, Dictionary<string, string>> classes = new Dictionary<string, Dictionary<string, string>>();
                foreach (SkillDef skill in SkillCatalog.All)
                {
                    if (skill == null || string.IsNullOrEmpty(skill.ClassId) || string.IsNullOrEmpty(skill.Button))
                    {
                        continue;
                    }

                    string motif;
                    if (string.IsNullOrEmpty(skill.Name) || !motifs.TryGetValue(skill.ClassId + "|" + skill.Name, out motif))
                    {
                        if (!motifs.TryGetValue(skill.ClassId + "|" + skill.Button, out motif))
                        {
                            motif = null;
                        }
                    }

                    Dictionary<string, string> entries;
                    if (!classes.TryGetValue(skill.ClassId, out entries))
                    {
                        entries = new Dictionary<string, string>();
                        classes[skill.ClassId] = entries;
                    }

                    string key = skill.Button + "|" + (motif ?? string.Empty);
                    if (!entries.ContainsKey(key))
                    {
                        entries[key] = (skill.Name ?? skill.Button) + " [" + skill.Button + " -> " + (motif ?? "none") + "]";
                    }
                }

                Dictionary<string, string> hashes = new Dictionary<string, string>();
                foreach (KeyValuePair<string, Dictionary<string, string>> cls in classes)
                {
                    Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>();
                    foreach (KeyValuePair<string, string> entry in cls.Value)
                    {
                        string motif = entry.Key.Substring(entry.Key.IndexOf('|') + 1);
                        string icon = IconKey(folder, motif, hashes);
                        List<string> list;
                        if (!groups.TryGetValue(icon, out list))
                        {
                            list = new List<string>();
                            groups[icon] = list;
                        }

                        list.Add(entry.Value);
                    }

                    foreach (KeyValuePair<string, List<string>> group in groups)
                    {
                        if (group.Value.Count > 1)
                        {
                            log.LogWarning("Valheim Classes icon check: " + cls.Key + " uses the same icon for " + string.Join("; ", group.Value.ToArray()) + ". Icons must be unique within each class.");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Valheim Classes icon check could not run: " + ex.Message);
            }
        }

        private static string IconKey(string folder, string motif, Dictionary<string, string> hashes)
        {
            if (string.IsNullOrEmpty(motif))
            {
                return "none";
            }

            string found;
            if (hashes.TryGetValue(motif, out found))
            {
                return found;
            }

            string path = Path.Combine(folder ?? string.Empty, "icons", motif + ".png");
            if (!File.Exists(path))
            {
                found = "missing";
            }
            else
            {
                using (MD5 md5 = MD5.Create())
                {
                    found = Convert.ToBase64String(md5.ComputeHash(File.ReadAllBytes(path)));
                }
            }

            hashes[motif] = found;
            return found;
        }

        private static Dictionary<string, string> ReadMotifs()
        {
            Dictionary<string, string> motifs = new Dictionary<string, string>();
            Stream stream = typeof(IconCheck).Assembly.GetManifestResourceStream("ValheimClasses.Catalog.icon_map.txt");
            if (stream == null)
            {
                return motifs;
            }

            using (stream)
            using (StreamReader reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#')
                    {
                        continue;
                    }

                    string[] parts = line.Split('|');
                    if (parts.Length >= 3)
                    {
                        motifs[parts[0] + "|" + parts[1]] = parts[2];
                    }
                }
            }

            return motifs;
        }
    }
}
