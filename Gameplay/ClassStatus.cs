using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// One status row in the vanilla top-right icon list.
    /// </summary>
    public class ClassStatus : SE_Stats
    {
        public string Token = string.Empty;
        public float Power;
        public float SpeedMul = 1f;
        public float ArmorAdd;
        public float StaggerMul = 1f;
        public float NoiseMul = 1f;
        public float FallMul = 1f;
        public string DotElement = string.Empty;
        public float DotDps;
        public float Absorb;

        /// <summary>
        /// Fraction of a hit moved onto the caster's elemental. Zero leaves the hit alone.
        /// </summary>
        public float Share;
        public float Thorns;
        public float DamageCut;
        public float HotPerSecond;
        public float Cleave;
        public float ArmorPierce;
        public float StaminaMul = 1f;
        public float BlockAdd;
        public int RuneHits;
        public float RuneDamage;
        public float ResistAdd;
        public float PoisonCut;

        /// <summary>
        /// Share of a weapon hit added as spirit damage while this buff is up. Zero adds none.
        /// </summary>
        public float SpiritShare;

        /// <summary>
        /// True when this row draws a halo over the character while it lasts.
        /// </summary>
        public bool Halo;

        /// <summary>
        /// Fraction of weapon damage added or removed while this form is up. 0.35 is +35%, -0.35 is -35%.
        /// </summary>
        public float HitMul;

        /// <summary>
        /// Attack-speed change while this form is up. -0.15 is 15% slower. Zero leaves attack speed alone.
        /// </summary>
        public float AttackSpeedAdd;

        /// <summary>
        /// Extra max health while this form is up. Added in the health patch, then current health moves with it.
        /// </summary>
        public float HealthAdd;

        /// <summary>
        /// Extra carry weight while this form is up. Added on top of the normal maximum.
        /// </summary>
        public float CarryAdd;

        public bool DoubleDots;
        public float BonusHit;
        public long CasterId;

        /// <summary>
        /// Eitr cost multiplier while this elite row is up. 1 leaves the cost alone.
        /// </summary>
        public float CostMul = 1f;

        /// <summary>
        /// Player id this creature has lost. 0 leaves their target alone.
        /// </summary>
        public long ForgetId;

        /// <summary>
        /// False when the row is kept alive by refresh, or the time is a sentinel. The HUD then draws no number.
        /// </summary>
        public bool ShowTimer = true;

        private float tick;
        private GameObject glow;
        private GameObject halo;
        private static bool sharing;

        /// <summary>
        /// The number under the icon. Empty hides it. A refresh or a sentinel is not a countdown.
        /// </summary>
        /// <returns>The remaining time, or an empty string when this row should not show one.</returns>
        public override string GetIconText()
        {
            if (!ShowTimer)
            {
                return string.Empty;
            }

            return base.GetIconText();
        }

        public override void Setup(Character character)
        {
            base.Setup(character);
            if (m_icon == null)
            {
                m_icon = EffectVisuals.Icon(Token);
            }

            if (glow == null && Power > 0f && Token != "attr")
            {
                glow = EffectVisuals.AttachGlow(character, Token);
            }

            if (halo == null && Halo)
            {
                halo = EffectVisuals.AttachHalo(character);
            }
        }

        public override void Stop()
        {
            if (name == "vc_feign")
            {
                Player lying = m_character as Player;
                if (lying != null)
                {
                    lying.StopEmote();
                }
            }

            if (glow != null)
            {
                Object.Destroy(glow);
                glow = null;
            }

            if (halo != null)
            {
                Object.Destroy(halo);
                halo = null;
            }

            base.Stop();
        }

        public override void UpdateStatusEffect(float dt)
        {
            base.UpdateStatusEffect(dt);
            if (m_character != null && HotPerSecond > 0f && !m_character.IsDead())
            {
                m_character.Heal(HotPerSecond * dt, false);
            }

            if (name == "vc_bond" && m_character is Player)
            {
                Character pet = PetService.Pet((Player)m_character, 0);
                if (pet == null || pet.IsDead())
                {
                    m_ttl = 0.05f;
                }
            }

            if (name == "vc_sleep" && m_character != null && !m_character.IsDead())
            {
                MonsterAI ai = m_character.GetComponent<MonsterAI>();
                if (ai != null)
                {
                    SkillCast.DropFocus(ai);
                }
            }

            if (DotDps <= 0f || m_character == null)
            {
                return;
            }

            tick += dt;
            float interval = name == "vc_dot" && CasterSpeeds() ? 0.5f : 1f;
            if (tick < interval)
            {
                return;
            }

            tick -= interval;
            EffectVisuals.Hit(m_character, null, DotElement, DotDps, false);
        }

        /// <summary>
        /// Spends one rune charge and returns its bonus damage.
        /// </summary>
        /// <returns>Bonus physical damage for this weapon hit, or 0 when no charges remain.</returns>
        public float TakeRune()
        {
            if (RuneHits <= 0)
            {
                return 0f;
            }

            RuneHits -= 1;
            if (RuneHits <= 0)
            {
                m_ttl = 0.1f;
            }

            return RuneDamage;
        }

        private bool CasterSpeeds()
        {
            if (CasterId == 0 || GameRefs.Players == null)
            {
                return false;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null || player.GetPlayerID() != CasterId)
                {
                    continue;
                }

                ClassStatus elite = Statuses.Find(player, "vc_elite");
                return elite != null && elite.DoubleDots;
            }

            return false;
        }

        public override void ModifySpeed(float baseSpeed, ref float speed, Character character, Vector3 dir)
        {
            speed *= SpeedMul;
        }

        public override void ModifyArmorMods(ref float armor)
        {
            armor += ArmorAdd;
        }

        public override void ModifyStagger(float baseValue, ref float use)
        {
            use *= StaggerMul;
        }

        public override void ModifyNoise(float baseNoise, ref float noise)
        {
            noise *= NoiseMul;
        }

        public override void ModifyFallDamage(float baseDamage, ref float damage)
        {
            damage *= FallMul;
        }

        public override void OnDamaged(HitData hit, Character attacker)
        {
            if (hit == null)
            {
                return;
            }

            if (name == "vc_feign" && hit.GetTotalDamage() > 0.5f)
            {
                m_ttl = 0.05f;
            }

            if (Share > 0.01f && !sharing && hit.m_statusEffectHash != 4242)
            {
                Player owner = m_character as Player;
                Character pet = owner != null ? PetService.Pet(owner, 0) : null;
                float total = hit.GetTotalDamage();
                if (pet != null && !pet.IsDead() && hit.GetAttacker() != pet && total > 0.5f)
                {
                    HitData share = hit.Clone();
                    share.ApplyModifier(Share);
                    share.m_statusEffectHash = 4242;
                    share.m_toolTier = 99;
                    share.m_point = pet.transform.position + Vector3.up;
                    hit.ApplyModifier(1f - Share);
                    sharing = true;
                    try
                    {
                        pet.Damage(share);
                    }
                    finally
                    {
                        sharing = false;
                    }
                }
            }

            if (Absorb > 0f)
            {
                float total = hit.GetTotalDamage();
                if (total > 0f)
                {
                    float used = Mathf.Min(Absorb, total);
                    Absorb -= used;
                    hit.ApplyModifier(Mathf.Max(0f, (total - used) / total));
                    if (Absorb <= 0f)
                    {
                        m_ttl = 0.1f;
                    }
                }
            }

            if (Thorns > 0f && attacker != null && attacker != m_character)
            {
                EffectVisuals.Hit(attacker, m_character, "spirit", Thorns, false);
            }
        }
    }
}
