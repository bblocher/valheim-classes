using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Finds loose Celestial Knight assets next to the plugin DLL.
    /// Thunderstore and r2modman both install the package as
    /// BepInEx/plugins/ValheimClasses/ with models/ and textures/ beside the DLL,
    /// but a manual install can leave the DLL directly in plugins/ or nest an extra folder.
    /// </summary>
    internal static class CelestialAssetPaths
    {
        internal static string Find(string relative)
        {
            List<string> tried = new List<string>();
            foreach (string root in Roots())
            {
                if (string.IsNullOrEmpty(root))
                {
                    continue;
                }

                string direct = Path.Combine(root, relative);
                tried.Add(direct);
                if (File.Exists(direct))
                {
                    return direct;
                }

                string nested = Path.Combine(root, "ValheimClasses", relative);
                tried.Add(nested);
                if (File.Exists(nested))
                {
                    return nested;
                }
            }

            return null;
        }

        internal static string DescribeSearch(string relative)
        {
            List<string> tried = new List<string>();
            foreach (string root in Roots())
            {
                if (string.IsNullOrEmpty(root))
                {
                    continue;
                }

                tried.Add(Path.Combine(root, relative));
                tried.Add(Path.Combine(root, "ValheimClasses", relative));
            }

            return string.Join("; ", tried.ToArray());
        }

        private static IEnumerable<string> Roots()
        {
            List<string> roots = new List<string>();
            Add(roots, DirOf(SafeLocation(typeof(CelestialAssetPaths).Assembly)));
            Add(roots, DirOf(SafeLocation(Assembly.GetExecutingAssembly())));

            try
            {
                Add(roots, Paths.PluginPath);
                if (!string.IsNullOrEmpty(Paths.PluginPath))
                {
                    Add(roots, Path.Combine(Paths.PluginPath, "ValheimClasses"));
                }
            }
            catch (Exception)
            {
            }

            return roots;
        }

        private static string SafeLocation(Assembly asm)
        {
            try
            {
                if (asm == null)
                {
                    return null;
                }

                if (!string.IsNullOrEmpty(asm.Location))
                {
                    return asm.Location;
                }

                // Some loaders leave Location empty and only fill CodeBase.
                string codeBase = asm.CodeBase;
                if (!string.IsNullOrEmpty(codeBase))
                {
                    Uri uri = new Uri(codeBase);
                    if (uri.IsFile)
                    {
                        return uri.LocalPath;
                    }
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static string DirOf(string file)
        {
            if (string.IsNullOrEmpty(file))
            {
                return null;
            }

            try
            {
                return Path.GetDirectoryName(file);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void Add(List<string> roots, string root)
        {
            if (string.IsNullOrEmpty(root))
            {
                return;
            }

            for (int i = 0; i < roots.Count; i++)
            {
                if (string.Equals(roots[i], root, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            roots.Add(root);
        }
    }
}
