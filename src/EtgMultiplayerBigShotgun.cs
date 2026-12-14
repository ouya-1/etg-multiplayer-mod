using System;
using System.Runtime.InteropServices;
using System.Collections;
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
        [StructLayout(LayoutKind.Explicit)]
        private struct BigShotgunBytes
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Put32(byte[] packet, int at)
            {
                packet[at] = b0;
                packet[at + 1] = b1;
                packet[at + 2] = b2;
                packet[at + 3] = b3;
            }
        }

        private const byte BigShotgunEnvironmentKind = 18;
        private static readonly MethodInfo BigShotgunCreateCopy = AccessTools.Method(typeof(BigShotgunController), "CreateEmptySprite");
        private static readonly MethodInfo BigShotgunSuck = AccessTools.Method(typeof(BigShotgunController), "HandleEnemySuck");
        [ThreadStatic] private static Transform bigShotgunConfirmedCopy;

        private sealed class PendingBigShotgun
        {
            internal int Enemy;
            internal BigShotgunController Controller;
            internal Transform Copy;
        }

        private readonly Dictionary<uint, PendingBigShotgun> pendingBigShotgun = new Dictionary<uint, PendingBigShotgun>();
        private readonly HashSet<int> bigShotgunClientTargets = new HashSet<int>();
        private readonly HashSet<int> bigShotgunConsumedEnemies = new HashSet<int>();

        private void InstallBigShotgunHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BigShotgunController), "LateUpdate"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BigShotgunTargetsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BigShotgunController), "ProcessEnemy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BigShotgunProcessEnemyPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BigShotgunTargetsTranspiler"));
            harmony.Patch(BigShotgunCreateCopy,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BigShotgunCreateCopyPrefix"));
        }

        public static IEnumerable<CodeInstruction> BigShotgunTargetsTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo query = AccessTools.Method(typeof(RoomHandler), "ApplyActionToNearbyEnemies",
                new Type[] { typeof(Vector2), typeof(float), typeof(Action<AIActor, float>) });
            FieldInfo gun = AccessTools.Field(typeof(BigShotgunController), "m_gun");
            MethodInfo erase = AccessTools.Method(typeof(AIActor), "EraseFromExistence", new Type[] { typeof(bool) });
            foreach (CodeInstruction instruction in original)
            {
                bool enemyAction = instruction.Calls(query);
                if (!enemyAction && !instruction.Calls(erase)) { yield return instruction; continue; }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                yield return new CodeInstruction(OpCodes.Ldfld, gun);
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), enemyAction ? "BigShotgunEnemyAction" : "EraseNativeBigShotgunEnemy"));
            }
        }

        public static void BigShotgunEnemyAction(RoomHandler room, Vector2 position, float radius,
            Action<AIActor, float> action, Gun gun)
        {
            PlayerLifeOrbBurstEnemyAction(room, position, radius, action, gun.CurrentOwner as PlayerController);
        }

        public static bool BigShotgunProcessEnemyPrefix(BigShotgunController __instance, AIActor target, Gun ___m_gun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || ___m_gun.CurrentOwner != GameManager.Instance.PrimaryPlayer) return true;
            if (Array.IndexOf(__instance.TargetEnemies, target.EnemyGuid) < 0) return true;
            int id = plugin.EnemyIdForActor(target);
            if (!plugin.IsClient) return id < 0 || plugin.bigShotgunConsumedEnemies.Add(id);
            if (id >= 0 && plugin.LocalVitalsReady()) plugin.RequestBigShotgun(__instance, target, ___m_gun, id);
            return false;
        }

        public static bool BigShotgunCreateCopyPrefix(ref Transform __result)
        {
            if (bigShotgunConfirmedCopy == null) return true;
            __result = bigShotgunConfirmedCopy;
            bigShotgunConfirmedCopy = null;
            __result.gameObject.SetActive(true);
            return false;
        }

        private void RequestBigShotgun(BigShotgunController controller, AIActor target, Gun gun, int id)
        {
            if (!TransportReady || !HasManualPeer || pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity
                || bigShotgunClientTargets.Contains(id)) return;
            PlayerController owner = (PlayerController)gun.CurrentOwner;
            Transform copy = (Transform)BigShotgunCreateCopy.Invoke(controller, new object[] { target });
            copy.gameObject.SetActive(false);
            uint transaction = ++environmentRequestCounter;
            if (transaction == 0) transaction = ++environmentRequestCounter;
            pendingBigShotgun.Add(transaction, new PendingBigShotgun { Enemy = id, Controller = controller, Copy = copy });
            bigShotgunClientTargets.Add(id);
            byte[] packet = new byte[EnvironmentPacketSize];
            new BigShotgunBytes { Word = unchecked((uint)(Magic)) }.Put32(packet, 0);
            packet[4] = MsgEnvironmentState; packet[5] = mySlot; packet[7] = ProtocolRevision;
            new BigShotgunBytes { Word = unchecked((uint)(id)) }.Put32(packet, 8);
            new BigShotgunBytes { Word = transaction }.Put32(packet, 12);
            new BigShotgunBytes { Single = owner.CenterPosition.x }.Put32(packet, 16);
            new BigShotgunBytes { Single = owner.CenterPosition.y }.Put32(packet, 20);
            packet[24] = EnvironmentTrapRequest; packet[25] = BigShotgunEnvironmentKind;
            new BigShotgunBytes { Word = unchecked((uint)(owner.CurrentRoom.area.basePosition.x)) }.Put32(packet, 28);
            new BigShotgunBytes { Word = unchecked((uint)(owner.CurrentRoom.area.basePosition.y)) }.Put32(packet, 32);
            new BigShotgunBytes { Single = controller.SuckRadius }.Put32(packet, 36);
            DispatchEnvironmentRequest(packet, id, transaction);
        }

        private static bool ValidBigShotgunRequest(byte[] packet, byte revision)
        {
            return ValidBigShotgunRequestSlice(new PacketSlice(packet), revision);
        }

        private static bool ValidBigShotgunRequestSlice(PacketSlice packet, byte revision)
        {
            return packet.Length == EnvironmentPacketSize
                && packet.ReadUInt32(0) == Magic && packet[4] == MsgEnvironmentState
                && packet[5] >= 1 && packet[5] <= 3 && packet[6] == 0 && packet[7] == revision
                && packet.ReadInt32(8) >= 0 && packet.ReadInt32(8) <= ushort.MaxValue
                && packet.ReadUInt32(12) != 0 && IsFinite(packet.ReadSingle(16))
                && IsFinite(packet.ReadSingle(20)) && packet[24] == EnvironmentTrapRequest
                && packet[25] == BigShotgunEnvironmentKind && packet[26] == 0 && packet[27] == 0
                && IsFinite(packet.ReadSingle(36));
        }

        private bool CurrentBigShotgunOwner(PendingEnvironmentRequest request, Peer connection)
        {
            Peer owner;
            return peers.TryGetValue(request.source, out owner) && owner != null && owner == connection
                && owner.assignedSlot == request.slot && owner.originBinding == request.bigShotgunBinding
                && owner.connectionGeneration == request.connectionGeneration;
        }

        private byte ApplyBigShotgunRequest(byte[] packet, int slot)
        {
            int id = BitConverter.ToInt32(packet, 8);
            EnemyState enemy;
            if (!enemyStates.TryGetValue(id, out enemy) || enemy.floor != hostFloorCounter || enemy.actor == null
                || bigShotgunConsumedEnemies.Contains(id)) return EnvironmentAckUnknown;
            Gun template = (Gun)PickupObjectDatabase.GetById(601);
            BigShotgunController controller = template.GetComponent<BigShotgunController>();
            AIActor actor = enemy.actor;
            if (Array.IndexOf(controller.TargetEnemies, actor.EnemyGuid) < 0) return EnvironmentAckUnknown;
            RoomHandler room = actor.ParentRoom;
            if (room == null || room.area.basePosition.x != BitConverter.ToInt32(packet, 28)
                || room.area.basePosition.y != BitConverter.ToInt32(packet, 32)) return EnvironmentAckUnknown;
            Vector2 origin = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            float radius = BitConverter.ToSingle(packet, 36);
            if (!IsFinite(radius)
                || (radius >= 0f && (actor.CenterPosition - origin).sqrMagnitude >= radius * radius))
                return EnvironmentAckUnknown;
            bigShotgunConsumedEnemies.Add(id);
            EraseBigShotgunEnemy(actor, true, slot);
            return EnvironmentAckApplied;
        }

        public static void EraseNativeBigShotgunEnemy(AIActor actor, bool suppressDeathSounds, Gun gun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && gun.CurrentOwner == GameManager.Instance.PrimaryPlayer)
                plugin.EraseBigShotgunEnemy(actor, suppressDeathSounds, 0);
            else actor.EraseFromExistence(suppressDeathSounds);
        }

        private void EraseBigShotgunEnemy(AIActor actor, bool suppressDeathSounds, int slot)
        {
            int previousSlot = applyingEffectAttributionSlot;
            applyingEffectAttributionSlot = slot;
            try { actor.EraseFromExistence(suppressDeathSounds); }
            finally { applyingEffectAttributionSlot = previousSlot; }
        }

        private void CompleteBigShotgun(uint transaction, byte status)
        {
            PendingBigShotgun pending;
            if (!pendingBigShotgun.TryGetValue(transaction, out pending)) return;
            pendingBigShotgun.Remove(transaction);
            if (status != EnvironmentAckApplied || pending.Controller == null || pending.Copy == null)
            {
                bigShotgunClientTargets.Remove(pending.Enemy);
                if (pending.Copy != null) DestroyBigShotgunSnapshot(pending.Copy);
                return;
            }
            IEnumerator native = (IEnumerator)BigShotgunSuck.Invoke(pending.Controller, new object[] { null });
            IEnumerator scoped = new ScopedNativeIterator<Transform>(native, pending.Copy,
                delegate { return bigShotgunConfirmedCopy; },
                delegate(Transform value) { bigShotgunConfirmedCopy = value; }, null);
            StartCoroutine(ReleaseBigShotgunMaterial(scoped, pending.Copy));
        }

        private static IEnumerator ReleaseBigShotgunMaterial(IEnumerator native, Transform copy)
        {
            Material material = null;
            tk2dSprite image = copy.GetComponentInChildren<tk2dSprite>(true);
            if (image != null && image.renderer != null) material = image.renderer.material;
            try
            {
                while (native.MoveNext()) yield return native.Current;
            }
            finally
            {
                if (material != null) UnityEngine.Object.Destroy(material);
            }
        }

        // Unsent and retry packets have no envelope yet. Never rewrap an old
        // action with a new owner, or drop another environment kind's escrow.
        private void RetireBigShotgunRequests()
        {
            if (pendingBigShotgun.Count == 0) return;
            for (int i = pendingEnvironmentSends.Count - 1; i >= 0; i--)
                if (pendingEnvironmentSends[i][25] == BigShotgunEnvironmentKind) pendingEnvironmentSends.RemoveAt(i);
            foreach (KeyValuePair<uint, PendingBigShotgun> entry in pendingBigShotgun)
            {
                pendingEnvironmentRequests.Remove(entry.Key);
                bigShotgunClientTargets.Remove(entry.Value.Enemy);
                if (entry.Value.Copy != null) DestroyBigShotgunSnapshot(entry.Value.Copy);
            }
            pendingBigShotgun.Clear();
        }

        private void ClearBigShotgun()
        {
            RetireBigShotgunRequests();
            bigShotgunClientTargets.Clear();
            bigShotgunConsumedEnemies.Clear();
        }

        private static void DestroyBigShotgunSnapshot(Transform copy)
        {
            tk2dSprite image = copy.GetComponentInChildren<tk2dSprite>(true);
            if (image != null && image.renderer != null) UnityEngine.Object.Destroy(image.renderer.material);
            UnityEngine.Object.Destroy(copy.gameObject);
        }
    }
}
