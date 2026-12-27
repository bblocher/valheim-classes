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
        // The body's middle above the feet, and the shrunk size for each meter of the sphere's radius.
        private const float BodyMiddle = 0.9f;
        private const float SizePerRadius = 0.7f;
        // Longer than the game ever holds a teleport, so nobody stays held or shrunk if one never finishes.
        private const float GiveUpSeconds = 30f;

        private static SpirePull running;

        private readonly LineRenderer[] streams = new LineRenderer[Streams];
        private Player player;
        private SpireWorld.Entry spire;
        private Vector3 orb;
        private Vector3 from;
        private Light flash;
        private float started;
        private float doneAt = -1f;
        private float endSize;
        private float size = 1f;
        private Vector3 destination;
        private bool departed;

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
        /// <param name="radius">The sphere's radius, which sets how small the wizard becomes.</param>
        /// <param name="spire">The undiscovered spire the wizard is bound for.</param>
        internal static void Begin(Player player, Vector3 orb, float radius, SpireWorld.Entry spire)
        {
            if (running != null || player == null)
            {
                return;
            }

            running = new GameObject("vc_spire_pull").AddComponent<SpirePull>();
            running.player = player;
            running.spire = spire;
            running.orb = orb;
            running.endSize = Mathf.Clamp(radius * SizePerRadius, 0.15f, 1f);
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
            Vector3 center = player != null ? player.transform.position + (Vector3.up * size) : orb;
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
            try
            {
                Carry();
            }
            catch
            {
                Finish();
                throw;
            }
        }

        private void Carry()
        {
            if (player == null || player.IsDead())
            {
                return;
            }

            float progress = Mathf.Clamp01((Time.time - started) / Seconds);
            if (doneAt < 0f)
            {
                if (!player.IsTeleporting())
                {
                    Hold(Vector3.Lerp(from, Seat(size), progress * progress));
                }
            }
            else if (!departed && player.IsTeleporting() && !Departed())
            {
                // Stay inside the sphere while the screen darkens.
                Hold(Seat(size));
            }
        }

        // Where the feet go so a body of this size is centred on the sphere.
        private Vector3 Seat(float scale)
        {
            return orb - (Vector3.up * (BodyMiddle * scale));
        }

        private void Hold(Vector3 point)
        {
            Rigidbody body = player.GetComponent<Rigidbody>();
            player.transform.position = point;
            if (body != null)
            {
                body.position = point;
            }

            player.SetVelocity(Vector3.zero);
        }

        // True once the game has moved the wizard away from the sphere.
        private bool Departed()
        {
            Vector3 at = player.transform.position;
            return Vector3.Distance(at, Seat(size)) > 3f || Vector3.Distance(at, destination) < 0.5f;
        }

        private void Update()
        {
            try
            {
                Advance();
            }
            catch
            {
                Finish();
                throw;
            }
        }

        private void Advance()
        {
            if (player == null || player.IsDead() || Time.time - started > GiveUpSeconds)
            {
                Finish();
                return;
            }

            if (doneAt >= 0f)
            {
                // Normal size again as soon as the wizard has left for the spire.
                if (!departed && (!player.IsTeleporting() || Departed()))
                {
                    departed = true;
                    SphereShrink.Release(player);
                }

                // The discovery message waits until the loading screen is gone.
                if (!player.IsTeleporting())
                {
                    EffectVisuals.Say(player, "You have discovered the " + SpireMap.Label(spire.Biome) + ".");
                    Finish();
                }

                return;
            }

            float progress = Mathf.Clamp01((Time.time - started) / Seconds);
            size = Mathf.SmoothStep(1f, endSize, progress);
            SphereShrink.Set(player, size);
            Swirl(progress);
            if (progress < 1f)
            {
                return;
            }

            destination = SpirePortal.Arrival(spire.Position);
            if (!ArcaneTravel.Go(player, destination, player.transform.rotation))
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
            SphereShrink.Release(player);
            running = null;
            Destroy(gameObject);
        }

        // Also runs on logout and scene changes, and if something else destroys the pull.
        private void OnDestroy()
        {
            SphereShrink.Release(player);
            if (running == this)
            {
                running = null;
            }
        }
    }
}
