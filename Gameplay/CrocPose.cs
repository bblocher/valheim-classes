using System;

namespace ValheimClasses.Gameplay
{
    // The crocodile's movements as plain numbers, so they can be checked outside the game.
    // Each bone gets x (pitch, positive turns the front down), y (yaw), and z (roll) in degrees.
    internal static class CrocPose
    {
        internal const float ChompSeconds = 0.6f;
        internal const float RollSeconds = 0.8f;
        // The death roll sweeps to one side and back across to the other, turning once by the time it reaches each side.
        private const float RollSide = 0.9f;
        private const float RollTurn = 360f;
        // The highest value of sin(2 pi s) * sin(pi s)^2, so the sweep reaches 1 at each side.
        private const float SweepPeak = 0.649519f;

        internal static readonly string[] Bones =
        {
            "root", "roll", "chest", "neck", "head", "jaw", "hips", "tail1", "tail2", "tail3", "tail4", "tail5", "tail6",
            "fl_up", "fl_low", "fl_foot", "fr_up", "fr_low", "fr_foot", "hl_up", "hl_low", "hl_foot", "hr_up", "hr_low", "hr_foot"
        };

        private const int Roll = 1, Chest = 2, Neck = 3, Head = 4, Jaw = 5, Hips = 6, Tail = 7;
        private const int FrontLeft = 13, FrontRight = 16, HindLeft = 19, HindRight = 22;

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

        private static void Add(float[] turn, int bone, float x, float y, float z)
        {
            turn[bone * 3] += x;
            turn[(bone * 3) + 1] += y;
            turn[(bone * 3) + 2] += z;
        }

        /// <summary>Fills in every bone's turn and the body's shift for one moment.</summary>
        /// <param name="time">Seconds, for the slow idle motion and swimming.</param>
        /// <param name="stride">The walk cycle in radians, advanced by distance covered.</param>
        /// <param name="move">How much it is walking, 0 to 1.</param>
        /// <param name="swim">How much it is swimming, 0 to 1.</param>
        /// <param name="chomp">Seconds into a bite, or negative.</param>
        /// <param name="roll">Seconds into a death roll, or negative.</param>
        /// <param name="turn">Three angles for every bone.</param>
        /// <param name="shift">The body's offset: right, up, forward.</param>
        internal static void Pose(float time, float stride, float move, float swim, float chomp, float roll, float[] turn, float[] shift)
        {
            Array.Clear(turn, 0, turn.Length);
            shift[0] = 0f;
            shift[1] = 0f;
            shift[2] = 0f;
            float land = 1f - swim;
            float idle = (1f - move) * land;

            // Resting: a slow breath, a lazy tail, and now and then the basking gape.
            shift[1] += 0.008f * Sin(time * 1.6f) * idle;
            Add(turn, Head, 1.5f * Sin(time * 0.7f) * idle, 7f * Sin(time * 0.31f) * idle, 0f);
            float gape = Smooth((Sin(time * 0.55f) - 0.72f) / 0.2f) * idle;
            Add(turn, Head, -9f * gape, 0f, 0f);
            Add(turn, Jaw, 2f + (22f * gape), 0f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float sway = 4.5f * Sin((time * 0.8f) - (i * 0.55f)) * idle;
                float walk = (4f + (1.6f * i)) * Sin(stride - (i * 0.65f)) * move * land;
                float paddle = (7f + (3.2f * i)) * Sin((time * 6f) - (i * 0.75f)) * swim;
                Add(turn, Tail + i, 0f, sway + walk + paddle + 3f * idle, 0f);
            }

            // Walking: diagonal pairs of legs, and the body snaking between them.
            float wave = Sin(stride) * move * land;
            Add(turn, Chest, 0f, 6f * wave, 0f);
            Add(turn, Neck, 0f, -4f * wave, 0f);
            Add(turn, Head, 0f, -3f * wave, 0f);
            Add(turn, Hips, 0f, -7f * wave, 0f);
            shift[1] += 0.018f * Math.Abs((float)Math.Cos(stride)) * move * land;
            Leg(turn, FrontLeft, -1f, stride, move * land);
            Leg(turn, HindRight, 1f, stride, move * land);
            Leg(turn, FrontRight, 1f, stride + (float)Math.PI, move * land);
            Leg(turn, HindLeft, -1f, stride + (float)Math.PI, move * land);

            // Swimming: legs laid back along the body while the whole animal snakes through the water.
            if (swim > 0f)
            {
                Add(turn, Chest, 0f, 5f * Sin((time * 6f) + 1.4f) * swim, 0f);
                Add(turn, Hips, 0f, -7f * Sin((time * 6f) + 0.7f) * swim, 0f);
                Add(turn, Head, -5f * swim, -4f * Sin((time * 6f) + 1.4f) * swim, 0f);
                Tuck(turn, swim);
            }

            if (chomp >= 0f && chomp < ChompSeconds)
            {
                // Rear the head and gape, throw the body forward, snap, and settle.
                float open = chomp < 0.22f ? Smooth(chomp / 0.18f) : 1f - Smooth((chomp - 0.22f) / 0.07f);
                float lunge = chomp < 0.3f ? Smooth(chomp / 0.26f) : 1f - Smooth((chomp - 0.34f) / 0.26f);
                float jolt = chomp > 0.29f && chomp < 0.46f ? Sin((chomp - 0.29f) * 55f) * (0.46f - chomp) * 6f : 0f;
                shift[2] += 0.42f * lunge;
                shift[1] += 0.06f * lunge;
                Add(turn, Chest, -5f * open, 0f, 0f);
                Add(turn, Neck, -7f * open, jolt * 9f, 0f);
                Add(turn, Head, -19f * open, jolt * 8f, jolt * 12f);
                Add(turn, Jaw, 40f * open, 0f, 0f);
                for (int i = 0; i < 6; i++)
                {
                    Add(turn, Tail + i, 0f, 9f * lunge * Sin((chomp * 14f) - (i * 0.7f)), 0f);
                }

                // The feet stay back while the body drives forward over them.
                Reach(turn, -0.9f * lunge);
            }

            if (roll >= 0f && roll < RollSeconds)
            {
                float k = roll / RollSeconds;
                // Right first, spinning clockwise seen from behind, then across to the left the other way, then back to the middle.
                // The sweep and its speed are zero at both ends, so a following roll starts without a jump.
                float lobe = Sin(k * (float)Math.PI);
                float sweep = Sin(k * (float)Math.PI * 2f) * lobe * lobe / SweepPeak;
                float held = Smooth(k / 0.12f) * (1f - Smooth((k - 0.86f) / 0.14f));
                float open = roll < 0.12f ? Smooth(roll / 0.07f) * (1f - Smooth((roll - 0.08f) / 0.04f)) : 0f;
                Add(turn, Roll, 0f, 5f * Sin(k * 19f) * held, -RollTurn * sweep);
                shift[0] += RollSide * sweep;
                shift[1] += 0.27f * held;
                shift[2] += 0.3f * held;
                Add(turn, Jaw, 30f * open, 0f, 0f);
                Add(turn, Head, -10f * open, 9f * Sin(roll * 34f) * held, 0f);
                Add(turn, Chest, 0f, 8f * Sin(roll * 25f) * held, 0f);
                Add(turn, Hips, 0f, -11f * Sin((roll * 25f) - 1f) * held, 0f);
                for (int i = 0; i < 6; i++)
                {
                    Add(turn, Tail + i, 3f * held * Sin((roll * 21f) - i), 13f * held * Sin((roll * 25f) - (i * 0.85f) - 2f), 0f);
                }

                Tuck(turn, held * 0.85f);
            }
        }

        // One leg's step: swing forward while lifted, then push back with the foot on the ground.
        private static void Leg(float[] turn, int up, float side, float phase, float amount)
        {
            float swing = Sin(phase) * 24f * amount;
            float lift = Math.Max(0f, (float)Math.Cos(phase)) * 17f * amount;
            Add(turn, up, 0f, -side * swing, side * lift);
            Add(turn, up + 2, 0f, side * swing, -side * lift);
        }

        private static void Reach(float[] turn, float amount)
        {
            int[] legs = { FrontLeft, FrontRight, HindLeft, HindRight };
            for (int i = 0; i < legs.Length; i++)
            {
                float side = (i & 1) == 0 ? -1f : 1f;
                float swing = 26f * amount;
                Add(turn, legs[i], 0f, -side * swing, 0f);
                Add(turn, legs[i] + 2, 0f, side * swing, 0f);
            }
        }

        private static void Tuck(float[] turn, float amount)
        {
            int[] legs = { FrontLeft, FrontRight, HindLeft, HindRight };
            for (int i = 0; i < legs.Length; i++)
            {
                float side = (i & 1) == 0 ? -1f : 1f;
                Add(turn, legs[i], 0f, side * (i < 2 ? 68f : 55f) * amount, -side * 12f * amount);
                Add(turn, legs[i] + 1, 0f, side * 22f * amount, 0f);
            }
        }
    }
}
