using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Loads the class paintings that sit beside the skill list.
    /// </summary>
    public static class PortraitLoader
    {
        private static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        /// <summary>
        /// Loads the male painting for this class.
        /// </summary>
        /// <param name="id">Class id, such as beastlord.</param>
        public static Texture2D Load(string id)
        {
            return Load(id, false);
        }

        /// <summary>
        /// Loads portraits/{id}.jpg or portraits/{id}-f.jpg. A missing file falls back to the other sex.
        /// </summary>
        /// <param name="id">Class id, such as beastlord.</param>
        /// <param name="female">True when the player body is the female model.</param>
        public static Texture2D Load(string id, bool female)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            string key = female ? id + "-f" : id;
            Texture2D cached;
            if (cache.TryGetValue(key, out cached))
            {
                return cached;
            }

            Texture2D texture = ReadFile(key);
            if (texture == null)
            {
                texture = ReadFile(female ? id : id + "-f");
            }

            cache[key] = texture;
            return texture;
        }

        private static Texture2D ReadFile(string fileId)
        {
            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "portraits", fileId + ".jpg");
            if (!File.Exists(path))
            {
                return null;
            }

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!TryLoadImage(texture, File.ReadAllBytes(path)))
            {
                return null;
            }

            return texture;
        }

        /// <summary>
        /// Calls Unity's image loader without a compile reference. That module pulls a newer netstandard than this project.
        /// </summary>
        private static bool TryLoadImage(Texture2D texture, byte[] bytes)
        {
            try
            {
                Assembly.Load("UnityEngine.ImageConversionModule");
            }
            catch (Exception)
            {
                return false;
            }

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType("UnityEngine.ImageConversion");
                if (type == null)
                {
                    continue;
                }

                MethodInfo two = type.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                if (two != null)
                {
                    object result = two.Invoke(null, new object[] { texture, bytes });
                    return !(result is bool) || (bool)result;
                }

                MethodInfo three = type.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
                if (three != null)
                {
                    object result = three.Invoke(null, new object[] { texture, bytes, false });
                    return !(result is bool) || (bool)result;
                }
            }

            return false;
        }
    }
}
