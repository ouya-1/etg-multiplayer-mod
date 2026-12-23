using System.Collections.Generic;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<MeduziDeathController, ushort> meduziCorpseOwners =
            new Dictionary<MeduziDeathController, ushort>();
        private readonly Queue<ushort> meduziCorpseOutbound = new Queue<ushort>();
        private readonly HashSet<ushort> meduziCorpseTerminals = new HashSet<ushort>();

        private void InstallMeduziCorpseHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(MeduziDeathController), "OnBossDeath"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziCorpseDeathPrefix"));
            harmony.Patch(AccessTools.Method(typeof(MeduziDeathController), "Shatter"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziCorpseShatterPostfix"));
        }

        public static void MeduziCorpseDeathPrefix(MeduziDeathController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient) return;
            int id;
            if (plugin.TryFindEnemyActor(__instance.aiActor, out id))
                plugin.meduziCorpseOwners[__instance] = (ushort)id;
        }

        public static void MeduziCorpseShatterPostfix(MeduziDeathController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient) return;
            ushort id;
            if (!plugin.meduziCorpseOwners.TryGetValue(__instance, out id)) return;
            plugin.meduziCorpseOwners.Remove(__instance);
            plugin.meduziCorpseTerminals.Add(id);
            plugin.meduziCorpseOutbound.Enqueue(id);
        }

        private void FlushMeduziCorpseTerminals()
        {
            while (meduziCorpseOutbound.Count != 0)
                BroadcastWorldPacket(MeduziCorpseWire.Build(ProtocolRevision, meduziCorpseOutbound.Dequeue()));
        }

        private void HandleMeduziCorpseTerminal(ushort id)
        {
            meduziCorpseTerminals.Add(id);
        }

        private void ReplayMeduziCorpseTerminals(PeerHandle target)
        {
            foreach (ushort id in meduziCorpseTerminals)
                SendWorldPacket(MeduziCorpseWire.Build(ProtocolRevision, id), target);
        }

        private void ClearMeduziCorpses()
        {
            meduziCorpseOwners.Clear();
            meduziCorpseOutbound.Clear();
            meduziCorpseTerminals.Clear();
        }

        // CacheCensus reads these exact per-plugin fields and the declared fields of its tail.
        private sealed class GullOutroTailState
        {
            internal readonly Dictionary<int, GatlingGullOutroDoer> gullOutroWaiting = new Dictionary<int, GatlingGullOutroDoer>();
            internal readonly Dictionary<int, GullOutroPlayback.GullOutroPending> gullOutroPending = new Dictionary<int, GullOutroPlayback.GullOutroPending>();
            internal readonly VisualWireScratch<GullOutroWire.Part> gullPartBuffer =
                new VisualWireScratch<GullOutroWire.Part>(GullOutroWire.MaxParts);
            internal readonly List<GullOutroWire.Part> gullSampleParts = new List<GullOutroWire.Part>();
            internal readonly List<byte> gullBirdKeys = new List<byte>();
            internal readonly HashSet<byte> gullUsedBirds = new HashSet<byte>();
            internal readonly List<int> gullOutroIds = new List<int>();
            internal float gullOutroAt;
        }

        private readonly GullOutroTailState gullOutroTailState = new GullOutroTailState();
        private readonly Dictionary<int, GullOutroPlayback.GullOutroSource> gullOutroSources = new Dictionary<int, GullOutroPlayback.GullOutroSource>();
        private readonly Dictionary<int, GullOutroPlayback.GullOutroReplica> gullOutroReplicas = new Dictionary<int, GullOutroPlayback.GullOutroReplica>();
        private readonly HashSet<int> gullOutroFinished = new HashSet<int>();
        // Only borrowed by synchronous encoders. The packets they return own their
        // bytes; never put these input buffers into pending or replay state.
        private sealed class VisualWireScratch<T>
        {
            private readonly T[][] byCount;

            internal VisualWireScratch(int maximum)
            {
                byCount = new T[maximum + 1][];
            }

            internal T[] Get(int count)
            {
                // Preserve encoder behavior for oversized inputs without caching them.
                if (count >= byCount.Length) return new T[count];
                return byCount[count] ?? (byCount[count] = new T[count]);
            }

            internal T[] Copy(List<T> source)
            {
                T[] result = Get(source.Count);
                source.CopyTo(result);
                return result;
            }
        }

        private uint gullOutroSequence;
        private int gullOutroErrors, gullOutroFrames;

        internal struct GullOutroCrowSnapshot
        {
            public int id;
            public int crows;
            public int visible;
            public int firstSprite;
            public uint sequence;
            public bool found;
        }

        // A stack-only view of this plugin's existing storage and private services.
        internal struct GullOutroPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal GullOutroPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal Dictionary<int, GatlingGullOutroDoer> Waiting { get { return owner.gullOutroTailState.gullOutroWaiting; } }
            internal Dictionary<int, GullOutroPlayback.GullOutroPending> Pending { get { return owner.gullOutroTailState.gullOutroPending; } }
            internal List<GullOutroWire.Part> SampleParts { get { return owner.gullOutroTailState.gullSampleParts; } }
            internal List<byte> BirdKeys { get { return owner.gullOutroTailState.gullBirdKeys; } }
            internal HashSet<byte> UsedBirds { get { return owner.gullOutroTailState.gullUsedBirds; } }
            internal List<int> Ids { get { return owner.gullOutroTailState.gullOutroIds; } }
            internal float SampleAt
            {
                get { return owner.gullOutroTailState.gullOutroAt; }
                set { owner.gullOutroTailState.gullOutroAt = value; }
            }
            internal GullOutroWire.Part[] CopyParts(List<GullOutroWire.Part> parts) { return owner.gullOutroTailState.gullPartBuffer.Copy(parts); }
            internal Dictionary<int, GullOutroPlayback.GullOutroSource> Sources { get { return owner.gullOutroSources; } }
            internal Dictionary<int, GullOutroPlayback.GullOutroReplica> Replicas { get { return owner.gullOutroReplicas; } }
            internal HashSet<int> Finished { get { return owner.gullOutroFinished; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool TryGetCorpse(int id, out UnityEngine.GameObject corpse) { return owner.corpseObjectByEntity.TryGetValue(id, out corpse); }
            internal void BroadcastWorldPacket(byte[] packet) { owner.BroadcastWorldPacket(packet); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal uint NextSequence()
            {
                if (++owner.gullOutroSequence == 0) ++owner.gullOutroSequence;
                return owner.gullOutroSequence;
            }
            internal int RecordError() { return ++owner.gullOutroErrors; }
            internal int RecordDraw() { return ++owner.gullOutroFrames; }
        }

        // Share the Beholster resource checks without copying its collection table.
        internal struct GullSpriteTemplate
        {
            private readonly ChargeTemplate template;
            internal GullSpriteTemplate(tk2dSprite sprite)
            {
                template = new ChargeTemplate { source = sprite, valid = sprite != null && sprite.renderer != null };
            }
            internal bool valid { get { return template != null && template.valid; } }
            internal tk2dSprite source { get { return template.source; } }
            internal Dictionary<uint, tk2dSpriteCollectionData> collections { get { return template.collections; } }
            internal void AddCollection(tk2dSpriteCollectionData collection) { AddChargeCollection(template, collection); }
            internal static bool CreatesCollider(tk2dSpriteDefinition definition) { return ChargeCreatesCollider(definition); }
            internal static void DestroySprite(tk2dSprite sprite) { DestroyChargeSprite(sprite); }
        }

        private bool RegisterGullOutroSource(int id, UnityEngine.GameObject corpse)
        { return GullOutroPlayback.RegisterGullOutroSource(new GullOutroPort(this), id, corpse); }
        private void RegisterGullOutroReplica(int id, UnityEngine.GameObject corpse)
        { GullOutroPlayback.RegisterGullOutroReplica(new GullOutroPort(this), id, corpse); }
        private void TickGullOutro() { GullOutroPlayback.TickGullOutro(new GullOutroPort(this)); }
        private void HandleGullOutro(byte[] packet) { GullOutroPlayback.HandleGullOutro(new GullOutroPort(this), packet); }
        private void ClearGullOutro() { GullOutroPlayback.ClearGullOutro(new GullOutroPort(this)); }
        internal GullOutroCrowSnapshot SnapshotGullOutroCrowForActor(AIActor actor)
        { return GullOutroPlayback.SnapshotGullOutroCrowForActor(new GullOutroPort(this), SnapshotBossIntroIdForActor(actor)); }

        // Boss death sequences (BulletKing/Blobulord/Helicopter/TankTreader/…)
        // use ManualDeathHandling: the generic death chain never runs and a
        // dedicated death controller stages a multi-phase show (death clip ->
        // serial explosions -> final big explosion).  The controller is a
        // serialized component on the enemy prefab, so the client's frozen
        // replica carries it - including its VFX prefab references.  The host
        // marks boss deaths in the remove packet; the client then simply
        // invokes the controller's own death coroutine on the replica, which
        // replays the full native show without any per-boss protocol.
        private const byte DeathFlagsBoss = 0x01;

        private long bossDeathShows;

        private sealed class BossDeathState
        {
            // ------------------------------------------------------------------ M4
            public long bossDeathDirectorRefusals;
            public long ratBurrowShows;
            public long mechDeathShows;
        }

        private readonly BossDeathState bossDeathState = new BossDeathState();
        private void RetireBossBody(AIActor actor, int token, RetiringVisualReason reason)
        {
            activeEnemyDeaths.Remove(token);
            ObserveOldKingRetireEntry(token);
            DropBossActorVisual(EnemyIdOfInstance(token));
            // #77 N4 证据：原生 show 是否真的产出了王座/死亡灯光，以及子动画器是否被:57 隐藏。
            LogBulletKingNativeShow(token, reason);
            if (actor != null && actor.gameObject != null)
                try { UnityEngine.Object.Destroy(actor.gameObject); } catch { }
            retiringVisuals.Dispose(token, reason, UnityEngine.Time.unscaledTime);
            ObserveOldKingRetired(token, reason);
        }
        private static bool HasManualDeathShow(AIActor actor) { return BossDeathPresentationFlow.HasManualDeathShow(actor); }
        private void ReplayBossDeathShow(EnemyState st)
        {
            ObserveOldKingReplay(st);
            BossDeathPresentationFlow.Replay(new BossDeathNative(this, st), st == null ? null : st.actor);
        }
        private struct BossDeathNative : BossDeathPresentationFlow.INative
        {
            private readonly EtgMultiplayerPlugin owner;
            private readonly EnemyState state;
            internal BossDeathNative(EtgMultiplayerPlugin owner, EnemyState state) { this.owner = owner; this.state = state; }
            public ushort Id { get { return state.wireId; } }
            public string Guid { get { return state.guid; } }
            public bool HasHelicopter(AIActor actor) { foreach (HelicopterDeathLease h in owner.helicopterDeaths.Values) if (object.ReferenceEquals(h.Actor, actor)) return true; return false; }
            public void Restore() { if (state.replica != null && state.replica.rootPlayback != null) state.replica.rootPlayback.Restore(); }
            public void Prepare(AIActor actor, UnityEngine.Component controller) { owner.PrepareBulletKingNativeDeathShow(actor, controller, state); }
            public bool Begin(int token) { return owner.retiringVisuals.Begin(token, UnityEngine.Time.unscaledTime); }
            public void Missing() { owner.retiringVisuals.Dispose(0, RetiringVisualReason.MissingEntry, UnityEngine.Time.unscaledTime); }
            public void Schedule(AIActor actor, int token, System.Collections.IEnumerator routine) { new DeathFxPort(owner).BeginPlayback(token, actor.gameObject, routine); }
            public void Retire(AIActor actor, int token, RetiringVisualReason reason) { owner.RetireBossBody(actor, token, reason); }
            public bool Current(UnityEngine.GameObject body, int token) { EnemyDeathPlayback p; return owner.activeEnemyDeaths.TryGetValue(token, out p) && object.ReferenceEquals(p.body, body); }
            public bool Terminal(ushort id) { return owner.meduziCorpseTerminals.Contains(id); }
            public void LogBoth(string message) { owner.LogBoth(message); }
            public long CountRefusal() { return ++owner.bossDeathState.bossDeathDirectorRefusals; }
            public long CountRat() { return ++owner.bossDeathState.ratBurrowShows; }
            public long CountMech() { return ++owner.bossDeathState.mechDeathShows; }
            public void CountShow() { ++owner.bossDeathShows; }
            public void ReplayGunonDeathShow(AIActor actor, UnityEngine.Component controller, int token) { owner.ReplayGunonDeathShow(actor, controller, token); }
            public void ReplayGuideDeathShow(AIActor actor, UnityEngine.Component controller, int token) { owner.ReplayGuideDeathShow(actor, controller, token); }
            public void ReplayConvictDeathShow(AIActor actor, UnityEngine.Component controller, int token) { owner.ReplayConvictDeathShow(actor, controller, token); }
            public void ReplayHelicopterDeathShow(AIActor actor, UnityEngine.Component controller, int token) { owner.ReplayHelicopterDeathShow(actor, controller, token); }
        }
    }
}
