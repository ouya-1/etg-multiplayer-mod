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
            if (!TransportReady || !HasManualPeer || environmentState.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity
                || bigShotgunClientTargets.Contains(id)) return;
            PlayerController owner = (PlayerController)gun.CurrentOwner;
            Transform copy = (Transform)BigShotgunCreateCopy.Invoke(controller, new object[] { target });
            copy.gameObject.SetActive(false);
            uint transaction = ResolveEnvironmentTransaction();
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
            int previousSlot = BeginEffectAttributionScope(slot);
            try { actor.EraseFromExistence(suppressDeathSounds); }
            finally { EndEffectAttributionScope(previousSlot); }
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
            for (int i = environmentState.pendingEnvironmentSends.Count - 1; i >= 0; i--)
                if (environmentState.pendingEnvironmentSends[i][25] == BigShotgunEnvironmentKind) environmentState.pendingEnvironmentSends.RemoveAt(i);
            foreach (KeyValuePair<uint, PendingBigShotgun> entry in pendingBigShotgun)
            {
                environmentState.pendingEnvironmentRequests.Remove(entry.Key);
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

        // Non-owning adapter. Every mutable lease, source clock and native visual belongs to this plugin.
        internal struct PlayerShotLeasePort
        {
            private readonly EtgMultiplayerPlugin p;
            internal PlayerShotLeasePort(EtgMultiplayerPlugin p) { this.p = p; }
            internal bool Started { get { return p.sessionStarted; } }
            internal Guid Session { get { return p.wireSessionId; } }
            internal uint Epoch { get { return p.sessionEpoch; } }
            internal object Lifetime { get { return p.playerShotLifetime; } }
            internal bool Client { get { return p.IsClient; } }
            internal PeerHandle Host { get { return p.manualPeer; } }
            internal int Floor { get { return p.IsClient ? p.myFloor : p.hostFloorCounter; } }
            internal int Slot { get { return p.IsClient ? p.mySlot : 0; } }
            internal bool Blocked { get { return p.ClientRecoveryBlocked; } }
            internal uint Binding { get { return p.currentEnvelopeBinding; } }
            internal PlayerShotOwnerLease Local { get { return p.localPlayerShotOwner; } }
            internal const uint WireMagic = Magic;
            internal const byte Revision = ProtocolRevision, Shots = MsgPlayerShots, Ends = MsgPlayerShotEnds;
            internal const int Records = PlayerShotRecordSize, Peers = MaxPeers;
            internal Peer PeerAt(int slot) { return p.PlayerShotPeer(slot); }
            internal bool Find(int slot, out PlayerShotOwnerLease lease) { return p.playerShotOwners.TryGetValue(slot, out lease); }
            internal void Install(int slot, PlayerShotOwnerLease lease) { p.playerShotOwners[slot] = lease; }
            internal void Retire(int slot, PlayerShotOwnerLease lease) { p.RetirePlayerShotOwner(slot, lease); }
            internal uint LocalBinding() { return p.LocalOriginBinding(); }
            internal void Bind(int floor, int slot, uint binding)
            {
                p.localPlayerShots.Clear();
                p.pendingPlayerShotReplays.Clear();
                p.pendingPlayerShotEnds.Clear();
                p.playerShotSourceClock.BindLocalLease(p.wireSessionId, p.sessionEpoch, floor, slot, binding,
                    p.playerShotLifetime, p.IsClient, p.manualPeer);
                p.playerShotLifecycleCounters.WakeSnapshots();
            }
            internal uint NextSequence() { if (++p.playerShotSequence == 0) ++p.playerShotSequence; return p.playerShotSequence; }
        }
        private PlayerShotLeasePort ShotLeasePort { get { return new PlayerShotLeasePort(this); } }

        // Plan #215 C2.1: the bounded per-slot operation record.  It is rebuilt only from the
        // footer's existing phase / operationId / flags bytes (C1): no wire field, byte or opcode
        // is added and the protocol revision is untouched.  The record exists before a gun can be
        // drawn (the descriptor gate is a drawing gate) and is retired with the slot lease.
        internal sealed class RemoteGunOperation
        {
            public Peer owner;
            public Guid wireSession;
            public uint epoch, originBinding;
            public int slot;
            public byte phase;
            public ushort operationId;
            public byte flags;
            public float ingestedAt;
            public float reloadStartedAt, reloadDuration, reloadEndedAt;
            public float fireStartedAt, fireDeadline, fireCheckAt;
            public bool firePending, fireShotSeen;
            public ushort fireGunId;
            public int emptyGuarded, staleDrops, segments, reloads;

            // At most one timestamp per recent gun, scoped to this slot's owner.
            // Never retain a mutable PlayerShot or its pooled frame.
            internal struct Arrival
            {
                internal PlayerShotOwnerLease lease;
                internal ushort gun;
                internal float at;
                internal bool counted;
            }

            internal readonly Arrival[] arrivals = new Arrival[8];
            internal PlayerShotOwnerLease fireLease;
            private int nextArrival;

            internal bool MatchesFire(Arrival arrival)
            {
                PlayerShotOwnerLease lease = arrival.lease;
                return lease != null && phase == PhaseFire && arrival.gun == fireGunId
                    && fireGunId != NoRemoteGun && slot == lease.slot && owner.originBinding == originBinding
                    && wireSession == lease.session && epoch == lease.epoch && originBinding == lease.binding
                    && owner.remoteGunId == fireGunId && owner.remoteOperationId == operationId
                    && arrival.at >= fireStartedAt - RemoteGunFireSampleWindow && arrival.at <= fireDeadline;
            }

            internal bool AlreadyCounted(Arrival arrival)
            {
                for (int i = 0; i < arrivals.Length; i++)
                    if (arrivals[i].gun == arrival.gun && ReferenceEquals(arrivals[i].lease, arrival.lease)
                        && arrivals[i].counted && arrivals[i].at >= arrival.at) return true;
                return false;
            }

            internal void Remember(Arrival arrival)
            {
                for (int i = 0; i < arrivals.Length; i++)
                {
                    if (arrivals[i].lease == null || arrivals[i].gun != arrival.gun) continue;
                    arrivals[i] = arrival;
                    return;
                }
                arrivals[nextArrival] = arrival;
                nextArrival = (nextArrival + 1) % arrivals.Length;
            }
        }

        // ---- #218 reload casings/clips ---------------------------------------------------
        // The footer only reports "a reload operation started" (phase + operation id); the
        // native reload coroutine (decompiled/Gun.cs:5069-5132) then waits until the reload
        // animation reaches reloadShellLaunchFrame / reloadClipLaunchFrame to eject
        // shellsToLaunchOnReload shells / clipsToLaunchOnReload clips from the prefab's
        // Casing / Clip attach points.  These rebuild that from the gun resource the footer
        // names. Bind both hands to the actual slot incarnation. Rebuilding a
        // visual is not a new reload; a new floor or binding can reuse the id.
        internal sealed class RemoteReloadOrigin
        {
            public Peer owner;
            public uint binding, epoch;
            public Guid wire;
            public int floor;
            public ushort primaryOp, secondaryOp, primaryGun, secondaryGun, secondaryRevision;
        }

        // Value-type view of this plugin; the playback service never owns player shots or Unity resources.
        internal struct RemoteGunPlaybackHost
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal RemoteGunPlaybackHost(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }

            internal const byte Fire = PhaseFire, Reload = PhaseReload;
            internal const float FireWindow = RemoteGunFireSampleWindow, LogSeconds = RemoteReloadLogSeconds;
            internal const int LogLimit = RemoteReloadLogLimit;
            internal EtgMultiplayerWeaponsState State { get { return plugin.weaponsState; } }
            internal bool Started { get { return plugin.sessionStarted; } }
            internal Guid Session { get { return plugin.wireSessionId; } }
            internal uint Epoch { get { return plugin.sessionEpoch; } }
            internal int Floor { get { return plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter; } }
            internal bool Verbose { get { return plugin.verboseLogs; } }
            internal float SendRate { get { return plugin.cfgSendRateHz.Value; } }

            internal Peer Owner(int slot) { return plugin.WeaponOwnerForSlot(slot); }
            internal bool LeaseCurrent(PlayerShotOwnerLease lease) { return plugin.PlayerShotOwnerCurrent(lease); }
            internal ushort LocalGun(int wireId) { return plugin.FromWireGunId(wireId); }
            internal GunVisualResource Visual(ushort id) { return plugin.ResolveGunVisual(id); }
            internal RemoteWeaponDescriptor Descriptor(int slot) { return plugin.DescriptorFor(slot); }
            internal bool ReloadSceneCurrent(int slot, RemoteReloadOrigin origin)
            {
                return plugin.ReloadSceneRoutineCurrent(origin.epoch, origin.wire, origin.floor, slot, origin.binding);
            }
            internal bool ProbeShots(RemoteGunOperation operation)
            {
                foreach (KeyValuePair<ulong, PlayerShot> pair in plugin.teammateShots)
                    if (plugin.LatchRemoteGunShot(pair.Value, operation)) return true;
                return false;
            }
            internal bool HasGhost(int slot)
            {
                GameObject ghost;
                return plugin.ghosts.TryGetValue(slot, out ghost) && ghost != null;
            }
            internal Gun ShadowGun(ushort id)
            {
                return plugin.pickupWireMap != null ? plugin.pickupWireMap.ShadowGun(id) : null;
            }
            internal static float ClipFps(Gun gun, string name, out bool fallback) { return RemoteGunClipFps(gun, name, out fallback); }
            internal void Start(System.Collections.IEnumerator routine) { plugin.StartCoroutine(routine); }
            internal bool Mount(int slot, ushort id, string name, float angle, out Vector3 position,
                out string source, out bool fallback, bool secondary)
            {
                return plugin.RemoteCasingWorldPosition(slot, id, name, angle, out position, out source, out fallback, secondary);
            }
            internal void SpawnShell(GameObject prefab, Vector3 position, float angle) { plugin.SpawnRemoteShellCasing(prefab, position, angle); }
            internal void Log(string message) { plugin.LogBoth(message); }
        }

        private RemoteGunPlaybackHost RemotePlayback { get { return new RemoteGunPlaybackHost(this); } }

        private void IngestRemoteGunOperation(Peer peer) { RemoteGunOperationPlayback.IngestRemoteGunOperation(RemotePlayback, peer); }
        private void ConsumeRemoteGunOperation(Peer peer) { RemoteGunOperationPlayback.ConsumeRemoteGunOperation(RemotePlayback, peer); }
        private void PruneRemoteGunOperations() { RemoteGunOperationPlayback.PruneRemoteGunOperations(RemotePlayback); }
        private bool LatchRemoteGunShot(PlayerShot shot, RemoteGunOperation probe = null)
        {
            // Keep the pooled PlayerShot private. Its frame is inspected synchronously, never retained.
            if (shot == null || shot.frame == null || shot.shell || shot.derivedVisual) return false;
            return RemoteGunOperationPlayback.LatchRemoteGunShot(RemotePlayback, shot.ownerLease, shot.frame, shot.firstSeen, probe);
        }
        private bool RemoteGunShotSeen(RemoteGunOperation operation) { return RemoteGunOperationPlayback.RemoteGunShotSeen(RemotePlayback, operation); }
        private void StartRemoteReloadCasings(int slot, Peer peer, bool secondary = false,
            ushort overrideGunId = NoRemoteGun, ushort overrideOperation = 0)
        {
            RemoteGunOperationPlayback.StartRemoteReloadCasings(RemotePlayback, slot, peer, secondary, overrideGunId, overrideOperation);
        }
        private bool TakeRemoteReloadLog() { return RemoteGunOperationPlayback.TakeRemoteReloadLog(RemotePlayback); }
        private static bool MirrorGun(bool mirrored, float angle) { return RemoteGunOperationPlayback.MirrorGun(mirrored, angle); }
        private static float BrakeAngle180(float angle) { return RemoteGunOperationPlayback.BrakeAngle180(angle); }
        internal string DescribeRemotePhase(int slot) { return RemoteGunOperationPlayback.DescribeRemotePhase(weaponsState, remotePlayers, slot); }

        // #246：头 20→24B（尾部 sourceMillis，见 Protocol.Revision 135 注释）。记录布局不变。
        private const int PlayerShotHeaderSize = PlayerShotLeasePolicy.PlayerShotHeaderSize;
        private const int PlayerShotSourceOffset = PlayerShotLeasePolicy.PlayerShotSourceOffset;

        internal sealed class PlayerShotOwnerLease
        {
            public Peer owner;
            public object lifetime;
            public PeerHandle host;
            public bool client;
            public Guid session;
            public uint epoch, binding;
            public int floor, slot;
        }

        private readonly Dictionary<int, PlayerShotOwnerLease> playerShotOwners =
            new Dictionary<int, PlayerShotOwnerLease>();
        private object playerShotLifetime = new object();
        private readonly PlayerShotSourceClockCore playerShotSourceClock = new PlayerShotSourceClockCore();
        private PlayerShotOwnerLease localPlayerShotOwner { get { return playerShotSourceClock.LocalLease; } }

        private sealed class PlayerShotSourceClockCore
        {
            private PlayerShotOwnerLease localPlayerShotOwner;
            private long sourceClockNetGaps, sourceClockSourceStalls, sourceClockAnomalies, sourceClockRelocations;

            internal PlayerShotOwnerLease LocalLease { get { return localPlayerShotOwner; } }
            internal long NetGaps { get { return sourceClockNetGaps; } }
            internal long SourceStalls { get { return sourceClockSourceStalls; } }
            internal long Anomalies { get { return sourceClockAnomalies; } }
            internal long Relocations { get { return sourceClockRelocations; } }

            internal void BindLocalLease(Guid session, uint epoch, int floor, int slot, uint binding,
                object lifetime, bool client, PeerHandle host)
            {
                localPlayerShotOwner = new PlayerShotOwnerLease { session = session, epoch = epoch,
                    floor = floor, slot = slot, binding = binding, lifetime = lifetime, client = client, host = host };
            }

            internal void RevokeLocalLease() { localPlayerShotOwner = null; }

            internal void RecordGap(byte kind)
            {
                if (kind == 1) sourceClockNetGaps++;
                else if (kind == 2) sourceClockSourceStalls++;
            }

            internal void RecordAnomaly() { sourceClockAnomalies++; }
            internal void RecordRelocation() { sourceClockRelocations++; }

            internal void ResetCounters()
            {
                sourceClockNetGaps = sourceClockSourceStalls = sourceClockAnomalies = 0;
                sourceClockRelocations = 0;
            }
        }

        private static bool IsCompletePlayerShotPacket(byte[] data, bool ending, int offset = 0, int length = -1)
        {
            return PlayerShotLeasePolicy.IsCompletePlayerShotPacket(data, ending, offset, length);
        }

        private Peer PlayerShotPeer(int slot)
        {
            Peer owner;
            if (IsClient) return remotePlayers.TryGetValue(slot, out owner) ? owner : null;
            return FindPeerBySlot(slot);
        }

        private bool PlayerShotOwnerContextCurrent(PlayerShotOwnerLease lease)
        {
            return PlayerShotLeasePolicy.PlayerShotOwnerContextCurrent(ShotLeasePort, lease);
        }

        private bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease)
        {
            return PlayerShotLeasePolicy.PlayerShotOwnerCurrent(ShotLeasePort, lease);
        }

        private bool TryPlayerShotOwner(byte[] packet, out PlayerShotOwnerLease lease)
        {
            return PlayerShotLeasePolicy.TryPlayerShotOwner(ShotLeasePort, packet, out lease);
        }

        private bool TryPlayerShotOwner(int slot, int floor, uint binding, out PlayerShotOwnerLease lease)
        {
            return PlayerShotLeasePolicy.TryPlayerShotOwner(ShotLeasePort, slot, floor, binding, out lease);
        }

        private void RetirePlayerShotOwner(int slot, PlayerShotOwnerLease expected)
        {
            PlayerShotOwnerLease current;
            if (expected == null || !playerShotOwners.TryGetValue(slot, out current)
                || !ReferenceEquals(current, expected)) return;
            playerShotOwners.Remove(slot);
            ClearEndedTeammateShotsForSlot(slot);
            lastCasingTime[slot] = 0f;
            lastCasingPosition[slot] = Vector2.zero;
            // #246：owner 退役后该 slot 的源时钟 offset 必须重新播种（前 8 包）。
            if (slot >= 0 && slot < playerShotSourceOffset.Length) playerShotSourceOffset[slot].Reset();
            // Detach every old entry before a callback can admit a replacement owner.
            List<KeyValuePair<ulong, PlayerShot>> retiring =
                new List<KeyValuePair<ulong, PlayerShot>>(teammateShots);
            foreach (KeyValuePair<ulong, PlayerShot> pair in retiring)
                if (ReferenceEquals(pair.Value.ownerLease, expected))
                {
                    teammateShots.Remove(pair.Key);
                    playerShotLifecycleCounters.RecordRetiredShot();
                }
            RetirePlayerMeshes(slot);
            foreach (KeyValuePair<ulong, PlayerShot> pair in retiring)
                if (ReferenceEquals(pair.Value.ownerLease, expected))
                    DestroyPlayerShotVisual(pair.Value);
        }

        private void ForceRetirePlayerShotSlot(int slot)
        {
            if (slot <= 0 || slot > MaxPeers) return;
            PlayerShotOwnerLease lease;
            if (playerShotOwners.TryGetValue(slot, out lease) && lease != null)
            {
                RetirePlayerShotOwner(slot, lease);
                return;
            }
            ClearEndedTeammateShotsForSlot(slot);
            if (slot < playerShotSourceOffset.Length) playerShotSourceOffset[slot].Reset();
        }

        private void RetirePlayerShotPeer(Peer peer)
        {
            PlayerShotLeasePolicy.RetirePlayerShotPeer(ShotLeasePort, peer);
        }

        private bool PlayerShotRenderCurrent(ulong key, PlayerShot shot)
        {
            PlayerShot current;
            return shot != null && teammateShots.TryGetValue(key, out current)
                && ReferenceEquals(current, shot) && PlayerShotOwnerCurrent(shot.ownerLease);
        }

        private bool PrepareLocalPlayerShotOwner()
        {
            return PlayerShotLeasePolicy.PrepareLocalPlayerShotOwner(ShotLeasePort);
        }

        // #246：发送端的源采样时刻。量化口径=Time.unscaledTime 毫秒（真实时间；hit-stop 照走），
        // 与 0x30 表现钟同域；中继缓存头原样携带该值，重发不重打。
        private static uint SourceMillisNow()
        {
            return PlayerShotLeasePolicy.SourceMillisNow();
        }

        private byte[] BuildPlayerShotHeader(byte type, int count, int recordSize, uint sourceMillis, byte[] packet = null)
        {
            return PlayerShotLeasePolicy.BuildPlayerShotHeader(ShotLeasePort, type, count, recordSize, sourceMillis, packet);
        }

        private static void WritePlayerShotHeader(byte[] packet, byte type, int count, PlayerShotOwnerLease owner,
            uint sequence, uint sourceMillis, bool legacy = false)
        {
            PlayerShotLeasePolicy.WritePlayerShotHeader(packet, type, count, owner, sequence, sourceMillis, legacy);
        }

        private byte[] BuildPlayerShotEndsPacket(List<uint> ends, PlayerShotOwnerLease expected, byte[] packet = null)
        {
            return PlayerShotLeasePolicy.BuildPlayerShotEndsPacket(ShotLeasePort, ends, expected, packet);
        }

        // #246 诊断：两通道共用计数（只读、有界节流打印）与有界 TRACE 环。零逐帧分配。
        private const int SourceClockTraceCapacity = 512;
        private readonly EtgMultiplayerSourceClockDiagnosticsCore sourceClockDiagnostics =
            new EtgMultiplayerSourceClockDiagnosticsCore(SourceClockTraceCapacity);

        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint sourceMillis, float receivedAt,
            float displayTime, byte mode, byte flags)
        {
            if (!SourceClock.Trace) return;
            SourceClockTraceRow row;
            row.channel = channel; row.slot = slot; row.id = id; row.sourceMillis = sourceMillis;
            row.receivedAt = receivedAt; row.displayTime = displayTime; row.mode = mode; row.flags = flags;
            sourceClockDiagnostics.Record(row);
        }

        private void SourceClockCountMode(byte mode)
        {
            if (!SourceClock.Diag) return;
            sourceClockDiagnostics.CountMode(mode);
        }

        private void SourceClockDiagLog()
        {
            if (!SourceClock.Diag) return;
            float now = Time.unscaledTime;
            if (!sourceClockDiagnostics.TryBeginLog(now)) return;
            LogBoth("[source-clock] netGaps=" + playerShotSourceClock.NetGaps + " sourceStalls=" + playerShotSourceClock.SourceStalls
                + " anomalies=" + playerShotSourceClock.Anomalies + " relocations=" + playerShotSourceClock.Relocations
                + " extrapFrames=" + sourceClockDiagnostics.ExtrapFrames + " holdFrames=" + sourceClockDiagnostics.HoldFrames
                + " recoverFrames=" + sourceClockDiagnostics.RecoverFrames + " shapeRejected=" + projectilesState.projectileSnapshotShapeRejected
                + " legacy=" + (SourceClock.Legacy ? 1 : 0)
                // #267 F0c/F0f：估计器只读快照 + 逐帧目标冻结/推进计数（零行为、零 wire）。
                + " offset=" + SourceClock.DiagOffset.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                + " offsetSeeded=" + (SourceClock.DiagSeeded ? 1 : 0)
                + " rejectedAge=" + SourceClock.DiagRejectedAges
                + " fallback=" + (SourceClock.DiagFallback ? 1 : 0)
                + " freezeFrames=" + SourceClock.FrozenFrames
                + " advanceFrames=" + SourceClock.AdvanceFrames
                + " freezeRatio=" + SourceClock.FrozenRatio().ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static void DestroyPlayerShotVisual(PlayerShot shot)
        {
            if (shot.afterImage != null) shot.afterImage.Stop();
            shot.afterImage = null;
            tk2dSprite visual = shot.visual;
            shot.visual = null;
            if (visual != null) UnityEngine.Object.Destroy(visual.gameObject);
        }
    }
}
