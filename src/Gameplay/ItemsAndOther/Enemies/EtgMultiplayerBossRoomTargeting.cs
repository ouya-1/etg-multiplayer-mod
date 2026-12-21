using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallBossRoomTargetingHooks(Harmony h)
        {
            var priest = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PriestWallRoomTranspiler");
            h.Patch(AccessTools.Method(typeof(HighPriestMergoBehavior), "ShootWallBulletScript"), transpiler: priest);
            h.Patch(AccessTools.Method(typeof(HighPriestSimpleMergoBehavior), "ShootWallBulletScript"), transpiler: priest);
            var statue = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StatueRoomTargetTranspiler");
            h.Patch(AccessTools.Method(typeof(BossStatueController), "Update"), transpiler: statue);
            h.Patch(AccessTools.Method(typeof(BossStatuesStompBehavior), "InitPositions"), transpiler: statue);
            h.Patch(AccessTools.Method(typeof(BossStatuesStompBehavior), "UpdatePositions"), transpiler: statue);
        }

        // Seed the search with the caller's bound. Strict comparison keeps a local tie
        // and leaves a wall point exactly eight units away admissible.
        private bool TryCloserBossRoomPeer(RoomHandler room, Vector2 origin, float bestSq,
            bool activeOnly, out Vector2 result)
        {
            result = default(Vector2);
            bool found = false;
            foreach (KeyValuePair<int, Peer> entry in remotePlayers)
            {
                Peer peer = entry.Value;
                if (peer == null || !CoopSlotConnected(entry.Key) || !IsRemoteTargetEligible(entry.Key, peer)
                    || IsSlotDownOrDeadForMastery(entry.Key) || ResolveRemoteTargetRoomReadOnly(peer) != room) continue;
                PlayerVitals pv;
                if (activeOnly && (peer.remoteStealthed || (playerVitals.TryGetValue(entry.Key, out pv) && pv != null && (pv.flags & 2) != 0))) continue;
                float sq = ((Vector2)peer.netPos - origin).sqrMagnitude;
                if (!(sq < bestSq)) continue;
                bestSq = sq;
                result = peer.netPos;
                found = true;
            }
            return found;
        }

        private static bool PriestWallBlockedByRemote(Vector2 origin, AIActor actor)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.hosting || !p.sessionStarted || actor == null || actor.ParentRoom == null) return false;
            Vector2 unused;
            return p.TryCloserBossRoomPeer(actor.ParentRoom, origin, 8f * 8f, false, out unused);
        }

        private static IEnumerable<CodeInstruction> PriestWallRoomTranspiler(IEnumerable<CodeInstruction> original,
            ILGenerator generator, MethodBase __originalMethod)
        {
            var code = new List<CodeInstruction>(original);
            MethodInfo choose = AccessTools.Method(__originalMethod.DeclaringType, "RandomWallPoint");
            for (int i = 0; i + 2 < code.Count; i++)
            {
                if (!Equals(code[i].operand, choose) || code[i + 1].opcode != OpCodes.Stloc_1) continue;
                Label resume = generator.DefineLabel();
                code[i + 2].labels.Add(resume);
                code.InsertRange(i + 2, new[] { new CodeInstruction(OpCodes.Ldloc_1),
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, NativeBehaviorActor),
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "PriestWallBlockedByRemote")),
                    new CodeInstruction(OpCodes.Brfalse, resume), new CodeInstruction(OpCodes.Ret) });
                return code;
            }
            throw new InvalidOperationException("Missing priest wall-point local: " + __originalMethod);
        }

        // Keep the native lookup's local filters and its exact assignment when local wins.
        // A remote winner writes the coordinate here; returning null skips just that assignment.
        private static PlayerController SelectStatueRoomTarget(PlayerController local, BossStatueController statue, bool bank)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.hosting || !p.sessionStarted) return local;
            RoomHandler room = statue.aiActor.GetAbsoluteParentRoom();
            if (room == null) return local;
            if (!p.IsLivingLocalRoomOccupant(local) || local.CurrentRoom != room) local = null;
            Vector2 origin = bank ? statue.Target.Value : statue.GroundPosition;
            float bestSq = local != null ? (local.CenterPosition - origin).sqrMagnitude : float.PositiveInfinity;
            Vector2 position;
            if (!p.TryCloserBossRoomPeer(room, origin, bestSq, bank, out position)) return local;
            if (bank) statue.bulletBank.FixedPlayerPosition = position;
            else statue.Target = position;
            return null;
        }

        private static IEnumerable<CodeInstruction> StatueRoomTargetTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            var code = new List<CodeInstruction>(original);
            bool bank = __originalMethod.DeclaringType == typeof(BossStatueController);
            MethodInfo query = bank
                ? AccessTools.Method(typeof(GameManager), "GetActivePlayerClosestToPoint", new[] { typeof(Vector2), typeof(bool) })
                : AccessTools.Method(typeof(GameManager), "GetPlayerClosestToPoint", new[] { typeof(Vector2) });
            for (int i = 2; i < code.Count; i++)
            {
                if (!Equals(code[i].operand, query)) continue;
                // In both stomp loops the statue loaded for GroundPosition is the current statue.
                CodeInstruction source = code[i - 2];
                if (!bank && (source.opcode != OpCodes.Ldloc_1 ||
                    !Equals(code[i - 1].operand, AccessTools.PropertyGetter(typeof(BossStatueController), "GroundPosition")))) break;
                code.InsertRange(i + 1, new[] { new CodeInstruction(bank ? OpCodes.Ldarg_0 : source.opcode),
                    new CodeInstruction(bank ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "SelectStatueRoomTarget")) });
                return code;
            }
            throw new InvalidOperationException("Missing statue player lookup: " + __originalMethod);
        }
    }
}
