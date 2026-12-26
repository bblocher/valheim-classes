using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Where a summon was called from, and which way the caller faced then. Runners and the animals they stand for
    // are placed from it, so walking during the cast drags nothing along.
    internal sealed class SummonSpot
    {
        internal Vector3 Position;
        internal Vector3 Forward;

        internal static SummonSpot Of(Player player)
        {
            return At(player.transform.position, player.transform.forward);
        }

        internal static SummonSpot At(Vector3 position, Vector3 forward)
        {
            forward.y = 0f;
            return new SummonSpot { Position = position, Forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward };
        }
    }
}
