using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using GhostShot = EtgMultiplayer.GhostShotReplication.GhostShot;
using GhostShotEmitter = EtgMultiplayer.GhostShotReplication.GhostShotEmitter;
using GhostShotReceiveSequenceCore = EtgMultiplayer.GhostShotReplication.GhostShotReceiveSequenceCore;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string GhostDamageSource = "etgm-ghost";
        private HealthHaver ghostDamageTarget;

        internal sealed class GhostShotState
        {
            public readonly Dictionary<uint, GhostShot> ghostShots = new Dictionary<uint, GhostShot>();
            public readonly Dictionary<uint, uint> clientEndedGhostShotSeq = new Dictionary<uint, uint>();
            public readonly Dictionary<int, uint> clientSlotClearedSeq = new Dictionary<int, uint>();
            public readonly Dictionary<SpeculativeRigidbody, GhostShot> ghostShotBodies = new Dictionary<SpeculativeRigidbody, GhostShot>();
            public readonly Dictionary<int, GhostShotEmitter> ghostShotEmitters = new Dictionary<int, GhostShotEmitter>();
            public readonly List<GhostShot> scratchGhostShots = new List<GhostShot>();
            public readonly List<GhostShotFrame> scratchGhostShotFrames = new List<GhostShotFrame>();
            public readonly byte[][] ghostShotStatePackets = new byte[GhostShotWire.MaxStateRecords + 1][];
            public readonly List<GhostShot> scratchGhostShotClear = new List<GhostShot>();
            public uint nextGhostShotId, localGhostShotSequence, ghostShotSampleSequence;
            public bool receivedGhostShotSequenceKnown;
            public float ghostShotTime, nextLocalGhostShotAt, ghostShotSendTimer;
            public int ghostShotStateFrame = -1;
            public long ghostShotIntents, ghostShotHits, ghostShotBlocked;
        }

        private readonly GhostShotState ghostShotState = new GhostShotState();
        private readonly GhostShotReceiveSequenceCore ghostShotReceiveSequence = new GhostShotReceiveSequenceCore();

        // These two instance owners and the declared state fields are reflection anchors.
        internal GhostShotState GhostShotData { get { return ghostShotState; } }
        internal GhostShotReceiveSequenceCore GhostShotSequence { get { return ghostShotReceiveSequence; } }
        internal bool GhostShotSessionStarted { get { return sessionStarted; } }
        internal bool GhostShotClient { get { return IsClient; } }
        internal bool GhostShotGameOver { get { return gameOverRequested; } }
        internal bool GhostShotSettlementPending { get { return settlementPending; } }
        internal bool GhostShotSettlementFinalized { get { return settlementFinalized; } }
        internal int GhostShotClientFloor { get { return myFloor; } }
        internal int GhostShotHostFloor { get { return hostFloorCounter; } }
        internal bool GhostShotHosting { get { return hosting; } }
        internal bool GhostShotLocalDowned { get { return localDowned; } }
        internal int GhostShotDeaths { get { return localVitals.deaths; } }
        internal bool GhostShotCheckpointBlocked { get { return CheckpointLocalBlocked; } }
        internal int GhostShotLocalSlot { get { return mySlot; } }
        internal Color GhostShotColor { get { return GhostFormColor; } }
        internal bool GhostShotVitalsReady() { return LocalVitalsReady(); }
        internal bool GhostShotBackgroundBlocked() { return BackgroundInputGuardActive(); }
        internal bool GhostShotInput(PlayerController player, out BraveInput input) { return TryGetBraveInput(player, out input); }
        internal uint GhostShotBinding() { return LocalOriginBinding(); }
        internal void SendGhostShotIntent(byte[] packet) { SendWorldPacket(packet, manualPeer); }
        internal void BroadcastGhostShotPacket(byte[] packet) { BroadcastWorldPacket(packet); }
        internal bool GhostShotTryPosition(int slot, out Vector2 position) { return TryCoopPosition(slot, out position); }

        internal bool GhostShotOwnerContinues(int slot, System.Guid identity, int episode)
        {
            CoopLife life;
            return CoopSlotConnected(slot) && coopLives.TryGetValue(slot, out life)
                && life.downed && life.identity == identity && life.deaths == episode;
        }

        internal bool GhostShotAcceptOwner(int slot, int episode, out System.Guid identity)
        {
            CoopLife life;
            identity = System.Guid.Empty;
            if (!coopLives.TryGetValue(slot, out life) || !life.downed
                || life.identity != ParticipantForSlot(slot) || life.deaths != episode
                || life.anchorFloor != hostFloorCounter) return false;
            identity = life.identity;
            return true;
        }

        internal bool GhostShotClientOwner(int slot, int episode, out System.Guid identity)
        {
            CoopLife life;
            identity = System.Guid.Empty;
            if (!coopLives.TryGetValue(slot, out life) || !life.downed || life.deaths != episode) return false;
            identity = life.identity;
            return true;
        }

        internal void BindGhostShotCollision(SpeculativeRigidbody body)
        {
            body.OnCollision = GhostShotCollision;
            body.OnTriggerCollision = delegate(SpeculativeRigidbody other, SpeculativeRigidbody self, CollisionData collision) {
                GhostShotCollision(collision);
            };
        }

        internal void ApplyGhostShotDamage(HealthHaver health, float damage, Vector2 velocity, CollisionData collision)
        {
            ghostDamageTarget = health;
            try
            {
                health.ApplyDamage(damage, velocity.normalized, GhostDamageSource,
                    CoreDamageTypes.None, DamageCategory.Normal, false, collision.OtherPixelCollider, false);
            }
            finally { ghostDamageTarget = null; }
        }

        private void TickGhostShots(float deltaTime) { GhostShotReplication.TickGhostShots(this, deltaTime); }
        private void AcceptGhostShotIntent(int slot, GhostShotIntent intent, uint originBinding) { GhostShotReplication.AcceptGhostShotIntent(this, slot, intent, originBinding); }
        private void CreateGhostShotView(GhostShot shot, bool physical) { GhostShotReplication.CreateGhostShotView(this, shot, physical); }
        private void GhostShotCollision(CollisionData collision) { GhostShotReplication.GhostShotCollision(this, collision); }
        private void BroadcastGhostShotState() { GhostShotReplication.BroadcastGhostShotState(this); }
        private void HandleGhostShotState(byte[] packet) { GhostShotReplication.HandleGhostShotState(this, packet); }
        private void HandleGhostShotEnd(byte[] packet) { GhostShotReplication.HandleGhostShotEnd(this, packet); }
        private void EndGhostShot(GhostShot shot, byte outcome) { GhostShotReplication.EndGhostShot(this, shot, outcome); }
        private void ClearGhostShots(int slot = -1) { GhostShotReplication.ClearGhostShots(this, slot); }

        private bool IsGhostDamage(HealthHaver health, string source)
        {
            return ghostDamageTarget == health && source == GhostDamageSource;
        }

        public static bool GhostFinalDamageAllowed(HealthHaver health, float damage, string source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsGhostDamage(health, source)) return true;
            float currentHealth = health.GetCurrentHealth();
            if (!(currentHealth > damage)) return false;
            float remainingHealth = currentHealth - damage;
            if (health.quantizeHealth)
                remainingHealth = BraveMathCollege.QuantizeFloat(remainingHealth, health.quantizedIncrement);
            return Mathf.Clamp(remainingHealth, health.minimumHealth, health.GetMaxHealth()) > 0f;
        }

        public static IEnumerable<CodeInstruction> GhostFinalDamageTranspiler(
            IEnumerable<CodeInstruction> original, ILGenerator generator)
        {
            FieldInfo armorReset = AccessTools.Field(typeof(HealthHaver), "NextDamageIgnoresArmor");
            foreach (CodeInstruction instruction in original)
            {
                yield return new CodeInstruction(instruction);
                if (instruction.opcode != OpCodes.Stfld || !Equals(instruction.operand, armorReset)) continue;
                Label continuation = generator.DefineLabel();
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldarg_3);
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostFinalDamageAllowed"));
                yield return new CodeInstruction(OpCodes.Brtrue, continuation);
                yield return new CodeInstruction(OpCodes.Ret);
                CodeInstruction resume = new CodeInstruction(OpCodes.Nop);
                resume.labels.Add(continuation);
                yield return resume;
            }
        }
    }
}
