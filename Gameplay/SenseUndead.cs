using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric Sense Undead (level 18, button senseundead): for 30 s (scaling to 45 s with Divinity),
    /// shows nearby undead creatures within 80 m (scaling to 120 m with Divinity) as glowing spirit
    /// pins on both the minimap and world map, with no footprints. Removes all pins when it expires.
    /// </summary>
    internal static class SenseUndead
    {
        internal const string Status = "vc_sense_undead";
        internal const float BaseDuration = 30f;
        internal const float BaseRadius = 80f;

        private const float RefreshInterval = 0.4f;

        private static readonly List<Minimap.PinData> pins = new List<Minimap.PinData>();
        private static Minimap pinMap;
        private static float wait;
        private static Sprite dotSprite;

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Op == "clesense";
        }

        internal static float Duration(Player player)
        {
            return BaseDuration * DivinitySkill.ClericFactor(player);
        }

        internal static float Radius(Player player)
        {
            return BaseRadius * DivinitySkill.ClericFactor(player);
        }

        internal static void Cast(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float seconds = Duration(player);
            float radius = Radius(player);
            Statuses.FromSkill(player, Status, "gold", seconds, radius, skill, true, delegate (ClassStatus st)
            {
                st.Power = radius;
            });

            wait = RefreshInterval;
            EffectVisuals.Flash(player.GetCenterPoint(), "spirit", 4f);
        }

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || !Statuses.Has(player, Status))
            {
                ClearPins();
                return;
            }

            wait += Time.deltaTime;
            if (wait < RefreshInterval)
            {
                return;
            }

            wait = 0f;
            RefreshPins(player, Radius(player));
        }

        internal static void ClearPins()
        {
            if (pins.Count == 0)
            {
                pinMap = null;
                return;
            }

            Minimap map = pinMap != null ? pinMap : Minimap.instance;
            if (map != null)
            {
                for (int i = 0; i < pins.Count; i++)
                {
                    if (pins[i] != null)
                    {
                        map.RemovePin(pins[i]);
                    }
                }
            }

            pins.Clear();
            pinMap = null;
        }

        private static void RefreshPins(Player player, float radius)
        {
            ClearPins();
            Minimap map = Minimap.instance;
            if (map == null)
            {
                return;
            }

            pinMap = map;
            Sprite icon = GetDotSprite();
            List<Character> near = new List<Character>();
            Character.GetCharactersInRange(player.transform.position, radius, near);
            for (int i = 0; i < near.Count; i++)
            {
                Character creature = near[i];
                if (creature == null || creature.IsDead() || creature.IsPlayer())
                {
                    continue;
                }

                if (!SkillCast.IsUndead(creature) || creature.GetComponent<PetMark>() != null || PetService.Owner(creature) != null)
                {
                    continue;
                }

                Minimap.PinData pin = map.AddPin(
                    creature.transform.position,
                    Minimap.PinType.Ping,
                    string.Empty,
                    false,
                    false,
                    0L,
                    default(Splatform.PlatformUserID));
                if (pin != null)
                {
                    if (icon != null)
                    {
                        pin.m_icon = icon;
                    }

                    pin.m_animate = false;
                    pin.m_doubleSize = false;
                    pins.Add(pin);
                }
            }
        }

        private static Sprite GetDotSprite()
        {
            if (dotSprite != null)
            {
                return dotSprite;
            }

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float center = (size - 1) * 0.5f;
            float outer = size * 0.45f;
            float inner = size * 0.28f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float d = Mathf.Sqrt((dx * dx) + (dy * dy));
                    if (d > outer)
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                    else if (d > inner)
                    {
                        float edge = 1f - Mathf.Clamp01((d - inner) / (outer - inner));
                        tex.SetPixel(x, y, new Color(0.2f, 0.15f, 0.05f, edge * 0.9f));
                    }
                    else
                    {
                        tex.SetPixel(x, y, new Color(1f, 0.95f, 0.65f, 1f));
                    }
                }
            }

            tex.Apply();
            dotSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
            return dotSprite;
        }
    }
}
