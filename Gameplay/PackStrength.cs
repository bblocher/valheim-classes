using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The druid's Pack Stride aura. Nearby players and pets move faster while a wolf-form druid is close.
    /// Nature's Avatar includes the wolf, so it gives the same speed bonus.
    /// The druid does not receive their own aura.
    /// </summary>
    public static class PackStrength
    {
        public const string Status = "vc_stride";
        private const string FormKey = "vc_form";
        private const float Radius = 12f;
        private static float next;

        private struct Bonus
        {
            public float Speed;

            public bool Any
            {
                get { return Speed > 0f; }
            }
        }

        /// <summary>
        /// Shares the local druid's form and refreshes the bonus on the local player and on pets this machine owns.
        /// </summary>
        public static void Tick()
        {
            if (Time.time < next || GameRefs.Players == null)
            {
                return;
            }

            next = Time.time + 0.5f;
            Publish();
            Player local = Player.m_localPlayer;
            if (local != null && !local.IsDead())
            {
                Apply(local, Around(local.transform.position, local));
            }

            Character[] all = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < all.Length; i++)
            {
                Character creature = all[i];
                if (creature == null || creature is Player || creature.IsDead() || CrowSwarm.IsCrow(creature))
                {
                    continue;
                }

                if (creature.GetComponent<PetMark>() == null && !creature.IsTamed())
                {
                    continue;
                }

                ZNetView view = creature.GetComponent<ZNetView>();
                if (view == null || !view.IsValid() || !view.IsOwner())
                {
                    continue;
                }

                Apply(creature, Around(creature.transform.position, null));
            }
        }

        // Other machines cannot see a player's class statuses, so the form travels on the player's network record.
        private static void Publish()
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
                return;
            }

            ZNetView view = local.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            ClassStatus shape = Statuses.Find(local, "vc_shape");
            string form = shape == null ? string.Empty : shape.DotElement ?? string.Empty;
            if (view.GetZDO().GetString(FormKey, string.Empty) != form)
            {
                view.GetZDO().Set(FormKey, form);
            }
        }

        private static string FormOf(Player druid)
        {
            if (druid == Player.m_localPlayer)
            {
                ClassStatus shape = Statuses.Find(druid, "vc_shape");
                return shape == null ? string.Empty : shape.DotElement;
            }

            ZNetView view = druid.GetComponent<ZNetView>();
            return view != null && view.IsValid() ? view.GetZDO().GetString(FormKey, string.Empty) : string.Empty;
        }

        private static Bonus Around(Vector3 point, Player listener)
        {
            Bonus best = new Bonus();
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player druid = GameRefs.Players[i];
                if (druid == null || druid == listener || druid.IsDead() || GameRefs.IsDummy(druid))
                {
                    continue;
                }

                if (Vector3.Distance(druid.transform.position, point) > Radius)
                {
                    continue;
                }

                string form = FormOf(druid);
                if (form == "avatar" || form == "wolf")
                {
                    best.Speed = Mathf.Max(best.Speed, SkillMath.Stat(druid, "formSpeed"));
                }
            }

            return best;
        }

        private static void Apply(Character who, Bonus bonus)
        {
            ClassStatus current = Statuses.Find(who, Status);
            if (!bonus.Any)
            {
                if (current != null)
                {
                    Statuses.Clear(who, Status);
                }

                return;
            }

            float before = current == null ? 0f : current.HealthAdd;
            SkillDef skill = SkillCatalog.Find("druid.50.pack");
            Sprite icon = skill == null ? null : SkillIcons.StatusSprite(skill);
            Statuses.Apply(who, Status, "speed", 1.5f, bonus.Speed, icon, "Pack Stride", false, delegate (ClassStatus status)
            {
                status.SpeedMul = 1f + bonus.Speed;
                status.AttackSpeedAdd = 0f;
                status.HealthAdd = 0f;
                status.ArmorAdd = 0f;
            });

            // A leftover Pack Strength health bonus ends with the old aura.
            if (before > 0f && !who.IsDead())
            {
                who.SetHealth(Mathf.Max(1f, who.GetHealth() - before));
            }

        }
    }
}
