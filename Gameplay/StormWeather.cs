using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Forces a storm's sky on this client while the local player is near it, then puts the real sky back.
    /// Only looks and sound change: wet, cold, freezing, and darkness rules stay those of the real weather.
    /// </summary>
    internal static class StormWeather
    {
        private const float InSeconds = 5f;
        private const float OutSeconds = 4f;

        private static EnvMan owner;
        private static EnvSetup shown;
        private static EnvSetup real;
        private static EnvSetup storm;
        private static string kind;
        private static float blend;

        internal static void Tick(string wanted)
        {
            if (EnvMan.instance == null)
            {
                Forget();
                return;
            }

            if (shown != null && owner != EnvMan.instance)
            {
                Forget();
            }

            if (wanted != null && wanted != kind)
            {
                Restore();
                Begin(wanted);
            }

            if (shown == null)
            {
                return;
            }

            blend = Mathf.MoveTowards(blend, wanted == null ? 0f : 1f, Time.deltaTime / (wanted == null ? OutSeconds : InSeconds));
            if (wanted == null && blend <= 0f)
            {
                Restore();
                return;
            }

            Mix(shown, real, storm, blend);
        }

        // Puts the game's own weather back at once.
        internal static void Restore()
        {
            if (shown != null && owner != null)
            {
                owner.SetForceEnvironment(string.Empty);
                owner.m_environments.Remove(shown);
            }

            Forget();
        }

        private static void Forget()
        {
            owner = null;
            shown = null;
            real = null;
            storm = null;
            kind = null;
            blend = 0f;
        }

        private static void Begin(string wanted)
        {
            EnvMan env = EnvMan.instance;
            EnvSetup current = env.GetCurrentEnvironment();
            if (current == null)
            {
                return;
            }

            EnvSetup template = current;
            if (wanted == "blizzard")
            {
                template = Find(env, "DeepNorth", "Blizzard") ?? Find(env, "DeepNorth", "SnowStorm") ?? Find(env, "SnowStorm", "SnowStorm") ?? current;
            }
            else if (wanted == "lightningstorm")
            {
                template = Find(env, "ThunderStorm", "ThunderStorm") ?? Find(env, "Rain", "Rain") ?? current;
            }
            else if (wanted == "meteor")
            {
                template = Find(env, "Clear", "Clear") ?? current;
            }

            owner = env;
            kind = wanted;
            blend = 0f;
            real = current.Clone();
            storm = Shape(template, wanted);
            shown = template.Clone();
            shown.m_name = "vc_storm_" + wanted;
            shown.m_default = false;
            shown.m_isWet = current.m_isWet;
            shown.m_isFreezing = current.m_isFreezing;
            shown.m_isFreezingAtNight = current.m_isFreezingAtNight;
            shown.m_isCold = current.m_isCold;
            shown.m_isColdAtNight = current.m_isColdAtNight;
            shown.m_alwaysDark = current.m_alwaysDark;
            Mix(shown, real, storm, 0f);
            // Added straight to the list: AppendEnvironment would switch off the particles this copy shares.
            env.m_environments.Add(shown);
            env.SetForceEnvironment(shown.m_name);
        }

        // The first environment whose name holds both words, preferring an exact match of the first.
        private static EnvSetup Find(EnvMan env, string first, string second)
        {
            EnvSetup partial = null;
            for (int i = 0; i < env.m_environments.Count; i++)
            {
                EnvSetup one = env.m_environments[i];
                if (one == null || string.IsNullOrEmpty(one.m_name) || one.m_name.StartsWith("vc_storm_", System.StringComparison.Ordinal))
                {
                    continue;
                }

                if (one.m_name == first && first == second)
                {
                    return one;
                }

                if (partial == null && first != second
                    && one.m_name.IndexOf(first, System.StringComparison.OrdinalIgnoreCase) >= 0
                    && one.m_name.IndexOf(second, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    partial = one;
                }
            }

            if (partial == null && first == second)
            {
                for (int i = 0; i < env.m_environments.Count; i++)
                {
                    EnvSetup one = env.m_environments[i];
                    if (one != null && one.m_name != null && one.m_name.EndsWith(first, System.StringComparison.OrdinalIgnoreCase))
                    {
                        return one;
                    }
                }
            }

            return partial;
        }

        private static EnvSetup Shape(EnvSetup template, string wanted)
        {
            EnvSetup look = template.Clone();
            if (wanted == "blizzard")
            {
                Sky(look, new Color(0.8f, 0.83f, 0.88f), 0.075f, new Color(0.75f, 0.8f, 0.9f), new Color(0.62f, 0.66f, 0.74f), 0.55f);
                look.m_windMin = 0.9f;
                look.m_windMax = 1f;
            }
            else if (wanted == "lightningstorm")
            {
                Sky(look, new Color(0.055f, 0.065f, 0.1f), 0.04f, new Color(0.13f, 0.16f, 0.28f), new Color(0.09f, 0.1f, 0.16f), 0.12f);
                look.m_windMin = 0.7f;
                look.m_windMax = 1f;
                look.m_rainCloudAlpha = 1f;
            }
            else if (wanted == "meteor")
            {
                Sky(look, new Color(0.085f, 0.045f, 0.03f), 0.032f, new Color(0.4f, 0.15f, 0.06f), new Color(0.13f, 0.075f, 0.055f), 0.22f);
                look.m_rainCloudAlpha = 0f;
                look.m_psystems = null;
                look.m_envObject = null;
            }
            else
            {
                // Avalanche keeps the time of day and lays a brown dust haze over it.
                Color dust = new Color(0.45f, 0.39f, 0.3f);
                look.m_fogColorDay = Color.Lerp(look.m_fogColorDay, dust, 0.7f);
                look.m_fogColorMorning = Color.Lerp(look.m_fogColorMorning, dust, 0.7f);
                look.m_fogColorEvening = Color.Lerp(look.m_fogColorEvening, dust, 0.7f);
                look.m_fogColorNight = Color.Lerp(look.m_fogColorNight, dust * 0.35f, 0.7f);
                look.m_fogDensityDay = Mathf.Max(look.m_fogDensityDay, 0.024f);
                look.m_fogDensityMorning = Mathf.Max(look.m_fogDensityMorning, 0.024f);
                look.m_fogDensityEvening = Mathf.Max(look.m_fogDensityEvening, 0.024f);
                look.m_fogDensityNight = Mathf.Max(look.m_fogDensityNight, 0.024f);
                look.m_lightIntensityDay *= 0.75f;
                look.m_windMin = Mathf.Max(look.m_windMin, 0.5f);
            }

            return look;
        }

        // One flat look at every hour, so a night storm is dark at noon.
        private static void Sky(EnvSetup look, Color fog, float density, Color sun, Color ambient, float light)
        {
            look.m_fogColorNight = look.m_fogColorMorning = look.m_fogColorDay = look.m_fogColorEvening = fog;
            look.m_fogColorSunNight = look.m_fogColorSunMorning = look.m_fogColorSunDay = look.m_fogColorSunEvening = fog;
            look.m_fogDensityNight = look.m_fogDensityMorning = look.m_fogDensityDay = look.m_fogDensityEvening = density;
            look.m_sunColorNight = look.m_sunColorMorning = look.m_sunColorDay = look.m_sunColorEvening = sun;
            look.m_ambColorNight = look.m_ambColorDay = ambient;
            look.m_lightIntensityDay = look.m_lightIntensityNight = light;
        }

        private static void Mix(EnvSetup into, EnvSetup a, EnvSetup b, float t)
        {
            into.m_fogColorNight = Color.Lerp(a.m_fogColorNight, b.m_fogColorNight, t);
            into.m_fogColorMorning = Color.Lerp(a.m_fogColorMorning, b.m_fogColorMorning, t);
            into.m_fogColorDay = Color.Lerp(a.m_fogColorDay, b.m_fogColorDay, t);
            into.m_fogColorEvening = Color.Lerp(a.m_fogColorEvening, b.m_fogColorEvening, t);
            into.m_fogColorSunNight = Color.Lerp(a.m_fogColorSunNight, b.m_fogColorSunNight, t);
            into.m_fogColorSunMorning = Color.Lerp(a.m_fogColorSunMorning, b.m_fogColorSunMorning, t);
            into.m_fogColorSunDay = Color.Lerp(a.m_fogColorSunDay, b.m_fogColorSunDay, t);
            into.m_fogColorSunEvening = Color.Lerp(a.m_fogColorSunEvening, b.m_fogColorSunEvening, t);
            into.m_fogDensityNight = Mathf.Lerp(a.m_fogDensityNight, b.m_fogDensityNight, t);
            into.m_fogDensityMorning = Mathf.Lerp(a.m_fogDensityMorning, b.m_fogDensityMorning, t);
            into.m_fogDensityDay = Mathf.Lerp(a.m_fogDensityDay, b.m_fogDensityDay, t);
            into.m_fogDensityEvening = Mathf.Lerp(a.m_fogDensityEvening, b.m_fogDensityEvening, t);
            into.m_sunColorNight = Color.Lerp(a.m_sunColorNight, b.m_sunColorNight, t);
            into.m_sunColorMorning = Color.Lerp(a.m_sunColorMorning, b.m_sunColorMorning, t);
            into.m_sunColorDay = Color.Lerp(a.m_sunColorDay, b.m_sunColorDay, t);
            into.m_sunColorEvening = Color.Lerp(a.m_sunColorEvening, b.m_sunColorEvening, t);
            into.m_ambColorNight = Color.Lerp(a.m_ambColorNight, b.m_ambColorNight, t);
            into.m_ambColorDay = Color.Lerp(a.m_ambColorDay, b.m_ambColorDay, t);
            into.m_lightIntensityDay = Mathf.Lerp(a.m_lightIntensityDay, b.m_lightIntensityDay, t);
            into.m_lightIntensityNight = Mathf.Lerp(a.m_lightIntensityNight, b.m_lightIntensityNight, t);
        }
    }
}
