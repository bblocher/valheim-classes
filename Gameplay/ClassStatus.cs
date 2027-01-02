using System.Collections.Generic;
using System.Text;
using UnityEngine;
using ValheimClasses.Catalog;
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

        /// <summary>Share of armor added while this buff lasts, such as 0.5 for +50% armor.</summary>
        public float ArmorPercent;

        /// <summary>Share of damage output added while this buff lasts, such as 0.25 for +25% damage.</summary>
        public float DamagePercent;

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

        /// <summary>Additive eitr regeneration multiplier bonus while this status lasts (e.g. 0.4 for +40%).</summary>
        public float EitrRegenAdd;

        /// <summary>Additive stamina regeneration multiplier bonus while this status lasts (e.g. 0.4 for +40%).</summary>
        public float StaminaRegenAdd;

        /// <summary>Stamina restored each second while this status lasts, including while active.</summary>
        public float StaminaPerSecond;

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
        /// True while this vc_dot row is the Necromancer's Infect.
        /// </summary>
        public bool Infected;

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

        /// <summary>
        /// Text drawn under the icon instead of the status timer, such as a paused passive cooldown. Null uses the normal timer text.
        /// </summary>
        public string IconText;

        private float tick;
        private float bleedMarkWait;
        private float blessTime;
        private float blessHealing;

        /// <summary>Most rogue Bleed stacks one creature can carry at once.</summary>
        public const int MaxBleedStacks = 5;

        /// <summary>Seconds each rogue Bleed stack lasts, and the number of one-second ticks it deals.</summary>
        public const float BleedStackSeconds = 15f;

        private List<BleedStack> bleedStacks;

        private struct BleedStack
        {
            public float Dps;
            public int TicksLeft;
            public float Age;
        }

        private GameObject glow;
        private GameObject halo;

        /// <summary>
        /// True when this row wraps the character in Shield Of Faith's low golden glow.
        /// </summary>
        public bool FaithGlow;
        public bool BarrierGlow;
        private bool barrierSent;

        private GameObject faith;
        private GameObject markIndicator;
        private static bool sharing;

        /// <summary>
        /// The hover text for this row. It lists the benefits this status is applying right now, without a duration.
        /// </summary>
        /// <returns>One line per benefit currently applied by this status.</returns>
        public override string GetTooltipString()
        {
            StringBuilder text = new StringBuilder();
            if (name == EnchanterKit.MindControlStatus && m_character is Player)
            {
                float reserved = Concentration.Reserved((Player)m_character, name);
                if (reserved > 0f)
                {
                    Line(text, "Concentration " + reserved.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
                }

                return text.ToString();
            }
            if (name == "vc_feign")
            {
                // The effects menu shows this line instead of the held-still and silent benefits.
                return "Playing dead is more effective than it sounds.";
            }

            if (name == "vc_light" && m_name == "Grave Candle")
            {
                Line(text, "An animated skull whose fire is fueled by the souls of the damned.");
            }

            AddBenefitLines(text);
            return text.ToString();
        }

        /// <summary>
        /// The number under the icon. Empty hides it. A refresh or a sentinel is not a countdown.
        /// </summary>
        /// <returns>The remaining time, or an empty string when this row should not show one.</returns>
        public override string GetIconText()
        {
            if (name == EnchanterKit.MindControlStatus && m_character is Player)
            {
                float reserved = Concentration.Reserved((Player)m_character, name);
                return reserved > 0f ? Mathf.RoundToInt(reserved).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            }

            if (IconText != null)
            {
                return IconText;
            }

            if (name == "vc_aura_protection")
            {
                // The passive aura has no timer, so the number under its icon is the armor it adds.
                return Power > 0.05f ? "+" + Whole(Power) : string.Empty;
            }

            if (!ShowTimer)
            {
                return string.Empty;
            }

            string time = base.GetIconText();
            if ((FaithGlow || BarrierGlow) && Absorb > 0.05f)
            {
                // Shield Of Faith shows its remaining time and the absorb it has left under the icon.
                string left = Mathf.CeilToInt(Absorb).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return string.IsNullOrEmpty(time) ? left : time + " " + left;
            }

            return time;
        }

        public override void Setup(Character character)
        {
            base.Setup(character);
            if (name == BleedDrips.Status)
            {
                BleedDrips.Mark(character, GetRemaningTime());
            }

            if (Thorns > 0f)
            {
                ThornsWrap.Hold(character, GetRemaningTime());
            }

            if (m_icon == null)
            {
                m_icon = EffectVisuals.Icon(Token);
            }

            // Bless (Halo) keeps its light on the halo above the head, so it gets no chest-height glow.
            bool casterControl = name == EnchanterKit.MindControlStatus && character is Player;
            if (!casterControl && glow == null && Power > 0f && Token != "attr" && !FaithGlow && !BarrierGlow && !Halo)
            {
                glow = EffectVisuals.AttachGlow(character, Token);
                // One-handed concentration beams leave the left hand, so their glow sits there too instead of on the chest.
                if (glow != null && IsOneHandConcentration(name))
                {
                    glow.AddComponent<HandGlow>();
                }
            }

            SyncGlows();
        }

        private static bool IsOneHandConcentration(string status)
        {
            return status == "vc_earthgrasp" || status == "vc_frostray" || status == "vc_witchbolt" || status == "vc_immolation";
        }

        // Rows such as heals and shields are shared between skills, so the special glows follow the current flags.
        private void SyncGlows()
        {
            float left = GetRemaningTime();
            bool ending = m_ttl > 0f && left < 1.2f;
            halo = Sync(halo, Halo, ending, true);
            faith = Sync(faith, FaithGlow, ending, false);
            markIndicator = SyncMark(markIndicator, name == "vc_mark" && m_character != null && !m_character.IsDead(), ending);
            if (BarrierGlow != barrierSent && m_character != null)
            {
                barrierSent = BarrierGlow;
                HolyBarrierVisual.Broadcast(m_character, BarrierGlow);
            }

            if ((FaithGlow || BarrierGlow) && glow != null)
            {
                Object.Destroy(glow);
                glow = null;
            }
        }

        // Marked and exposed mobs share vc_mark, so one red arrow covers every mark.
        private GameObject SyncMark(GameObject current, bool wanted, bool ending)
        {
            if (!wanted)
            {
                Release(current);
                return null;
            }

            if (current == null)
            {
                current = EffectVisuals.AttachMarkIndicator(m_character);
            }

            SoftGlow soft = current == null ? null : current.GetComponent<SoftGlow>();
            if (soft != null)
            {
                soft.Ending = ending;
            }

            return current;
        }

        private GameObject Sync(GameObject current, bool wanted, bool ending, bool ring)
        {
            if (!wanted)
            {
                Release(current);
                return null;
            }

            if (current == null)
            {
                current = ring ? EffectVisuals.AttachHalo(m_character) : EffectVisuals.AttachFaithGlow(m_character);
            }

            SoftGlow soft = current == null ? null : current.GetComponent<SoftGlow>();
            if (soft != null)
            {
                soft.Ending = ending;
            }

            return current;
        }

        private static void Release(GameObject effect)
        {
            SoftGlow soft = effect == null ? null : effect.GetComponent<SoftGlow>();
            if (soft != null)
            {
                soft.Release();
            }
        }

        public override void Stop()
        {
            // Valheim removes a status only after Stop returns, so an error here would leave it attached for good.
            try
            {
                StopEffects();
            }
            catch (System.Exception ex)
            {
                UnityEngine.Debug.LogWarning("Valheim Classes could not finish stopping status " + name + ": " + ex.Message);
            }
        }

        /// <summary>Shows any remaining Bless healing as one green number before the status ends or changes.</summary>
        internal void FlushBlessNumber()
        {
            ShowBlessNumber();
            blessTime = 0f;
        }

        private void ShowBlessNumber()
        {
            float amount = blessHealing;
            blessHealing = 0f;
            if (amount >= 0.05f && m_character != null && !m_character.IsDead()
                && !DownedBody.BlocksRecovery(m_character) && !Infect.BlocksHeal(m_character))
            {
                LesserRestoration.ShowHealingNumber(m_character, amount);
            }
        }

        private void StopEffects()
        {
            FlushBlessNumber();
            if (name == "vc_sleep" && m_character != null)
            {
                MesmerizeVisual.End(m_character);
            }
            if (name == "vc_feign")
            {
                Player lying = m_character as Player;
                if (lying != null)
                {
                    FeignBody.Finish(lying);
                }
            }

            if (glow != null)
            {
                Object.Destroy(glow);
                glow = null;
            }

            Release(halo);
            halo = null;
            Release(faith);
            if (barrierSent && m_character != null)
            {
                barrierSent = false;
                HolyBarrierVisual.Broadcast(m_character, false);
            }
            faith = null;
            Release(markIndicator);
            markIndicator = null;

            // Losing Pack Strength's health takes the added health back.
            if (name == PackStrength.Status && HealthAdd > 0f && m_character != null && !m_character.IsDead())
            {
                m_character.SetHealth(Mathf.Max(1f, m_character.GetHealth() - HealthAdd));
                HealthAdd = 0f;
            }

            if (name == BleedDrips.Status)
            {
                BleedDrips.Clear(m_character);
            }

            if (Thorns > 0f)
            {
                ThornsWrap.Release(m_character);
            }

            if (name == "vc_dot" && Infected)
            {
                Infect.Clear(m_character);
            }

            base.Stop();
        }

        public override void UpdateStatusEffect(float dt)
        {
            base.UpdateStatusEffect(dt);
            if (Thorns > 0f && m_character != null)
            {
                ThornsWrap.Hold(m_character, GetRemaningTime());
            }

            if (name == BleedDrips.Status && m_character != null)
            {
                bleedMarkWait -= dt;
                if (bleedMarkWait <= 0f)
                {
                    bleedMarkWait = 1f;
                    BleedDrips.Mark(m_character, GetRemaningTime());
                }
            }

            if (m_character != null)
            {
                SyncGlows();
            }

            if (StaminaPerSecond > 0f && m_character != null && !m_character.IsDead())
            {
                m_character.AddStamina(StaminaPerSecond * dt);
            }

            if (m_character != null && HotPerSecond > 0f && !m_character.IsDead() && !DownedBody.BlocksRecovery(m_character))
            {
                float healing = HotPerSecond * dt;
                // Keep quiet healing unchanged: the shown-heal flag also changes how Dark Arts treats a heal.
                m_character.Heal(healing, false);
                if (name == "vc_hot" && Halo && !Infect.BlocksHeal(m_character))
                {
                    blessTime += dt;
                    blessHealing += healing;
                    if (blessTime >= 1f)
                    {
                        ShowBlessNumber();
                        blessTime = Mathf.Max(0f, blessTime - 1f);
                        if (blessTime >= 1f)
                        {
                            blessTime = 0f;
                        }
                    }
                }
            }
            else if (m_character == null || m_character.IsDead() || DownedBody.BlocksRecovery(m_character))
            {
                blessTime = 0f;
                blessHealing = 0f;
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

            if (name == BleedDrips.Status)
            {
                AgeBleedStacks(dt);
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
            NatureSkill.NoteTick(m_character, DotElement, CasterId);
            bool meditationTick = MeditationDamage.BeginClassTick(this);
            try
            {
                EffectVisuals.Hit(m_character, null, DotElement, DotDps, false);
            }
            finally
            {
                MeditationDamage.EndTick(meditationTick);
            }
            if (name == BleedDrips.Status)
            {
                CountBleedTick();
            }
        }

        /// <summary>
        /// Adds one rogue Bleed stack that deals its own damage on each one-second tick, 15 ticks in all.
        /// Up to 5 stacks bleed at once. A sixth stack replaces the stack with the fewest ticks left.
        /// </summary>
        /// <param name="dps">Damage this stack deals on each tick.</param>
        public void AddBleedStack(float dps)
        {
            if (bleedStacks == null)
            {
                bleedStacks = new List<BleedStack>();
            }

            if (bleedStacks.Count >= MaxBleedStacks)
            {
                int fewest = 0;
                for (int i = 1; i < bleedStacks.Count; i++)
                {
                    if (bleedStacks[i].TicksLeft < bleedStacks[fewest].TicksLeft)
                    {
                        fewest = i;
                    }
                }

                bleedStacks.RemoveAt(fewest);
            }

            bleedStacks.Add(new BleedStack { Dps = dps, TicksLeft = (int)BleedStackSeconds, Age = 0f });
            DotDps = BleedStackDps();
        }

        // Keeps the bleed row alive while any stack still has ticks, and ends it once the last stack is done.
        private void AgeBleedStacks(float dt)
        {
            if (bleedStacks == null || bleedStacks.Count == 0)
            {
                return;
            }

            for (int i = 0; i < bleedStacks.Count; i++)
            {
                BleedStack stack = bleedStacks[i];
                stack.Age += dt;
                bleedStacks[i] = stack;
            }

            // A stalled tick clock must not keep a finished bleed alive.
            for (int i = bleedStacks.Count - 1; i >= 0; i--)
            {
                if (bleedStacks[i].Age > BleedStackSeconds + 2f)
                {
                    bleedStacks.RemoveAt(i);
                }
            }

            DotDps = BleedStackDps();
            if (bleedStacks.Count == 0)
            {
                EndBleed();
                return;
            }

            if (m_ttl > 0f && GetRemaningTime() < 2f)
            {
                m_ttl = GetDuration() + 2f;
            }
        }

        // Each tick, every stack pays one of its 15 ticks. A stack that has paid all 15 drops off.
        private void CountBleedTick()
        {
            if (bleedStacks == null)
            {
                return;
            }

            for (int i = bleedStacks.Count - 1; i >= 0; i--)
            {
                BleedStack stack = bleedStacks[i];
                stack.TicksLeft -= 1;
                if (stack.TicksLeft <= 0)
                {
                    bleedStacks.RemoveAt(i);
                }
                else
                {
                    bleedStacks[i] = stack;
                }
            }

            DotDps = BleedStackDps();
            if (bleedStacks.Count == 0)
            {
                EndBleed();
            }
        }

        private void EndBleed()
        {
            if (m_ttl > 0f)
            {
                m_ttl = Mathf.Min(m_ttl, GetDuration() - 0.01f);
            }
        }

        private float BleedStackDps()
        {
            float sum = 0f;
            if (bleedStacks == null)
            {
                return 0f;
            }

            for (int i = 0; i < bleedStacks.Count; i++)
            {
                sum += bleedStacks[i].Dps;
            }

            return sum;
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

        public override void ModifyEitrRegen(ref float eitrRegen)
        {
            if (EitrRegenAdd > 0.001f)
            {
                eitrRegen *= 1f + EitrRegenAdd;
            }
        }

        public override void ModifyStaminaRegen(ref float staminaRegen)
        {
            if (StaminaRegenAdd > 0.001f)
            {
                staminaRegen *= 1f + StaminaRegenAdd;
            }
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

            // Thorns answers the physical damage that arrived, before a ward or a shared hit reduces it.
            float physical = hit.m_damage.m_blunt + hit.m_damage.m_slash + hit.m_damage.m_pierce;

            if (name == "vc_feign" && hit.GetTotalDamage() > 0.5f)
            {
                m_ttl = 0.05f;
            }

            RecklessAttack.OnDamaged(this, hit);

            if (Share > 0.01f && !sharing && !EffectVisuals.IsClassHit(hit.m_statusEffectHash))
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
                    if (name == ArcaneShield.Status)
                    {
                        ArcaneShield.Struck(m_character);
                    }

                    hit.ApplyModifier(Mathf.Max(0f, (total - used) / total));
                    if (Absorb <= 0f)
                    {
                        m_ttl = 0.1f;
                    }
                }
            }

            if (Thorns > 0f && physical > 0f && attacker != null && attacker != m_character)
            {
                EffectVisuals.Hit(attacker, m_character, "pierce", physical * Thorns, false);
                ThornsWrap.Flash(m_character);
            }
        }

        private void AddBenefitLines(StringBuilder text)
        {
            if (SpeedMul <= 0.001f)
            {
                Line(text, "Held still.");
            }
            else if (SpeedMul > 1.001f)
            {
                Line(text, "Speed " + SignedPercent(SpeedMul - 1f));
            }
            else if (SpeedMul < 0.999f)
            {
                Line(text, "Speed " + Whole(SpeedMul * 100f) + "%");
            }

            if (AttackSpeedAdd > 0.001f || (Token == "haste" && Power > 0.001f) || name == "vc_haste")
            {
                float attack = AttackSpeedAdd;
                if (Token == "haste" || name == "vc_haste")
                {
                    attack += Power;
                }

                if (Mathf.Abs(attack) > 0.001f)
                {
                    Line(text, "Attack speed " + SignedPercent(attack));
                }
            }
            else if (Mathf.Abs(AttackSpeedAdd) > 0.001f)
            {
                Line(text, "Attack speed " + SignedPercent(AttackSpeedAdd));
            }

            if (BonusHit > 0.05f)
            {
                Line(text, "Damage " + Signed(BonusHit));
            }

            if (Mathf.Abs(HitMul) > 0.001f)
            {
                Line(text, "Weapon damage " + SignedPercent(HitMul));
            }

            if (Token == "damage" && name != "vc_shape" && Power > 0.001f)
            {
                Line(text, "Damage " + SignedPercent(Power));
            }

            if (name == RetaliateEffect.Status)
            {
                Line(text, "Absorbing " + Whole(Power * 100f) + "% of incoming damage");
                Line(text, "Stored release " + Whole(Absorb));
            }

            if (name == BlessedHammer.Status && Power > 0.001f)
            {
                Line(text, "1h/2h blunt weapon damage " + SignedPercent(Power));
            }

            if (name == SenseUndead.Status && Power > 0.001f)
            {
                Line(text, "Undead shown on minimap and map within " + Whole(Power) + " m");
            }

            if (name == TurnUndead.Status)
            {
                Line(text, "Turned in fear (fleeing)");
            }

            if (name == ClericSummons.HammerStatus)
            {
                Line(text, "Floating spirit hammer active (+" + Whole(Power) + " spirit damage)");
            }

            if (name == ClericSummons.KnightStatus)
            {
                Line(text, "Celestial Knight active (taunts 12 m, +" + Whole(Power) + " spirit damage)");
            }

            if (name == "vc_mark" && Power > 0.001f)
            {
                float taken = Token == "dot" ? Power * 0.5f : Power;
                Line(text, "Damage taken " + SignedPercent(taken));
            }

            if (Token == "poison" && PoisonCut <= 0.001f && Power > 0.05f)
            {
                Line(text, "Poison " + Signed(Power));
            }

            if (SpiritShare > 0.001f)
            {
                Line(text, "Spirit " + SignedPercent(SpiritShare) + " of the hit");
            }

            if (Mathf.Abs(ArmorAdd) > 0.05f)
            {
                Line(text, "Armor " + Signed(ArmorAdd));
            }

            if (name == "vc_aura_protection" && Power > 0.05f)
            {
                Line(text, "Armor +" + Whole(Power));
            }

            if (EitrRegenAdd > 0.001f)
            {
                Line(text, "Eitr regen " + SignedPercent(EitrRegenAdd));
            }

            if (StaminaRegenAdd > 0.001f)
            {
                Line(text, "Stamina regen " + SignedPercent(StaminaRegenAdd));
            }

            if (StaminaPerSecond > 0.001f)
            {
                Line(text, "Stamina +" + StaminaPerSecond.ToString("0.0") + "/s");
            }

            if (HealthAdd > 0.05f)
            {
                Line(text, "Health " + Signed(HealthAdd));
            }

            if (CarryAdd > 0.05f)
            {
                Line(text, "Carry " + Signed(CarryAdd));
            }

            if (PoisonCut > 0.001f)
            {
                Line(text, "Poison damage " + SignedPercent(-PoisonCut));
            }

            if (StaggerMul <= 0.001f)
            {
                Line(text, "No stagger.");
            }
            else if (StaggerMul < 0.999f)
            {
                Line(text, "Stagger taken " + SignedPercent(StaggerMul - 1f));
            }

            if (DamageCut > 0.001f)
            {
                Line(text, "Damage taken " + SignedPercent(-DamageCut));
            }

            if (ResistAdd > 0.001f)
            {
                Line(text, "Resist " + Whole(ResistAdd * 100f) + "%");
            }

            if (Absorb > 0.05f)
            {
                Line(text, "Ward " + Whole(Absorb));
            }

            if (Thorns > 0.001f)
            {
                Line(text, "Thorns " + Whole(Thorns * 100f) + "%");
            }

            if (HotPerSecond > 0.05f)
            {
                Line(text, "Heal " + Signed(HotPerSecond) + "/s");
            }

            if (Mathf.Abs(BlockAdd) > 0.05f)
            {
                Line(text, "Block " + Signed(BlockAdd));
            }

            if (StaminaMul < 0.999f)
            {
                Line(text, "Stamina cost " + Whole(StaminaMul * 100f) + "%");
            }

            if (FallMul < 0.999f)
            {
                Line(text, "Fall damage " + Whole(FallMul * 100f) + "%");
            }

            if (NoiseMul <= 0.001f)
            {
                Line(text, "Silent.");
            }
            else if (NoiseMul < 0.999f)
            {
                Line(text, "Noise " + Whole(NoiseMul * 100f) + "%");
            }

            if (RuneHits > 0 && RuneDamage > 0.05f)
            {
                Line(text, "Rune " + RuneHits.ToString(System.Globalization.CultureInfo.InvariantCulture) + " hits " + Signed(RuneDamage));
            }

            if (Share > 0.001f)
            {
                Line(text, "Shares " + Whole(Share * 100f) + "% with your companion");
            }

            if (Cleave > 0.05f)
            {
                Line(text, "Splash " + Cleave.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "m");
            }

            if (ArmorPierce > 0.001f)
            {
                Line(text, "Ignores " + Whole(ArmorPierce * 100f) + "% of armor");
            }

            if (DotDps > 0.05f)
            {
                Line(text, ElementWord(DotElement) + " " + Signed(DotDps) + "/s");
            }

            if (CostMul < 0.999f)
            {
                Line(text, "Eitr cost " + Whole(CostMul * 100f) + "%");
            }

            if (DoubleDots)
            {
                Line(text, "Damage over time ticks twice.");
            }

            if (ForgetId != 0)
            {
                Line(text, "Ignores its target.");
            }

            if (name == "vc_shape" && DotElement == "drake")
            {
                Line(text, "You can fly.");
            }

            if (name == "vc_elite")
            {
                Line(text, "Companion health +45%");
                Line(text, "Companion damage +45%");
            }

            if (name == "vc_aria")
            {
                Line(text, "Songs are doubled.");
            }

            if (name == "vc_challenge" && m_character is Player)
            {
                float armor = SkillMath.Stat((Player)m_character, "challengeArmor");
                if (armor > 0.5f)
                {
                    Line(text, "Armor " + Signed(armor));
                }
            }

            AddSongLines(text);
        }

        private void AddSongLines(StringBuilder text)
        {
            if (name == null || name.IndexOf("vc_song", System.StringComparison.Ordinal) != 0)
            {
                return;
            }

            if (BardKit.StatusLines(this, text))
            {
                return;
            }

            SkillDef song = null;
            System.Collections.Generic.IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Name == m_name)
                {
                    song = all[i];
                    break;
                }
            }

            if (song == null || song.Op != "song" || string.IsNullOrEmpty(song.Arg) || Power <= 0.001f)
            {
                return;
            }

            string arg = song.Arg;
            bool percent = Mathf.Abs(song.A) > 0.001f && Mathf.Abs(song.A) < 1f;
            string amount = percent ? SignedPercent(Power) : Signed(Power);
            if (arg.IndexOf("speed") >= 0 && arg.IndexOf("attack") < 0)
            {
                Line(text, "Speed " + amount);
            }

            if (arg.IndexOf("attack") >= 0)
            {
                Line(text, "Attack speed " + amount);
            }

            if (arg.IndexOf("damage") >= 0)
            {
                Line(text, "Damage " + amount);
            }

            if (arg.IndexOf("resist") >= 0)
            {
                Line(text, "Resist " + Whole(Power * 100f) + "%");
            }

            if (arg.IndexOf("frost") >= 0)
            {
                Line(text, "Frost ward " + Whole(Power * 100f) + "%");
            }

            if (arg.IndexOf("poison") >= 0)
            {
                Line(text, "Poison ward " + Whole(Power * 100f) + "%");
            }

            if (arg.IndexOf("fire") >= 0)
            {
                Line(text, "Fire ward " + Whole(Power * 100f) + "%");
            }

            if (arg.IndexOf("pierce") >= 0)
            {
                Line(text, "Pierce ward " + Whole(Power * 100f) + "%");
            }

            if (arg.IndexOf("stamina") >= 0)
            {
                Line(text, "Stamina " + Signed(Power));
            }

            if (arg.IndexOf("regen") >= 0)
            {
                Line(text, "Heal " + Signed(Power));
            }

            if (arg.IndexOf("armor") >= 0 && Mathf.Abs(ArmorAdd) <= 0.05f)
            {
                Line(text, "Armor " + Signed(Power));
            }

            if (arg.IndexOf("slow") >= 0)
            {
                Line(text, "Foe speed " + Whole(Power * 100f) + "%");
            }
        }

        private static void Line(StringBuilder text, string line)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(line);
        }

        private static string SignedPercent(float fraction)
        {
            float points = Mathf.Round(fraction * 100f);
            string number = points.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            if (points > 0f)
            {
                return "+" + number + "%";
            }

            return number + "%";
        }

        private static string Signed(float value)
        {
            string number = Mathf.Abs(value) >= 10f
                ? Mathf.Round(value).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                : value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            if (value > 0f)
            {
                return "+" + number;
            }

            return number;
        }

        private static string Whole(float value)
        {
            return Mathf.Round(value).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string ElementWord(string element)
        {
            if (string.IsNullOrEmpty(element))
            {
                return "Damage";
            }

            return char.ToUpperInvariant(element[0]) + element.Substring(1);
        }
    }

    /// <summary>
    /// Keeps a one-handed concentration glow on the caster's left hand, falling back to the chest only when that bone is missing.
    /// </summary>
    internal sealed class HandGlow : MonoBehaviour
    {
        private Transform hand;
        private Transform body;
        private bool searched;
        private bool parented;

        private void LateUpdate()
        {
            if (parented)
            {
                return;
            }

            if (!searched)
            {
                searched = true;
                body = transform.parent;
                Animator animator = body != null ? body.GetComponentInChildren<Animator>() : null;
                if (animator != null && animator.isHuman)
                {
                    hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                }
            }

            if (hand != null)
            {
                // Parent directly to the posed hand bone so the glow never lags or separates during ChannelPose.
                transform.SetParent(hand, false);
                transform.localPosition = Vector3.zero;
                parented = true;
            }
            else if (body != null)
            {
                transform.position = body.position + (Vector3.up * 1.2f);
            }
        }
    }
}
