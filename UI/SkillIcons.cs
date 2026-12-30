using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Painted skill medallions. Upgrades share a button, and they share its picture unless the upgrade has its own row.
    /// A class does not use the same picture for two different buttons.
    /// </summary>
    public static class SkillIcons
    {
        private const int Size = 32;
        private const float BrightSum = 280f / 255f;
        private const float GlowSum = 140f / 255f;
        private static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Sprite> statusSprites = new Dictionary<string, Sprite>();
        private static Dictionary<string, string> motifs;
        private static Texture2D padlock;
        private static MethodInfo loadImage;

        /// <summary>
        /// The picture for this skill. Every rank of the button uses the same file.
        /// </summary>
        /// <param name="skill">The skill row being shown.</param>
        public static Texture2D For(SkillDef skill)
        {
            if (skill == null || string.IsNullOrEmpty(skill.Button))
            {
                return Lock();
            }

            string motif = Motif(skill);
            if (motif == null)
            {
                return Lock();
            }

            return Cached(motif);
        }

        /// <summary>
        /// The medallion as a sprite for the status icon row.
        /// </summary>
        /// <param name="skill">The skill whose picture should show.</param>
        /// <returns>The painted icon, or null when that skill has no picture file.</returns>
        public static Sprite SpriteFor(SkillDef skill)
        {
            Texture2D texture = For(skill);
            if (texture == null)
            {
                return null;
            }

            string key = (skill.ClassId ?? string.Empty) + "|" + skill.Button + "|" + (skill.Name ?? string.Empty);
            Sprite sprite;
            if (sprites.TryGetValue(key, out sprite) && sprite != null)
            {
                return sprite;
            }

            sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            sprites[key] = sprite;
            return sprite;
        }

        // The Instruments skill has its own picture, which no ability uses.
        internal static Sprite InstrumentsSprite()
        {
            Texture2D texture = Cached("skill_instruments");
            return texture != null
                ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
                : null;
        }

        internal static Sprite OriginalDivinitySprite()
        {
            Texture2D texture = Cached("lantern");
            return texture != null
                ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
                : null;
        }

        /// <summary>
        /// The medallion cropped to a circle for the vanilla status row.
        /// A mark that is only a speck in the disc is drawn larger so it reads at HUD size.
        /// </summary>
        /// <param name="skill">The skill whose picture should show on the status row.</param>
        /// <returns>The circular icon, or null when that skill has no picture file.</returns>
        public static Sprite StatusSprite(SkillDef skill)
        {
            if (skill == null || string.IsNullOrEmpty(skill.Button))
            {
                return null;
            }

            string motif = Motif(skill);
            if (motif == null)
            {
                return null;
            }

            Sprite sprite;
            if (statusSprites.TryGetValue(motif, out sprite) && sprite != null)
            {
                return sprite;
            }

            Texture2D texture = Cached(motif);
            if (texture == null)
            {
                return null;
            }

            Texture2D round = Circle(texture);
            sprite = Sprite.Create(round, new Rect(0f, 0f, round.width, round.height), new Vector2(0.5f, 0.5f), 100f);
            statusSprites[motif] = sprite;
            return sprite;
        }

        /// <summary>
        /// The picture for one secondary skill.
        /// </summary>
        /// <param name="id">Secondary id, such as cook.</param>
        public static Texture2D Secondary(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return Lock();
            }

            return Cached("sec-" + id);
        }

        /// <summary>
        /// The picture for one attribute, loaded from icons/attr-&lt;id&gt;.png beside the plugin.
        /// </summary>
        /// <param name="id">Attribute id, such as con.</param>
        /// <returns>The attribute medallion, or a plain disc when the file is missing.</returns>
        public static Texture2D Attribute(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return Lock();
            }

            return Cached("attr-" + id);
        }

        /// <summary>
        /// The padlock shown on a skill the character has not reached.
        /// </summary>
        public static Texture2D Lock()
        {
            if (padlock != null)
            {
                return padlock;
            }

            padlock = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[Size * Size];
            Color iron = new Color(0.75f, 0.7f, 0.6f, 1f);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    bool body = x >= 8 && x <= 23 && y >= 4 && y <= 16;
                    bool shackle = y >= 14 && y <= 24 && (x == 10 || x == 11 || x == 20 || x == 21 || (y >= 22 && x >= 10 && x <= 21));
                    pixels[(y * Size) + x] = body || shackle ? iron : Color.clear;
                }
            }

            padlock.SetPixels(pixels);
            padlock.Apply();
            return padlock;
        }

        private static Texture2D Cached(string motif)
        {
            Texture2D found;
            if (cache.TryGetValue(motif, out found))
            {
                return found;
            }

            Texture2D texture = Load(motif);
            cache[motif] = texture;
            return texture;
        }

        /// <summary>
        /// The picture name for this skill. An upgrade row keyed by its own name wins. Otherwise the button's picture is used.
        /// </summary>
        /// <param name="skill">The skill row being shown.</param>
        /// <returns>The motif name, or null when this skill has no picture.</returns>
        private static string Motif(SkillDef skill)
        {
            if (skill == null)
            {
                return null;
            }

            EnsureMotifs();
            if (motifs == null)
            {
                return null;
            }

            string motif;
            if (!string.IsNullOrEmpty(skill.Name) && motifs.TryGetValue(skill.ClassId + "|" + skill.Name, out motif))
            {
                return motif;
            }

            if (!string.IsNullOrEmpty(skill.Button) && motifs.TryGetValue(skill.ClassId + "|" + skill.Button, out motif))
            {
                return motif;
            }

            return null;
        }

        private static void EnsureMotifs()
        {
            if (motifs != null)
            {
                return;
            }

            motifs = new Dictionary<string, string>();
            Assembly asm = typeof(SkillIcons).Assembly;
            Stream stream = asm.GetManifestResourceStream("ValheimClasses.Catalog.icon_map.txt");
            if (stream == null)
            {
                return;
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
                    if (parts.Length < 3)
                    {
                        continue;
                    }

                    motifs[parts[0] + "|" + parts[1]] = parts[2];
                }
            }
        }

        private static Texture2D Load(string motif)
        {
            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "icons", motif + ".png");
            if (!File.Exists(path))
            {
                return Disc();
            }

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!TryLoadImage(texture, File.ReadAllBytes(path)))
            {
                return Disc();
            }

            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            Brighten(texture);
            return texture;
        }

        private static void Brighten(Texture2D texture)
        {
            if (texture == null)
            {
                return;
            }

            Color[] pixels = texture.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color color = pixels[i];
                color.r = Mathf.Clamp01(Mathf.Pow(color.r, 0.55f) * 1.05f);
                color.g = Mathf.Clamp01(Mathf.Pow(color.g, 0.55f) * 1.05f);
                color.b = Mathf.Clamp01(Mathf.Pow(color.b, 0.55f) * 1.05f);
                pixels[i] = color;
            }

            texture.SetPixels(pixels);
            texture.Apply();
        }

        internal static bool TryLoadImage(Texture2D texture, byte[] bytes)
        {
            try
            {
                if (loadImage == null)
                {
                    Assembly.Load("UnityEngine.ImageConversionModule");
                    Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < assemblies.Length; i++)
                    {
                        Type type = assemblies[i].GetType("UnityEngine.ImageConversion");
                        if (type == null)
                        {
                            continue;
                        }

                        loadImage = type.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                        if (loadImage == null)
                        {
                            loadImage = type.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
                        }

                        break;
                    }
                }
            }
            catch (Exception)
            {
                return false;
            }

            if (loadImage == null)
            {
                return false;
            }

            object[] args = loadImage.GetParameters().Length == 3
                ? new object[] { texture, bytes, false }
                : new object[] { texture, bytes };
            object result = loadImage.Invoke(null, args);
            return !(result is bool) || (bool)result;
        }

        /// <summary>
        /// Drops the black corners and, when the painted mark is a small part of the disc, scales that mark up inside the rim.
        /// </summary>
        /// <param name="source">The painted medallion. This texture is left unchanged.</param>
        /// <returns>A circular texture for the status row.</returns>
        private static Texture2D Circle(Texture2D source)
        {
            int w = source.width;
            int h = source.height;
            Color[] src;
            try
            {
                src = source.GetPixels();
            }
            catch (Exception)
            {
                return source;
            }

            Color[] dst = new Color[src.Length];
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float maxR = Mathf.Min(w, h) * 0.5f;
            float inner = maxR * 0.78f;
            int minX = w;
            int minY = h;
            int maxX = 0;
            int maxY = 0;
            int bright = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w) + x;
                    Color color = src[i];
                    float dx = x - cx;
                    float dy = y - cy;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    if (dist <= inner && (color.r + color.g + color.b) > BrightSum)
                    {
                        bright++;
                        if (x < minX)
                        {
                            minX = x;
                        }

                        if (y < minY)
                        {
                            minY = y;
                        }

                        if (x > maxX)
                        {
                            maxX = x;
                        }

                        if (y > maxY)
                        {
                            maxY = y;
                        }
                    }

                    if (dist >= maxR)
                    {
                        color.a = 0f;
                    }
                    else if (dist > maxR * 0.96f)
                    {
                        color.a *= (maxR - dist) / (maxR * 0.04f);
                    }

                    dst[i] = color;
                }
            }

            float span = Mathf.Max(maxX - minX + 1, maxY - minY + 1);
            if (w >= 64 && bright > 30 && span < inner * 2f * 0.45f)
            {
                float scale = (inner * 2f * 0.70f) / Mathf.Max(1f, span);
                float keep = maxR * 0.90f;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float dx = x - cx;
                        float dy = y - cy;
                        if (Mathf.Sqrt((dx * dx) + (dy * dy)) > keep)
                        {
                            continue;
                        }

                        int sx = Mathf.RoundToInt(cx + (dx / scale));
                        int sy = Mathf.RoundToInt(cy + (dy / scale));
                        if (sx < 0 || sy < 0 || sx >= w || sy >= h)
                        {
                            continue;
                        }

                        Color sample = src[(sy * w) + sx];
                        if ((sample.r + sample.g + sample.b) > GlowSum)
                        {
                            dst[(y * w) + x] = sample;
                        }
                    }
                }
            }

            Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.SetPixels(dst);
            texture.Apply();
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }

        private static Texture2D Disc()
        {
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[Size * Size];
            Color bronze = new Color(0.62f, 0.46f, 0.24f, 1f);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int dx = x - 16;
                    int dy = y - 16;
                    int d = (dx * dx) + (dy * dy);
                    if (d <= 196 && d >= 121)
                    {
                        pixels[(y * Size) + x] = bronze;
                    }
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.filterMode = FilterMode.Bilinear;
            return texture;
        }
    }
}
