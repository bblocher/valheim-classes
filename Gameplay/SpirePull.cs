using UnityEngine;
using UnityEngine.Rendering;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The astrolabe drawing the wizard into its sphere, then sending them to an undiscovered spire.
    /// </summary>
    internal class SpirePull : MonoBehaviour
    {
        private const float Seconds = 1.4f;
        private const int Streams = 6;
        private const int Points = 18;

        private static SpirePull running;

        private readonly LineRenderer[] streams = new LineRenderer[Streams];
        private Player player;
        private SpireWorld.Entry spire;
        private Vector3 orb;
        private Vector3 from;
        private Light flash;
        private float started;
        private float doneAt = -1f;

        /// <summary>
        /// True while a wizard is being drawn in or carried away.
        /// </summary>
        internal static bool Busy
        {
            get { return running != null; }
        }

        /// <summary>
        /// Begins drawing the wizard into the sphere.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="orb">The sphere's center.</param>
        /// <param name="spire">The undiscovered spire the wizard is bound for.</param>
        internal static void Begin(Player player, Vector3 orb, SpireWorld.Entry spire)
        {
            if (running != null || player == null)
            {
                return;
            }

            running = new GameObject("vc_spire_pull").AddComponent<SpirePull>();
            running.player = player;
            running.spire = spire;
            running.orb = orb;
            running.from = player.transform.position;
            running.started = Time.time;
            running.Dress();
        }

        private void Dress()
        {
            Material glow = WizardSpire.Glow();
            for (int i = 0; i < Streams && glow != null; i++)
            {
                GameObject go = new GameObject("stream");
                go.transform.SetParent(transform, false);
                LineRenderer line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.sharedMaterial = glow;
                line.startColor = new Color(0.75f, 0.92f, 1f, 0.95f);
                line.endColor = new Color(0.2f, 0.55f, 1f, 0f);
                line.startWidth = 0.09f;
                line.endWidth = 0.02f;
                line.positionCount = Points;
                line.shadowCastingMode = ShadowCastingMode.Off;
                streams[i] = line;
            }

            GameObject light = new GameObject("flash");
            light.transform.SetParent(transform, false);
            light.transform.position = orb;
            flash = light.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(0.45f, 0.75f, 1f);
            flash.range = 14f;
            flash.intensity = 1f;
            ArcaneSounds.Play(ArcaneSounds.Draw(), orb, 0.8f);
        }

        private void Swirl(float progress)
        {
            Vector3 center = player != null ? player.transform.position + Vector3.up : orb;
            for (int i = 0; i < Streams; i++)
            {
                if (streams[i] == null)
                {
                    continue;
                }

                float turn = (i * Mathf.PI * 2f / Streams) + (Time.time * 9f);
                for (int p = 0; p < Points; p++)
                {
                    float t = p / (float)(Points - 1);
                    float angle = turn + (t * 4.5f);
                    float radius = Mathf.Sin(t * Mathf.PI) * Mathf.Lerp(1.5f, 0.4f, progress);
                    Vector3 point = Vector3.Lerp(orb, center, t);
                    point += new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle * 1.7f) * radius * 0.4f, Mathf.Sin(angle) * radius);
                    streams[i].SetPosition(p, point);
                }
            }

            if (flash != null)
            {
                flash.intensity = 1f + (7f * progress * progress * progress);
            }
        }

        private void FixedUpdate()
        {
            if (doneAt >= 0f || player == null || player.IsDead() || player.IsTeleporting())
            {
                return;
            }

            float progress = Mathf.Clamp01((Time.time - started) / Seconds);
            Vector3 point = Vector3.Lerp(from, orb - (Vector3.up * 0.9f), progress * progress);
            Rigidbody body = player.GetComponent<Rigidbody>();
            player.transform.position = point;
            if (body != null)
            {
                body.position = point;
            }

            player.SetVelocity(Vector3.zero);
        }

        private void Update()
        {
            if (player == null || player.IsDead())
            {
                Finish();
                return;
            }

            if (doneAt >= 0f)
            {
                // The discovery message waits until the loading screen is gone.
                if (!player.IsTeleporting())
                {
                    EffectVisuals.Say(player, "You have discovered the " + SpireMap.Label(spire.Biome) + ".");
                    Finish();
                }

                return;
            }

            float progress = Mathf.Clamp01((Time.time - started) / Seconds);
            Swirl(progress);
            if (progress < 1f)
            {
                return;
            }

            if (!ArcaneTravel.Go(player, SpirePortal.Arrival(spire.Position), player.transform.rotation))
            {
                EffectVisuals.Say(player, "The sphere releases you.");
                Finish();
                return;
            }

            SpireMap.Discover(player, spire.Position);
            CallingOrbCooldown.Start(player);
            doneAt = Time.time;
            for (int i = 0; i < Streams; i++)
            {
                if (streams[i] != null)
                {
                    streams[i].enabled = false;
                }
            }
        }

        private void Finish()
        {
            running = null;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (running == this)
            {
                running = null;
            }
        }
    }
}
