using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The quick blue passage used by Spire Portal, Grounding Recall, and the Spire Astrolabe. It shortens the fade and
    /// the fixed holds of a game teleport, still waits for the destination to load, and turns the orange loading swirl blue.
    /// Ordinary portals are left exactly as the game has them.
    /// </summary>
    internal static class ArcaneTravel
    {
        private const float FadeSeconds = 0.3f;
        // A joined client gets the destination's objects from the server, so it allows a little longer for them.
        private const float HostSettle = 0.2f;
        private const float ClientSettle = 1f;

        private static readonly List<Component> anchors = new List<Component>();
        private static readonly List<Action> restores = new List<Action>();
        private static Player traveller;
        private static bool travelling;
        private static bool blue;
        private static bool painted;
        private static float movedAt = -1f;

        /// <summary>
        /// Remembers a spire or grounding stone that is loaded, so arrivals can wait for the one they are headed to.
        /// </summary>
        /// <param name="anchor">The loaded structure.</param>
        internal static void AddAnchor(Component anchor)
        {
            if (!anchors.Contains(anchor))
            {
                anchors.Add(anchor);
            }
        }

        /// <summary>
        /// Forgets a structure that has unloaded.
        /// </summary>
        /// <param name="anchor">The structure.</param>
        internal static void RemoveAnchor(Component anchor)
        {
            anchors.Remove(anchor);
        }

        /// <summary>
        /// Teleports the local wizard's machine player with the quick blue passage.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="target">Where the player arrives.</param>
        /// <param name="rotation">The facing on arrival.</param>
        /// <returns>True when the game started the teleport.</returns>
        internal static bool Go(Player player, Vector3 target, Quaternion rotation)
        {
            if (player == null || player != Player.m_localPlayer || !player.TeleportTo(target, rotation, true))
            {
                return false;
            }

            traveller = player;
            travelling = true;
            blue = true;
            movedAt = -1f;
            return true;
        }

        private static Component AnchorNear(Vector3 point)
        {
            for (int i = anchors.Count - 1; i >= 0; i--)
            {
                Component anchor = anchors[i];
                if (anchor == null)
                {
                    anchors.RemoveAt(i);
                }
                else if (Utils.DistanceXZ(anchor.transform.position, point) < 6f)
                {
                    return anchor;
                }
            }

            return null;
        }

        [HarmonyPatch(typeof(Player), "UpdateTeleport")]
        private static class Hurry
        {
            private static void Prefix(Player __instance, bool ___m_teleporting, ref float ___m_teleportTimer, ref Vector3 ___m_teleportTargetPos)
            {
                if (!travelling || __instance != traveller)
                {
                    return;
                }

                if (!___m_teleporting || __instance.IsDead())
                {
                    travelling = false;
                    return;
                }

                // The game moves the player once its timer passes 2 seconds. Do it as soon as the screen is dark.
                if (movedAt < 0f)
                {
                    bool dark = Hud.instance != null && Hud.instance.m_loadingScreen != null && Hud.instance.m_loadingScreen.alpha >= 0.99f;
                    if (dark || ___m_teleportTimer >= 1.2f)
                    {
                        ___m_teleportTimer = Mathf.Max(___m_teleportTimer, 2f);
                        movedAt = Time.time;
                    }

                    return;
                }

                Component anchor = AnchorNear(___m_teleportTargetPos);
                if (anchor == null)
                {
                    // Nothing to confirm the destination with, so the game keeps its own safe timing.
                    return;
                }

                if (anchor is SpireGround)
                {
                    Vector3 foot = anchor.transform.position;
                    float ground;
                    if (Heightmap.GetHeight(foot, out ground))
                    {
                        ___m_teleportTargetPos.y = Mathf.Max(ground, foot.y) + 0.45f;
                    }
                }

                float settle = ZNet.instance != null && ZNet.instance.IsServer() ? HostSettle : ClientSettle;
                float floor;
                if (___m_teleportTimer <= 8f && Time.time - movedAt >= settle
                    && ZNetScene.instance.IsAreaReady(___m_teleportTargetPos)
                    && ZoneSystem.instance.FindFloor(___m_teleportTargetPos, out floor))
                {
                    // Past the game's 8 second minimum. Its own area and floor checks still run this same frame.
                    ___m_teleportTimer = 8.01f;
                }
            }
        }

        [HarmonyPatch(typeof(Hud), "UpdateBlackScreen")]
        private static class Screen
        {
            private static void Postfix(Hud __instance, Player player, float dt)
            {
                if (!blue || __instance.m_loadingScreen == null)
                {
                    return;
                }

                CanvasGroup screen = __instance.m_loadingScreen;
                bool gone = player == null || player != traveller || player.IsDead();
                if (!gone && player.IsTeleporting())
                {
                    screen.alpha = Mathf.MoveTowards(screen.alpha, 1f, dt / FadeSeconds);
                    Paint(__instance.m_teleportingProgress);
                    return;
                }

                if (!gone && screen.alpha > 0f)
                {
                    screen.alpha = Mathf.MoveTowards(screen.alpha, 0f, dt / FadeSeconds);
                    if (screen.alpha > 0f)
                    {
                        return;
                    }

                    screen.gameObject.SetActive(false);
                }

                Restore();
            }
        }

        // Warm colors turn to arcane blue. Greys, whites, and blacks stay as they are.
        private static Color Arcane(Color color)
        {
            float hue;
            float saturation;
            float value;
            Color.RGBToHSV(color, out hue, out saturation, out value);
            if (saturation < 0.12f || (hue > 0.2f && hue < 0.9f))
            {
                return color;
            }

            Color turned = Color.HSVToRGB(0.585f, saturation * 0.92f, value, true);
            turned.a = color.a;
            return turned;
        }

        // Runs every frame the screen is up, so colors an animation writes back are turned again.
        private static void Paint(GameObject swirl)
        {
            if (swirl == null)
            {
                return;
            }

            try
            {
                if (!painted)
                {
                    painted = true;
                    PaintPictures(swirl);
                }

                foreach (Graphic graphic in swirl.GetComponentsInChildren<Graphic>(true))
                {
                    Color now = graphic.color;
                    Color turned = Arcane(now);
                    if (turned != now)
                    {
                        Graphic target = graphic;
                        restores.Add(() => { if (target != null) { target.color = now; } });
                        graphic.color = turned;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not recolor the loading swirl: " + ex.Message);
            }
        }

        private static void PaintPictures(GameObject swirl)
        {
            foreach (Image image in swirl.GetComponentsInChildren<Image>(true))
            {
                Sprite before = image.overrideSprite;
                Sprite original = image.sprite;
                if (original == null || before == null)
                {
                    continue;
                }

                try
                {
                    Rect area = before.textureRect;
                    Texture2D copy = Recolor(before.texture, area);
                    Vector2 pivot = new Vector2(before.pivot.x / before.rect.width, before.pivot.y / before.rect.height);
                    Sprite turned = Sprite.Create(copy, new Rect(0f, 0f, copy.width, copy.height), pivot, before.pixelsPerUnit, 0, SpriteMeshType.FullRect, before.border);
                    Image target = image;
                    image.overrideSprite = turned;
                    restores.Add(() =>
                    {
                        if (target != null)
                        {
                            target.overrideSprite = null;
                        }

                        UnityEngine.Object.Destroy(turned);
                        UnityEngine.Object.Destroy(copy);
                    });
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not recolor a loading picture: " + ex.Message);
                }
            }

            foreach (RawImage raw in swirl.GetComponentsInChildren<RawImage>(true))
            {
                Texture before = raw.texture;
                if (before == null)
                {
                    continue;
                }

                Texture2D copy = Recolor(before, new Rect(0f, 0f, before.width, before.height));
                RawImage target = raw;
                raw.texture = copy;
                restores.Add(() =>
                {
                    if (target != null)
                    {
                        target.texture = before;
                    }

                    UnityEngine.Object.Destroy(copy);
                });
            }

            foreach (Graphic graphic in swirl.GetComponentsInChildren<Graphic>(true))
            {
                Material shared = graphic.material;
                if (shared == null || shared == graphic.defaultMaterial)
                {
                    continue;
                }

                Graphic target = graphic;
                Material copy = Turned(shared);
                graphic.material = copy;
                restores.Add(() =>
                {
                    if (target != null)
                    {
                        target.material = shared;
                    }

                    UnityEngine.Object.Destroy(copy);
                });
            }

            foreach (Renderer renderer in swirl.GetComponentsInChildren<Renderer>(true))
            {
                Material shared = renderer.sharedMaterial;
                if (shared == null)
                {
                    continue;
                }

                Renderer target = renderer;
                Material copy = Turned(shared);
                Texture picture = shared.HasProperty("_MainTex") ? shared.mainTexture : null;
                Texture2D recolored = picture != null ? Recolor(picture, new Rect(0f, 0f, picture.width, picture.height)) : null;
                if (recolored != null)
                {
                    copy.mainTexture = recolored;
                }

                renderer.sharedMaterial = copy;
                restores.Add(() =>
                {
                    if (target != null)
                    {
                        target.sharedMaterial = shared;
                    }

                    UnityEngine.Object.Destroy(copy);
                    if (recolored != null)
                    {
                        UnityEngine.Object.Destroy(recolored);
                    }
                });
            }

            foreach (ParticleSystem system in swirl.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem target = system;
                ParticleSystem.MainModule main = system.main;
                ParticleSystem.MinMaxGradient before = main.startColor;
                Color color = before.color;
                if (Arcane(color) == color)
                {
                    continue;
                }

                main.startColor = Arcane(color);
                restores.Add(() =>
                {
                    if (target != null)
                    {
                        ParticleSystem.MainModule back = target.main;
                        back.startColor = before;
                    }
                });
            }
        }

        private static Material Turned(Material source)
        {
            Material copy = new Material(source);
            string[] names = { "_Color", "_TintColor", "_EmissionColor" };
            for (int i = 0; i < names.Length; i++)
            {
                if (copy.HasProperty(names[i]))
                {
                    copy.SetColor(names[i], Arcane(copy.GetColor(names[i])));
                }
            }

            return copy;
        }

        // Game textures cannot be read directly, so the wanted area is drawn to a buffer and read back.
        private static Texture2D Recolor(Texture source, Rect area)
        {
            RenderTexture buffer = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(source, buffer);
            RenderTexture.active = buffer;
            Texture2D copy = new Texture2D((int)area.width, (int)area.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(area, 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(buffer);
            Color[] pixels = copy.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Arcane(pixels[i]);
            }

            copy.SetPixels(pixels);
            copy.wrapMode = source.wrapMode;
            copy.Apply();
            return copy;
        }

        private static void Restore()
        {
            // Newest first, so the first value saved for anything is the one left in place.
            for (int i = restores.Count - 1; i >= 0; i--)
            {
                restores[i]();
            }

            restores.Clear();
            painted = false;
            blue = false;
            travelling = false;
            traveller = null;
        }
    }
}
