using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric timed summons reusing PetService:
    /// - Hammer of Wrath (level 56, op clewrathhammer): floating glowing spirit hammer (20-30 s by Divinity).
    /// - Celestial Knight (level 66, op cleknight): translucent glowing white mounted knight that rides in,
    ///   taunts nearby foes (12 m), and fights for 10-60 s based on Divinity.
    /// </summary>
    internal static class ClericSummons
    {
        internal const int HammerSlot = 19;
        internal const int KnightSlot = 20;
        internal const string HammerLook = "cle_hammer";
        internal const string KnightLook = "cle_knight";
        internal const string HammerStatus = "vc_hammer_wrath";
        internal const string KnightStatus = "vc_celestial_knight";

        internal const float HammerBaseDuration = 20f;
        internal const float HammerBaseHp = 180f;
        internal const float HammerBaseDamage = 30f;

        internal const float KnightMinDuration = 10f;
        internal const float KnightMaxDuration = 60f;
        internal const float KnightBaseHp = 450f;
        internal const float KnightBaseDamage = 38f;
        internal const float KnightTauntRadius = 12f;

        private const string PetLookKey = "vc_pet";
        private static bool hadHammer;
        private static bool hadKnight;
        private static float scanWait;

        internal static bool IsHammer(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Op == "clewrathhammer";
        }

        internal static bool IsKnight(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Op == "cleknight";
        }

        internal static float HammerDuration(Player player)
        {
            return HammerBaseDuration * DivinitySkill.ClericFactor(player);
        }

        internal static float HammerDamage(Player player)
        {
            return HammerBaseDamage * DivinitySkill.ClericFactor(player);
        }

        internal static float KnightDuration(Player player)
        {
            float div = player != null ? DivinitySkill.Level(player) : 0f;
            return Mathf.Lerp(KnightMinDuration, KnightMaxDuration, Mathf.Clamp01(div / 100f));
        }

        internal static float KnightDamage(Player player)
        {
            return KnightBaseDamage * DivinitySkill.ClericFactor(player);
        }

        internal static void CastHammer(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float factor = DivinitySkill.ClericFactor(player);
            float duration = HammerDuration(player);
            float hp = HammerBaseHp * factor;
            float dmg = HammerBaseDamage * factor;

            Statuses.FromSkill(player, HammerStatus, "gold", duration, dmg, skill, true, delegate (ClassStatus st)
            {
                st.Power = dmg;
            });

            hadHammer = true;
            PetService.Request(player, "Wraith", hp, dmg, "spirit", HammerSlot, false, false, HammerLook);
            EffectVisuals.Flash(player.GetCenterPoint() + (player.transform.forward * 1.5f), "spirit", 4f);
        }

        internal static void CastKnight(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float factor = DivinitySkill.ClericFactor(player);
            float duration = KnightDuration(player);
            float hp = KnightBaseHp * factor;
            float dmg = KnightBaseDamage * factor;

            Statuses.FromSkill(player, KnightStatus, "gold", duration, dmg, skill, true, delegate (ClassStatus st)
            {
                st.Power = dmg;
            });

            hadKnight = true;
            PetService.Request(player, "Lox", hp, dmg, "spirit", KnightSlot, false, false, KnightLook);
            EffectVisuals.Flash(player.GetCenterPoint() + (player.transform.forward * 2f), "spirit", 6f);
        }

        internal static void Tick()
        {
            Player local = Player.m_localPlayer;
            if (local != null)
            {
                bool hammerOn = !local.IsDead() && Statuses.Has(local, HammerStatus);
                if (hadHammer && !hammerOn)
                {
                    hadHammer = false;
                    PetService.DismissLook(local, HammerLook);
                }
                else if (hammerOn)
                {
                    hadHammer = true;
                }

                bool knightOn = !local.IsDead() && Statuses.Has(local, KnightStatus);
                if (hadKnight && !knightOn)
                {
                    hadKnight = false;
                    PetService.DismissLook(local, KnightLook);
                }
                else if (knightOn)
                {
                    hadKnight = true;
                }
            }

            scanWait += Time.deltaTime;
            if (scanWait < 0.25f)
            {
                return;
            }

            scanWait = 0f;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer())
                {
                    continue;
                }

                ZNetView view = GameRefs.View(c);
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo == null)
                {
                    continue;
                }

                string look = zdo.GetString(PetLookKey, string.Empty);
                if (look == HammerLook && c.GetComponent<HammerOfWrathLook>() == null)
                {
                    c.gameObject.AddComponent<HammerOfWrathLook>();
                }
                else if (look == KnightLook && c.GetComponent<CelestialKnightLook>() == null)
                {
                    c.gameObject.AddComponent<CelestialKnightLook>();
                }
            }
        }

        internal static Material CreateCelestialMaterial(Color tint, Color emission)
        {
            Shader shader = Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(shader);
            if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 3f);
            }

            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", tint);
            }

            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }

            return mat;
        }
    }

    internal class HammerOfWrathLook : MonoBehaviour
    {
        private Transform hammerRoot;
        private float phase;

        private void Start()
        {
            Character c = GetComponent<Character>();
            if (c != null)
            {
                c.m_name = "Hammer of Wrath";
            }

            Renderer[] existing = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < existing.Length; i++)
            {
                existing[i].enabled = false;
            }

            GameObject root = new GameObject("vc_hammer_wrath_visual");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            hammerRoot = root.transform;

            Material mat = ClericSummons.CreateCelestialMaterial(
                new Color(1f, 0.94f, 0.65f, 0.85f),
                new Color(1f, 0.88f, 0.45f, 1f) * 2.2f);

            bool builtFromItem = false;
            if (ObjectDB.instance != null)
            {
                GameObject itemPrefab = ObjectDB.instance.GetItemPrefab("SledgeIron")
                    ?? ObjectDB.instance.GetItemPrefab("MaceSilver");
                if (itemPrefab != null)
                {
                    Transform attach = itemPrefab.transform.Find("attach");
                    GameObject copy = Object.Instantiate(attach != null ? attach.gameObject : itemPrefab, hammerRoot);
                    StripComponents(copy);
                    copy.transform.localPosition = Vector3.zero;
                    copy.transform.localRotation = Quaternion.Euler(20f, 0f, -15f);
                    copy.transform.localScale = Vector3.one * 1.65f;
                    ApplyMat(copy, mat);
                    builtFromItem = true;
                }
            }

            if (!builtFromItem)
            {
                GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                StripComponents(shaft);
                shaft.transform.SetParent(hammerRoot, false);
                shaft.transform.localScale = new Vector3(0.11f, 0.7f, 0.11f);
                ApplyMat(shaft, mat);

                GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                StripComponents(head);
                head.transform.SetParent(hammerRoot, false);
                head.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                head.transform.localScale = new Vector3(0.65f, 0.34f, 0.34f);
                ApplyMat(head, mat);
            }

            GameObject lightGo = new GameObject("light");
            lightGo.transform.SetParent(hammerRoot, false);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.92f, 0.6f);
            light.range = 6f;
            light.intensity = 2.2f;

            GameObject psGo = new GameObject("sparks");
            psGo.transform.SetParent(hammerRoot, false);
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = 0.75f;
            main.startSpeed = 0.8f;
            main.startSize = 0.1f;
            main.startColor = new Color(1f, 0.94f, 0.6f, 0.85f);
            main.maxParticles = 40;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 16f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.4f;
        }

        private void Update()
        {
            if (hammerRoot == null)
            {
                return;
            }

            phase += Time.deltaTime;
            hammerRoot.localPosition = new Vector3(0f, 1.55f + (Mathf.Sin(phase * 3.4f) * 0.22f), 0f);
            hammerRoot.localRotation = Quaternion.Euler(Mathf.Sin(phase * 4.5f) * 18f, phase * 95f, 0f);
        }

        internal static void StripComponents(GameObject go)
        {
            Component[] all = go.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Component comp = all[i];
                if (comp is Transform || comp is MeshFilter || comp is Renderer)
                {
                    continue;
                }

                Object.Destroy(comp);
            }
        }

        internal static void ApplyMat(GameObject go, Material mat)
        {
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Material[] mats = new Material[rends[i].sharedMaterials.Length];
                for (int m = 0; m < mats.Length; m++)
                {
                    mats[m] = mat;
                }

                rends[i].sharedMaterials = mats;
            }
        }
    }

    internal class CelestialKnightLook : MonoBehaviour
    {
        private Character self;
        private float tauntWait;
        private bool ridingIn;
        private Vector3 rideStart;
        private Vector3 rideEnd;
        private float rideElapsed;
        private const float RideDuration = 0.65f;

        private void Start()
        {
            self = GetComponent<Character>();
            if (self != null)
            {
                self.m_name = "Celestial Knight";
            }

            // Horse-sized translucent glowing white steed.
            transform.localScale = Vector3.one * 0.68f;
            Material glowMat = ClericSummons.CreateCelestialMaterial(
                new Color(0.95f, 0.98f, 1f, 0.62f),
                new Color(0.95f, 0.98f, 1f, 1f) * 2.1f);
            HammerOfWrathLook.ApplyMat(gameObject, glowMat);

            BuildKnightRider(glowMat);

            GameObject lightGo = new GameObject("vc_celestial_light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = Color.white;
            light.range = 9f;
            light.intensity = 2.8f;

            // Ride-in from 6 m behind toward the Cleric's front.
            if (self != null && self.IsOwner())
            {
                rideEnd = transform.position;
                rideStart = rideEnd - (transform.forward * 6f);
                float floor;
                if (ZoneSystem.instance != null && ZoneSystem.instance.FindFloor(rideStart + (Vector3.up * 2f), out floor))
                {
                    rideStart.y = floor;
                }

                transform.position = rideStart;
                ridingIn = true;
                rideElapsed = 0f;
                tauntWait = 0.25f;
            }
        }

        private void BuildKnightRider(Material mat)
        {
            GameObject rider = new GameObject("vc_celestial_rider");
            rider.transform.SetParent(transform, false);
            rider.transform.localPosition = new Vector3(0f, 2.15f, 0.15f);

            // Armored torso
            GameObject torso = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            HammerOfWrathLook.StripComponents(torso);
            torso.transform.SetParent(rider.transform, false);
            torso.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            torso.transform.localScale = new Vector3(0.62f, 0.62f, 0.42f);
            HammerOfWrathLook.ApplyMat(torso, mat);

            // Pauldrons
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject pauldron = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                HammerOfWrathLook.StripComponents(pauldron);
                pauldron.transform.SetParent(rider.transform, false);
                pauldron.transform.localPosition = new Vector3(side * 0.42f, 0.96f, 0f);
                pauldron.transform.localScale = new Vector3(0.32f, 0.28f, 0.32f);
                HammerOfWrathLook.ApplyMat(pauldron, mat);
            }

            // Helmeted head
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            HammerOfWrathLook.StripComponents(head);
            head.transform.SetParent(rider.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.32f, 0.04f);
            head.transform.localScale = new Vector3(0.34f, 0.40f, 0.36f);
            HammerOfWrathLook.ApplyMat(head, mat);

            if (ObjectDB.instance != null)
            {
                AttachItem(rider.transform, "ShieldBlackmetal", new Vector3(-0.55f, 0.72f, 0.25f), Quaternion.Euler(0f, -35f, 0f), 1.15f, mat);
                AttachItem(rider.transform, "SwordSilver", new Vector3(0.55f, 0.85f, 0.35f), Quaternion.Euler(35f, 0f, -15f), 1.25f, mat);
            }
        }

        private static void AttachItem(Transform parent, string prefabName, Vector3 pos, Quaternion rot, float scale, Material mat)
        {
            GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            if (prefab == null)
            {
                return;
            }

            Transform attach = prefab.transform.Find("attach");
            GameObject copy = Object.Instantiate(attach != null ? attach.gameObject : prefab, parent);
            HammerOfWrathLook.StripComponents(copy);
            copy.transform.localPosition = pos;
            copy.transform.localRotation = rot;
            copy.transform.localScale = Vector3.one * scale;
            HammerOfWrathLook.ApplyMat(copy, mat);
        }

        private void Update()
        {
            if (self == null || self.IsDead() || !self.IsOwner())
            {
                return;
            }

            if (ridingIn)
            {
                rideElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(rideElapsed / RideDuration);
                Vector3 pos = Vector3.Lerp(rideStart, rideEnd, 1f - ((1f - t) * (1f - t)));
                transform.position = pos;
                if (t >= 1f)
                {
                    ridingIn = false;
                    PulseTaunt();
                }

                return;
            }

            tauntWait -= Time.deltaTime;
            if (tauntWait <= 0f)
            {
                tauntWait = 1.5f;
                PulseTaunt();
            }
        }

        private void PulseTaunt()
        {
            Player owner = PetService.Owner(self);
            if (owner == null)
            {
                return;
            }

            SkillCast.Taunt(owner, ClericSummons.KnightTauntRadius, self);
        }
    }
}
