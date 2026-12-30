using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    public static partial class DownedBody
    {
        private static readonly AccessTools.FieldRef<EnemyHud, Vector3> HudReference =
            AccessTools.FieldRefAccess<EnemyHud, Vector3>("m_refPoint");

        // Every client finds the body's networked object itself, without relying on who is dragging it.
        private static Vector3 HudBodyPosition(Player player)
        {
            Vector3 point;
            if (IsPracticeDowned(player))
            {
                if (BodyPoint(practice.Body, out point))
                {
                    return point;
                }
                if (practice.Bag != null)
                {
                    return practice.Bag.transform.position - (Vector3.up * 0.25f);
                }
            }
            else if (local != null && local.Player == player)
            {
                if (BodyPoint(local.Body, out point))
                {
                    return point;
                }
                if (local.Bag != null)
                {
                    return local.Bag.transform.position - (Vector3.up * 0.25f);
                }
            }

            ZDOID bodyId = PublishedZdoId(player, BodyUserKey, BodyIdKey);
            if (bodyId != ZDOID.None)
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(bodyId) : null;
                if (go != null)
                {
                    if (BodyPoint(go.GetComponent<Ragdoll>(), out point))
                    {
                        return point;
                    }
                    return go.transform.position;
                }
            }

            ZDOID bagId = PublishedZdoId(player, BagUserKey, BagIdKey);
            if (bagId != ZDOID.None)
            {
                GameObject bag = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(bagId) : null;
                if (bag != null)
                {
                    return bag.transform.position - (Vector3.up * 0.25f);
                }
            }

            return player.transform.position;
        }

        internal static Vector3 HealthBarBase(Character character)
        {
            Player player = character as Player;
            if (player != null && IsDowned(player))
            {
                return HudBodyPosition(player);
            }
            return character.transform.position;
        }

        private static Vector3 HealthBarHead(Character character)
        {
            Player player = character as Player;
            if (player != null && IsDowned(player))
            {
                // The game adds another 0.3 m above the returned point.
                return HudBodyPosition(player) + (Vector3.up * 0.4f);
            }
            return character.GetHeadPoint();
        }

        private static Vector3 HealthBarPosition(Character character)
        {
            return HealthBarBase(character);
        }

        private static Vector3 HealthBarReference(EnemyHud hud)
        {
            Player viewer = Player.m_localPlayer;
            if (viewer != null && IsDowned(viewer))
            {
                return HudBodyPosition(viewer);
            }
            return HudReference(hud);
        }

        private static bool IsCall(CodeInstruction instruction, string type, string method)
        {
            MethodBase called = instruction.operand as MethodBase;
            return (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                && called != null && called.DeclaringType != null
                && called.DeclaringType.FullName == type && called.Name == method;
        }

        [HarmonyPatch(typeof(EnemyHud), "UpdateHuds")]
        private static class DownedHealthBarPatch
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                List<CodeInstruction> list = new List<CodeInstruction>(instructions);
                int changed = 0;
                foreach (CodeInstruction instruction in list)
                {
                    if (IsCall(instruction, "Character", "GetHeadPoint"))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = AccessTools.Method(typeof(DownedBody), nameof(HealthBarHead));
                        changed++;
                    }
                }
                if (changed != 1)
                {
                    Debug.LogWarning("Valheim Classes found " + changed + " health bar anchors to move to downed bodies.");
                }
                return list;
            }
        }

        [HarmonyPatch(typeof(EnemyHud), "TestShow")]
        private static class DownedHealthBarDistancePatch
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                List<CodeInstruction> list = new List<CodeInstruction>(instructions);
                int positions = 0;
                int references = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    CodeInstruction instruction = list[i];
                    if (i + 1 < list.Count
                        && IsCall(instruction, "UnityEngine.Component", "get_transform")
                        && IsCall(list[i + 1], "UnityEngine.Transform", "get_position"))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = AccessTools.Method(typeof(DownedBody), nameof(HealthBarPosition));
                        list[i + 1].opcode = OpCodes.Nop;
                        list[i + 1].operand = null;
                        positions++;
                    }
                    else if (instruction.opcode == OpCodes.Ldfld
                        && instruction.operand is FieldInfo field
                        && field.DeclaringType == typeof(EnemyHud) && field.Name == "m_refPoint")
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = AccessTools.Method(typeof(DownedBody), nameof(HealthBarReference));
                        references++;
                    }
                }
                if (positions != 1 || references != 1)
                {
                    Debug.LogWarning("Valheim Classes could not fully adjust health bar distance for downed bodies.");
                }
                return list;
            }
        }
    }
}
