using System;

namespace ValheimClasses.Gameplay
{
    // The snow leopard's movements as plain numbers, so they can be checked outside the game.
    // Each bone gets x (pitch, positive turns the front down), y (yaw), and z (roll) in degrees.
    // The legs are solved from where each paw should be, so planted paws stay on the ground and do not slide.
    internal static class LeopardPose
    {
        internal const float SwipeSeconds = 0.75f;

        internal static readonly string[] Bones =
        {
            "root", "body", "hips", "chest", "neck", "head", "jaw", "earl", "earr",
            "tail1", "tail2", "tail3", "tail4", "tail5", "tail6", "tail7", "tail8",
            "fl_up", "fl_low", "fl_foot", "fr_up", "fr_low", "fr_foot", "hl_up", "hl_low", "hl_foot", "hr_up", "hr_low", "hr_foot"
        };

        private const int Body = 1, Hips = 2, Chest = 3, Neck = 4, Head = 5, Jaw = 6, EarLeft = 7, EarRight = 8, Tail = 9;
        private const int FrontLeft = 17, FrontRight = 20, HindLeft = 23, HindRight = 26;
        private const float Degrees = 57.29578f;
        private const float Turn = 6.2831853f;

        private static float Clamp(float v)
        {
            return v < 0f ? 0f : v > 1f ? 1f : v;
        }

        private static float Smooth(float v)
        {
            v = Clamp(v);
            return v * v * (3f - (2f * v));
        }

        private static float Sin(float v)
        {
            return (float)Math.Sin(v);
        }

        private static float Cos(float v)
        {
            return (float)Math.Cos(v);
        }

        private static float Mix(float a, float b, float k)
        {
            return a + ((b - a) * k);
        }

        private static void Add(float[] turn, int bone, float x, float y, float z)
        {
            turn[bone * 3] += x;
            turn[(bone * 3) + 1] += y;
            turn[(bone * 3) + 2] += z;
        }

        /// <summary>How far one full cycle of the legs carries the leopard.</summary>
        /// <param name="run">0 for a walk, 1 for a full run.</param>
        /// <returns>Metres covered in one cycle.</returns>
        internal static float Cycle(float run)
        {
            return Mix(0.9f, 2.3f, Clamp(run));
        }

        /// <summary>Fills in every bone's turn and the body's shift for one moment.</summary>
        /// <param name="rest">Each bone's resting position, three numbers per bone.</param>
        /// <param name="time">Seconds, for breathing, the tail, and looking about.</param>
        /// <param name="stride">The leg cycle, in whole cycles, advanced by distance covered.</param>
        /// <param name="move">How much it is moving, 0 to 1.</param>
        /// <param name="run">0 for a walk, 1 for a full run.</param>
        /// <param name="swipe">Seconds into an attack, or negative.</param>
        /// <param name="side">1 to strike with the right paw, -1 with the left.</param>
        /// <param name="turn">Three angles for every bone.</param>
        /// <param name="shift">The body's offset: right, up, forward.</param>
        internal static void Pose(float[] rest, float time, float stride, float move, float run, float swipe, int side, float[] turn, float[] shift)
        {
            Array.Clear(turn, 0, turn.Length);
            float gallop = run * move;
            float idle = 1f - move;
            float cycle = stride * Turn;

            // The attack: a crouch, a spring onto the prey with a raised paw and open jaws, then settling back.
            float crouch = 0f, spring = 0f, raise = 0f, rake = 0f, gape = 0f;
            if (swipe >= 0f)
            {
                crouch = Smooth(swipe / 0.16f) * (1f - Smooth((swipe - 0.16f) / 0.14f));
                spring = Smooth((swipe - 0.14f) / 0.18f) * (1f - Smooth((swipe - 0.42f) / 0.32f));
                raise = Smooth((swipe - 0.08f) / 0.16f) * (1f - Smooth((swipe - 0.40f) / 0.22f));
                rake = Smooth((swipe - 0.25f) / 0.14f);
                gape = Smooth((swipe - 0.06f) / 0.16f) * (1f - Smooth((swipe - 0.34f) / 0.08f));
            }

            // Breathing while still, a light bob walking, and a bounding rise and fall running.
            float breath = Sin(time * 1.7f);
            shift[0] = 0f;
            shift[1] = (0.005f * breath * idle) + (((0.012f * Sin(cycle * 2f)) - 0.035f) * move * (1f - run))
                + (((0.045f * Sin(cycle + 0.6f)) - 0.06f) * gallop) - (0.11f * crouch) + (0.02f * spring);
            shift[2] = (-0.06f * crouch) + (0.30f * spring);
            float pitch = (5.5f * Sin(cycle + 2.2f) * gallop) + (3f * crouch) - (13f * spring);
            float flex = 6f * Sin(cycle) * gallop;
            Add(turn, Body, pitch, 0f, 1.2f * Sin(cycle) * move * (1f - run));
            Add(turn, Chest, flex + (4f * spring), 2.5f * Sin(cycle) * move * (1f - run), 0f);
            Add(turn, Hips, -flex + (6f * spring), -3f * Sin(cycle) * move * (1f - run), 0f);

            // The head stays level over a moving body, looks about when standing, and drives forward to bite.
            float look = Sin(time * 0.37f) * Sin(time * 0.13f + 1f);
            float nod = (1.5f * breath * idle) + (2.5f * Sin(cycle * 2f + 1f) * move * (1f - run));
            Add(turn, Neck, (-pitch * 0.5f) - (flex * 0.5f) + (7f * gallop) + (10f * crouch) + (12f * spring) + (nod * 0.5f), 17f * look * idle * (1f - raise), 0f);
            Add(turn, Head, (-pitch * 0.5f) - (flex * 0.5f) - (6f * gallop) - (6f * crouch) - (4f * spring) - (nod * 0.3f), 13f * look * idle * (1f - raise), 4f * Sin(time * 0.23f) * idle);
            // Standing and walking, the head is carried high above the shoulders.
            float proud = (1f - gallop) * (1f - Clamp(crouch + spring));
            Add(turn, Neck, -13f * proud, 0f, 0f);
            Add(turn, Head, 12f * proud, 0f, 0f);
            Add(turn, Jaw, (32f * gape) + (3f * gallop * Clamp(Sin(cycle))), 0f, 0f);
            float flick = Smooth((Sin(time * 2.1f) - 0.93f) / 0.07f);
            Add(turn, EarLeft, (-10f * gallop) - (22f * raise), 0f, (-9f * flick * idle) - (10f * raise));
            Add(turn, EarRight, (-10f * gallop) - (22f * raise), 0f, (9f * Smooth((Sin(time * 1.3f + 2f) - 0.94f) / 0.06f) * idle) + (10f * raise));

            // A long heavy tail: it sways and curls at the tip when still, trails in a wave walking, and streams out behind running.
            for (int i = 0; i < 8; i++)
            {
                float yaw = (3.2f + (0.5f * i)) * Sin((time * 1.05f) - (i * 0.55f)) * idle
                    + (4.5f * Sin(cycle - (i * 0.6f)) * move * (1f - run))
                    + (2f * Sin(cycle - (i * 0.5f)) * gallop);
                float lifted = i == 0 ? 17f : i == 1 ? 11f : i == 2 ? 5f : i < 5 ? 1f : -5f;
                float wave = (3.5f * Sin(cycle - (i * 0.7f)) * gallop) + (i >= 6 ? 5f * Sin((time * 1.6f) - i) * idle : 0f);
                float level = i == 0 ? -pitch - flex : 0f;
                Add(turn, Tail + i, (lifted * gallop) + wave + (level * 0.6f) + (i == 0 ? 8f * spring : 0f), yaw, 0f);
            }

            Legs(rest, stride, move, run, crouch, raise, rake, side, pitch, flex, turn, shift);
        }

        private static void Legs(float[] rest, float stride, float move, float run, float crouch, float raise, float rake, int side, float pitch, float flex, float[] turn, float[] shift)
        {
            float duty = Mix(0.64f, 0.34f, run);
            float reach = duty * Cycle(run);
            float lift = Mix(0.11f, 0.19f, run);
            for (int leg = 0; leg < 4; leg++)
            {
                int up = leg == 0 ? FrontLeft : leg == 1 ? FrontRight : leg == 2 ? HindLeft : HindRight;
                bool front = leg < 2;

                // Walking puts the feet down one at a time; running pairs the hind feet, then the front.
                float offset = leg == 0 ? Mix(0.25f, 0.60f, run) : leg == 1 ? Mix(0.75f, 0.50f, run) : leg == 2 ? 0f : Mix(0.5f, 0.12f, run);
                float u = stride + offset;
                u -= (float)Math.Floor(u);
                float ahead, high = 0f, curl = 0f;
                if (u < duty)
                {
                    // Planted: the paw goes back exactly as fast as the body goes forward.
                    ahead = reach * (0.5f - (u / duty));
                }
                else
                {
                    float t = (u - duty) / (1f - duty);
                    ahead = reach * (Smooth(t) - 0.5f);
                    float arc = Sin((float)Math.PI * t);
                    high = lift * arc;
                    curl = Mix(30f, 45f, run) * arc * (front ? 1f : 0.7f);
                }

                int foot = (up + 2) * 3;
                float z = rest[foot + 2] + (ahead * move);
                float y = rest[foot + 1] + (high * move) + (curl > 0f ? 0.05f * (curl / 45f) * move : 0f);
                curl *= move;
                if (front && raise > 0f && (leg == 1) == (side > 0))
                {
                    // The striking paw goes up and out, then rakes down in front.
                    z = Mix(z, rest[foot + 2] + shift[2] + Mix(0.36f, 0.46f, rake), raise);
                    y = Mix(y, rest[foot + 1] + Mix(0.58f, 0.22f, rake), raise);
                    curl = Mix(curl, Mix(-35f, 25f, rake), raise);
                }
                else if (!front)
                {
                    z += 0.02f * crouch;
                }

                Solve(rest, up, front ? Chest : Hips, z, y, curl, pitch, front ? turn[Chest * 3] : turn[Hips * 3], turn, shift);
            }
        }

        // Bends one leg so its wrist or hock lands on the wanted spot, keeping the knee or elbow on its natural side.
        private static void Solve(float[] rest, int up, int parent, float wantZ, float wantY, float curl, float bodyPitch, float parentPitch, float[] turn, float[] shift)
        {
            int b = Body * 3, p = parent * 3, u = up * 3, l = (up + 1) * 3, f = (up + 2) * 3;
            float py = rest[p + 1] - rest[b + 1], pz = rest[p + 2] - rest[b + 2];
            float jy = rest[u + 1] - rest[p + 1], jz = rest[u + 2] - rest[p + 2];
            Rotate(parentPitch, ref jz, ref jy);
            float sy = py + jy, sz = pz + jz;
            Rotate(bodyPitch, ref sz, ref sy);
            sy += rest[b + 1] + shift[1];
            sz += rest[b + 2] + shift[2];

            float ay = rest[l + 1] - rest[u + 1], az = rest[l + 2] - rest[u + 2];
            float cy = rest[f + 1] - rest[l + 1], cz = rest[f + 2] - rest[l + 2];
            float first = (float)Math.Sqrt((ay * ay) + (az * az));
            float second = (float)Math.Sqrt((cy * cy) + (cz * cz));
            float dy = wantY - sy, dz = wantZ - sz;
            float length = (float)Math.Sqrt((dy * dy) + (dz * dz));
            float reach = Math.Max(Math.Abs(first - second) + 0.001f, Math.Min(first + second - 0.001f, length));
            float toward = (float)Math.Atan2(dy, dz);
            float inner = (float)Math.Acos(Math.Max(-1f, Math.Min(1f, ((first * first) + (reach * reach) - (second * second)) / (2f * first * reach))));
            float bend = ((az * (ay + cy)) - (ay * (az + cz))) > 0f ? -1f : 1f;
            float upper = toward + (bend * inner);
            float kneeY = sy + (first * Sin(upper)), kneeZ = sz + (first * Cos(upper));
            float lower = (float)Math.Atan2(sy + (reach * Sin(toward)) - kneeY, sz + (reach * Cos(toward)) - kneeZ);

            float above = bodyPitch + parentPitch;
            float one = Wrap(((float)Math.Atan2(ay, az) - upper) * Degrees - above);
            float two = Wrap(((float)Math.Atan2(cy, cz) - lower) * Degrees - above - one);
            turn[u] = one;
            turn[l] = two;
            turn[f] = curl - above - one - two;
        }

        // Turns a point in the up and forward plane the same way a positive pitch does.
        private static void Rotate(float degrees, ref float z, ref float y)
        {
            float a = degrees / Degrees;
            float ny = (y * Cos(a)) - (z * Sin(a));
            float nz = (y * Sin(a)) + (z * Cos(a));
            y = ny;
            z = nz;
        }

        private static float Wrap(float degrees)
        {
            while (degrees > 180f)
            {
                degrees -= 360f;
            }

            while (degrees < -180f)
            {
                degrees += 360f;
            }

            return degrees;
        }
    }
}
