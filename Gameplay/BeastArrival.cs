using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Shaggy, the snow leopard, Asksvin, and the menagerie are seen running to their Beastlord before they join.
    // The runners are pictures only, like the Warder's pack: no body to hit, no AI, and no network record.
    // The real animal is asked for where the runner stops. Pack Fusion and the Primal Behemoth never run in.
    internal static class BeastArrival
    {
        internal const string Wolf = "wolf";
        internal const string Bear = "bear";
        internal const string Leopard = "leopard";
        internal const string Lox = "lox";
        internal const string Asksvin = "asksvin";

        private const string RunRpc = "VC_BeastRun";
        private const float RunSeconds = 3f;
        private const float ShakeSeconds = 1.3f;
        private const float WaitSeconds = 2f;

        internal static void Register()
        {
            ZRoutedRpc.instance.Register<long, string>(RunRpc, OnRun);
        }

        /// <summary>Shows everyone the animals running in, then calls back once they have arrived.</summary>
        internal static void Call(Player caller, string[] kinds, System.Action arrived)
        {
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RunRpc, caller.GetPlayerID(), string.Join(",", kinds));
            }

            Waiting waiting = new GameObject("vc-beast-arrival").AddComponent<Waiting>();
            waiting.Caller = caller;
            waiting.Arrived = arrived;
            waiting.Delay = RunSeconds + (System.Array.IndexOf(kinds, Leopard) >= 0 ? ShakeSeconds : 0f);
        }

        private sealed class Waiting : MonoBehaviour
        {
            public Player Caller;
            public System.Action Arrived;
            public float Delay;

            private void Update()
            {
                if (Caller == null || Caller.IsDead())
                {
                    Destroy(gameObject);
                    return;
                }

                Delay -= Time.deltaTime;
                if (Delay <= 0f)
                {
                    Destroy(gameObject);
                    Arrived();
                }
            }
        }

        private static void OnRun(long sender, long ownerId, string list)
        {
            Player owner = null;
            List<Player> players = Player.GetAllPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && players[i].GetPlayerID() == ownerId)
                {
                    owner = players[i];
                }
            }

            if (owner == null || ZNetScene.instance == null || string.IsNullOrEmpty(list))
            {
                return;
            }

            string[] kinds = list.Split(',');
            float linger = RunSeconds + (System.Array.IndexOf(kinds, Leopard) >= 0 ? ShakeSeconds : 0f) + 0.25f;
            for (int i = 0; i < kinds.Length && i < 5; i++)
            {
                string name = kinds[i] == Bear ? "Bjorn" : kinds[i] == Lox ? BeastCompanions.LoxPrefab : kinds[i] == Asksvin ? BeastCompanions.AsksvinPrefab : "Wolf";
                GameObject prefab = ZNetScene.instance.GetPrefab(name);
                if (prefab == null)
                {
                    continue;
                }

                // Built under an inactive holder, so no creature script ever wakes before it is stripped.
                GameObject hold = new GameObject("vc-beast-hold");
                hold.SetActive(false);
                GameObject body = Object.Instantiate(prefab, hold.transform);
                body.name = "vc-beast-runner";
                ShapeBody.Strip(body);

                // The same spots the real animals are spawned on.
                float turn = kinds.Length > 1 ? (i - 2) * 55f : 0f;
                float reach = kinds.Length > 1 ? 4.5f : kinds[i] == Lox ? 4f : 3f;
                float speed = kinds[i] == Lox ? 4.5f : 4.2f;
                Vector3 local = Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0f, reach);
                Vector3 from = owner.transform.position + (owner.transform.rotation * (local.normalized * (reach + (speed * RunSeconds))));
                from.y = Ground(from, owner.transform.position.y);
                body.transform.SetParent(null, false);
                body.transform.position = from;
                Object.DestroyImmediate(hold);
                if (kinds[i] == Leopard)
                {
                    BeastForm.DressRunner(body, prefab);
                }

                body.AddComponent<Runner>().Set(owner, kinds[i], local, from, linger, kinds[i] == Lox ? FootSounds(prefab) : null);
            }
        }

        private static float Ground(Vector3 at, float near)
        {
            RaycastHit hit;
            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
            Vector3 top = new Vector3(at.x, near + 20f, at.z);
            return Physics.Raycast(top, Vector3.down, out hit, 60f, mask) ? hit.point.y : near;
        }

        // The Lox's own footstep clips from the game.
        private static List<AudioClip> FootSounds(GameObject prefab)
        {
            List<AudioClip> clips = new List<AudioClip>();
            FootStep steps = prefab.GetComponent<FootStep>();
            if (steps == null || steps.m_effects == null)
            {
                return clips;
            }

            for (int i = 0; i < steps.m_effects.Count; i++)
            {
                GameObject[] effects = steps.m_effects[i].m_effectPrefabs;
                for (int e = 0; effects != null && e < effects.Length; e++)
                {
                    ZSFX sound = effects[e] != null ? effects[e].GetComponentInChildren<ZSFX>(true) : null;
                    for (int c = 0; sound != null && sound.m_audioClips != null && c < sound.m_audioClips.Length; c++)
                    {
                        if (sound.m_audioClips[c] != null && !clips.Contains(sound.m_audioClips[c]))
                        {
                            clips.Add(sound.m_audioClips[c]);
                        }
                    }
                }
            }

            return clips;
        }

        private sealed class Runner : MonoBehaviour
        {
            private Player owner;
            private string kind;
            private Vector3 local;
            private Vector3 from;
            private float linger;
            private float age;
            private float step;
            private float flurry;
            private int foot;
            private List<AudioClip> sounds;
            private AudioSource voice;
            private Animator[] animators;
            private float look;
            private bool joined;

            public void Set(Player caster, string animal, Vector3 spot, Vector3 start, float seconds, List<AudioClip> footfalls)
            {
                owner = caster;
                kind = animal;
                local = spot;
                from = start;
                linger = seconds;
                sounds = footfalls;
                animators = GetComponentsInChildren<Animator>(true);
                if (kind == Lox)
                {
                    voice = gameObject.AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    voice.dopplerLevel = 0f;
                    voice.spatialBlend = 1f;
                    voice.minDistance = 6f;
                    voice.maxDistance = 45f;
                    voice.rolloffMode = AudioRolloffMode.Linear;
                }
            }

            private void Update()
            {
                age += Time.deltaTime;
                if (owner == null || owner.IsDead() || age > linger + WaitSeconds)
                {
                    Destroy(gameObject);
                    return;
                }

                // Hold the picture until the real animal stands where it stopped, so nothing blinks out and back in.
                if (age > linger)
                {
                    look -= Time.deltaTime;
                    if (look <= 0f)
                    {
                        look = 0.1f;
                        joined = RealArrived();
                    }

                    if (joined)
                    {
                        Destroy(gameObject);
                        return;
                    }
                }

                Vector3 to = owner.transform.position + (owner.transform.rotation * local);
                float along = Mathf.Clamp01(age / RunSeconds);
                Vector3 next = Vector3.Lerp(from, to, along);
                next.y = Ground(next, next.y);
                Vector3 way = along >= 1f ? owner.transform.position - next : to - next;
                way.y = 0f;
                Quaternion face = way.sqrMagnitude > 0.01f ? Quaternion.LookRotation(way) : transform.rotation;
                if (kind == Leopard && along >= 1f)
                {
                    Shake(ref face, next);
                }

                transform.rotation = face;
                transform.position = next;
                if (kind == Lox && along < 1f)
                {
                    Stomp(next);
                }

                Animate(along < 1f ? Vector3.Distance(from, to) / RunSeconds : 0f);
            }

            private bool RealArrived()
            {
                List<Character> all = Character.GetAllCharacters();
                long id = owner.GetPlayerID();
                for (int i = 0; i < all.Count; i++)
                {
                    Character creature = all[i];
                    if (creature == null || creature is Player)
                    {
                        continue;
                    }

                    PetMark mark = creature.GetComponent<PetMark>();
                    if (mark == null || mark.OwnerId != id)
                    {
                        continue;
                    }

                    Vector3 gap = creature.transform.position - transform.position;
                    gap.y = 0f;
                    if (gap.sqrMagnitude < 3f * 3f)
                    {
                        return true;
                    }
                }

                return false;
            }

            // A wet-dog shudder that throws the snow off, strongest in the middle.
            private void Shake(ref Quaternion face, Vector3 at)
            {
                float t = Mathf.Clamp01((age - RunSeconds) / ShakeSeconds);
                float strength = Mathf.Sin(Mathf.PI * t);
                face *= Quaternion.Euler(0f, Mathf.Sin(age * 31f) * 5f * strength, Mathf.Sin(age * 38f) * 17f * strength);
                flurry -= Time.deltaTime;
                if (flurry <= 0f && t < 0.85f)
                {
                    flurry = 0.09f;
                    Vector3 back = at + (Vector3.up * 0.9f) + (face * new Vector3(0f, 0f, Random.Range(-0.8f, 0.6f)));
                    Puff.Burst(back, new Color(0.95f, 0.97f, 1f, 0.95f), 10, 0.09f, -0.4f, 2.6f, 1.1f, 6f, 0.8f);
                }
            }

            // Heavy, uneven footfalls like a small herd, each with a puff of dust.
            private void Stomp(Vector3 at)
            {
                step -= Time.deltaTime;
                if (step > 0f)
                {
                    return;
                }

                step = Random.Range(0.11f, 0.2f);
                foot = (foot + 1) % 4;
                Vector3 paw = new Vector3((foot & 1) == 0 ? -1f : 1f, 0.15f, foot < 2 ? 1.7f : -1.2f);
                Puff.Burst(at + (transform.rotation * paw), new Color(0.55f, 0.46f, 0.34f, 0.55f), 6, 0.35f, 2.2f, 0.9f, 0.45f, 0.6f, 0.9f);
                if (voice != null && sounds != null && sounds.Count > 0)
                {
                    voice.pitch = Random.Range(0.75f, 1.05f);
                    voice.PlayOneShot(sounds[Random.Range(0, sounds.Count)], Random.Range(0.6f, 0.9f));
                }
            }

            private void Animate(float pace)
            {
                for (int i = 0; i < animators.Length; i++)
                {
                    Animator anim = animators[i];
                    if (anim == null || anim.runtimeAnimatorController == null)
                    {
                        continue;
                    }

                    anim.applyRootMotion = false;
                    foreach (AnimatorControllerParameter parameter in anim.parameters)
                    {
                        if (parameter.name == "forward_speed")
                        {
                            anim.SetFloat(parameter.nameHash, pace);
                        }
                        else if (parameter.name == "onGround")
                        {
                            anim.SetBool(parameter.nameHash, true);
                        }
                    }
                }
            }
        }
    }
}
