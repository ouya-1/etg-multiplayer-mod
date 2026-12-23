using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // One local mark: a volley or piercing shot moves it to the latest contact instead of stacking effects.
    internal sealed class ShooterContactCue
    {
        private Vector2 point;
        private float expiresAt;

        internal void Show(Vector2 contact, float now)
        {
            point = contact;
            expiresAt = now + 0.12f;
        }

        internal bool TryGetPoint(float now, out Vector2 contact)
        {
            contact = point;
            return now < expiresAt;
        }

        internal void Clear() { expiresAt = 0f; }
    }

    public partial class EtgMultiplayerPlugin : global::EtgMultiplayer.RemoteGunPresentationService.IHost
    {
        private readonly ShooterContactCue shooterContactCue = new ShooterContactCue();

        private void InstallShooterContactHook(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ShooterContactTranspiler"));
        }

        public static IEnumerable<CodeInstruction> ShooterContactTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo damage = AccessTools.Method(typeof(Projectile), "HandleDamage");
            MethodInfo observe = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ObserveShooterContact");
            foreach (CodeInstruction instruction in instructions)
            {
                // This call site is after the native ghost-exception return. Leave the damage arguments and result alone.
                if (instruction.Calls(damage))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, observe);
                }
                yield return instruction;
            }
        }

        public static void ObserveShooterContact(Projectile projectile, CollisionData collision)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || plugin.hosting || !plugin.sessionStarted || plugin.mySlot <= 0) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.PrimaryPlayer == null || projectile.Owner != gm.PrimaryPlayer
                || plugin.PlayerShotTrackedByWorld(projectile)) return;

            // Detached body hitboxes (e.g. Bashellisk's segments) point to the owning actor rather than parenting to it.
            SpeculativeRigidbody body = collision.OtherRigidbody;
            AIActor actor = body.aiActor;
            Component target = actor != null ? (Component)actor : body;
            NetworkEnemyReplica replica = target.GetComponentInParent<NetworkEnemyReplica>();
            // A retired replica can still be playing its death show; transmogrification can also replace the body for this ID.
            EnemyState current;
            if (replica != null && plugin.enemyStates.TryGetValue(replica.wireId, out current)
                && current.replica == replica && current.floor == plugin.myFloor)
            {
                // Contact precedes damage resolution. Show the HUD mark, not a hit flash.
                plugin.shooterContactCue.Show(collision.Contact, Time.unscaledTime);
            }
        }

        private void DrawShooterContactCue()
        {
            Vector2 world, hud;
            if (Event.current.type != EventType.Repaint || !shooterContactCue.TryGetPoint(Time.unscaledTime, out world)
                || mySlot <= 0 || !SessionOverlayAllowed()) return;
            CameraController controller = GameManager.Instance.MainCameraController;
            Camera camera = controller != null ? controller.Camera : null;
            if (!WorldToHud(camera, world, out hud)
                || !CameraHudRect(camera).Contains(hud)) return;
            float unit = Mathf.Round(HudScale());
            UiTheme.Frame(new Rect(Mathf.Round(hud.x) - 4f * unit, Mathf.Round(hud.y) - 4f * unit,
                8f * unit, 8f * unit), UiTheme.BrassBright, unit);
        }

        private readonly global::EtgMultiplayer.RemoteWeaponVisualRuntime remoteWeaponVisuals =
            new global::EtgMultiplayer.RemoteWeaponVisualRuntime();
        private RemoteWeaponVisualPort RemoteVisualPort { get { return new global::EtgMultiplayer.EtgMultiplayerPlugin.RemoteWeaponVisualPort(this); } }

        WireSessionKey RemoteGunPresentationService.IHost.Run { get { return new WireSessionKey(wireSessionId, sessionEpoch); } }
        bool RemoteGunPresentationService.IHost.Verbose { get { return verboseLogs; } }
        Peer RemoteGunPresentationService.IHost.OwnerForSlot(int slot) { return WeaponOwnerForSlot(slot); }
        bool RemoteGunPresentationService.IHost.OriginCurrent(Peer peer, RemoteWeaponDescriptor origin)
        {
            return WeaponDescriptorOriginCurrent(peer, origin);
        }
        GunVisualResource RemoteGunPresentationService.IHost.ResolveGun(ushort gunId) { return ResolveGunVisual(gunId); }
        float RemoteGunPresentationService.IHost.SignedAngle(float angle) { return BrakeAngle180(angle); }
        void RemoteGunPresentationService.IHost.Log(string message) { LogBoth(message); }

        // Synchronous view: all shared tables and callbacks still belong to this plugin.
        internal struct RemoteWeaponVisualPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal RemoteWeaponVisualPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal const byte FirePhase = PhaseFire, CapturedFire = FlagFireCaptured;
            internal const byte ChargePhase = PhaseCharge, OutOfHandPhase = PhaseThrownOut;
            internal const int CacheCapacity = GunVisualCacheCapacity, ChargeCloneLimit = ChargeCloneCapacity;
            internal const float FlipDebounce = RemoteAimFlipDebounceSeconds;
            internal const float AtlasRetry = GunAtlasRetrySeconds, AtlasPositiveRecheck = GunAtlasPositiveRecheckSeconds;

            internal EtgMultiplayerWeaponsState State { get { return owner.weaponsState; } }
            internal RemoteGunPresentationService.IHost Presentation { get { return owner; } }
            internal CompatPickupWireMap Pickups { get { return owner.pickupWireMap; } }
            internal float ChargeRate(int slot) { return owner.statsTable.ValueFor(slot, PlayerStatsWire.ChargeAmountPosition, 1f); }
            internal bool TryGetGhost(int slot, out GameObject body) { return owner.ghosts.TryGetValue(slot, out body); }
            internal RemoteWeaponDescriptor DescriptorFor(int slot) { return owner.DescriptorFor(slot); }
            internal bool EnvelopeReady() { return owner.IsWorldSessionEnvelopeReady(); }
            internal void RequestDescriptor(Peer peer) { owner.RequestWeaponDescriptor(peer); }
            internal void ConsumeOperation(Peer peer) { owner.ConsumeRemoteGunOperation(peer); }
            internal void PruneOperations() { owner.PruneRemoteGunOperations(); }
            internal void LogRemoteGun(int slot, Peer peer, string reason) { owner.LogRemoteGun(slot, peer, reason); }
            internal void InvalidatePublication() { owner.InvalidateLocalWeaponDescriptorPublication(); }
            internal void ResetLocalAim() { owner.ResetLocalAimDeadzoneState(); }
        }

        internal string DescribeRemoteGunPresentation(int slot) { return remoteWeaponVisuals.DescribeRemoteGunPresentation(slot); }
        private void UpdateRemoteGunVisual(Peer peer, GameObject ghost)
        { remoteWeaponVisuals.UpdateRemoteGunVisual(RemoteVisualPort, peer, ghost); }
        private void DisposeRemoteSecondaryGunVisual(int slot, string reason)
        { remoteWeaponVisuals.DisposeRemoteSecondaryGunVisual(RemoteVisualPort, slot, reason); }
        private bool SetRemoteGunVisualsVisible(Peer peer, GameObject ghost, bool visible)
        { return remoteWeaponVisuals.SetRemoteGunVisualsVisible(RemoteVisualPort, peer, ghost, visible); }
        private void DisposeAllRemoteGunVisuals(string reason)
        { remoteWeaponVisuals.DisposeAllRemoteGunVisuals(RemoteVisualPort, reason); }
        private void PruneRemoteGunVisuals()
        { remoteWeaponVisuals.PruneRemoteGunVisuals(RemoteVisualPort); }
        private string DescribeRemoteGuns()
        { return remoteWeaponVisuals.DescribeRemoteGuns(RemoteVisualPort); }
        private GunVisualResource ResolveGunVisual(ushort gunId)
        { return remoteWeaponVisuals.ResolveGunVisual(RemoteVisualPort, gunId); }
        private GunVisualResource ResolveGunVisualByHash(ushort hash, ushort baseSprite)
        { return remoteWeaponVisuals.ResolveGunVisualByHash(RemoteVisualPort, hash, baseSprite); }
        private GunVisualResource ResolveProvenFormGunVisual(ushort gunId, ushort atlasHash, ushort baseSprite)
        { return remoteWeaponVisuals.ResolveProvenFormGunVisual(RemoteVisualPort, gunId, atlasHash, baseSprite); }

        // Other presentation and weapons owners name these DTOs through the plugin.
        internal struct RemoteGunVisual
        {
            public GameObject go;
            public GameObject body;
            public RemoteWeaponDescriptor origin;
            public tk2dBaseSprite sprite;
            public ushort gunId;
            public ushort spriteId;
            public ushort aimAngle;
            public byte stateFlags;
            public bool drawReady;
            // The native gun mirror: the game flips the gun sprite vertically (not horizontally)
            // and rotates it to the aim, with hysteresis at 75/105 degrees.  Mirroring the other
            // way round draws a left-aiming gun as its own upside-down twin.
            public bool mirrored;
            // 最新 footer 的镜像迟滞独立于身体旧样本的绘制镜像；新 visual 两者均从 false 起步。
            public bool footerMirrored;
            public long created;
            // #225: each hand keeps its own operation bookkeeping; the receiver never infers the
            // second gun's operation state from the primary hand's slot.
            public ushort lastOperationId;
            public byte lastPhase;
            public uint lastFirePoseSequence;
            // Batch 2 (#5): 60ms opposite-flip ping-pong debounce state.
            public float lastMirrorFlipAt;
            public float lastAppliedAngle;
        }

        internal sealed class GunVisualResource
        {
            public Gun spriteSource; // May supply an atlas without permission to run native effects.
            public Gun nativeGun;
            public tk2dSpriteCollectionData collection;
            public int spriteId;
            // A record resolved from the atlas hash rather than from a gun the database knows:
            // there is no native gun to take an idle sprite from, so the descriptor's own base
            // sprite is the picture (plan 11.3: "mod 资产走协商 descriptor").
            public bool fromHash;
            // 原生只给没声明 PreventOutlines 的枪加描边；这条是从本进程自己那份 Gun 上读的。
            public bool preventOutlines;
            // Batch 2 (#5): native gun orientation flags cached from the template.
            public bool preventRotation;
            public bool usesDirectionalIdleAnimations;
            public bool forceFlat;
        }

        internal struct ChargePoolKey : System.IEquatable<ChargePoolKey>
        {
            public int slot;
            public ushort gunId;
            public int level;

            public ChargePoolKey(int slot, ushort gunId, int level)
            {
                this.slot = slot;
                this.gunId = gunId;
                this.level = level;
            }

            public bool Equals(ChargePoolKey other)
            {
                return slot == other.slot && gunId == other.gunId && level == other.level;
            }

            public override bool Equals(object obj)
            {
                return obj is ChargePoolKey && Equals((ChargePoolKey)obj);
            }

            public override int GetHashCode()
            {
                return (slot * 397) ^ (gunId * 31) ^ level;
            }
        }

        // One charge level currently playing for this slot: the clone that owns its objects.
        internal struct RemoteChargeLevel
        {
            public int level;
            public VFXPool clone;
        }

        // What the receiver believes about one slot's current charge operation.  The identity is the
        // footer's own operation key (slot, gunId, operationId); the phase leaving 3 retires it.
        internal sealed class RemoteChargeState
        {
            public int slot;
            public ushort gunId;
            public ushort operationId;
            public float elapsed;
            public int level = -1;
            public bool active, anchorReady;
            public GameObject anchor;
            public bool lastMirrored;
            public bool unresolvedCounted;
            public Vector2 anchorOffset;
            public readonly List<RemoteChargeLevel> levels = new List<RemoteChargeLevel>(4);
        }
    }
}
