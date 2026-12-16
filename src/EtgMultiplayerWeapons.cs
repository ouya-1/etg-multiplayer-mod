using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// R8.2/R8.3 (plan 11.3/11.4): the pose weapon footer and the remote gun/hand visual.
//
// The ghost keeps only the body sprite (see MakeGhost), so a teammate's gun has to be built
// from resources rather than copied from a live Gun: a sprite-only object with no AI, no
// collider, no ammo, no damage and no native attack callback.  The footer rides the existing
// pose cadence (8 bytes appended to the pose packet, with the protocol revision in it so a
// packet from a build with a different layout is refused instead of misread), and every value
// it carries describes the local player's real gun state at that sample.
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const ushort NoRemoteGun = 0xffff;

        // Pose/descriptor views use local IDs, projectile descriptions and relay bytes use wire IDs.
        private ushort ToWireGunId(int localId)
        {
            return pickupWireMap == null || (uint)localId >= NoRemoteGun ? NoRemoteGun
                : unchecked((ushort)pickupWireMap.ToWirePickupId(localId, true));
        }

        private ushort FromWireGunId(int wireId)
        {
            int localId = pickupWireMap != null ? pickupWireMap.FromWirePickupId(wireId, true) : -1;
            return (uint)localId < NoRemoteGun ? (ushort)localId : NoRemoteGun;
        }

        private Gun ResolveWireGun(int wireId)
        {
            ushort localId = FromWireGunId(wireId);
            return localId != NoRemoteGun ? PickupObjectDatabase.GetById(localId) as Gun : null;
        }

        // 12 bytes: the plan's 8 bytes plus the hand offset.  The offset is not an extra
        // decoration - the ghost carries no animation-driven hand anchor (MakeGhost strips every
        // child but the body sprite), so without the sampled hand position a receiver can only
        // draw the gun at a hard-coded guess, which is the misalignment between a player's own
        // gun and the same gun on a teammate's screen.
        //
        // The plan's field table lists a visual *revision* there.  This ships the sprite id the
        // shooter is actually drawing instead, for a measured reason: a live gun's sprite changes
        // every few frames (recoil, muzzle flash), so a revision derived from the drawn sprite
        // churned - one ladder run measured 4301 gun objects created and 4298 destroyed in 120s,
        // with a 639ms client frame inside the soak.  Reading the sprite id costs the same two
        // bytes, lets the receiver re-sprite an existing object instead of rebuilding it, and
        // makes a morph (which swaps the live sprite) visible without guessing.
        // #225 (protocol 134): the footer is append-only.  The original 24-byte primary block keeps
        // offsets 32..55 and their values; a 14-byte secondary block follows at 56..69.  The
        // reflection name WeaponSecondaryOffset is the fixture's wire anchor, so it is fixed.
        private const int WeaponSecondaryBlockSize = 14;
        private const int WeaponFooterSize = 24 + WeaponSecondaryBlockSize + 4;
        private const int WeaponFooterOffset = PacketSize + 8;
        private const int WeaponSecondaryOffset = WeaponFooterOffset + 24;
        private const int WeaponMuzzleOverrideOffset = WeaponSecondaryOffset + WeaponSecondaryBlockSize;
        private static readonly System.Reflection.FieldInfo ShipAimAngleField =
            AccessTools.Field(typeof(PlayerSpaceshipController), "m_aimAngle");
        // Plan 11.3: the phase of the current weapon operation, the operation's id and the two
        // edges that matter (a new operation started / the previous one stopped without a
        // completion signal).  The receiver uses them to close the "a one-shot End packet was
        // lost" hole the plan calls out, instead of trusting a single End event.
        private const int WeaponPhaseOffset = WeaponFooterOffset + 12;
        // R10.3 (protocol 46): the shooter's own override colour, RGBA one byte each - the same value
        // the native code puts on the body material while an effect is active.  Alpha 0 means "no
        // override" ((1,1,1,0) is the game's own empty-stack default), so the receiver applies exactly
        // what the shooter has, in every state, and the two ends read the same material colour.
        private const int OverrideColorOffset = WeaponFooterOffset + 16;
        // R10.3 (protocol 46): the second colour channel the native player body carries.  The override
        // stack above is what poison/curse/ammo-drain write, but fire does NOT go through it: while
        // `PlayerController.IsOnFire` the player's own update writes the *flat* colour
        // (`_FlatColor`, id at PlayerController.cs:1196, value (1,0,0,0.7) for fire at :2191) and the
        // override stack stays empty.  A receiver given only the override colour therefore shows
        // nothing at all for a burning teammate - measured, not assumed (counterexample run
        // 20260916-200428-489 and 20260916-200900-996: every receiver read `flat=1/0/0/0.7` absent
        // while the authority's own body had it).  Alpha 0 means "no flat override" (the game's own
        // `baseFlatColorOverride` default is (0,0,0,0)).
        private const int FlatColorOffset = WeaponFooterOffset + 20;
        private const byte PhaseIdle = 0, PhaseFire = 1, PhaseReload = 2, PhaseCharge = 3;
        private const byte PhaseThrowPrep = 4, PhaseThrownOut = 5, PhaseTransform = 6, PhaseSlash = 7;

        // Plan 11.3 descriptor (message 0x14): the low-frequency equipment record.  Fixed size so
        // a truncated or padded datagram is refused instead of misread.
        // #225: the descriptor grew by an 18-byte secondary identity block (40..57), so a 133 build
        // and a 134 build can never read each other's record: length and revision are both gate
        // bytes.  The original 0..39 layout is untouched.
        internal const int WeaponDescriptorSize = 58;
        internal const byte WeaponDescriptorKindGun = 0, WeaponDescriptorKindEmpty = 1;

        internal sealed class RemoteWeaponDescriptor
        {
            public bool present;
            public byte kind;
            public ushort equipmentRevision;
            public ushort gunId;
            public ushort baseSpriteId;
            public ushort collectionHash;
            public ushort contentHash;
            public Vector2 handAnchor;
            public Vector2 muzzleAnchor;
            public byte clipCount;
            public byte variant;
            public uint sourceTick;
            public long receivedAt;
            public object owner;
            public Guid wireSession;
            public uint epoch, originBinding;
            public int floor;
            public byte[] sample;
            // #225 (protocol 134): the second gun of a native dual-wield pair.  Only meaningful when
            // secondaryFlags bit0 is set; an absent pair is a sentinel gun id plus a zero tail.
            public ushort secondaryGunId;
            public ushort secondaryBaseSpriteId;
            public ushort secondaryCollectionHash;
            public ushort secondaryContentHash;
            public Vector2 secondaryHandAnchor;
            public Vector2 secondaryMuzzleAnchor;
            public byte secondaryClipCount;
            public byte secondaryFlags;
        }

        private struct RemoteGunVisual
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

        // #225: one pose sample's secondary weapon block, decoded by IngestWeaponFooter.  It is kept
        // here (Weapons-owned) instead of on Peer so the pose path in Mod.cs stays unchanged.
        private struct RemoteSecondarySample
        {
            public const byte Versioned = 0x80;
            public const byte PrimaryOverride = FlagFireCaptured | FlagFinalPool | FlagCriticalPool;
            public bool present, versioned;
            public ushort equipmentRevision, gunId;
            public uint sourceTick, binding, epoch;
            public Guid wire;
            public int floor;
            public Peer owner;

            public bool Matches(RemoteWeaponDescriptor descriptor)
            {
                if (!present || descriptor == null || !descriptor.present || (descriptor.secondaryFlags & 1) == 0
                    || descriptor.kind != WeaponDescriptorKindGun || !ReferenceEquals(owner, descriptor.owner)
                    || binding != descriptor.originBinding || wire != descriptor.wireSession
                    || epoch != descriptor.epoch || floor != descriptor.floor) return false;
                // An untagged 402 sample (including primary override) has no
                // equipment witness except a descriptor from the exact same tick.
                return versioned ? equipmentRevision == descriptor.equipmentRevision && gunId == descriptor.secondaryGunId
                    : sourceTick == descriptor.sourceTick;
            }
            public ushort spriteId;
            public ushort angle;
            public byte state;
            public Vector2 offset;
            public byte phase;
            public ushort operationId;
            public byte operationFlags;
        }

        // Plan #215 C2.1: the bounded per-slot operation record.  It is rebuilt only from the
        // footer's existing phase / operationId / flags bytes (C1): no wire field, byte or opcode
        // is added and the protocol revision is untouched.  The record exists before a gun can be
        // drawn (the descriptor gate is a drawing gate) and is retired with the slot lease.
        private sealed class RemoteGunOperation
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

        private sealed class GunVisualResource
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

        // Batch 2 (#5): KBM self-aim Schmitt deadzone (R_in=0.35, R_out=0.50) & remote 60ms flip debounce.
        private const float KbmAimDeadzoneInSqr = 0.1225f;
        private const float KbmAimDeadzoneOutSqr = 0.2500f;
        private const float RemoteAimFlipDebounceSeconds = 0.06f;
        private static readonly System.Reflection.FieldInfo PlayerCurrentGunAngleField =
            AccessTools.Field(typeof(PlayerController), "m_currentGunAngle");
        private static readonly Action<PlayerController, float> PlayerSetCurrentGunAngleDelegate =
            BuildPlayerCurrentGunAngleSetter();

        private static Action<PlayerController, float> BuildPlayerCurrentGunAngleSetter()
        {
            if (PlayerCurrentGunAngleField == null) return null;
            try
            {
                System.Reflection.Emit.DynamicMethod dm = new System.Reflection.Emit.DynamicMethod(
                    "Etgm_SetPlayerCurrentGunAngle", typeof(void),
                    new Type[] { typeof(PlayerController), typeof(float) },
                    typeof(PlayerController), true);
                System.Reflection.Emit.ILGenerator il = dm.GetILGenerator();
                il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0);
                il.Emit(System.Reflection.Emit.OpCodes.Ldarg_1);
                il.Emit(System.Reflection.Emit.OpCodes.Stfld, PlayerCurrentGunAngleField);
                il.Emit(System.Reflection.Emit.OpCodes.Ret);
                return (Action<PlayerController, float>)dm.CreateDelegate(typeof(Action<PlayerController, float>));
            }
            catch (Exception)
            {
                return null;
            }
        }
        private bool localAimDeadzoneLatched;
        private bool localAimAngleInitialized;
        private float localAimLatchedDegrees;
        private int localAimLatchedGunId = -1;
        private bool localPrimaryHandOffsetLatched;
        private Vector2 localLastPrimaryHandOffset;
        private bool localSecondaryHandOffsetLatched;
        private Vector2 localLastSecondaryHandOffset;

        private void ResetLocalAimDeadzoneState()
        {
            localAimDeadzoneLatched = false;
            localAimAngleInitialized = false;
            localAimLatchedGunId = -1;
            localPrimaryHandOffsetLatched = false;
            localLastPrimaryHandOffset = Vector2.zero;
            localSecondaryHandOffsetLatched = false;
            localLastSecondaryHandOffset = Vector2.zero;
        }

        private bool IsLocalKbmAimDeadzoneActive(PlayerController player, Vector2 aimPoint,
            out Vector2 center, out Vector2 delta)
        {
            center = Vector2.zero;
            delta = Vector2.zero;
            if (player == null || !player.IsPrimaryPlayer || player.forceAimPoint.HasValue
                || player is PlayerSpaceshipController)
            {
                localAimDeadzoneLatched = false;
                return false;
            }
            BraveInput input;
            if (!TryGetBraveInput(player, out input) || !input.IsKeyboardAndMouse())
            {
                localAimDeadzoneLatched = false;
                return false;
            }
            if (player.specRigidbody != null && player.specRigidbody.HitboxPixelCollider != null)
                center = player.specRigidbody.HitboxPixelCollider.UnitCenter;
            else
                center = player.CenterPosition;
            delta = aimPoint - center;
            float sqr = delta.sqrMagnitude;
            if (localAimDeadzoneLatched)
            {
                if (sqr >= KbmAimDeadzoneOutSqr)
                {
                    localAimDeadzoneLatched = false;
                    return false;
                }
                return true;
            }
            if (sqr <= KbmAimDeadzoneInSqr)
            {
                localAimDeadzoneLatched = true;
                return true;
            }
            return false;
        }

        private float ResolveStabilizedAimDegrees(PlayerController player, Vector2 aimPoint, int currentGunId)
        {
            if (currentGunId != localAimLatchedGunId)
            {
                localAimDeadzoneLatched = false;
                localPrimaryHandOffsetLatched = false;
                localSecondaryHandOffsetLatched = false;
                localAimLatchedGunId = currentGunId;
            }
            Vector2 center, delta;
            if (IsLocalKbmAimDeadzoneActive(player, aimPoint, out center, out delta) && localAimAngleInitialized)
                return localAimLatchedDegrees;
            if (delta.sqrMagnitude < 1e-6f)
            {
                Vector3 c = player.CenterPosition;
                delta = aimPoint - new Vector2(c.x, c.y);
            }
            if (delta.sqrMagnitude < 1e-6f && localAimAngleInitialized)
                return localAimLatchedDegrees;
            float degrees = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            if (degrees < 0f) degrees += 360f;
            localAimLatchedDegrees = degrees;
            localAimAngleInitialized = true;
            return degrees;
        }

        private Vector2 StabilizeLocalHandOffset(Vector2 sampled, ref bool latched, ref Vector2 lastOffset)
        {
            if (localAimDeadzoneLatched && latched)
            {
                // Suppress sudden horizontal cross-center jitter while the cursor is inside the deadzone.
                if ((sampled.x > 0.05f && lastOffset.x < -0.05f) || (sampled.x < -0.05f && lastOffset.x > 0.05f))
                    return lastOffset;
            }
            lastOffset = sampled;
            latched = true;
            return sampled;
        }

        public static void LocalGunAimDeadzonePrefix(Gun __instance, ref Vector3 ownerAimPoint)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || __instance == null) return;
            PlayerController player = __instance.CurrentOwner as PlayerController;
            if (player == null || !player.IsPrimaryPlayer || IsShadowPlayer(player)) return;
            int gunId = player.CurrentGun != null ? player.CurrentGun.PickupObjectId : __instance.PickupObjectId;
            if (gunId != mod.localAimLatchedGunId)
            {
                mod.localAimDeadzoneLatched = false;
                mod.localPrimaryHandOffsetLatched = false;
                mod.localSecondaryHandOffsetLatched = false;
                mod.localAimLatchedGunId = gunId;
            }
            Vector2 center, delta;
            if (mod.IsLocalKbmAimDeadzoneActive(player, new Vector2(ownerAimPoint.x, ownerAimPoint.y), out center, out delta))
            {
                if (mod.localAimAngleInitialized)
                {
                    float rad = mod.localAimLatchedDegrees * Mathf.Deg2Rad;
                    ownerAimPoint = new Vector3(center.x + Mathf.Cos(rad) * 2.0f,
                        center.y + Mathf.Sin(rad) * 2.0f, ownerAimPoint.z);
                }
            }
            else if (delta.sqrMagnitude > 1e-4f)
            {
                float degrees = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                if (degrees < 0f) degrees += 360f;
                mod.localAimLatchedDegrees = degrees;
                mod.localAimAngleInitialized = true;
            }
        }

        public static void LocalPlayerHandleFlippingPrefix(PlayerController __instance, ref float gunAngle)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || __instance == null || !__instance.IsPrimaryPlayer || IsShadowPlayer(__instance)) return;
            if (!mod.localAimDeadzoneLatched || !mod.localAimAngleInitialized || __instance.forceAimPoint.HasValue) return;
            gunAngle = mod.localAimLatchedDegrees;
            if (PlayerSetCurrentGunAngleDelegate != null)
            {
                PlayerSetCurrentGunAngleDelegate(__instance, mod.localAimLatchedDegrees);
            }
            else if (PlayerCurrentGunAngleField != null)
            {
                try { PlayerCurrentGunAngleField.SetValue(__instance, mod.localAimLatchedDegrees); }
                catch (Exception) { }
            }
        }

        // Bounded diagnostic: one line per slot per RemoteGunLogSeconds that answers, from the objects
        // this process actually draws against, whether the teammate's gun exists and from which native
        // sprite.  It is throttled per slot so a gated/unresolved gun cannot flood the log.
        private const float RemoteGunLogSeconds = 5f;
        private readonly Dictionary<int, float> remoteGunLogAt = new Dictionary<int, float>();

        private void LogRemoteGun(int slot, Peer peer, string reason)
        {
            if (!verboseLogs) return;
            float last;
            if (remoteGunLogAt.TryGetValue(slot, out last) && Time.unscaledTime - last < RemoteGunLogSeconds) return;
            remoteGunLogAt[slot] = Time.unscaledTime;
            string collection = "";
            string sprite = "";
            bool visible = false;
            bool bound = false;
            try
            {
                RemoteGunVisual visual;
                if (remoteGunVisuals.TryGetValue(slot, out visual) && visual.go != null && visual.sprite != null)
                {
                    tk2dBaseSprite drawn = visual.sprite;
                    tk2dSpriteCollectionData data = drawn.Collection;
                    if (data != null)
                    {
                        collection = data.spriteCollectionName != null ? data.spriteCollectionName : "";
                        int id = drawn.spriteId;
                        if (data.spriteDefinitions != null && id >= 0 && id < data.spriteDefinitions.Length
                            && data.spriteDefinitions[id] != null)
                            sprite = data.spriteDefinitions[id].name != null ? data.spriteDefinitions[id].name : "";
                    }
                    visible = drawn.renderer != null && drawn.renderer.enabled;
                    bound = data != null && sprite.Length > 0;
                }
            }
            catch (Exception) { }
            LogBoth("REMOTE-GUN slot=" + slot
                + " gunId=" + (peer != null ? peer.remoteGunId : NoRemoteGun)
                + " spriteId=" + (peer != null ? peer.remoteGunSprite : NoRemoteGun)
                + " collection=" + collection + " sprite=" + sprite
                + " visible=" + (visible ? "true" : "false")
                + " bound=" + (bound ? "true" : "false")
                + " reason=" + reason);
        }

        private readonly Dictionary<int, RemoteGunVisual> remoteGunVisuals = new Dictionary<int, RemoteGunVisual>();
        // Plan #215 C2.1: one operation record per slot, bounded by the slot namespace
        // (0..MaxPeers); an origin change replaces the record, it is never appended beside a key.
        private readonly Dictionary<int, RemoteGunOperation> remoteGunOperations =
            new Dictionary<int, RemoteGunOperation>();
        // The window a Fire phase gets to be accompanied by a 0x77 shot on this receiver.  It only
        // measures the diagnostic counter below; the receiver never synthesizes fire from a phase.
        private const float RemoteGunFireSampleWindow = 0.25f;
        // #225: the second gun of a native dual pair is its own visual line.  Kept here (not on Peer)
        // so Mod.cs's pose/peer records and the primary gun drive stay byte-for-byte unchanged.
        private readonly Dictionary<int, RemoteGunVisual> remoteSecondaryGunVisuals =
            new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, RemoteSecondarySample> remoteSecondarySamples =
            new Dictionary<int, RemoteSecondarySample>();
        private readonly List<int> scratchSecondaryGunSlots = new List<int>();
        private readonly Dictionary<ushort, GunVisualResource> gunVisualResources = new Dictionary<ushort, GunVisualResource>();
        // Offset quantisation: 1/256 of a world unit is far below one screen pixel at the game's
        // camera scale, and it keeps the two axes inside one int16 each.
        private const float HandOffsetScale = 256f;
        private ushort lastLocalGunId = NoRemoteGun;
        private tk2dSpriteCollectionData lastLocalGunCollection;
        private long localGunSwitches;
        // #225: the descriptor-level identity of the secondary gun as last written.  A change here
        // (including pair appear/disappear) is what forces a descriptor on its own; the per-sample
        // sprite is not identity and must not churn the equipment revision.
        private ushort lastLocalSecondaryGunId = NoRemoteGun;
        private ushort lastLocalSecondaryBaseSprite;
        private ushort lastLocalSecondaryCollectionHash;
        private ushort lastLocalSecondaryContentHash;
        private byte lastLocalSecondaryClipCount;
        private bool lastLocalSecondaryPresent;
        private long localSecondarySwitches;
        private long secondaryPresenceSamples;
        private long secondaryFooterMisses;
        private long remoteSecondarySamplesReceived;
        private long remoteSecondaryVisualsCreated, remoteSecondaryVisualsDisposed, remoteSecondaryRetired;
        private long remoteSecondaryAwaitingDescriptor, remoteSecondarySpriteUpdates, remoteSecondarySpriteFallbacks;
        private long remoteSecondaryCollectionMismatches;
        private long remoteGunVisualsCreated, remoteGunVisualsDisposed, remoteGunFooterMisses;
        private long remoteGunOutOfHandFrames;
        private long remoteGunSpriteUpdates, remoteGunSpriteFallbacks;
        // Plan #215 C2.3 diagnostics: operation segments rebuilt from the footer, stale operation
        // ids dropped as delayed traffic, records replaced by an origin change, reload windows
        // opened, and Fire phases that arrived without a matching 0x77 shot.  The last number is
        // diagnostic only (momus 口径): it is never read by a pass/failure decision.
        private long remoteGunOperationSegments, remoteGunOperationStale, remoteGunOperationResets;
        private long remoteGunReloadWindows, remoteGunEmptyGuardedSamples;
        // Descriptor accounting: what the receiver actually did with the low-frequency record.
        // A missing atlas can be observed on both hands every render frame.
        // Snapshot numbers now; format only when DescribeRemoteGuns is read.
        private struct DescriptorRefusal
        {
            public string label, missing;
            public ushort gun, hash, local, sprite;

            public override string ToString()
            {
                if (missing != null) return "gun" + gun + " atlas" + hash + missing;
                return label == null ? "" : label + gun + " remote" + hash + " local" + local + " sprite" + sprite;
            }
        }
        private DescriptorRefusal descriptorLastRefusal;
        private long descriptorAccepted, descriptorStale, descriptorHashMismatch, descriptorGated,
            descriptorRequestsSent, descriptorRequestsAnswered, descriptorRefused;
        // A record whose atlas this process cannot resolve is not drawable; a record whose *id* is
        // unknown here but whose atlas exists is (the mod-asset case).  Both are counted, and the
        // atlas lookup behind the second one is cached, so the search runs at most once per atlas.
        private long descriptorCollectionUnresolved, descriptorResolvedByHash, descriptorDrawnFromHash,
            collectionIndexBuilds;
        private readonly Dictionary<ushort, GunVisualResource> gunVisualResourcesByHash =
            new Dictionary<ushort, GunVisualResource>();
        private readonly List<tk2dSpriteCollectionData> collectionIndex = new List<tk2dSpriteCollectionData>();
        // 同一枪 id 下原生允许的另一种图集形态（TransformGunSynergyProcessor 换图集但保留 id），
        // key=((ulong)gunId<<16)|atlasHash，与 gunVisualResourcesByHash 一样有界、命中时复验。
        private readonly Dictionary<ulong, GunVisualResource> provenFormGunVisuals =
            new Dictionary<ulong, GunVisualResource>();
        private readonly HashSet<ulong> provenFormGunVisualMisses = new HashSet<ulong>();
        private bool collectionIndexReady;
        private const int GunVisualCacheCapacity = 128;
        private const float GunAtlasRetrySeconds = 1f;
        private const float GunAtlasPositiveRecheckSeconds = 30f;
        private float gunAtlasRetryAt, gunAtlasPositiveRecheckAt;
        private ushort localEquipmentRevision = 1;
        private float descriptorResendAt;
        private float weaponFailureLogAt;
        private readonly byte[] weaponDescriptorScratchA = new byte[WeaponDescriptorSize];
        private readonly byte[] weaponDescriptorScratchB = new byte[WeaponDescriptorSize];
        private bool weaponDescriptorUseB;
        private int weaponDescriptorFailStreak;
        private int weaponDescriptorFailSuppressed;
        private bool weaponDescriptorHadFailure;
        private const float DescriptorRetryMinSeconds = 0.25f;
        private const float DescriptorRetryMaxSeconds = 4.0f;
        private readonly Dictionary<int, RemoteWeaponDescriptor> remoteGunDescriptors =
            new Dictionary<int, RemoteWeaponDescriptor>();
        private readonly Dictionary<int, RemoteWeaponDescriptor> remoteWeaponDescriptorHeads =
            new Dictionary<int, RemoteWeaponDescriptor>();
        private byte[] lastBuiltWeaponDescriptor;
        private readonly List<int> scratchGunSlots = new List<int>();

        private void InvalidateLocalWeaponDescriptorPublication()
        {
            lastBuiltWeaponDescriptor = null;
            descriptorResendAt = 0f;
            weaponDescriptorFailStreak = 0;
            weaponDescriptorFailSuppressed = 0;
            weaponDescriptorHadFailure = false;
            lastLocalGunId = NoRemoteGun;
            lastLocalGunCollection = null;
            lastLocalSecondaryPresent = false;
            lastLocalSecondaryGunId = NoRemoteGun;
            lastLocalSecondaryBaseSprite = 0;
            lastLocalSecondaryCollectionHash = 0;
            lastLocalSecondaryContentHash = 0;
            lastLocalSecondaryClipCount = 0;
        }

        private void ResetLocalWeaponSendState()
        {
            InvalidateLocalWeaponDescriptorPublication();
            ResetLocalAimDeadzoneState();
        }

        // ---- receive-side charge VFX (lane #221) ------------------------------------------
        //
        // The footer carries phase 3 while the shooter charges, but not the shooter's charge time
        // or its active level.  A receiver therefore re-runs the native level lookup locally on the
        // same gun template: the clock is BraveTime.DeltaTime (Gun.cs:4131), the level is
        // ProjectileModule.GetChargeProjectile (ProjectileModule.cs:434-446), and each level's own
        // VfxPool is what the native Gun spawns (Gun.cs:3389-3401).  Nothing is added to the wire.
        //
        // Effect ownership is the one thing that must never be shared: the template pools belong to
        // the PickupObjectDatabase template and to the local player's own gun.  Each (slot, gunId,
        // level) gets a shallow clone - new VFXPool/VFXComplex wrappers over the same prefab
        // references - so the clone owns its spawned-object list and its DestroyAll can only
        // despawn this slot's effects.  The key includes the slot for exactly that reason: two
        // teammates holding the same gun must not share one clone.
        private const int ChargeCloneCapacity = 128;
        private readonly Dictionary<ChargePoolKey, VFXPool> remoteChargePools =
            new Dictionary<ChargePoolKey, VFXPool>();
        private readonly Dictionary<int, RemoteChargeState> remoteChargeStates =
            new Dictionary<int, RemoteChargeState>();
        private readonly List<int> scratchChargeSlots = new List<int>();
        private long remoteChargeStarts, remoteChargeLevelChanges, remoteChargeSpawns,
            remoteChargeRetires, remoteChargeUnresolved, remoteChargeErrors;
        private byte remoteChargeLastFlags;
        private Vector2 remoteChargeLastAnchorOffset;
        private string remoteChargeLastRetire = "";

        private struct ChargePoolKey : IEquatable<ChargePoolKey>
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
        private struct RemoteChargeLevel
        {
            public int level;
            public VFXPool clone;
        }

        // What the receiver believes about one slot's current charge operation.  The identity is the
        // footer's own operation key (slot, gunId, operationId); the phase leaving 3 retires it.
        private sealed class RemoteChargeState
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

        // ---- send side -------------------------------------------------------------------

        // The flat colour the shooter's own body material carries right now.  Read from the material
        // rather than from `PlayerController.baseFlatColorOverride`: the base is only the *starting*
        // value, and the value the game really writes for fire ((1,0,0,0.7)) is computed in the
        // player's own update.  Reading the material is the same statement the fixture makes when it
        // measures "what this end draws", so sender and receiver cannot disagree about the source.
        private static Color LocalFlatColor(tk2dBaseSprite sprite)
        {
            if (sprite == null || sprite.renderer == null) return new Color(0f, 0f, 0f, 0f);
            Material material = sprite.renderer.material;
            if (material == null || !material.HasProperty("_FlatColor")) return new Color(0f, 0f, 0f, 0f);
            return material.GetColor("_FlatColor");
        }

        // The footer is written straight into the pose packet.  Every field is read from the live
        // local player at this sample: the gun it actually holds, its quantised aim angle and the
        // animation state the body is in, so a receiver never has to infer a gun from the body.
        // Protocol 134 (#225): after the unchanged 24-byte primary footer, 14 bytes carry the same
        // sample for the second gun of a native dual-wield pair (player.CurrentSecondaryGun).
        private void WriteWeaponFooter(byte[] pkt)
        {
            pkt[WeaponFooterOffset] = ProtocolRevision;
            WriteDeathPresentation(pkt, GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null);
            ushort gunId = NoRemoteGun;
            ushort angle = 0;
            byte state = 0;
            // R10.3 (protocol 46): 这一帧射手自己身上的两个颜色通道——原生把活动效果的颜色写在身体
            // 材质的 _OverrideColor 上（毒/诅咒/吸蓝，空栈时是 (1,1,1,0)），火则写在 _FlatColor 上
            // （PlayerController 自己的 Update 每帧写，空的时候是 (0,0,0,0)）。声明在 try 外，读取在 try 内。
            Color overrideColor = new Color(1f, 1f, 1f, 0f);
            Color flatColor = new Color(0f, 0f, 0f, 0f);
            Vector2 handOffset = Vector2.zero;
            tk2dSpriteCollectionData collection = null;
            int spriteId = -1;
            byte phase = PhaseIdle;
            byte phaseFlags = 0;
            Gun gunInHand = null, secondaryInHand = null;
            ushort primaryBefore = localOperationId, secondaryBefore = localSecondaryOperationId;
            bool secondaryPresent = false;
            ushort secondaryGunId = NoRemoteGun;
            ushort secondaryBaseSprite = 0;
            ushort secondaryCollectionHash = 0;
            ushort secondaryContentHash = 0;
            byte secondaryClipCount = 0;
            ushort secondarySpriteId = 0;
            ushort secondaryAngle = 0;
            byte secondaryState = 0;
            Vector2 secondaryHandOffset = Vector2.zero;
            byte secondaryPhase = PhaseIdle;
            byte secondaryPhaseFlags = 0;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            bool primarySampled = false, secondarySampled = false;
            try
            {
                if (player != null)
                {
                    try { overrideColor = player.CurrentOverrideColor; }
                    catch (Exception error) { LogWeaponFailure("override color", error); }
                    try { flatColor = LocalFlatColor(player.sprite); }
                    catch (Exception error) { LogWeaponFailure("flat color", error); }
                }
                Gun gun = player != null ? player.CurrentGun : null;
                if (gun != null) gunId = ToWireGunId(EffectiveGunPickupId(gun));
                if (gunId != NoRemoteGun)
                {
                    gunInHand = gun;
                    Vector2 aimPoint = player.unadjustedAimPoint;
                    float degrees = ResolveStabilizedAimDegrees(player, aimPoint, gun.PickupObjectId);
                    angle = (ushort)Mathf.Clamp(Mathf.RoundToInt(degrees * 65535f / 360f), 0, 65535);
                    state = GunStateFlags(gun, player);
                    // The hand position the game itself is drawing at this sample, measured against
                    // the character *root* - the same transform the pose carries and the receiver
                    // positions the ghost with.  It moves with the animation and with the aim (the
                    // hand reaches out along the aim), so it has to travel per sample.
                    Vector3 gunPos = gun.transform.position;
                    Vector3 rootPos = player.transform.position;
                    handOffset = StabilizeLocalHandOffset(
                        new Vector2(gunPos.x - rootPos.x, gunPos.y - rootPos.y),
                        ref localPrimaryHandOffsetLatched, ref localLastPrimaryHandOffset);
                    tk2dBaseSprite gunSprite = gun.sprite;
                    if (gunSprite != null)
                    {
                        collection = gunSprite.Collection;
                        spriteId = gunSprite.spriteId;
                    }
                    phase = GunPhase(gun, player);
                    phase = SlashPhase(phase, gun);    // #223: legal Hero Sword swing window (7)
                    phaseFlags = UpdateOperation(phase, gun, ref localOperationId,
                        ref lastLocalPhase, ref localPhaseStartedAt);
                }
                else
                {
                    ResetLocalAimDeadzoneState();
                    SlashPhase(PhaseIdle, null);
                    PlayerSpaceshipController ship = player as PlayerSpaceshipController;
                    if (ship != null && ShipAimAngleField != null)
                    {
                        float degrees = (float)ShipAimAngleField.GetValue(ship) % 360f;
                        if (degrees < 0f) degrees += 360f;
                        angle = (ushort)Mathf.Clamp(Mathf.RoundToInt(degrees * 65535f / 360f), 0, 65535);
                    }
                }
                primarySampled = true;
            }
            catch (Exception error)
            {
                gunId = NoRemoteGun;
                gunInHand = null;
                spriteId = -1;
                angle = 0;
                state = 0;
                handOffset = Vector2.zero;
                phase = PhaseIdle;
                phaseFlags = 0;
                LogWeaponFailure("primary sample", error);
            }
            try
            {
                // #225: the second gun is sampled from the object the shooter's own game draws, by
                // the same rules as the primary (own sprite id/aim/hand/phase, never the primary's
                // values standing in for it).  CurrentSecondaryGun is the native reading: it is null
                // unless the native inventory is actually dual-wielding.
                Gun secondary = player != null ? player.CurrentSecondaryGun : null;
                if ((!primarySampled || gunId != NoRemoteGun) && secondary != null)
                    secondaryGunId = ToWireGunId(EffectiveGunPickupId(secondary));
                if (secondaryGunId != NoRemoteGun)
                {
                    secondaryInHand = secondary;
                    secondaryPresent = true;
                    Vector2 aimPoint = player.unadjustedAimPoint;
                    float degrees = ResolveStabilizedAimDegrees(player, aimPoint, gunInHand != null ? gunInHand.PickupObjectId : secondary.PickupObjectId);
                    secondaryAngle = (ushort)Mathf.Clamp(Mathf.RoundToInt(degrees * 65535f / 360f), 0, 65535);
                    secondaryState = GunStateFlags(secondary, player, true);
                    Vector3 gunPos = secondary.transform.position;
                    Vector3 rootPos = player.transform.position;
                    secondaryHandOffset = StabilizeLocalHandOffset(
                        new Vector2(gunPos.x - rootPos.x, gunPos.y - rootPos.y),
                        ref localSecondaryHandOffsetLatched, ref localLastSecondaryHandOffset);
                    tk2dBaseSprite secondarySprite = secondary.sprite;
                    if (secondarySprite != null)
                    {
                        secondarySpriteId = (ushort)Mathf.Clamp(secondarySprite.spriteId, 0, 65535);
                        secondaryBaseSprite = secondarySpriteId;
                        secondaryCollectionHash = CollectionHash(secondarySprite.Collection);
                        secondaryClipCount = (byte)Mathf.Clamp(
                            secondarySprite.Collection != null && secondarySprite.Collection.spriteDefinitions != null
                                ? secondarySprite.Collection.spriteDefinitions.Length : 0, 0, 255);
                    }
                    secondaryContentHash = GunContentHash(secondary, secondaryGunId);
                    secondaryPhase = GunPhase(secondary, player, true);
                    secondaryPhaseFlags = UpdateOperation(secondaryPhase, secondary, ref localSecondaryOperationId,
                        ref lastSecondaryPhase, ref secondaryPhaseStartedAt);
                }
                secondarySampled = true;
            }
            catch (Exception error)
            {
                secondaryPresent = false;
                secondaryInHand = null;
                secondaryState = 0;
                secondaryPhase = PhaseIdle;
                LogWeaponFailure("secondary sample", error);
            }
            // If primary sampling failed, SendWeaponDescriptor cannot publish a swapped pair this
            // frame. Suppress secondary presence unless its descriptor-level identity matches the
            // last announced pair so B's pose/sprite can never be rendered under A's descriptor.
            if (!primarySampled && secondaryPresent
                && !(lastLocalSecondaryPresent
                    && secondaryGunId == lastLocalSecondaryGunId
                    && secondaryCollectionHash == lastLocalSecondaryCollectionHash
                    && secondaryContentHash == lastLocalSecondaryContentHash
                    && secondaryClipCount == lastLocalSecondaryClipCount
                    && lastBuiltWeaponDescriptor != null
                    && lastBuiltWeaponDescriptor.Length == WeaponDescriptorSize
                    && lastBuiltWeaponDescriptor[7] == WeaponDescriptorKindGun
                    && lastBuiltWeaponDescriptor[57] == 1
                    && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 40) == secondaryGunId
                    && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 44) == secondaryCollectionHash
                    && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 46) == secondaryContentHash
                    && lastBuiltWeaponDescriptor[56] == secondaryClipCount))
            {
                secondaryPresent = false;
                secondaryInHand = null;
                secondaryState = 0;
                secondaryPhase = PhaseIdle;
                secondaryPhaseFlags = 0;
            }
            bool channelReady = IsWorldSessionEnvelopeReady();
            gunSwitchedThisSample = false;
            bool secondarySwitchedThisSample = false;
            if (channelReady && primarySampled && secondarySampled
                && (gunId != lastLocalGunId || collection != lastLocalGunCollection))
            {
                // A new gun - or the same gun drawn from another atlas - is a switch, and only a
                // switch makes the receiver build a new object.  Sprite changes within one gun are
                // written into the existing object instead.
                lastLocalGunId = gunId;
                lastLocalGunCollection = collection;
                localGunSwitches++;
                localEquipmentRevision++;
                if (localEquipmentRevision == 0) localEquipmentRevision = 1;
                gunSwitchedThisSample = true;
            }
            // lane #217: the native VFXPool calls captured since the previous sample ride the
            // phase-flag bits nothing wrote before (plan §2.1).  Calls captured for a gun that is
            // no longer in hand are dropped here, so an old gun's muzzle flash can never be drawn
            // on the new one; one sample takes at most GunVfxEventsPerSample and the rest wait.
            phaseFlags |= DrainGunVfxEvents(gunInHand, phase);
            secondaryPhaseFlags |= DrainSecondaryGunVfxEvents(secondaryInHand, secondaryPhase);
            state |= primaryShot.Sample(gunInHand, phase, ref localOperationId, primaryBefore);
            secondaryState |= secondaryShot.Sample(secondaryInHand, secondaryPhase, ref localSecondaryOperationId, secondaryBefore);
            ProjectileWire.WriteUInt32(pkt, WeaponMuzzleOverrideOffset, gunVfxOverrideAddress);
            // #225: SameWeaponIdentity only names primary bytes, so a secondary-only identity change
            // (other gun, atlas, content, clip, or the pair appearing/disappearing) has to move the
            // equipment revision explicitly or the receiver would never receive the new record.
            // A swap changes the primary too, so the revision is bumped once per sample.
            if (channelReady && primarySampled && secondarySampled
                && (secondaryPresent != lastLocalSecondaryPresent || secondaryGunId != lastLocalSecondaryGunId
                || secondaryCollectionHash != lastLocalSecondaryCollectionHash
                || secondaryContentHash != lastLocalSecondaryContentHash
                || secondaryClipCount != lastLocalSecondaryClipCount))
            {
                lastLocalSecondaryPresent = secondaryPresent;
                lastLocalSecondaryGunId = secondaryGunId;
                lastLocalSecondaryBaseSprite = secondaryBaseSprite;
                lastLocalSecondaryCollectionHash = secondaryCollectionHash;
                lastLocalSecondaryContentHash = secondaryContentHash;
                lastLocalSecondaryClipCount = secondaryClipCount;
                localSecondarySwitches++;
                if (!gunSwitchedThisSample)
                {
                    localEquipmentRevision++;
                    if (localEquipmentRevision == 0) localEquipmentRevision = 1;
                }
                secondarySwitchedThisSample = true;
            }
            if (secondaryPresent) secondaryPresenceSamples++;
            ProjectileWire.WriteUInt16(pkt, WeaponFooterOffset + 1, gunId);
            ProjectileWire.WriteUInt16(pkt, WeaponFooterOffset + 3, (ushort)Mathf.Clamp(spriteId, 0, 65535));
            ProjectileWire.WriteUInt16(pkt, WeaponFooterOffset + 5, angle);
            // bit6 = LifeOrb soul level (lifeOrbStateBits; see the GUN_STATE_FLAGS table above the
            // field's declaration in the lane #229 block).  An older receiver only masks 16|32 and
            // reads bit6 as "no soul"; an older sender leaves it clear.
            pkt[WeaponFooterOffset + 7] = (byte)(state | lifeOrbStateBits);
            pkt[OverrideColorOffset] = (byte)Mathf.Clamp(Mathf.RoundToInt(overrideColor.r * 255f), 0, 255);
            pkt[OverrideColorOffset + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(overrideColor.g * 255f), 0, 255);
            pkt[OverrideColorOffset + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(overrideColor.b * 255f), 0, 255);
            pkt[OverrideColorOffset + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(overrideColor.a * 255f), 0, 255);
            pkt[FlatColorOffset] = (byte)Mathf.Clamp(Mathf.RoundToInt(flatColor.r * 255f), 0, 255);
            pkt[FlatColorOffset + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(flatColor.g * 255f), 0, 255);
            pkt[FlatColorOffset + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(flatColor.b * 255f), 0, 255);
            pkt[FlatColorOffset + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(flatColor.a * 255f), 0, 255);
            WriteQuantised(pkt, WeaponFooterOffset + 8, handOffset.x);
            WriteQuantised(pkt, WeaponFooterOffset + 10, handOffset.y);
            pkt[WeaponPhaseOffset] = phase;
            ProjectileWire.WriteUInt16(pkt, WeaponPhaseOffset + 1, localOperationId);
            pkt[WeaponPhaseOffset + 3] = phaseFlags;
            // The secondary block is cleared even though the pose buffer is new: an unchanged
            // buffer must never resurrect a pair the shooter already broke.
            Array.Clear(pkt, WeaponSecondaryOffset, WeaponSecondaryBlockSize);
            if (secondaryPresent)
            {
                pkt[WeaponSecondaryOffset] = 1;
                ProjectileWire.WriteUInt16(pkt, WeaponSecondaryOffset + 1, secondarySpriteId);
                ProjectileWire.WriteUInt16(pkt, WeaponSecondaryOffset + 3, secondaryAngle);
                pkt[WeaponSecondaryOffset + 5] = secondaryState;
                WriteQuantised(pkt, WeaponSecondaryOffset + 6, secondaryHandOffset.x);
                WriteQuantised(pkt, WeaponSecondaryOffset + 8, secondaryHandOffset.y);
                pkt[WeaponSecondaryOffset + 10] = secondaryPhase;
                ProjectileWire.WriteUInt16(pkt, WeaponSecondaryOffset + 11, localSecondaryOperationId);
                pkt[WeaponSecondaryOffset + 13] = secondaryPhaseFlags;
            }
            // A descriptor rides the same equipment change that starts a new gun: the receiver
            // cannot draw before it arrives, so it must not be left to a slow periodic tick alone.
            bool overrideActive = (phaseFlags & RemoteSecondarySample.PrimaryOverride) == RemoteSecondarySample.PrimaryOverride;
            if (channelReady && primarySampled && secondarySampled
                && (Time.unscaledTime >= descriptorResendAt || gunSwitchedThisSample || secondarySwitchedThisSample
                    || (secondaryPresent && overrideActive)))
                SendWeaponDescriptor(BitConverter.ToUInt32(pkt, 28));

            // 402 reads only presence bit 0 and ignores 70..73 unless the primary
            // override flags are all set. A tagged pose uses that idle word only;
            // an actual override keeps the complete address and pairs by source tick.
            // BuildWeaponDescriptor may advance the revision, so tag after it returns.
            if (channelReady && secondaryPresent && !overrideActive)
            {
                pkt[WeaponSecondaryOffset] |= RemoteSecondarySample.Versioned;
                ProjectileWire.WriteUInt16(pkt, WeaponMuzzleOverrideOffset, localEquipmentRevision);
                ProjectileWire.WriteUInt16(pkt, WeaponMuzzleOverrideOffset + 2, secondaryGunId);
            }
        }

        private void LogWeaponFailure(string operation, Exception error)
        {
            if (Time.unscaledTime < weaponFailureLogAt) return;
            weaponFailureLogAt = Time.unscaledTime + 2f;
            LogBoth("WEAPON: " + operation + " failed: " + (error == null ? "send rejected" : error.Message));
        }

        // Gun.ContinueAttack keeps IsFiring set even after a blocked muzzle clears this
        // instance's loop. Read the actual latch without boxing a bool on every pose.
        private static readonly Func<Gun, bool> ContinuousMuzzleOut = BuildContinuousMuzzleReader();

        private static Func<Gun, bool> BuildContinuousMuzzleReader()
        {
            System.Reflection.FieldInfo field = AccessTools.Field(typeof(Gun), "m_isContinuousMuzzleFlashOut");
            if (field == null) return null;
            try
            {
                var getter = new System.Reflection.Emit.DynamicMethod("Etgm_ContinuousMuzzleOut",
                    typeof(bool), new Type[] { typeof(Gun) }, typeof(Gun), true);
                var il = getter.GetILGenerator();
                il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0);
                il.Emit(System.Reflection.Emit.OpCodes.Ldfld, field);
                il.Emit(System.Reflection.Emit.OpCodes.Ret);
                return (Func<Gun, bool>)getter.CreateDelegate(typeof(Func<Gun, bool>));
            }
            catch (Exception) { return null; }
        }

        private static bool GunFireActive(Gun gun)
        {
            if (!gun.IsFiring) return false;
            if (!gun.usesContinuousMuzzleFlash || ContinuousMuzzleOut == null || ContinuousMuzzleOut(gun)) return true;
            // Beam loops have their own presentation and don't depend on a muzzle pool.
            ProjectileModule module = gun.DefaultModule;
            return module != null && module.shootStyle == ProjectileModule.ShootStyle.Beam;
        }

        // The native phase of the held weapon, as far as this process can read it.  A phase is
        // reported only when the native state actually says so; anything unreadable stays Idle.
        private static byte GunPhase(Gun gun, PlayerController player)
        {
            return GunPhase(gun, player, false);
        }

        // #225: the same reading for either hand.  Comparing a second gun against player.CurrentGun
        // would report it as thrown out on every sample, so the hand the caller is sampling decides
        // which slot names "in hand now".
        private static byte GunPhase(Gun gun, PlayerController player, bool secondary)
        {
            try
            {
                // Same reading as the state bits: the phase describes the *hand*, so a gun that
                // is back under the player's attach point is not "thrown out" even while its
                // CurrentOwner is still null and its IsInWorld flag is still set from the throw.
                if (!GunInHand(gun, player)
                    || (secondary ? player.CurrentSecondaryGun != gun : player.CurrentGun != gun))
                    return PhaseThrownOut;
                if (gun.CurrentOwner == null && gun.IsPreppedForThrow) return PhaseThrownOut;
                if (gun.IsPreppedForThrow) return PhaseThrowPrep;
                if (gun.IsCharging) return PhaseCharge;
                if (gun.IsReloading || (gun.IsHeroSword && gun.spriteAnimator != null
                    && !string.IsNullOrEmpty(gun.reloadAnimation)
                    && gun.spriteAnimator.IsPlaying(gun.reloadAnimation))) return PhaseReload;
                if (GunFireActive(gun)) return PhaseFire;
                if (gun.DidTransformGunThisFrame) return PhaseTransform;
            }
            catch (Exception) { }
            return PhaseIdle;
        }

        // Repeat the event ID, not the trigger level. If another native operation owns the ID,
        // its reload/charge/VFX must never be relabelled as a retransmission of this shot.
        private const byte ShadowShotBit = 0x80;
        private struct ShadowShotPulse
        {
            private Gun gun;
            private int copies, pending, lastFrame;
            private ushort sentId;

            public void Note(Gun fired)
            {
                if (gun == fired && lastFrame == Time.frameCount) return; // pellet/mirrored setter
                if (gun != fired) pending = 0;
                gun = fired;
                lastFrame = Time.frameCount;
                pending = fired.DefaultModule != null
                    && fired.DefaultModule.shootStyle == ProjectileModule.ShootStyle.SemiAutomatic ? pending + 1 : 1;
            }

            public byte Sample(Gun inHand, byte phase, ref ushort operationId, ushort before)
            {
                if (gun == null) return 0;
                // A 1-clip gun (e.g. Quad Laser) or final bullet in any magazine immediately
                // transitions to PhaseReload on the same frame it fires; preserve the already-noted
                // shot pulse across that transition instead of dropping it.
                bool reloadWithShot = phase == PhaseReload
                    && (pending > 0 || (copies > 0 && operationId == sentId));
                if (gun != inHand || (phase != PhaseFire && phase != PhaseIdle && phase != PhaseSlash && !reloadWithShot))
                {
                    this = default(ShadowShotPulse);
                    return 0;
                }
                if (pending > 0)
                {
                    pending--;
                    if (before == operationId)
                    {
                        operationId++;
                        if (operationId == 0) operationId = 1;
                    }
                    sentId = operationId;
                    copies = 3;
                }
                if (copies == 0 || operationId != sentId) return 0;
                copies--;
                return ShadowShotBit;
            }
        }
        private ShadowShotPulse primaryShot, secondaryShot;
        private ushort localOperationId;
        private ushort localSecondaryOperationId;
        private byte lastLocalPhase = PhaseIdle;
        private byte lastSecondaryPhase = PhaseIdle;
        private bool gunSwitchedThisSample;

        // Operation semantics, exactly as far as they can be read natively: a new operation id
        // means "a new fire/reload/charge/throw started at this sample", and the stop flag means
        // "the previous operation phase ended here, with or without a completion packet".  The
        // receiver therefore never depends on a single End event surviving.
        private byte UpdateOperation(byte phase, Gun gun, ref ushort operationId,
            ref byte lastPhase, ref float phaseStartedAt)
        {
            byte flags = 0;
            bool starting = phase != PhaseIdle
                && (phase != lastPhase || (phase == PhaseFire && !gun.IsFiring));
            if (starting && phase != lastPhase)
            {
                operationId++;
                if (operationId == 0) operationId = 1;
                flags |= 1;
                phaseStartedAt = Time.unscaledTime;
            }
            if (lastPhase != PhaseIdle && phase != lastPhase)
                flags |= 2;                       // the previous operation phase ended here
            if (phase == PhaseTransform && lastPhase == PhaseTransform)
                phase = PhaseIdle;                // the transform latch is consumed once
            lastPhase = phase;
            return flags;
        }

        // ---- #223 Hero Sword slash witness ------------------------------------------------
        // Native facts only: the gun is a sword (Gun.IsHeroSword) and its own animator is
        // playing the shoot clip that Gun.Attack starts ONLY inside the legal branch
        // (decompiled/Gun.cs:2897-2906: gate :2900, StartCoroutine(HandleSlash) :2903,
        // HandleShootAnimation(null) :2904).  A cooldown-rejected tap sets IsFiring (:2951) but
        // never reaches :2903-:2904, so it cannot latch here.
        //
        // Fixture expectation (momus plan review, A4): the cooldown variant taps once legally,
        // then again 50ms later and is refused by the 0.5s cooldown
        // (tests/GunSyncFixtureActions.cs:1085-1090); the refused tap sets IsFiring but never
        // enters the legal branch.  The expected evidence is therefore
        // "phase=7 edges == native HandleSlash rows (=1)", NOT "phase=7 absent", and the refused
        // tap adds no edge.  A 417/813 first tap from full health still captures its 0x77
        // projectile (P channel, untouched here, Gun.cs:4617-4620); 574 (HeroSwordDoesntBlank)
        // never captures 0x77.
        //
        // Semantics: phase 7 is the "legal swing animation window", NOT a damage window - a
        // receiver must not use it for damage.  When the 0.25s latch outlives the clip and the
        // phase falls back to a non-Idle value, the existing UpdateOperation raises the stop
        // bit (bit1) and opens the next operation (bit0); that extra op-id increment is normal
        // and is supporting evidence only.
        private const float SlashLatchSeconds = 0.25f;   // >= HandleSlash's 0.2s window; >= 4 samples at 20Hz
        private Gun localSwordGun;
        private bool localSwordAnimWasPlaying;
        private float localSlashLatchUntil;
        private bool localSlashUnobservableLogged;

        // The writer's phase with the Hero Sword swing witness folded in: PhaseSlash while the
        // sword's own shoot clip is playing (or within the latch), otherwise the given phase.
        private byte SlashPhase(byte phase, Gun gun)
        {
            try
            {
                if (localSwordGun != gun)
                {
                    localSwordGun = gun;
                    localSwordAnimWasPlaying = false;
                    localSlashLatchUntil = 0f;
                }
                if (gun == null || !gun.IsHeroSword || phase == PhaseReload
                    || phase == PhaseThrowPrep || phase == PhaseThrownOut)
                {
                    localSwordAnimWasPlaying = false;
                    localSlashLatchUntil = 0f;
                    return phase;
                }
                tk2dSpriteAnimator anim = gun.spriteAnimator;
                string clip = gun.shootAnimation;
                if (anim == null || string.IsNullOrEmpty(clip))
                {
                    if (!localSlashUnobservableLogged)
                    {
                        localSlashUnobservableLogged = true;
                        LogBoth("hero sword slash witness unavailable: gun=" + gun.PickupObjectId
                            + " anim=" + (anim != null) + " clip=" + (clip == null ? "null" : clip));
                    }
                    localSwordAnimWasPlaying = false;
                    localSlashLatchUntil = 0f;
                    return phase;
                }
                bool playing = anim.IsPlaying(clip);
                float now = Time.unscaledTime;
                if (playing && !localSwordAnimWasPlaying) localSlashLatchUntil = now + SlashLatchSeconds;
                localSwordAnimWasPlaying = playing;
                if (playing || now < localSlashLatchUntil) return PhaseSlash;
            }
            catch (Exception) { }
            return phase;
        }

        private float localPhaseStartedAt, secondaryPhaseStartedAt;

        private static void WriteQuantised(byte[] pkt, int offset, float value)
        {
            int quantised = Mathf.Clamp(Mathf.RoundToInt(value * HandOffsetScale), -32768, 32767);
            ProjectileWire.WriteUInt16(pkt, offset, unchecked((ushort)quantised));
        }

        private static float ReadQuantised(byte[] data, int offset)
        {
            return (float)BitConverter.ToInt16(data, offset) / HandOffsetScale;
        }

        // The state bits the receiver needs to pick a sprite phase.  They describe what the gun is
        // doing, not how it is drawn: the actual sprite still comes from the gun's own assets.
        // Only facts this process can read natively are set; a bit nobody sets stays clear.
        private static byte GunStateFlags(Gun gun, PlayerController player)
        {
            return GunStateFlags(gun, player, false);
        }

        // #225: the state bits are per hand for the same reason as GunPhase; bit 16 still describes
        // the body's primary hand only, so a secondary sample never invents a "holstered" reading.
        private static byte GunStateFlags(Gun gun, PlayerController player, bool secondary)
        {
            byte flags = 0;
            try
            {
                // DriveShadowGun also reads bit 0 as a hold independently of the phase.
                if (GunFireActive(gun)) flags |= 1;
                if (gun.IsReloading) flags |= 2;
                if (gun.IsCharging) flags |= 4;
                if (player.IsDodgeRolling) flags |= 8;
                if (!secondary && player.CurrentGun == null) flags |= 16;   // holstered / no gun in hand
                // 32 = this gun is not attached to the player's hand right now.  It is read from
                // the parent the game itself moves (see GunInHand): CurrentGun keeps naming a
                // thrown gun and Gun.IsInWorld stays true after the gun has come back, so neither
                // of those says whether it is in hand.
                if (!GunInHand(gun, player)
                    || (secondary ? player.CurrentSecondaryGun != gun : player.CurrentGun != gun))
                    flags |= 32;
                EtgMultiplayerPlugin plugin = Instance;
                if (gun != null && gun.IsTrickGun && plugin != null && plugin.IsLocalTrickGunAlternate(gun))
                    flags |= 64;
            }
            catch (Exception) { }
            return flags;
        }

        // Whether the shooter's own game currently has this gun attached to the player's hand.
        // The parent chain is the reading the game moves when a gun is thrown and when it comes
        // back: measured on a real throw, a returned gun sits under the player's GunAttachPoint
        // 0.81 units from the root with its renderer on and the same reference as CurrentGun,
        // while Gun.IsInWorld - which the phase used to be built on - stays true forever
        // afterwards.  A phase built on that sticky flag read "thrown out" for six seconds of
        // samples after the return and hid a gun the shooter's own game was drawing.
        private static bool GunInHand(Gun gun, PlayerController player)
        {
            if (gun == null) return false;
            try
            {
                if (player == null) return false;
                Transform parent = gun.transform.parent;
                return parent != null && parent.IsChildOf(player.transform);
            }
            catch (Exception)
            {
                // Unreadable is treated as "in hand": the other error hides a gun the shooter's
                // own game may be drawing, which a receiver cannot correct for.
                return true;
            }
        }

        // ---- plan 11.3 descriptor (0x14) and its request (0x15) ---------------------------

        // A stable 16-bit fingerprint of the sprite atlas a gun is drawn from, computed the same
        // way on both sides: a receiver whose atlas does not hash the same as the sender's must not
        // silently draw a different picture.
        internal static ushort CollectionHash(tk2dSpriteCollectionData collection)
        {
            if (collection == null) return 0;
            uint hash = 2166136261u;
            string name = collection.spriteCollectionName != null ? collection.spriteCollectionName : "";
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= name[i];
                hash *= 16777619u;
            }
            int count = collection.spriteDefinitions != null ? collection.spriteDefinitions.Length : 0;
            hash ^= (uint)count;
            hash *= 16777619u;
            return (ushort)(hash ^ (hash >> 16));
        }

        // What the gun *is*, not how it is drawn: the id, its module count and the first projectile
        // it fires.  Two builds whose gun ids agree but whose contents differ are a real content
        // mismatch, and this is the number that says so.
        internal static ushort GunContentHash(Gun gun, ushort wireId)
        {
            if (gun == null) return 0;
            uint hash = 2166136261u;
            hash ^= wireId; hash *= 16777619u;
            int modules = gun.Volley != null && gun.Volley.projectiles != null ? gun.Volley.projectiles.Count : 0;
            hash ^= (uint)modules; hash *= 16777619u;
            // A projectile is not a pickup, so its "what it is" identity is the prefab name the
            // descriptor fingerprint reads - a stable string for both sides of the wire.
            ProjectileModule first = gun.DefaultModule;
            Projectile projectile = first != null ? first.GetCurrentProjectile() : null;
            string projectileName = projectile != null && projectile.gameObject != null
                ? projectile.gameObject.name : "";
            for (int i = 0; i < projectileName.Length; i++)
            {
                hash ^= projectileName[i];
                hash *= 16777619u;
            }
            return (ushort)(hash ^ (hash >> 16));
        }

        // The anchors the plan asks for: where the game holds this gun and where it shoots from,
        // measured live at this sample because both are per gun *and* per character.
        private byte[] BuildWeaponDescriptor()
        {
            byte[] pkt = weaponDescriptorUseB ? weaponDescriptorScratchB : weaponDescriptorScratchA;
            Array.Clear(pkt, 0, pkt.Length);
            ProjectileWire.WriteUInt32(pkt, 0, Magic);
            pkt[4] = MsgWeaponDescriptor;
            pkt[5] = mySlot;
            pkt[6] = ProtocolRevision;
            ushort gunId = NoRemoteGun;
            ushort baseSprite = 0, collectionHash = 0, contentHash = 0, clipCount = 0;
            Vector2 hand = Vector2.zero, muzzle = Vector2.zero;
            ushort secondaryGunId = NoRemoteGun;
            ushort secondaryBaseSprite = 0, secondaryCollectionHash = 0, secondaryContentHash = 0,
                secondaryClipCount = 0;
            Vector2 secondaryHand = Vector2.zero, secondaryMuzzle = Vector2.zero;
            bool secondaryPresent = false;
            byte variant = 0;
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                Gun gun = player != null ? player.CurrentGun : null;
                variant = player != null ? (byte)player.characterIdentity : (byte)0;
                if (gun != null) gunId = ToWireGunId(EffectiveGunPickupId(gun));
                if (gunId != NoRemoteGun)
                {
                    tk2dBaseSprite gunSprite = gun.sprite;
                    if (gunSprite != null)
                    {
                        baseSprite = (ushort)Mathf.Clamp(gunSprite.spriteId, 0, 65535);
                        collectionHash = CollectionHash(gunSprite.Collection);
                        clipCount = (byte)Mathf.Clamp(
                            gunSprite.Collection != null && gunSprite.Collection.spriteDefinitions != null
                                ? gunSprite.Collection.spriteDefinitions.Length : 0, 0, 255);
                    }
                    contentHash = GunContentHash(gun, gunId);
                    Vector3 root = player.transform.position;
                    Vector3 gunPos = gun.transform.position;
                    hand = new Vector2(gunPos.x - root.x, gunPos.y - root.y);
                    if (gun.barrelOffset != null)
                    {
                        Vector3 barrel = gun.barrelOffset.position;
                        muzzle = new Vector2(barrel.x - root.x, barrel.y - root.y);
                    }
                }
                // #225: the descriptor names the second gun too - which gun it is, its atlas/content
                // fingerprint and the anchors the receiver places it by.  The per-sample block only
                // carries the mutable sample (sprite/aim/hand/phase), so a receiver can never draw a
                // pair member from a primary-gun stand-in.
                Gun secondary = player != null ? player.CurrentSecondaryGun : null;
                if (gunId != NoRemoteGun && secondary != null) secondaryGunId = ToWireGunId(EffectiveGunPickupId(secondary));
                if (secondaryGunId != NoRemoteGun)
                {
                    secondaryPresent = true;
                    tk2dBaseSprite secondarySprite = secondary.sprite;
                    if (secondarySprite != null)
                    {
                        secondaryBaseSprite = (ushort)Mathf.Clamp(secondarySprite.spriteId, 0, 65535);
                        secondaryCollectionHash = CollectionHash(secondarySprite.Collection);
                        secondaryClipCount = (ushort)Mathf.Clamp(
                            secondarySprite.Collection != null && secondarySprite.Collection.spriteDefinitions != null
                                ? secondarySprite.Collection.spriteDefinitions.Length : 0, 0, 255);
                    }
                    secondaryContentHash = GunContentHash(secondary, secondaryGunId);
                    Vector3 root = player.transform.position;
                    Vector3 secondaryPos = secondary.transform.position;
                    secondaryHand = new Vector2(secondaryPos.x - root.x, secondaryPos.y - root.y);
                    if (secondary.barrelOffset != null)
                    {
                        Vector3 barrel = secondary.barrelOffset.position;
                        secondaryMuzzle = new Vector2(barrel.x - root.x, barrel.y - root.y);
                    }
                }
            }
            pkt[7] = gunId == NoRemoteGun ? WeaponDescriptorKindEmpty : WeaponDescriptorKindGun;
            ProjectileWire.WriteUInt16(pkt, 8, localEquipmentRevision);
            ProjectileWire.WriteUInt16(pkt, 10, gunId);
            ProjectileWire.WriteUInt16(pkt, 12, baseSprite);
            ProjectileWire.WriteUInt16(pkt, 14, collectionHash);
            ProjectileWire.WriteUInt16(pkt, 16, contentHash);
            WriteQuantised(pkt, 18, hand.x);
            WriteQuantised(pkt, 20, hand.y);
            WriteQuantised(pkt, 22, muzzle.x);
            WriteQuantised(pkt, 24, muzzle.y);
            pkt[26] = (byte)clipCount;
            pkt[27] = variant;
            ProjectileWire.WriteUInt32(pkt, 28, (uint)(Time.unscaledTime * 1000f));
            ProjectileWire.WriteUInt32(pkt, 32, (uint)CurrentWorldFloor());
            // protocol 18: the binding this process's datagrams actually carry.  The
            // `localOriginBinding` *field* is written only by the client's slot assignment
            // (src/EtgMultiplayerSession.cs:186), so on a host it is 0 for the whole run
            // (src/EtgMultiplayerIdentity.cs:42) - every host descriptor then named originBinding 0
            // and the client refused it at WeaponDescriptorOriginCurrent (`descriptor.originBinding != 0`).
            // The envelope these descriptors ride already uses LocalOriginBinding()
            // (src/EtgMultiplayerWorld.cs:468, :478), and on a client that method returns the very same
            // field, so naming it here changes nothing on the client and fixes the host.
            ProjectileWire.WriteUInt32(pkt, 36, LocalOriginBinding());
            // #225: append-only secondary identity block.  An absent pair is the sentinel gun id plus
            // an all-zero tail, so a receiver that reused a record's bytes cannot see a stale pair.
            ProjectileWire.WriteUInt16(pkt, 40, secondaryGunId);
            ProjectileWire.WriteUInt16(pkt, 42, secondaryBaseSprite);
            ProjectileWire.WriteUInt16(pkt, 44, secondaryCollectionHash);
            ProjectileWire.WriteUInt16(pkt, 46, secondaryContentHash);
            WriteQuantised(pkt, 48, secondaryHand.x);
            WriteQuantised(pkt, 50, secondaryHand.y);
            WriteQuantised(pkt, 52, secondaryMuzzle.x);
            WriteQuantised(pkt, 54, secondaryMuzzle.y);
            pkt[56] = (byte)secondaryClipCount;
            pkt[57] = secondaryPresent ? (byte)1 : (byte)0;
            // Native content/character changes can occur without a gun or atlas switch.
            if (lastBuiltWeaponDescriptor != null && !SameWeaponIdentity(lastBuiltWeaponDescriptor, pkt)
                && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 8) == localEquipmentRevision)
            {
                if (++localEquipmentRevision == 0) localEquipmentRevision++;
                ProjectileWire.WriteUInt16(pkt, 8, localEquipmentRevision);
            }
            lastBuiltWeaponDescriptor = pkt;
            weaponDescriptorUseB = !weaponDescriptorUseB;
            return pkt;
        }

        private void SendWeaponDescriptor(uint? poseTick = null)
        {
            if (!IsWorldSessionEnvelopeReady()) return;
            ushort previousRevision = localEquipmentRevision;
            byte[] previousDescriptor = lastBuiltWeaponDescriptor;
            bool previousUseB = weaponDescriptorUseB;
            float now = Time.unscaledTime;
            float backoff = Mathf.Min(DescriptorRetryMaxSeconds,
                DescriptorRetryMinSeconds * (1 << Math.Min(weaponDescriptorFailStreak, 4)));
            descriptorResendAt = now + backoff;
            try
            {
                byte[] descriptor = BuildWeaponDescriptor();
                if (poseTick.HasValue) ProjectileWire.WriteUInt32(descriptor, 28, poseTick.Value);
                if (BroadcastWorldPacket(descriptor))
                {
                    if (weaponDescriptorHadFailure)
                    {
                        LogBoth("WEAPON: descriptor send recovered after " + weaponDescriptorFailStreak
                            + " failures (suppressed=" + weaponDescriptorFailSuppressed + ")");
                        weaponDescriptorHadFailure = false;
                        weaponDescriptorFailSuppressed = 0;
                    }
                    weaponDescriptorFailStreak = 0;
                    descriptorResendAt = now + DescriptorResendSeconds;
                    return;
                }
                weaponDescriptorFailStreak++;
                weaponDescriptorHadFailure = true;
                if (now >= weaponFailureLogAt)
                {
                    int suppressed = weaponDescriptorFailSuppressed;
                    weaponDescriptorFailSuppressed = 0;
                    weaponFailureLogAt = now + 2f;
                    LogBoth("WEAPON: descriptor failed: send rejected (streak=" + weaponDescriptorFailStreak
                        + (suppressed > 0 ? " suppressed=" + suppressed : "") + ")");
                }
                else
                {
                    weaponDescriptorFailSuppressed++;
                }
            }
            catch (Exception error)
            {
                weaponDescriptorFailStreak++;
                weaponDescriptorHadFailure = true;
                LogWeaponFailure("descriptor", error);
            }
            localEquipmentRevision = previousRevision;
            lastBuiltWeaponDescriptor = previousDescriptor;
            weaponDescriptorUseB = previousUseB;
        }

        private const float DescriptorResendSeconds = 2f;

        // The record a weapon descriptor belongs to is the SLOT record (remotePlayers[slot]) on
        // every end, never the *connection* record (peers[handle]).  The two are different objects
        // in this product: a connection record is built at attach time (src/EtgMultiplayerIdentity.cs:432,
        // :472) and the slot record is built from that connection's traffic
        // (src/EtgMultiplayerSession.cs:601-607, src/EtgMultiplayerIdentityAnnouncements.cs:144-150).
        // PeerForSlot() deliberately answers slot 0 with peers[manualPeer] (the connection), and a
        // connection record's originBinding is only ever written by the host's BindPeerOrigin
        // (src/EtgMultiplayerIdentity.cs:130-137) - on a client it stays 0, while the host's binding
        // lives on remotePlayers[0] (src/EtgMultiplayerIdentityAnnouncements.cs:157).  Resolving the
        // owner through PeerForSlot therefore made every descriptor look like it came from another
        // peer (host side) or compared it against binding 0 (client side).
        private Peer WeaponOwnerForSlot(int slot)
        {
            if (slot < 0 || slot > MaxPeers) return null;
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) && peer != null && peer.assignedSlot == slot
                ? peer : null;
        }

        private bool WeaponDescriptorOriginCurrent(Peer peer, RemoteWeaponDescriptor descriptor)
        {
            return peer != null && descriptor != null && sessionStarted
                && wireSessionId != Guid.Empty && sessionEpoch != 0
                && peer.assignedSlot >= 0 && peer.assignedSlot <= MaxPeers
                && ReferenceEquals(WeaponOwnerForSlot(peer.assignedSlot), peer)
                && ReferenceEquals(descriptor.owner, peer)
                && descriptor.wireSession == wireSessionId && descriptor.epoch == sessionEpoch
                && descriptor.originBinding != 0 && descriptor.originBinding == peer.originBinding
                && descriptor.floor == (IsClient ? myFloor : hostFloorCounter);
        }

        private static bool SameWeaponIdentity(byte[] a, byte[] b)
        {
            return a[7] == b[7] && a[10] == b[10] && a[11] == b[11]
                && a[14] == b[14] && a[15] == b[15] && a[16] == b[16] && a[17] == b[17]
                && a[26] == b[26] && a[27] == b[27]
                && a[40] == b[40] && a[41] == b[41]
                && a[44] == b[44] && a[45] == b[45] && a[46] == b[46] && a[47] == b[47]
                && a[56] == b[56] && a[57] == b[57];
        }

        private static bool SameWeaponSample(byte[] a, byte[] b)
        {
            for (int i = 0; i < WeaponDescriptorSize; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private bool IngestWeaponDescriptor(Peer peer, byte[] data)
        {
            if (peer == null || data == null || data.Length != WeaponDescriptorSize
                || BitConverter.ToInt32(data, 0) != Magic || data[4] != MsgWeaponDescriptor
                || data[5] != peer.assignedSlot || data[6] != ProtocolRevision
                || (data[7] != WeaponDescriptorKindGun && data[7] != WeaponDescriptorKindEmpty)
                || BitConverter.ToUInt16(data, 8) == 0
                || (data[7] == WeaponDescriptorKindEmpty) != (BitConverter.ToUInt16(data, 10) == NoRemoteGun)
                || data[57] > 1)
            {
                descriptorRefused++;
                return false;
            }
            // #225 (protocol 134): the secondary block is validated as one unit.  When its present
            // bit is set it must name a real gun and the primary record must be a gun too; when it
            // is clear the block is the sentinel gun id plus an all-zero tail, so a padded/rewritten
            // record cannot smuggle a pair past the gate.
            bool secondaryPresent = (data[57] & 1) != 0;
            ushort incomingSecondaryGunId = BitConverter.ToUInt16(data, 40);
            if (secondaryPresent)
            {
                if (data[7] != WeaponDescriptorKindGun || incomingSecondaryGunId == NoRemoteGun)
                {
                    descriptorRefused++;
                    return false;
                }
            }
            else
            {
                if (incomingSecondaryGunId != NoRemoteGun) { descriptorRefused++; return false; }
                for (int i = 42; i < WeaponDescriptorSize; i++)
                    if (data[i] != 0) { descriptorRefused++; return false; }
            }
            ushort incomingGunId = FromWireGunId(BitConverter.ToUInt16(data, 10));
            ushort localSecondaryGunId = secondaryPresent ? FromWireGunId(incomingSecondaryGunId) : NoRemoteGun;
            if ((data[7] == WeaponDescriptorKindGun && incomingGunId == NoRemoteGun)
                || (secondaryPresent && localSecondaryGunId == NoRemoteGun))
            { descriptorRefused++; return false; }
            ushort revision = BitConverter.ToUInt16(data, 8);
            int slot = peer.assignedSlot;
            int floor = BitConverter.ToInt32(data, 32);
            uint binding = BitConverter.ToUInt32(data, 36), tick = BitConverter.ToUInt32(data, 28);
            // Classify repeats before materializing the descriptor. A catalog
            // retry can reuse the retained sample but must not relay it twice.
            RemoteWeaponDescriptor current;
            bool fresh = true;
            if (remoteWeaponDescriptorHeads.TryGetValue(slot, out current)
                && WeaponDescriptorOriginCurrent(peer, current))
            {
                if (binding != current.originBinding || floor != current.floor)
                { descriptorRefused++; return false; }
                if (revision != current.equipmentRevision)
                {
                    if (unchecked((short)(revision - current.equipmentRevision)) <= 0)
                    { descriptorStale++; return false; }
                }
                else
                {
                    if (!SameWeaponIdentity(current.sample, data)) { descriptorRefused++; return false; }
                    if (tick == current.sourceTick)
                    {
                        if (!SameWeaponSample(current.sample, data)) { descriptorRefused++; return false; }
                        RemoteWeaponDescriptor installed;
                        if (remoteGunDescriptors.TryGetValue(slot, out installed) && ReferenceEquals(installed, current))
                        { descriptorStale++; return false; }
                        fresh = false; // A newly available catalog may resolve the identical retained sample.
                    }
                    else if (unchecked((int)(tick - current.sourceTick)) <= 0)
                    { descriptorStale++; return false; }
                }
            }
            var descriptor = fresh ? new RemoteWeaponDescriptor {
                owner = peer, wireSession = wireSessionId, epoch = sessionEpoch,
                floor = floor, originBinding = binding,
                present = true, kind = data[7],
                equipmentRevision = revision,
                gunId = incomingGunId, baseSpriteId = BitConverter.ToUInt16(data, 12),
                collectionHash = BitConverter.ToUInt16(data, 14), contentHash = BitConverter.ToUInt16(data, 16),
                handAnchor = new Vector2(ReadQuantised(data, 18), ReadQuantised(data, 20)),
                muzzleAnchor = new Vector2(ReadQuantised(data, 22), ReadQuantised(data, 24)),
                clipCount = data[26], variant = data[27], sourceTick = tick,
                receivedAt = (long)(Time.unscaledTime * 1000f),
                secondaryGunId = localSecondaryGunId,
                secondaryBaseSpriteId = BitConverter.ToUInt16(data, 42),
                secondaryCollectionHash = BitConverter.ToUInt16(data, 44),
                secondaryContentHash = BitConverter.ToUInt16(data, 46),
                secondaryHandAnchor = new Vector2(ReadQuantised(data, 48), ReadQuantised(data, 50)),
                secondaryMuzzleAnchor = new Vector2(ReadQuantised(data, 52), ReadQuantised(data, 54)),
                secondaryClipCount = data[56],
                secondaryFlags = localSecondaryGunId != NoRemoteGun ? data[57] : (byte)0
            } : current;
            if (fresh)
            {
                if (!WeaponDescriptorOriginCurrent(peer, descriptor)) { descriptorRefused++; return false; }
                descriptor.sample = (byte[])data.Clone();
                remoteWeaponDescriptorHeads[slot] = descriptor;
            }
            // The record is only installed when this process can actually resolve what it names.
            // Installing first and refusing later at draw time means one unresolvable record stays
            // "current": the receiver stops drawing, re-counts the same mismatch every frame, and
            // the last good record is gone.  So an atlas this process does not have is refused here
            // (counted, with the two numbers and the gun), and the previous record stays in place.
            ushort incomingHash = descriptor.collectionHash;
            if (descriptor.kind == WeaponDescriptorKindGun)
            {
                GunVisualResource known = ResolveGunVisual(incomingGunId);
                if (known != null && known.collection != null)
                {
                    ushort localHash = CollectionHash(known.collection);
                    if (localHash != incomingHash)
                    {
                        // A gun whose id is the base form can legitimately be drawn from another
                        // atlas after a native transform.  Accept only an atlas this same gun's own
                        // processor edges prove; otherwise the original refusal stands unchanged.
                        GunVisualResource form = ResolveProvenFormGunVisual(incomingGunId, incomingHash,
                            BitConverter.ToUInt16(data, 12));
                        if (form == null)
                        {
                            descriptorHashMismatch++;
                            descriptorRefused++;
                            descriptorLastRefusal = new DescriptorRefusal { label = "gun", gun = incomingGunId,
                                hash = incomingHash, local = localHash, sprite = descriptor.baseSpriteId };
                            return fresh;
                        }
                    }
                }
                else if (ResolveGunVisualByHash(incomingHash, BitConverter.ToUInt16(data, 12)) == null)
                {
                    // Neither the id nor the atlas is available here: nothing could ever be drawn
                    // from it, so it does not become the current record either.
                    descriptorCollectionUnresolved++;
                    descriptorRefused++;
                    descriptorLastRefusal = new DescriptorRefusal { gun = incomingGunId,
                        hash = incomingHash, missing = " unresolved" };
                    return fresh;
                }
            }
            remoteGunDescriptors[slot] = descriptor;
            descriptorAccepted++;
            // The equipment change that gated the gun is answered as soon as the record lands.
            peer.remoteGunGated = false;
            return fresh;
        }

        private void RequestWeaponDescriptor(Peer peer)
        {
            if (!IsWorldSessionEnvelopeReady()) return;
            if (peer == null || Time.unscaledTime - peer.lastDescriptorRequestAt < 1f) return;
            peer.lastDescriptorRequestAt = Time.unscaledTime;
            byte[] pkt = new byte[12];
            ProjectileWire.WriteUInt32(pkt, 0, Magic);
            pkt[4] = MsgWeaponDescriptorRequest;
            pkt[5] = (byte)peer.assignedSlot;
            pkt[6] = ProtocolRevision;
            pkt[7] = 1;                                     // reason: a gun is present without a descriptor
            ProjectileWire.WriteUInt16(pkt, 8, localEquipmentRevision);
            if (BroadcastWorldPacket(pkt)) descriptorRequestsSent++;
        }

        // ---- descriptor plumbing on the receiving and relaying ends ------------------------

        // Client side: the host (or a relayed teammate) published a descriptor.  The authoring
        // slot is in the packet, so the record is attributed to the player it describes.
        internal void AcceptWeaponDescriptorPacket(byte[] data)
        {
            if (data == null || data.Length != WeaponDescriptorSize) { descriptorRefused++; return; }
            int slot = data[5];
            // The descriptor describes a player, so it is installed on that player's slot record -
            // the record the gun gate and the ghost drive read (see WeaponOwnerForSlot).  Slot 0 is
            // the host: PeerForSlot(0) answers with the connection record, whose originBinding a
            // client never learns, which is why a null/foreign answer here is a refusal and not a
            // silent fallback.
            Peer peer = WeaponOwnerForSlot(slot);
            if (peer == null) { descriptorRefused++; return; }
            IngestWeaponDescriptor(peer, data);
        }

        internal void HandleWeaponDescriptorRequestFromHost(byte[] data)
        {
            if (data == null || data.Length < 12) { descriptorRefused++; return; }
            if (!IsWorldSessionEnvelopeReady()) return;
            // A request about this process's own gun is answered directly; anything else is the
            // host's business and is ignored here.
            if (data[5] == mySlot && data[6] == ProtocolRevision)
            {
                descriptorRequestsAnswered++;
                SendWeaponDescriptor();
            }
        }

        private bool WeaponDescriptorSenderCurrent(Peer connection)
        {
            Peer live;
            return hosting && !IsClient && connection != null && connection.assignedSlot > 0
                && currentEnvelopeBinding != 0 && currentEnvelopeBinding == connection.originBinding
                && peers.TryGetValue(connection.handle, out live) && ReferenceEquals(live, connection);
        }

        // Host side: a client's descriptor.  It must describe the sender's own slot (a client
        // cannot publish someone else's equipment), is ingested for the host's view of that peer,
        // and is then relayed to the other clients.
        private void HandleClientWeaponDescriptor(byte[] data, Peer connection)
        {
            if (data == null || data.Length != WeaponDescriptorSize || data[6] != ProtocolRevision
                || !WeaponDescriptorSenderCurrent(connection))
            {
                descriptorRefused++;
                return;
            }
            if (data[5] != connection.assignedSlot)
            {
                // Someone else's slot in the authoring field: refused, not relayed.
                descriptorRefused++;
                return;
            }
            // The connection is authenticated here (peers[handle] must BE this connection and the
            // authoring field must be the slot it was granted), but the record the descriptor is
            // installed on is the SLOT record.  Those are different Peer objects
            // (src/EtgMultiplayerSession.cs:601-607 builds the slot record; src/EtgMultiplayerIdentity.cs:432,
            // :472 builds the connection record), so the previous `ReferenceEquals(PeerForSlot(slot),
            // connection)` test could never be true and every client descriptor was counted as refused
            // and dropped - the host then answered descriptor requests forever without ever drawing or
            // relaying a gun (measured: `desc=ok0 ... req186/0:ref191` on both ends of
            // build/native237-floors-clean6).
            Peer peer = WeaponOwnerForSlot(data[5]);
            if (peer == null || peer.originBinding != connection.originBinding
                || !peer.handle.Equals(connection.handle)) { descriptorRefused++; return; }
            // Resource availability is local to each renderer. Relay only a fresh,
            // authenticated sample even when this host cannot draw its atlas.
            if (!IngestWeaponDescriptor(peer, data)) return;
            byte[] relay = (byte[])data.Clone();
            foreach (KeyValuePair<PeerHandle, Peer> other in peers)
                if (other.Value.assignedSlot > 0 && other.Value.lastRx < PeerTimeout
                    && !other.Key.Equals(connection.handle))
                    SendWorldPacket(relay, other.Key);
        }

        private void HandleClientWeaponDescriptorRequest(byte[] data, Peer connection)
        {
            if (data == null || data.Length < 12 || data[6] != ProtocolRevision
                || !WeaponDescriptorSenderCurrent(connection)) { descriptorRefused++; return; }
            if (!IsWorldSessionEnvelopeReady()) return;
            if (data[5] == mySlot)
            {
                descriptorRequestsAnswered++;
                SendWeaponDescriptor();
                return;
            }
            Peer wanted = PeerForSlot(data[5]);
            if (wanted == null || wanted.handle.IsValid == false) { descriptorRefused++; return; }
            byte[] relay = (byte[])data.Clone();
            SendWorldPacket(relay, wanted.handle);
        }

        // The peer that owns a slot, on either side of the connection: slot 0 is the host, which a
        // client reaches through its configured endpoint rather than through remotePlayers.
        private Peer PeerForSlot(int slot)
        {
            if (slot == 0)
            {
                Peer host;
                if (IsClient && HasManualPeer && peers.TryGetValue(manualPeer, out host)) return host;
                return null;
            }
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) ? peer : null;
        }

        internal RemoteWeaponDescriptor DescriptorFor(int slot)
        {
            RemoteWeaponDescriptor descriptor;
            return remoteGunDescriptors.TryGetValue(slot, out descriptor)
                && WeaponDescriptorOriginCurrent(WeaponOwnerForSlot(slot), descriptor) ? descriptor : null;
        }

        private static bool WeaponFooterValid(byte[] data)
        {
            return data.Length >= WeaponFooterOffset + WeaponFooterSize
                && data[WeaponFooterOffset] == ProtocolRevision;
        }

        // ---- receive side ----------------------------------------------------------------

        private void IngestWeaponFooter(Peer peer, byte[] data)
        {
            if (peer == null) return;
            bool validFooter = WeaponFooterValid(data);
            // Publish the library kind (or its absence) before the refused-footer return.
            IngestDeathPresentation(peer, validFooter ? data : null);
            if (!validFooter)
            {
                // A build with a different pose layout: keep the body pose (which is validated
                // separately) and show no gun rather than a wrong one.
                remoteGunFooterMisses++;
                peer.remoteGunId = NoRemoteGun;
                ObservePrimary(peer, data != null && data.Length >= 24 ? BitConverter.ToUInt16(data, 22) : (ushort)0);
                // #225: an invalid footer carries no trustworthy secondary block either.  The old
                // pair must not stay on screen behind a refused sample, so it is dropped here
                // instead of waiting for the next accepted footer.
                secondaryFooterMisses++;
                remoteSecondarySamples.Remove(peer.assignedSlot);
                DisposeRemoteSecondaryGunVisual(peer.assignedSlot, "footer-invalid");
                return;
            }
            peer.remoteGunId = FromWireGunId(BitConverter.ToUInt16(data, WeaponFooterOffset + 1));
            peer.remoteGunSprite = BitConverter.ToUInt16(data, WeaponFooterOffset + 3);
            peer.remoteGunAngle = BitConverter.ToUInt16(data, WeaponFooterOffset + 5);
            peer.remoteGunState = data[WeaponFooterOffset + 7];
            peer.remoteGunOffset = new Vector2(ReadQuantised(data, WeaponFooterOffset + 8),
                ReadQuantised(data, WeaponFooterOffset + 10));
            if (data.Length >= OverrideColorOffset + 4)
            {
                peer.remoteOverrideColor = new Color(data[OverrideColorOffset] / 255f,
                    data[OverrideColorOffset + 1] / 255f, data[OverrideColorOffset + 2] / 255f,
                    data[OverrideColorOffset + 3] / 255f);
                peer.hasRemoteOverrideColor = true;
            }
            if (data.Length >= FlatColorOffset + 4)
            {
                peer.remoteFlatColor = new Color(data[FlatColorOffset] / 255f,
                    data[FlatColorOffset + 1] / 255f, data[FlatColorOffset + 2] / 255f,
                    data[FlatColorOffset + 3] / 255f);
                peer.hasRemoteFlatColor = true;
            }
            if (data.Length >= WeaponPhaseOffset + 4)
            {
                peer.remotePhase = data[WeaponPhaseOffset];
                peer.remoteOperationId = BitConverter.ToUInt16(data, WeaponPhaseOffset + 1);
                peer.remoteOperationFlags = data[WeaponPhaseOffset + 3];
                peer.remoteMuzzleOverrideAddress = (peer.remoteOperationFlags
                    & (FlagFireCaptured | FlagFinalPool | FlagCriticalPool))
                    == (FlagFireCaptured | FlagFinalPool | FlagCriticalPool)
                    ? BitConverter.ToUInt32(data, WeaponMuzzleOverrideOffset) : 0u;
                // Plan #215 C2.2: the same sample's phase/opId/flags feed the bounded operation
                // record below.  Nothing is sent and no footer byte changes.
                IngestRemoteGunOperation(peer);
                ObservePrimary(peer, data != null && data.Length >= 24 ? BitConverter.ToUInt16(data, 22) : (ushort)0);
                // #218: a reload operation is the only reliable reload event on the wire (the
                // footer has no ammo or animation-frame fields), so latch it per slot: one new
                // operation id in PhaseReload starts exactly one rebuild of the native shells
                // and clips.
                int reloadSlot = peer.assignedSlot;
                RemoteGunOperation active;
                if (peer.remotePhase == PhaseReload && peer.remoteGunId != NoRemoteGun
                    && remoteGunOperations.TryGetValue(reloadSlot, out active)
                    && active.operationId == peer.remoteOperationId)
                {
                    // Never let a presentation failure escape into pose ingestion: the
                    // pose path must keep running even if the gun resource cannot be read.
                    try { StartRemoteReloadCasings(reloadSlot, peer); }
                    catch (Exception error)
                    {
                        remoteReloadCancelSkips++;
                        if (TakeRemoteReloadLog())
                            LogBoth("[casing] reload cancel slot=" + reloadSlot
                                + " op=" + peer.remoteOperationId + " gun=" + peer.remoteGunId
                                + " cancel=" + remoteReloadCancelSkips + " cause=exception "
                                + error.Message);
                    }
                }
            }
            // #225: the secondary block is sampled per pose, never inferred from the primary.  The
            // decoded sample is Weapons-owned; Peer keeps describing the primary gun only.
            RemoteSecondarySample secondary = new RemoteSecondarySample();
            secondary.present = (data[WeaponSecondaryOffset] & 1) != 0;
            if (secondary.present)
            {
                remoteSecondarySamplesReceived++;
                secondary.owner = peer;
                secondary.binding = peer.originBinding;
                secondary.epoch = sessionEpoch;
                secondary.wire = wireSessionId;
                secondary.floor = IsClient ? myFloor : hostFloorCounter;
                secondary.sourceTick = BitConverter.ToUInt32(data, 28);
                secondary.versioned = (data[WeaponSecondaryOffset] & RemoteSecondarySample.Versioned) != 0;
                if (secondary.versioned)
                {
                    if ((peer.remoteOperationFlags & RemoteSecondarySample.PrimaryOverride) == RemoteSecondarySample.PrimaryOverride)
                        secondary.present = false;
                    secondary.equipmentRevision = BitConverter.ToUInt16(data, WeaponMuzzleOverrideOffset);
                    secondary.gunId = FromWireGunId(BitConverter.ToUInt16(data, WeaponMuzzleOverrideOffset + 2));
                }
                secondary.spriteId = BitConverter.ToUInt16(data, WeaponSecondaryOffset + 1);
                secondary.angle = BitConverter.ToUInt16(data, WeaponSecondaryOffset + 3);
                secondary.state = data[WeaponSecondaryOffset + 5];
                secondary.offset = new Vector2(ReadQuantised(data, WeaponSecondaryOffset + 6),
                    ReadQuantised(data, WeaponSecondaryOffset + 8));
                secondary.phase = data[WeaponSecondaryOffset + 10];
                secondary.operationId = BitConverter.ToUInt16(data, WeaponSecondaryOffset + 11);
                secondary.operationFlags = data[WeaponSecondaryOffset + 13];
                // ShadowPlayer, shot mounts and the sprite must agree on whether
                // this hand is occupied, independently of the primary hand.
                if ((secondary.state & (16 | 32)) != 0 || secondary.phase == PhaseThrownOut)
                    secondary.present = false;
            }
            remoteSecondarySamples[peer.assignedSlot] = secondary;
            // Several accepted poses can precede one draw. Don't lose the stop between two bursts.
            ObserveRemoteMuzzlePhases(peer, secondary);
        }

        // ---- plan #215: receiver-side operation phases ------------------------------------

        // The footer already carries the shooter's phase, its operation segment id and the two
        // edges, so a receiver can rebuild "a fire/reload/charge segment ran from A to B" without
        // adding a byte: this is a local reconstruction gated by the same origin rules as the
        // descriptor.  A footer from a replaced connection, another epoch, another binding or
        // another slot record can never move the record the current body is drawn from.
        private void IngestRemoteGunOperation(Peer peer)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            if (slot < 0 || slot > MaxPeers) return;
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0) return;
            if (peer.originBinding == 0 || !ReferenceEquals(WeaponOwnerForSlot(slot), peer)) return;
            RemoteGunOperation operation;
            bool current = remoteGunOperations.TryGetValue(slot, out operation) && operation != null
                && ReferenceEquals(operation.owner, peer) && operation.wireSession == wireSessionId
                && operation.epoch == sessionEpoch && operation.originBinding == peer.originBinding;
            if (!current)
            {
                operation = new RemoteGunOperation {
                    owner = peer, wireSession = wireSessionId, epoch = sessionEpoch,
                    originBinding = peer.originBinding, slot = slot
                };
                remoteGunOperations[slot] = operation;
                remoteGunOperationResets++;
                BeginRemoteGunOperation(peer, operation);
                return;
            }
            if (operation.segments == 0)
            {
                BeginRemoteGunOperation(peer, operation);
                return;
            }
            if (peer.remoteOperationId != operation.operationId)
            {
                // The id is the shooter's operation-segment counter (wrap 0 -> 1, see
                // UpdateOperation).  An older id is delayed traffic: counted and dropped, never
                // applied to the current segment surface.
                if (unchecked((short)(peer.remoteOperationId - operation.operationId)) <= 0)
                {
                    operation.staleDrops++;
                    remoteGunOperationStale++;
                    return;
                }
                BeginRemoteGunOperation(peer, operation);
                return;
            }
            // Same segment: only the phase edge and the "previous operation ended" flag can move
            // inside it, and both mean the same thing here - an open reload window is closed.
            if (peer.remotePhase != operation.phase || (peer.remoteOperationFlags & 2) != 0)
            {
                CloseRemoteGunReload(operation);
                if (operation.phase == PhaseFire) ResolveRemoteGunFire(operation);
                operation.phase = peer.remotePhase;
                operation.flags = peer.remoteOperationFlags;
                operation.ingestedAt = Time.unscaledTime;
            }
        }

        private void BeginRemoteGunOperation(Peer peer, RemoteGunOperation operation)
        {
            // A new operation id means the previous segment is over even when its own end edge
            // was lost with a pose sample.
            CloseRemoteGunReload(operation);
            if (operation.phase == PhaseFire) ResolveRemoteGunFire(operation);
            operation.phase = peer.remotePhase;
            operation.operationId = peer.remoteOperationId;
            operation.flags = peer.remoteOperationFlags;
            operation.ingestedAt = Time.unscaledTime;
            operation.segments++;
            remoteGunOperationSegments++;
            if (operation.phase == PhaseReload)
            {
                // Edges come from the wire; the duration is the same gun's local reload time
                // because the owner's reload bonuses are not on the wire.  Presentation only:
                // progress is never a judgement input (plan §I).
                operation.reloadStartedAt = Time.unscaledTime;
                operation.reloadDuration = RemoteGunReloadDuration(peer.remoteGunId);
                operation.reloadEndedAt = 0f;
                operation.reloads++;
                remoteGunReloadWindows++;
            }
            else if (operation.phase == PhaseFire)
            {
                // An empty click never produces a Fire segment: Gun.Attack returns Empty from
                // HandleOutOfAmmo before m_isCurrentlyFiring is set (decompiled Gun.cs:2868-2878),
                // so this segment is where the receiver-side inconsistency diagnostic lives.
                operation.fireGunId = peer.remoteGunId;
                operation.fireShotSeen = false;
                operation.fireStartedAt = Time.unscaledTime;
                operation.fireDeadline = operation.fireStartedAt + RemoteGunFireSampleWindow;
                operation.fireCheckAt = operation.fireStartedAt;
                operation.firePending = true;
                operation.fireLease = null;
                for (int i = 0; i < operation.arrivals.Length; i++)
                {
                    RemoteGunOperation.Arrival arrival = operation.arrivals[i];
                    if (arrival.counted || !operation.MatchesFire(arrival) || !PlayerShotOwnerCurrent(arrival.lease)) continue;
                    operation.arrivals[i].counted = true;
                    operation.fireLease = arrival.lease;
                    operation.fireShotSeen = true;
                    break;
                }
            }
        }

        private void CloseRemoteGunReload(RemoteGunOperation operation)
        {
            if (operation.reloadStartedAt <= 0f || operation.reloadEndedAt >= operation.reloadStartedAt)
                return;
            operation.reloadEndedAt = Time.unscaledTime;
        }

        // Diagnostic only (momus 口径): a Fire phase that arrived without a matching 0x77 shot
        // inside its window is counted and nothing else happens - the product never synthesizes a
        // shot or a muzzle event from a phase; the 0x77 channel is the only fire surface here.
        private void ResolveRemoteGunFire(RemoteGunOperation operation)
        {
            if (!operation.firePending) return;
            operation.firePending = false;
            if (RemoteGunShotSeen(operation)) return;
            operation.emptyGuarded++;
            remoteGunEmptyGuardedSamples++;
        }

        // A first 0x77 may precede its Fire footer and may already be pooled by
        // the first render probe. Both ingestion and the live fallback use the
        // same lease, shell, wire-to-local gun and segment checks.
        private bool LatchRemoteGunShot(PlayerShot shot, RemoteGunOperation probe = null)
        {
            if (shot == null || shot.frame == null || shot.shell || shot.derivedVisual) return false;
            PlayerShotOwnerLease lease = shot.ownerLease;
            int slot = shot.frame.owner;
            // Filter unrelated and old live frames before resolving the owner
            // or mapping a wire id, even with a full teammate shot table.
            if (probe != null && (slot != probe.slot || shot.firstSeen > probe.fireDeadline
                || shot.firstSeen < probe.fireStartedAt - RemoteGunFireSampleWindow)) return false;
            if (lease == null || slot != lease.slot || slot < 0 || slot > MaxPeers
                || lease.owner == null || !PlayerShotOwnerCurrent(lease)
                || lease.session != wireSessionId || lease.epoch != sessionEpoch
                || lease.binding == 0 || lease.binding != lease.owner.originBinding) return false;
            // The host leases 0x77 to peers[handle], but receives the footer on
            // remotePlayers[slot]. PlayerShotOwnerCurrent authenticates the former;
            // join the latter by the same slot and live binding, not object identity.
            Peer body = WeaponOwnerForSlot(slot);
            if (body == null || body.originBinding != lease.binding
                || (probe != null && !ReferenceEquals(probe.owner, body))) return false;
            ushort gun = FromWireGunId(shot.frame.template);
            if (gun == NoRemoteGun) return false;
            RemoteGunOperation operation = probe;
            if (operation == null && (!remoteGunOperations.TryGetValue(slot, out operation)
                || operation == null || !ReferenceEquals(operation.owner, body)
                || operation.wireSession != lease.session || operation.epoch != lease.epoch
                || operation.originBinding != lease.binding))
            {
                // No pose yet. Seed only the slot lease, never a synthetic phase.
                operation = new RemoteGunOperation {
                    slot = slot, owner = body, wireSession = lease.session,
                    epoch = lease.epoch, originBinding = lease.binding
                };
                remoteGunOperations[slot] = operation;
                remoteGunOperationResets++;
            }
            if (operation.segments != 0 && body.remoteOperationId != operation.operationId) return false;
            RemoteGunOperation.Arrival arrival = new RemoteGunOperation.Arrival {
                lease = lease, gun = gun, at = shot.firstSeen
            };
            if (probe != null)
            {
                if (!operation.MatchesFire(arrival) || operation.AlreadyCounted(arrival)) return false;
                arrival.counted = true;
            }
            else if (operation.firePending && operation.MatchesFire(arrival))
            {
                operation.fireShotSeen = true;
                operation.fireLease = lease;
                arrival.counted = true;
            }
            operation.Remember(arrival);
            return arrival.counted;
        }

        private bool RemoteGunShotSeen(RemoteGunOperation operation)
        {
            if (operation.fireShotSeen)
            {
                operation.fireShotSeen = false;
                PlayerShotOwnerLease lease = operation.fireLease;
                operation.fireLease = null;
                // The next footer can already have changed the peer's operation
                // when resolving this segment. Validate the lease, not the new id.
                if (PlayerShotOwnerCurrent(lease)) return true;
            }
            try
            {
                foreach (KeyValuePair<ulong, PlayerShot> pair in teammateShots)
                    if (LatchRemoteGunShot(pair.Value, operation)) return true;
            }
            catch (Exception) { }
            return false;
        }

        private float RemoteGunReloadDuration(ushort gunId)
        {
            try
            {
                GunVisualResource resource = ResolveGunVisual(gunId);
                Gun gun = resource != null ? resource.nativeGun : null;
                return gun != null && gun.AdjustedReloadTime > 0f ? gun.AdjustedReloadTime : 0f;
            }
            catch (Exception) { return 0f; }
        }

        // ---- #218 reload casings/clips ---------------------------------------------------
        // The footer only reports "a reload operation started" (phase + operation id); the
        // native reload coroutine (decompiled/Gun.cs:5069-5132) then waits until the reload
        // animation reaches reloadShellLaunchFrame / reloadClipLaunchFrame to eject
        // shellsToLaunchOnReload shells / clipsToLaunchOnReload clips from the prefab's
        // Casing / Clip attach points.  These rebuild that from the gun resource the footer
        // names. Bind both hands to the actual slot incarnation. Rebuilding a
        // visual is not a new reload; a new floor or binding can reuse the id.
        private sealed class RemoteReloadOrigin
        {
            public Peer owner;
            public uint binding, epoch;
            public Guid wire;
            public int floor;
            public ushort primaryOp, secondaryOp, primaryGun, secondaryGun, secondaryRevision;
        }
        private readonly RemoteReloadOrigin[] remoteReloadOrigins = new RemoteReloadOrigin[MaxPeers + 1];
        private const int RemoteReloadLogLimit = 60;
        private const float RemoteReloadLogSeconds = 1f;
        private int remoteReloadLogs;
        private float remoteReloadLogAt;
        private long remoteReloadShells, remoteReloadClips, remoteReloadCancelSkips, remoteReloadNoConfig;

        // Reserve before concatenating any fields, including the coroutine's context.
        private bool TakeRemoteReloadLog()
        {
            if (!verboseLogs || remoteReloadLogs >= RemoteReloadLogLimit) return false;
            float now = Time.unscaledTime;
            if (now - remoteReloadLogAt < RemoteReloadLogSeconds) return false;
            remoteReloadLogAt = now;
            remoteReloadLogs++;
            return true;
        }

        private static string RemoteReloadContext(int slot, ushort operation, ushort gunId,
            int shellCount, int shellFrame, int clipCount, int clipFrame)
        {
            return " slot=" + slot + " op=" + operation + " gun=" + gunId
                + " nS=" + shellCount + " frameS=" + shellFrame
                + " nC=" + clipCount + " frameC=" + clipFrame;
        }

        // Momus #4: the same reload phase can carry a second operation (an interrupt that
        // starts a new reload without an idle sample in between), so a routine locked to the
        // previous operation id has to retire instead of racing the new one.
        private bool RemoteReloadRoutineCurrent(int slot, RemoteReloadOrigin origin,
            ushort gunId, ushort operation, bool secondary, ushort revision)
        {
            Peer peer = origin.owner;
            if (!ReferenceEquals(remoteReloadOrigins[slot], origin)
                || !ReferenceEquals(WeaponOwnerForSlot(slot), peer)
                || !ReloadSceneRoutineCurrent(origin.epoch, origin.wire, origin.floor, slot, origin.binding))
                return false;
            if (secondary)
            {
                RemoteSecondarySample sample;
                RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
                return descriptor != null && descriptor.secondaryGunId == gunId && descriptor.equipmentRevision == revision
                    && origin.secondaryOp == operation && origin.secondaryGun == gunId
                    && remoteSecondarySamples.TryGetValue(slot, out sample) && sample.Matches(descriptor)
                    && sample.phase == PhaseReload && sample.operationId == operation;
            }
            return origin.primaryOp == operation && origin.primaryGun == gunId
                && peer.remotePhase == PhaseReload && peer.remoteGunId == gunId
                && peer.remoteOperationId == operation;
        }

        private void StartRemoteReloadCasings(int slot, Peer peer, bool secondary = false,
            ushort overrideGunId = NoRemoteGun, ushort overrideOperation = 0)
        {
            if (!sessionStarted || peer == null || peer.originBinding == 0
                || !ReferenceEquals(WeaponOwnerForSlot(slot), peer)) return;
            ushort gunId = secondary ? overrideGunId : peer.remoteGunId;
            ushort operation = secondary ? overrideOperation : peer.remoteOperationId;
            if (operation == 0) return;
            RemoteReloadOrigin origin = remoteReloadOrigins[slot];
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (origin == null || !ReferenceEquals(origin.owner, peer) || origin.binding != peer.originBinding
                || origin.epoch != sessionEpoch || origin.wire != wireSessionId || origin.floor != floor)
            {
                remoteReloadOrigins[slot] = origin = new RemoteReloadOrigin {
                    owner = peer, binding = peer.originBinding, epoch = sessionEpoch, wire = wireSessionId, floor = floor
                };
            }
            if (secondary)
            {
                RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
                RemoteSecondarySample sample;
                if (!remoteSecondarySamples.TryGetValue(slot, out sample) || !sample.Matches(descriptor)
                    || descriptor.secondaryGunId != gunId || sample.operationId != operation) return;
                if (origin.secondaryOp == operation && origin.secondaryGun == gunId
                    && origin.secondaryRevision == descriptor.equipmentRevision) return;
                origin.secondaryRevision = descriptor.equipmentRevision;
                origin.secondaryOp = operation;
                origin.secondaryGun = gunId;
            }
            else
            {
                if (origin.primaryOp == operation && origin.primaryGun == gunId) return;
                origin.primaryOp = operation;
                origin.primaryGun = gunId;
            }
            Gun gun = pickupWireMap != null ? pickupWireMap.ShadowGun(gunId) : null;
            GameObject shellPrefab = gun != null ? gun.shellCasing : null;
            GameObject clipPrefab = gun != null ? gun.clipObject : null;
            int shellCount = gun != null ? gun.shellsToLaunchOnReload : 0;
            int shellFrame = gun != null ? gun.reloadShellLaunchFrame : 0;
            int clipCount = gun != null ? gun.clipsToLaunchOnReload : 0;
            int clipFrame = gun != null ? gun.reloadClipLaunchFrame : 0;
            bool wantShell = shellCount > 0 && shellPrefab != null;
            bool wantClip = clipCount > 0 && clipPrefab != null;
            if (!wantShell && !wantClip)
            {
                // Gun 2 (clipsToLaunchOnReload = 1 but clipObject is null) and gun 51 (all
                // zero) land here: their configured reload ejects nothing, and that is N/A
                // with config, not a missing effect.
                remoteReloadNoConfig++;
                if (TakeRemoteReloadLog())
                    LogBoth("[casing] reload slot=" + slot + " op=" + operation + " gun=" + gunId
                        + " nS=" + shellCount + " frameS=" + shellFrame
                        + " nC=" + clipCount + " frameC=" + clipFrame
                        + " wantS=0 wantC=0 cause=no-config");
                return;
            }
            bool fpsFallback;
            // The native coroutine plays emptyReloadAnimation only when it is set and the gun
            // is empty; the footer has no empty/half bit, so reloadAnimation is the primary
            // (momus note: 2/38/51 have no emptyReloadAnimation, so T1 has no difference).
            string clipName = gun != null && !string.IsNullOrEmpty(gun.reloadAnimation)
                ? gun.reloadAnimation : gun != null ? gun.emptyReloadAnimation : null;
            float fps = RemoteGunClipFps(gun, clipName, out fpsFallback);
            // The footer is sampled at the pose rate (20Hz by default) and the reload started
            // somewhere inside the last sampling interval: half an interval is subtracted so
            // the debris leaves roughly when the native one did, bounded below by zero.
            float sampleHalf = 0.5f / Mathf.Max(cfgSendRateHz.Value, 1f);
            float shellDelay = wantShell ? Mathf.Max(0f, shellFrame / fps - sampleHalf) : 0f;
            float clipDelay = wantClip ? Mathf.Max(0f, clipFrame / fps - sampleHalf) : 0f;
            if (TakeRemoteReloadLog())
                LogBoth("[casing] reload slot=" + slot + " op=" + operation + " gun=" + gunId
                    + " nS=" + shellCount + " frameS=" + shellFrame
                    + " nC=" + clipCount + " frameC=" + clipFrame
                    + " wantS=" + (wantShell ? "1" : "0") + " wantC=" + (wantClip ? "1" : "0")
                    + " fps=" + fps + " delayS=" + shellDelay + " delayC=" + clipDelay
                    + " fpsFallback=" + (fpsFallback ? "true" : "false"));
            StartCoroutine(RemoteReloadCasingRoutine(slot, origin, gunId, operation,
                shellPrefab, wantShell ? shellCount : 0, shellFrame, shellDelay,
                clipPrefab, wantClip ? clipCount : 0, clipFrame, clipDelay, secondary, origin.secondaryRevision));
        }

        private IEnumerator RemoteReloadCasingRoutine(int slot, RemoteReloadOrigin origin, ushort gunId, ushort operation,
            GameObject shellPrefab, int shellCount, int shellFrame, float shellDelay,
            GameObject clipPrefab, int clipCount, int clipFrame, float clipDelay, bool secondary, ushort revision)
        {
            Peer peer = origin.owner;
            bool shellDone = shellPrefab == null || shellCount <= 0;
            bool clipDone = clipPrefab == null || clipCount <= 0;
            string shellMount = "none", clipMount = "none";
            bool shellFallback = false, clipFallback = false;
            float elapsed = 0f;
            while (!shellDone || !clipDone)
            {
                yield return null;
                elapsed += BraveTime.DeltaTime;
                RemoteSecondarySample secSample = default(RemoteSecondarySample);
                if (secondary) remoteSecondarySamples.TryGetValue(slot, out secSample);
                if (!RemoteReloadRoutineCurrent(slot, origin, gunId, operation, secondary, revision))
                {
                    remoteReloadCancelSkips++;
                    if (TakeRemoteReloadLog())
                        LogBoth("[casing] reload cancel"
                            + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                            + " cancel=" + remoteReloadCancelSkips
                            + " phase=" + (secondary ? secSample.phase : peer.remotePhase));
                    yield break;
                }
                float aimAngle = (secondary ? secSample.angle : peer.remoteGunAngle) * 360f / 65535f;
                if (!shellDone && elapsed >= shellDelay)
                {
                    Vector3 position;
                    if (!RemoteCasingWorldPosition(slot, gunId, "Casing", aimAngle,
                            out position, out shellMount, out shellFallback, secondary))
                    {
                        remoteReloadCancelSkips++;
                        if (TakeRemoteReloadLog())
                            LogBoth("[casing] reload cancel"
                                + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                                + " cancel=" + remoteReloadCancelSkips
                                + " cause=no-mount");
                        yield break;
                    }
                    for (int i = 0; i < shellCount; i++) SpawnRemoteShellCasing(shellPrefab, position, aimAngle);
                    remoteReloadShells += shellCount;
                    shellDone = true;
                }
                if (!clipDone && elapsed >= clipDelay)
                {
                    Vector3 position;
                    if (!RemoteCasingWorldPosition(slot, gunId, "Clip", aimAngle,
                            out position, out clipMount, out clipFallback, secondary))
                    {
                        remoteReloadCancelSkips++;
                        if (TakeRemoteReloadLog())
                            LogBoth("[casing] reload cancel"
                                + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                                + " cancel=" + remoteReloadCancelSkips
                                + " cause=no-mount");
                        yield break;
                    }
                    for (int i = 0; i < clipCount; i++) SpawnRemoteReloadClip(clipPrefab, position, aimAngle);
                    remoteReloadClips += clipCount;
                    clipDone = true;
                }
            }
            if (TakeRemoteReloadLog())
                LogBoth("[casing] reload spawn"
                    + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                    + " shells=" + remoteReloadShells
                    + " clips=" + remoteReloadClips + " mountS=" + shellMount
                    + " fallbackS=" + (shellFallback ? "true" : "false")
                    + " mountC=" + clipMount + " fallbackC=" + (clipFallback ? "true" : "false"));
        }

        // Native SpawnClipAtPosition: position.WithZ(-0.05f), then DebrisObject.Trigger
        // ((0,-1,0), 0.25f) (decompiled/Gun.cs:3513-3538).
        private void SpawnRemoteReloadClip(GameObject prefab, Vector3 position, float angle)
        {
            if (prefab == null) return;
            GameObject go = SpawnManager.SpawnDebris(prefab, position.WithZ(-0.05f),
                Quaternion.Euler(0f, 0f, angle));
            if (go == null) return;
            DebrisObject debris = go.GetComponent<DebrisObject>();
            if (debris == null) return;
            debris.Trigger(new Vector3(0f, -1f, 0f), 0.25f);
        }

        // Gun.HandleAimRotation's own mirror rule, hysteresis included: the sprite flips to the
        // mirrored form once the quantised aim passes 105 degrees and back below 75.  Reproducing
        // the rule (instead of a single threshold) is what keeps a gun aimed straight up or down
        // from flickering between its two forms.
        private static bool MirrorGun(bool mirrored, float angle)
        {
            if (!mirrored && Mathf.Abs(BrakeAngle180(angle)) > 105f) return true;
            if (mirrored && Mathf.Abs(BrakeAngle180(angle)) < 75f) return false;
            return mirrored;
        }

        private static float BrakeAngle180(float angle)
        {
            angle = angle % 360f;
            if (angle > 180f) angle -= 360f;
            if (angle < -180f) angle += 360f;
            return angle;
        }

        // Plan #215 C2.3 (after the drawing gates): the descriptor gate has accepted this peer,
        // so read the operation record the same sample describes.  Reload progress and the
        // fire-phase check stay presentation-side bookkeeping - no sprite sample is changed, no
        // shot is synthesized, and the gun keeps drawing exactly what the shooter's game drew.
        private void ConsumeRemoteGunOperation(Peer peer)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            RemoteGunOperation operation;
            if (!remoteGunOperations.TryGetValue(slot, out operation) || operation == null) return;
            if (!ReferenceEquals(operation.owner, peer) || operation.wireSession != wireSessionId
                || operation.epoch != sessionEpoch || operation.originBinding != peer.originBinding)
            {
                // The same identity gate that keeps a descriptor current retires an operation
                // record: a replaced owner never inherits the previous segment.
                remoteGunOperations.Remove(slot);
                remoteGunOperationResets++;
                return;
            }
            if (!operation.firePending) return;
            // Diagnostic only: probe immediately, then at most twice more before the
            // mandatory final scan on deadline/phase change, regardless of render rate.
            float now = Time.unscaledTime;
            if (now >= operation.fireDeadline) ResolveRemoteGunFire(operation);
            else if (now >= operation.fireCheckAt)
            {
                operation.fireCheckAt = now + 0.1f;
                if (RemoteGunShotSeen(operation)) operation.firePending = false;
            }
        }

        // Called from the ghost drive with the body the receiver already interpolates, so the guns
        // use the same sample time as the body they belong to.  Both hands are driven from here;
        // the secondary runs after the primary's own returns so neither hand can suppress the other.
        private void UpdateRemoteGunVisual(Peer peer, GameObject ghost)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            if (ghost == null)
            {
                RetireRemoteCharge(slot, "ghost-missing");
                RetireRemoteGunPresentation(slot, "ghost-missing");
                return;
            }
            UpdateRemotePrimaryGunVisual(peer, ghost, slot);
            UpdateRemoteSecondaryGunVisual(peer, ghost, slot);
        }

        // R8.2/R8.3 primary gun drive; the pre-#225 primary path with #215's operation bookkeeping
        // (ConsumeRemoteGunOperation) kept exactly where #215 placed it.
        private void UpdateRemotePrimaryGunVisual(Peer peer, GameObject ghost, int slot)
        {
            // Lane #221 primary retirement judge: the footer phase leaving 3 (release, cancel,
            // fire, throw, transform, holster) retires the charge VFX unconditionally before any
            // branch below can keep drawing the gun.  The start/stop flags are diagnostic only.
            if (peer.remotePhase != PhaseCharge) RetireRemoteCharge(slot, "phase-left");
            RemoteGunVisual visual;
            bool exists = remoteGunVisuals.TryGetValue(slot, out visual) && visual.go != null;
            bool wasDrawReady = exists && visual.drawReady;
            if (exists)
            {
                // Presentation must not undo a failed sprite or placement update.
                visual.drawReady = false;
                remoteGunVisuals[slot] = visual;
            }
            // 16 = nothing in hand, 32 = the gun left the hand, and phase 5 = the sender's own
            // reading that this gun is out of its hand (in the world, or prepped and ownerless).
            // Any of them means this player must not be drawn holding a gun; the world object is a
            // separate channel.
            //
            // The phase is the one that actually carries it: the footer is written *from* the gun
            // that is in hand, so bits 16/32 can never be set in a footer (a footer cannot name a
            // gun that is not the current one), and a real throw was measured with the thrower's
            // own game reading inWorld=True for 247 of 294 frames while every receiver still had
            // gun 38 with state=0 and drew it glued to the ghost for the whole flight.  Phase 5 is
            // gated here instead, which is what the plan's held/air exclusivity clause needs.
            if (peer.remoteGunId == NoRemoteGun || (peer.remoteGunState & (16 | 32)) != 0
                || peer.remotePhase == PhaseThrownOut)
            {
                bool byPhase = peer.remoteGunId != NoRemoteGun && (peer.remoteGunState & (16 | 32)) == 0;
                if (byPhase) remoteGunOutOfHandFrames++;
                RetireRemoteCharge(slot, byPhase ? "out-of-hand-phase" : "no-gun");
                if (exists) DisposeRemoteGunVisual(slot, byPhase ? "out-of-hand-phase" : "no-gun");
                RetireRemoteGunPresentation(slot, byPhase ? "out-of-hand-phase" : "no-gun");
                LogRemoteGun(slot, peer, byPhase ? "out-of-hand-phase" : "no-gun");
                return;
            }
            // Plan 11.4.4: a gun is drawn only once the descriptor for it has arrived.  Drawing
            // first and correcting later is what puts a wrong gun on screen for a frame, and the
            // plan asks for the opposite: gate, request, then draw what was vouched for.
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            if (descriptor == null || !descriptor.present || descriptor.kind != WeaponDescriptorKindGun
                || descriptor.gunId != peer.remoteGunId)
            {
                RetireRemoteCharge(slot, "no-descriptor");
                if (exists) DisposeRemoteGunVisual(slot, "no-descriptor");
                RetireRemoteGunPresentation(slot, "no-descriptor");
                if (!peer.remoteGunGated)
                {
                    peer.remoteGunGated = true;
                    if (IsWorldSessionEnvelopeReady()) descriptorGated++;
                }
                RequestWeaponDescriptor(peer);
                LogRemoteGun(slot, peer, "no-descriptor");
                return;
            }
            peer.remoteGunGated = false;
            // Plan #215 C2.3: consume the operation this accepted sample described (reload
            // window bookkeeping and the diagnostic fire check only; the sprite chain below is
            // untouched and no shot is produced).
            ConsumeRemoteGunOperation(peer);
            // What to draw is decided in one place: the gun the id names if this process has it,
            // otherwise the atlas the descriptor vouched for (a mod asset, plan 11.3).  Nothing is
            // drawn from an id the database resolves to a different atlas than the shooter named.
            GunVisualResource resource = ResolveGunVisual(peer.remoteGunId);
            if (resource == null || resource.collection == null)
            {
                resource = ResolveGunVisualByHash(descriptor.collectionHash, descriptor.baseSpriteId);
                if (resource != null && resource.collection != null) descriptorDrawnFromHash++;
            }
            if (resource == null || resource.collection == null)
            {
                descriptorCollectionUnresolved++;
                descriptorLastRefusal = new DescriptorRefusal { gun = peer.remoteGunId,
                    hash = descriptor.collectionHash, missing = " unresolved at draw" };
                RetireRemoteCharge(slot, "resource-missing");
                if (exists) DisposeRemoteGunVisual(slot, "resource-missing");
                RetireRemoteGunPresentation(slot, "resource-missing");
                LogRemoteGun(slot, peer, "resource-missing");
                return;
            }
            // The descriptor names the atlas it was drawn from: if this process resolves a
            // different one for that gun id, the picture would be a different gun's, so the gun is
            // not drawn from it and the mismatch is counted instead of hidden.
            ushort localCollectionHash = CollectionHash(resource.collection);
            if (descriptor.collectionHash != localCollectionHash)
            {
                GunVisualResource form = ResolveProvenFormGunVisual(peer.remoteGunId,
                    descriptor.collectionHash, descriptor.baseSpriteId);
                if (form == null)
                {
                    descriptorHashMismatch++;
                    // Which gun, and the two numbers: a bare count cannot be told apart from a real
                    // content difference, and this one gates drawing entirely.
                    descriptorLastRefusal = new DescriptorRefusal { label = "draw gun", gun = peer.remoteGunId,
                        hash = descriptor.collectionHash, local = localCollectionHash, sprite = descriptor.baseSpriteId };
                    RetireRemoteCharge(slot, "collection-mismatch");
                    if (exists) DisposeRemoteGunVisual(slot, "collection-mismatch");
                    RetireRemoteGunPresentation(slot, "collection-mismatch");
                    LogRemoteGun(slot, peer, "collection-mismatch");
                    return;
                }
                resource = form;
            }
            if (!GunSpriteDrawable(resource, peer.remoteGunSprite))
            {
                remoteGunSpriteFallbacks++;
                RetireRemoteCharge(slot, "sprite-unavailable");
                if (exists) DisposeRemoteGunVisual(slot, "sprite-unavailable");
                RetireRemoteGunPresentation(slot, "sprite-unavailable");
                LogRemoteGun(slot, peer, "sprite-unavailable");
                return;
            }
            if (!exists || visual.gunId != peer.remoteGunId
                || !object.ReferenceEquals(visual.body, ghost)
                || !WeaponDescriptorOriginCurrent(peer, visual.origin))
            {
                if (exists) DisposeRemoteGunVisual(slot, "switch");
                visual = CreateRemoteGunVisual(slot, peer, resource, ghost, descriptor);
                wasDrawReady = false;
                if (visual.go == null)
                {
                    RetireRemoteCharge(slot, "create-failed");
                    RetireRemoteGunPresentation(slot, "create-failed");
                    LogRemoteGun(slot, peer, "create-failed");
                    return;
                }
            }
            else if (visual.sprite == null || visual.spriteId != peer.remoteGunSprite
                || !object.ReferenceEquals(visual.sprite.Collection, resource.collection))
            {
                // Same gun, a different sprite: the shooter's own gun is drawing a new form
                // (recoil frame, muzzle flash, or a morph).  Re-sprite the object that already
                // exists - building one per animation frame is what produced thousands of objects
                // a minute and a slow frame inside the soak.
                if (!ApplyRemoteGunSprite(slot, ref visual, resource, peer.remoteGunSprite))
                {
                    RetireRemoteCharge(slot, "sprite-unavailable");
                    return;
                }
            }
            // The gun is placed against the ghost root (the pose's own transform), not the body
            // sprite: the sampled offset above is relative to the character root, and mixing the two
            // frames is what moves a remote gun off the hand.
            Vector2 centre = ghost.transform.position;
            // 身体选了旧样本时，首枪几何也选同拍；当前身份/descriptor/资源和操作门保持即时。
            bool playedGeometry = peer.presGunPlayed && peer.presGunId == peer.remoteGunId;
            float footerAngle = peer.remoteGunAngle * 360f / 65535f;
            bool footerMirrored = resource.usesDirectionalIdleAnimations
                ? false
                : MirrorGun(visual.footerMirrored, footerAngle);
            float angle = playedGeometry ? peer.presGunAngle * 360f / 65535f : footerAngle;
            // The offset is the hand the shooter's own game is drawing at this sample, measured
            // against the same character root the ghost is positioned with, so it is applied as
            // it arrives - no re-mirroring, which would double the shooter's own facing.
            Vector2 offset = playedGeometry ? peer.presGunOffset : peer.remoteGunOffset;
            // A sample that carries no hand of its own (the very first after a switch) falls back
            // to the anchor the descriptor published, so the gun never appears at the body centre.
            if (offset.sqrMagnitude < 1e-6f) offset = descriptor.handAnchor;
            bool mirrored = resource.usesDirectionalIdleAnimations
                ? false
                : MirrorGun(visual.mirrored, angle);
            ushort appliedAimAngle = peer.remoteGunAngle;
            if (!resource.usesDirectionalIdleAnimations && wasDrawReady && mirrored != visual.mirrored)
            {
                float now = Time.unscaledTime;
                if (Mathf.Abs(Mathf.DeltaAngle(visual.lastAppliedAngle, angle)) > 150f
                    && now - visual.lastMirrorFlipAt < RemoteAimFlipDebounceSeconds)
                {
                    mirrored = visual.mirrored;
                    angle = visual.lastAppliedAngle;
                    footerMirrored = visual.footerMirrored;
                    footerAngle = visual.lastAppliedAngle;
                    appliedAimAngle = visual.aimAngle;
                }
                else
                {
                    visual.lastMirrorFlipAt = now;
                }
            }
            try
            {
                visual.go.transform.position = new Vector3(centre.x + offset.x, centre.y + offset.y,
                    ghost.transform.position.z - 0.01f);
                // The game's own rule: the gun's attach point rotates to the aim and the sprite is
                // mirrored vertically past 105 degrees (back below 75), so a left-aiming gun is
                // drawn as the same sprite rather than as its upside-down twin.
                visual.go.transform.localRotation = resource.preventRotation
                    ? Quaternion.identity
                    : Quaternion.Euler(0f, 0f, angle);
                tk2dBaseSprite gunSprite = visual.sprite;
                if (gunSprite != null)
                {
                    bool flipChanged = gunSprite.FlipY != mirrored;
                    if (flipChanged) gunSprite.FlipY = mirrored;
                    if (gunSprite.renderer != null && !gunSprite.renderer.enabled)
                        gunSprite.renderer.enabled = true;
                    if (!resource.forceFlat) gunSprite.UpdateZDepth();
                }
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++remoteGunSpriteFallbacks <= 8) LogBoth("remote gun placement failed: " + e.Message);
                RetireRemoteCharge(slot, "placement-failed");
                RetireRemoteGunPresentation(slot, "placement-failed");
                LogRemoteGun(slot, peer, "placement-failed");
                return;
            }
            visual.mirrored = mirrored;
            visual.footerMirrored = footerMirrored;
            visual.lastAppliedAngle = angle;
            visual.aimAngle = appliedAimAngle;
            visual.stateFlags = peer.remoteGunState;
            visual.lastOperationId = peer.remoteOperationId;
            visual.lastPhase = peer.remotePhase;
            visual.drawReady = true;
            remoteGunVisuals[slot] = visual;
            // lane #217: replay this sample's captured native pool calls now that the gun this
            // process draws is placed (plan §6 names this consumption point).  Only a fully
            // placed visual gets here, so a pool event can never invent a gun object; the native
            // spawn work itself lives in ReplayRemoteGunVfx, wired by InstallGunPresentationHooks.
            if (remoteGunVfxReplay != null) { try { remoteGunVfxReplay(slot); } catch (Exception) { } }
            // Lane #221: the charge VFX consumer runs only after the gun this process draws is
            // placed, so its anchor rides the same sample and aim as the gun.  It is the merged
            // file's only charge consumer and shares no mutable state with the #217/#222/#228
            // pool replay above.
            // Charge/VFX 仍读最新 footer 的角度，不跟随身体播放延迟。
            UpdateRemoteChargeVisual(slot, peer, visual.go, resource, descriptor, footerAngle, footerMirrored);
            LogRemoteGun(slot, peer, "drawn");
            TickRemoteGunPresentation(slot, peer, descriptor, visual);
        }

        // ---- #225 secondary gun drive -----------------------------------------------------
        // The second gun is created from the descriptor's own secondary identity (never the primary
        // gun's resource), updated from its own sample block and retired on its own conditions.  It
        // is deliberately not gated by the primary path: a refused/lost primary footer must not
        // leave a stale second gun, and the primary no-gun phase must not delete a gun the shooter
        // is still drawing.
        private void UpdateRemoteSecondaryGunVisual(Peer peer, GameObject ghost, int slot)
        {
            RemoteGunVisual visual;
            bool exists = remoteSecondaryGunVisuals.TryGetValue(slot, out visual) && visual.go != null;
            bool wasDrawReady = exists && visual.drawReady;
            if (exists)
            {
                visual.drawReady = false;
                remoteSecondaryGunVisuals[slot] = visual;
            }
            RemoteSecondarySample sample;
            bool sampled = remoteSecondarySamples.TryGetValue(slot, out sample) && sample.present;
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            if (!sampled || !sample.Matches(descriptor))
            {
                // A sample that names a second gun without a current descriptor naming it is waited
                // for, counted, and never drawn from a guess.
                if (sampled && IsWorldSessionEnvelopeReady())
                {
                    remoteSecondaryAwaitingDescriptor++;
                    RequestWeaponDescriptor(peer);
                }
                if (exists) DisposeRemoteSecondaryGunVisual(slot, sampled ? "no-descriptor" : "sample-absent");
                return;
            }
            GunVisualResource resource = ResolveGunVisual(descriptor.secondaryGunId);
            if (resource == null || resource.collection == null)
            {
                resource = ResolveGunVisualByHash(descriptor.secondaryCollectionHash,
                    descriptor.secondaryBaseSpriteId);
                if (resource != null && resource.collection != null) descriptorDrawnFromHash++;
            }
            if (resource == null || resource.collection == null)
            {
                remoteSecondaryAwaitingDescriptor++;
                if (exists) DisposeRemoteSecondaryGunVisual(slot, "resource-missing");
                return;
            }
            ushort localCollectionHash = CollectionHash(resource.collection);
            if (descriptor.secondaryCollectionHash != localCollectionHash)
            {
                GunVisualResource form = ResolveProvenFormGunVisual(descriptor.secondaryGunId,
                    descriptor.secondaryCollectionHash, descriptor.secondaryBaseSpriteId);
                if (form == null)
                {
                    remoteSecondaryCollectionMismatches++;
                    descriptorLastRefusal = new DescriptorRefusal { label = "secondary gun",
                        gun = descriptor.secondaryGunId, hash = descriptor.secondaryCollectionHash,
                        local = localCollectionHash, sprite = descriptor.secondaryBaseSpriteId };
                    if (exists) DisposeRemoteSecondaryGunVisual(slot, "collection-mismatch");
                    return;
                }
                resource = form;
            }
            if (!GunSpriteDrawable(resource, sample.spriteId))
            {
                remoteSecondarySpriteFallbacks++;
                if (exists) DisposeRemoteSecondaryGunVisual(slot, "sprite-unavailable");
                return;
            }
            if (!exists || visual.gunId != descriptor.secondaryGunId
                || !object.ReferenceEquals(visual.body, ghost) || !WeaponDescriptorOriginCurrent(peer, visual.origin)
                || visual.origin.equipmentRevision != descriptor.equipmentRevision)
            {
                if (exists) DisposeRemoteSecondaryGunVisual(slot, "switch");
                visual = CreateRemoteSecondaryGunVisual(slot, ghost, descriptor, resource, sample.spriteId);
                wasDrawReady = false;
                if (visual.go == null) return;
            }
            else if (visual.sprite == null || visual.spriteId != sample.spriteId
                || !object.ReferenceEquals(visual.sprite.Collection, resource.collection))
            {
                if (!ApplyRemoteSecondaryGunSprite(slot, ref visual, resource, sample.spriteId)) return;
            }
            Vector2 centre = ghost.transform.position;
            float angle = sample.angle * 360f / 65535f;
            Vector2 offset = sample.offset;
            if (offset.sqrMagnitude < 1e-6f) offset = descriptor.secondaryHandAnchor;
            bool mirrored = resource.usesDirectionalIdleAnimations
                ? false
                : MirrorGun(visual.mirrored, angle);
            ushort appliedAimAngle = sample.angle;
            if (!resource.usesDirectionalIdleAnimations && wasDrawReady && mirrored != visual.mirrored)
            {
                float now = Time.unscaledTime;
                if (Mathf.Abs(Mathf.DeltaAngle(visual.lastAppliedAngle, angle)) > 150f
                    && now - visual.lastMirrorFlipAt < RemoteAimFlipDebounceSeconds)
                {
                    mirrored = visual.mirrored;
                    angle = visual.lastAppliedAngle;
                    appliedAimAngle = visual.aimAngle;
                }
                else
                {
                    visual.lastMirrorFlipAt = now;
                }
            }
            try
            {
                visual.go.transform.position = new Vector3(centre.x + offset.x, centre.y + offset.y,
                    ghost.transform.position.z - 0.01f);
                visual.go.transform.localRotation = resource.preventRotation
                    ? Quaternion.identity
                    : Quaternion.Euler(0f, 0f, angle);
                tk2dBaseSprite gunSprite = visual.sprite;
                if (gunSprite != null)
                {
                    if (gunSprite.FlipY != mirrored) gunSprite.FlipY = mirrored;
                    if (gunSprite.renderer != null && !gunSprite.renderer.enabled)
                        gunSprite.renderer.enabled = true;
                    if (!resource.forceFlat) gunSprite.UpdateZDepth();
                }
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++remoteSecondarySpriteFallbacks <= 8)
                    LogBoth("remote secondary gun placement failed: " + e.Message);
                return;
            }
            visual.mirrored = mirrored;
            visual.lastAppliedAngle = angle;
            visual.aimAngle = appliedAimAngle;
            visual.stateFlags = sample.state;
            visual.lastOperationId = sample.operationId;
            visual.lastPhase = sample.phase;
            visual.drawReady = true;
            remoteSecondaryGunVisuals[slot] = visual;
            // #1512: replay the secondary gun's own fire/reload VFX and reload casings using its
            // own negative lease key (~slot), separate from the primary hand's slot lease.
            if (remoteGunVfxReplay != null) { try { remoteGunVfxReplay(~slot); } catch (Exception) { } }
        }

        private RemoteGunVisual CreateRemoteSecondaryGunVisual(int slot, GameObject body,
            RemoteWeaponDescriptor origin, GunVisualResource resource, ushort spriteId)
        {
            RemoteGunVisual visual = new RemoteGunVisual { body = body, origin = origin };
            try
            {
                GameObject go = new GameObject("EtgmRemoteSecondaryGun_" + slot);
                visual.go = go;
                go.transform.parent = null;
                tk2dSprite sprite = go.AddComponent<tk2dSprite>();
                visual.sprite = sprite;
                sprite.renderer.enabled = false;
                if (!GunSpriteDrawable(resource, spriteId))
                    throw new InvalidOperationException("remote secondary gun sprite unavailable");
                sprite.SetSprite(resource.collection, spriteId);
                visual.gunId = origin.secondaryGunId;
                visual.spriteId = spriteId;
                visual.created = (long)(Time.unscaledTime * 1000f);
                remoteSecondaryVisualsCreated++;
            }
            catch (Exception e)
            {
                LogBoth("remote secondary gun visual failed for gun " + origin.secondaryGunId + ": " + e.Message);
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (visual.go != null) UnityEngine.Object.Destroy(visual.go);
                visual.go = null;
            }
            remoteSecondaryGunVisuals[slot] = visual;
            return visual;
        }

        private bool ApplyRemoteSecondaryGunSprite(int slot, ref RemoteGunVisual visual,
            GunVisualResource resource, ushort spriteId)
        {
            try
            {
                if (visual.sprite == null || !GunSpriteDrawable(resource, spriteId)) return false;
                visual.sprite.renderer.enabled = false;
                visual.sprite.SetSprite(resource.collection, spriteId);
                visual.spriteId = spriteId;
                remoteSecondarySpriteUpdates++;
                remoteSecondaryGunVisuals[slot] = visual;
                return true;
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++remoteSecondarySpriteFallbacks <= 8)
                    LogBoth("remote secondary gun sprite failed: " + e.Message);
                remoteSecondaryGunVisuals[slot] = visual;
                return false;
            }
        }

        private void DisposeRemoteSecondaryGunVisual(int slot, string reason)
        {
            RemoteGunVisual visual;
            if (!remoteSecondaryGunVisuals.TryGetValue(slot, out visual)) return;
            if (remoteGunVfxRetire != null) { try { remoteGunVfxRetire(~slot); } catch (Exception) { } }
            if (visual.go != null)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                UnityEngine.Object.Destroy(visual.go);
                remoteSecondaryVisualsDisposed++;
            }
            remoteSecondaryGunVisuals.Remove(slot);
            remoteSecondaryRetired++;
        }

        // #225: one visibility decision for both guns (called from PlayerPresentation), so a hidden
        // or downed body can never be left holding one visible gun of the pair.  Private because
        // the peer record it takes is a private nested type (Mod.cs Peer) and both files are the
        // same partial class; the plan's "internal" wording cannot expose a private parameter type.
        private bool SetRemoteGunVisualsVisible(Peer peer, GameObject ghost, bool visible)
        {
            if (peer == null) return false;
            int slot = peer.assignedSlot;
            bool changed = false;
            RemoteGunVisual visual;
            if (remoteGunVisuals.TryGetValue(slot, out visual))
                changed |= SetRemoteGunRendererVisible(peer, ghost, visual, visible);
            if (remoteSecondaryGunVisuals.TryGetValue(slot, out visual))
                changed |= SetRemoteGunRendererVisible(peer, ghost, visual, visible);
            return changed;
        }

        private bool SetRemoteGunRendererVisible(Peer peer, GameObject ghost, RemoteGunVisual visual, bool visible)
        {
            if (visual.sprite == null) return false;
            visible = visible && visual.go != null && visual.drawReady
                && object.ReferenceEquals(visual.body, ghost)
                && WeaponDescriptorOriginCurrent(peer, visual.origin);
            Renderer renderer = visual.sprite.renderer;
            if (renderer == null || renderer.enabled == visible) return false;
            renderer.enabled = visible;
            return true;
        }

        // ---- charge VFX receive side (lane #221) -------------------------------------------

        // Called after the gun visual is placed for the frame.  The footer's phase is the primary
        // retirement signal: release, cancel, fire, throw and transform all leave phase 3, so the
        // old operation's effects go away before a new operation can start.  A changed operation id
        // is the defensive second trigger (a new charge whose phase edge was never sampled).
        private void UpdateRemoteChargeVisual(int slot, Peer peer, GameObject go,
            GunVisualResource resource, RemoteWeaponDescriptor descriptor, float angle, bool mirrored)
        {
            if (peer == null || go == null) return;
            try
            {
                remoteChargeLastFlags = peer.remoteOperationFlags;
                if (peer.remotePhase != PhaseCharge)
                {
                    RetireRemoteCharge(slot, "phase-left");
                    return;
                }
                RemoteChargeState state;
                if (!remoteChargeStates.TryGetValue(slot, out state) || state == null)
                {
                    state = new RemoteChargeState { slot = slot };
                    remoteChargeStates[slot] = state;
                }
                if (!state.active || state.gunId != peer.remoteGunId
                    || state.operationId != peer.remoteOperationId)
                {
                    if (state.active) RetireRemoteCharge(slot, "operation-changed");
                    state.gunId = peer.remoteGunId;
                    state.operationId = peer.remoteOperationId;
                    state.active = true;
                    remoteChargeStarts++;
                }
                else
                {
                    // The native gun scales BraveTime.DeltaTime by the owner's final charge stat
                    // (Gun.cs:4131); the existing stats table supplies the corresponding remote slot.
                    state.elapsed += BraveTime.DeltaTime
                        * statsTable.ValueFor(slot, PlayerStatsWire.ChargeAmountPosition, 1f);
                }
                ProjectileModule module = ResolveChargedModule(resource != null ? resource.nativeGun : null);
                if (module == null)
                {
                    // No local template for this gun (a mod asset resolved by atlas hash only) or no
                    // charged module: recorded as N/A, never faked.
                    if (!state.unresolvedCounted)
                    {
                        state.unresolvedCounted = true;
                        remoteChargeUnresolved++;
                    }
                    return;
                }
                ProjectileModule.ChargeProjectile charge = module.GetChargeProjectile(state.elapsed);
                int level = LevelIndexOf(module, charge);
                int previous = state.level;
                if (level == previous)
                {
                    if (level >= 0) EnsureRemoteChargeAnchor(state, go, descriptor, angle, mirrored);
                    return;
                }
                ProjectileModule.ChargeProjectile previousCharge = previous >= 0
                    && previous < module.chargeProjectiles.Count
                    ? module.chargeProjectiles[previous] : null;
                if (previousCharge != null && (charge == null || !previousCharge.DelayedVFXDestruction))
                {
                    // Native keeps the previous level's effect across a switch only when that level
                    // asks for delayed destruction; otherwise it is destroyed before the new effect
                    // spawns (Gun.cs:3369-3388).  Retained chain entries die with the whole state.
                    DestroyRemoteChargeLevel(state, previous);
                }
                state.level = level;
                if (previous >= 0) remoteChargeLevelChanges++;
                if (level < 0) return;
                Transform anchor = EnsureRemoteChargeAnchor(state, go, descriptor, angle, mirrored);
                if (anchor == null) return;
                if (!SpawnRemoteChargeLevel(state, level, module.chargeProjectiles[level], anchor, angle))
                    remoteChargeUnresolved++;
            }
            catch (Exception e)
            {
                if (++remoteChargeErrors <= 8) LogBoth("remote charge vfx failed: " + e.Message);
                RetireRemoteCharge(slot, "charge-error");
            }
        }

        private static int LevelIndexOf(ProjectileModule module, ProjectileModule.ChargeProjectile charge)
        {
            if (module == null || charge == null || module.chargeProjectiles == null) return -1;
            for (int i = 0; i < module.chargeProjectiles.Count; i++)
                if (object.ReferenceEquals(module.chargeProjectiles[i], charge)) return i;
            return -1;
        }

        private bool SpawnRemoteChargeLevel(RemoteChargeState state, int level,
            ProjectileModule.ChargeProjectile charge, Transform anchor, float angle)
        {
            if (state == null || anchor == null || charge == null) return false;
            if (!charge.UsesVfx || charge.VfxPool == null) return false;
            VFXPool clone = GetRemoteChargeClone(state.slot, state.gunId, level, charge.VfxPool);
            if (clone == null) return false;
            // The native call shape at Gun.cs:3391: world position at the anchor minus the native
            // 0.1 z nudge, the aim as z rotation, the gun's own transform as parent, both source
            // vectors explicitly zero (null would take a different VFXComplex path) and
            // keepReferences so the clone can despawn exactly the objects it spawned.  The native
            // gunAngle is signed (-180..180], and VFXComplex flips the effect only when
            // |zRotation| > 90, so the netted value is passed instead of the footer's 0..360 form.
            Vector3 position = anchor.position - new Vector3(0f, 0f, 0.1f);
            clone.SpawnAtPosition(position, BrakeAngle180(angle), anchor, Vector2.zero, Vector2.zero, 2f, true);
            try { clone.ToggleRenderers(true); } catch (Exception) { }
            state.levels.Add(new RemoteChargeLevel { level = level, clone = clone });
            remoteChargeSpawns++;
            return true;
        }

        private void DestroyRemoteChargeLevel(RemoteChargeState state, int level)
        {
            if (state == null) return;
            for (int i = state.levels.Count - 1; i >= 0; i--)
            {
                RemoteChargeLevel playback = state.levels[i];
                if (playback.level != level) continue;
                state.levels.RemoveAt(i);
                if (playback.clone == null) continue;
                try { playback.clone.DestroyAll(); } catch (Exception) { }
            }
        }

        private void RetireRemoteCharge(int slot, string reason)
        {
            RemoteChargeState state;
            if (!remoteChargeStates.TryGetValue(slot, out state) || state == null || !state.active) return;
            state.active = false;
            remoteChargeRetires++;
            remoteChargeLastRetire = reason;
            for (int i = 0; i < state.levels.Count; i++)
            {
                RemoteChargeLevel playback = state.levels[i];
                if (playback.clone == null) continue;
                // The clone belongs to this slot alone: DestroyAll only despawns objects this slot
                // spawned; the template pool (and other slots' clones) is never touched.
                try { playback.clone.DestroyAll(); } catch (Exception) { }
            }
            state.levels.Clear();
            state.level = -1;
            state.elapsed = 0f;
            state.gunId = state.operationId = 0;
            state.unresolvedCounted = state.anchorReady = state.lastMirrored = false;
            state.anchorOffset = Vector2.zero;
            if (state.anchor != null && state.anchor.activeSelf) state.anchor.SetActive(false);
        }

        // Only the visual lease owns the reusable anchor. Never carry it to another body.
        private void ReleaseRemoteCharge(int slot, string reason)
        {
            RemoteChargeState state;
            if (!remoteChargeStates.TryGetValue(slot, out state)) return;
            RetireRemoteCharge(slot, reason);
            remoteChargeStates.Remove(slot);
            if (state != null && state.anchor != null)
            {
                try { UnityEngine.Object.Destroy(state.anchor); } catch (Exception) { }
                state.anchor = null;
            }
        }

        private void RetireAllRemoteCharges(string reason)
        {
            scratchChargeSlots.Clear();
            foreach (KeyValuePair<int, RemoteChargeState> kv in remoteChargeStates)
                scratchChargeSlots.Add(kv.Key);
            for (int i = 0; i < scratchChargeSlots.Count; i++)
                ReleaseRemoteCharge(scratchChargeSlots[i], reason);
        }

        // The module selection the fixture and PlayerShots use for a runtime gun
        // (tests/GunSyncFixtureActions.cs:369-373, src/EtgMultiplayerPlayerShots.cs:201-202):
        // Volley.projectiles when a volley exists, otherwise the single module; the first Charged
        // module with charge projectiles is the one whose levels the sender is running.
        private static ProjectileModule ResolveChargedModule(Gun gun)
        {
            if (gun == null) return null;
            ProjectileVolleyData volley = gun.Volley;
            List<ProjectileModule> modules = volley != null ? volley.projectiles : null;
            int count = modules != null ? modules.Count : 1;
            for (int index = 0; index < count; index++)
            {
                ProjectileModule module = modules != null ? modules[index] : gun.DefaultModule;
                if (module == null || module.shootStyle != ProjectileModule.ShootStyle.Charged
                    || module.chargeProjectiles == null || module.chargeProjectiles.Count == 0) continue;
                return module;
            }
            return null;
        }

        // One clone per (slot, gunId, level).  The cache is bounded; when it is full the clone is
        // still created and owned by the active state, so retirement never depends on the cache.
        private VFXPool GetRemoteChargeClone(int slot, ushort gunId, int level, VFXPool template)
        {
            ChargePoolKey key = new ChargePoolKey(slot, gunId, level);
            VFXPool clone;
            if (remoteChargePools.TryGetValue(key, out clone) && clone != null) return clone;
            clone = CloneChargePool(template);
            if (clone == null) return null;
            if (remoteChargePools.Count < ChargeCloneCapacity) remoteChargePools[key] = clone;
            return clone;
        }

        // Shallow clone: new wrappers (VFXComplex keeps its own m_spawnedObjects list) over the
        // template's prefab array.  This is the ownership boundary - no template pool is ever
        // ForEach'd or DestroyAll'd for charge effects.
        private static VFXPool CloneChargePool(VFXPool template)
        {
            if (template == null || template.effects == null || template.effects.Length == 0) return null;
            List<VFXComplex> complexes = new List<VFXComplex>(template.effects.Length);
            for (int i = 0; i < template.effects.Length; i++)
            {
                VFXComplex source = template.effects[i];
                if (source == null) continue;
                complexes.Add(new VFXComplex { effects = source.effects });
            }
            if (complexes.Count == 0) return null;
            return new VFXPool { type = template.type, effects = complexes.ToArray() };
        }

        // The effect is parented to a child of the remote gun root, mirroring the native chargeOffset
        // (a gun child).  The descriptor publishes barrel and gun-origin anchors, so barrel-minus-gun
        // rotated back by the current aim recovers the local offset; chargeOffset itself is not on
        // the wire, which is this plan's accepted approximation and residual.
        private Transform EnsureRemoteChargeAnchor(RemoteChargeState state, GameObject go,
            RemoteWeaponDescriptor descriptor, float angle, bool mirrored)
        {
            if (state == null || go == null) return null;
            GameObject anchor = state.anchor;
            if (state.anchorReady && anchor != null && anchor.transform.parent == go.transform)
            {
                if (state.lastMirrored != mirrored) FlipRemoteChargeAnchor(state, mirrored);
                return anchor.transform;
            }
            // Recompute the local offset on every start, even if the mirror bit is unchanged.
            if (anchor == null) state.anchor = anchor = new GameObject("EtgmRemoteChargeAnchor_" + state.slot);
            if (anchor.transform.parent != go.transform) anchor.transform.parent = go.transform;
            anchor.transform.localRotation = Quaternion.identity;
            anchor.transform.localScale = Vector3.one;
            Vector2 local = Vector2.zero;
            if (descriptor != null)
            {
                Vector2 delta = descriptor.muzzleAnchor - descriptor.handAnchor;
                // A descriptor without a barrel anchor has no usable offset; falling back to the gun
                // root is the plan's stated fallback.
                if (delta.sqrMagnitude > 1e-6f)
                {
                    float radians = angle * Mathf.Deg2Rad;
                    float cos = Mathf.Cos(radians);
                    float sin = Mathf.Sin(radians);
                    // R(-angle) * delta: the published delta in the gun's own frame.
                    local = new Vector2(cos * delta.x + sin * delta.y, -sin * delta.x + cos * delta.y);
                }
            }
            anchor.transform.localPosition = new Vector3(local.x, local.y, 0f);
            if (!anchor.activeSelf) anchor.SetActive(true);
            state.anchorReady = true;
            state.lastMirrored = mirrored;
            state.anchorOffset = local;
            remoteChargeLastAnchorOffset = local;
            return anchor.transform;
        }

        // The native gun flips its chargeOffset y together with the sprite's vertical mirror
        // (Gun.cs:1862-1916); the anchor follows the same rule so the effect stays at the barrel
        // the receiver draws.
        private void FlipRemoteChargeAnchor(RemoteChargeState state, bool mirrored)
        {
            state.lastMirrored = mirrored;
            if (state.anchor == null) return;
            Vector3 local = state.anchor.transform.localPosition;
            local.y = -local.y;
            state.anchor.transform.localPosition = local;
            state.anchorOffset = new Vector2(local.x, local.y);
            remoteChargeLastAnchorOffset = state.anchorOffset;
        }

        private static bool GunSpriteDrawable(GunVisualResource resource, int spriteId)
        {
            if (resource == null || resource.collection == null || resource.collection.spriteDefinitions == null
                || spriteId < 0 || spriteId >= resource.collection.spriteDefinitions.Length) return false;
            tk2dSpriteDefinition definition = resource.collection.spriteDefinitions[spriteId];
            // SetSprite can create/re-enable a BoxCollider2D. Never build it even
            // temporarily on a presentation-only gun.
            return definition != null && !(definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
                && definition.colliderType != tk2dSpriteDefinition.ColliderType.None);
        }

        private bool ApplyRemoteGunSprite(int slot, ref RemoteGunVisual visual, GunVisualResource resource, ushort spriteId)
        {
            try
            {
                if (visual.sprite == null || !GunSpriteDrawable(resource, spriteId)) return false;
                visual.sprite.renderer.enabled = false;
                visual.sprite.SetSprite(resource.collection, spriteId);
                visual.spriteId = spriteId;
                remoteGunSpriteUpdates++;
                remoteGunVisuals[slot] = visual;
                return true;
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++remoteGunSpriteFallbacks <= 8) LogBoth("remote gun sprite failed: " + e.Message);
                remoteGunVisuals[slot] = visual;
                return false;
            }
        }

        private RemoteGunVisual CreateRemoteGunVisual(int slot, Peer peer, GunVisualResource resource,
            GameObject body, RemoteWeaponDescriptor origin)
        {
            RemoteGunVisual visual = new RemoteGunVisual { body = body, origin = origin };
            try
            {
                GameObject go = new GameObject("EtgmRemoteGun_" + slot);
                visual.go = go;
                go.transform.parent = null;
                tk2dSprite sprite = go.AddComponent<tk2dSprite>();
                visual.sprite = sprite;
                sprite.renderer.enabled = false;
                if (!GunSpriteDrawable(resource, peer.remoteGunSprite))
                    throw new InvalidOperationException("remote gun sprite unavailable");
                sprite.SetSprite(resource.collection, peer.remoteGunSprite);
                // 产品所有者要求（2026-09-16）：**只给角色描边，武器不描边**。原生 `PlayerController`
                // 会给本地玩家手里的枪加描边（decompiled/PlayerController.cs:7855），§11.48 当时按原生
                // 补了这条；现在按所有者口径去掉，夹具的判据也改成"任何一端画的远端枪都没有描边"。
                visual.gunId = peer.remoteGunId;
                visual.spriteId = peer.remoteGunSprite;
                visual.created = (long)(Time.unscaledTime * 1000f);
                remoteGunVisualsCreated++;
            }
            catch (Exception e)
            {
                LogBoth("remote gun visual failed for gun " + peer.remoteGunId + ": " + e.Message);
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (visual.go != null) UnityEngine.Object.Destroy(visual.go);
                visual.go = null;
            }
            remoteGunVisuals[slot] = visual;
            return visual;
        }

        private void DisposeRemoteGunVisual(int slot, string reason)
        {
            // Plan #215 C2.5: the operation record is part of the slot lease, so the one path
            // every retirement (gate refusal, gun switch, body gone) goes through clears it too.
            if (remoteGunOperations.Remove(slot)) remoteGunOperationResets++;
            // Lane #221: the charge VFX state belongs to that same lease; this one funnel retires
            // it even when the visual record itself is already gone.
            ReleaseRemoteCharge(slot, reason);
            // A temporary loss of the sprite/descriptor is not a change of slot owner.
            RemoteGunPresentation presentation;
            if (remoteGunPresentations.TryGetValue(slot, out presentation)
                && !GunPresentationOwnerCurrent(presentation, WeaponOwnerForSlot(slot)))
                ReleaseRemoteGunPresentation(slot);
            else RetireRemoteGunPresentation(slot, reason);
            RemoteGunVisual visual;
            if (!remoteGunVisuals.TryGetValue(slot, out visual)) return;
            // lane #217: every existing teardown path (gun switch, no gun, out of hand, no
            // descriptor, body gone, all) retires the VFX this slot's gun produced, so an old
            // gun's flash/reload effect never follows the new gun.
            if (remoteGunVfxRetire != null) { try { remoteGunVfxRetire(slot); } catch (Exception) { } }
            if (visual.go != null)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                UnityEngine.Object.Destroy(visual.go);
                remoteGunVisualsDisposed++;
            }
            remoteGunVisuals.Remove(slot);
        }

        private void DisposeAllRemoteGunVisuals(string reason)
        {
            RetireAllRemoteGunPresentations(reason);
            scratchGunSlots.Clear();
            foreach (int slot in remoteGunVisuals.Keys) scratchGunSlots.Add(slot);
            for (int i = 0; i < scratchGunSlots.Count; i++) DisposeRemoteGunVisual(scratchGunSlots[i], reason);
            // #225: the secondary visuals and their per-sample state die with the primary ones.
            // Ghost clearing, peer exit and floor changes all route through here, so no second gun
            // object or stale sample can outlive the body it was drawn for.
            scratchSecondaryGunSlots.Clear();
            foreach (int slot in remoteSecondaryGunVisuals.Keys) scratchSecondaryGunSlots.Add(slot);
            for (int i = 0; i < scratchSecondaryGunSlots.Count; i++)
                DisposeRemoteSecondaryGunVisual(scratchSecondaryGunSlots[i], reason);
            remoteSecondarySamples.Clear();
            // Lane #221: charge VFX state is part of the same slot lease as the gun visuals;
            // retire it before the resource swap below clears the clone cache.
            RetireAllRemoteCharges(reason);
            InvalidateGunVisualResources();
            remoteGunLogAt.Clear();
            remoteGunDescriptors.Clear();
            remoteWeaponDescriptorHeads.Clear();
            remoteGunOperations.Clear();
            Array.Clear(remoteReloadOrigins, 0, remoteReloadOrigins.Length);
            ClearLocalGunVfxQueues();
            InvalidateLocalWeaponDescriptorPublication();
        }

        private void ClearLocalGunVfxQueues()
        {
            gunVfxEvents.Clear();
            secondaryGunVfxEvents.Clear();
            gunVfxOverrideAddress = 0u;
            reloadScenePendingGun = null;
            reloadScenePendingBits = 0;
            ResetLocalAimDeadzoneState();
        }

        private void InvalidateGunVisualResources()
        {
            // Lane #221: the charge clones were copied from the catalog being invalidated; their
            // states were retired by the Dispose funnel, and a leftover clone is despawned here.
            foreach (KeyValuePair<ChargePoolKey, VFXPool> pair in remoteChargePools)
            {
                if (pair.Value == null) continue;
                try { pair.Value.DestroyAll(); } catch (Exception) { }
            }
            remoteChargePools.Clear();
            gunVisualResources.Clear();
            gunVisualResourcesByHash.Clear();
            provenFormGunVisuals.Clear();
            provenFormGunVisualMisses.Clear();
            collectionIndex.Clear();
            collectionIndexReady = false;
            gunAtlasRetryAt = 0f;
            gunAtlasPositiveRecheckAt = 0f;
        }

        // Database access is a typed lookup, not a component scan. Validate the
        // native reference so pooled/replaced templates cannot keep an old atlas.
        private GunVisualResource ResolveGunVisual(ushort gunId)
        {
            if (gunId == NoRemoteGun) return null;
            try
            {
                Gun gun = PickupObjectDatabase.GetById(gunId) as Gun;
                tk2dBaseSprite gunSprite = gun != null ? gun.GetSprite() : null;
                if (gun != null && gunSprite != null && gunSprite.Collection != null)
                {
                    Gun approved = pickupWireMap != null ? pickupWireMap.ShadowGun(gunId) : null;
                    GunVisualResource cached;
                    if (gunVisualResources.TryGetValue(gunId, out cached) && cached != null
                        && object.ReferenceEquals(cached.spriteSource, gun)
                        && object.ReferenceEquals(cached.collection, gunSprite.Collection))
                    {
                        cached.nativeGun = approved == gun ? gun : null;
                        return cached;
                    }
                    GunVisualResource resource = new GunVisualResource {
                        spriteSource = gun, nativeGun = approved == gun ? gun : null, collection = gunSprite.Collection };
                    // 与原版死亡页和本机运行时路径保持一致；模板刚载入时 DefaultSpriteID
                    // 可能仍是 0，此时才退回模板 sprite id，不能把它当成当前枪的唯一来源。
                    resource.spriteId = gun.DefaultSpriteID;
                    if (resource.spriteId <= 0 && gunSprite.spriteId > 0)
                        resource.spriteId = gunSprite.spriteId;
                    resource.preventOutlines = gun.PreventOutlines;
                    resource.preventRotation = gun.preventRotation;
                    resource.usesDirectionalIdleAnimations = gun.usesDirectionalIdleAnimations;
                    resource.forceFlat = gun.forceFlat;
                    if (gunVisualResources.Count >= GunVisualCacheCapacity) gunVisualResources.Clear();
                    gunVisualResources[gunId] = resource;
                    return resource;
                }
            }
            catch (Exception) { }
            gunVisualResources.Remove(gunId);
            return null;
        }

        // Retry the loaded catalog at a bounded interval, including prior misses.
        // A short hash collision must not silently select the first loaded atlas.
        // 2026-10-27（长局卡顿）：原来每次调用只要距上次重建满 1 秒，就先 Resources.FindObjectsOfTypeAll
        // 全量重建索引并清空缓存——远端枪按 id 解析不出时每个姿态样本都会进来，于是变成每秒一次、
        // 随已加载图集数增长的全量扫描（连已命中的也要重扫）。现在已验证有效的正向命中直接返回，
        // 只在 GunAtlasPositiveRecheckSeconds 到期时随重扫复核一次碰撞；未命中仍按原 1 秒节拍重扫。
        private GunVisualResource ResolveGunVisualByHash(ushort hash, ushort baseSprite)
        {
            if (hash == 0) return null;
            try
            {
                GunVisualResource cached;
                if (collectionIndexReady && Time.unscaledTime < gunAtlasPositiveRecheckAt
                    && gunVisualResourcesByHash.TryGetValue(hash, out cached) && cached != null
                    && GunHashResourceUsable(cached, hash, baseSprite))
                {
                    cached.spriteId = baseSprite;
                    return cached;
                }
                if (!collectionIndexReady || Time.unscaledTime >= gunAtlasRetryAt)
                {
                    collectionIndexReady = true;
                    gunAtlasRetryAt = Time.unscaledTime + GunAtlasRetrySeconds;
                    gunAtlasPositiveRecheckAt = Time.unscaledTime + GunAtlasPositiveRecheckSeconds;
                    collectionIndex.Clear();
                    gunVisualResourcesByHash.Clear();
                    collectionIndexBuilds++;
                    UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(typeof(tk2dSpriteCollectionData));
                    for (int i = 0; i < all.Length; i++)
                    {
                        tk2dSpriteCollectionData data = all[i] as tk2dSpriteCollectionData;
                        if (data != null && data.spriteDefinitions != null && data.spriteDefinitions.Length > 0)
                            collectionIndex.Add(data);
                    }
                }
                if (gunVisualResourcesByHash.TryGetValue(hash, out cached))
                {
                    if (cached == null) return null;
                    if (GunHashResourceUsable(cached, hash, baseSprite))
                    {
                        cached.spriteId = baseSprite;
                        return cached;
                    }
                    gunVisualResourcesByHash.Remove(hash);
                }
                tk2dSpriteCollectionData match = null;
                for (int i = 0; i < collectionIndex.Count; i++)
                {
                    tk2dSpriteCollectionData data = collectionIndex[i];
                    if (data == null || CollectionHash(data) != hash) continue;
                    if (match != null && !object.ReferenceEquals(match, data))
                    {
                        if (gunVisualResourcesByHash.Count >= GunVisualCacheCapacity) gunVisualResourcesByHash.Clear();
                        gunVisualResourcesByHash[hash] = null;
                        return null;
                    }
                    match = data;
                }
                if (match != null && match.spriteDefinitions != null && baseSprite < match.spriteDefinitions.Length
                    && match.spriteDefinitions[baseSprite] != null)
                {
                    GunVisualResource found = new GunVisualResource {
                        collection = match, spriteId = baseSprite, fromHash = true };
                    if (gunVisualResourcesByHash.Count >= GunVisualCacheCapacity) gunVisualResourcesByHash.Clear();
                    gunVisualResourcesByHash[hash] = found;
                    descriptorResolvedByHash++;
                    return found;
                }
            }
            catch (Exception e)
            {
                LogBoth("atlas lookup for hash " + hash + " failed: " + e.Message);
            }
            if (gunVisualResourcesByHash.Count >= GunVisualCacheCapacity) gunVisualResourcesByHash.Clear();
            gunVisualResourcesByHash[hash] = null;
            return null;
        }

        private static bool GunHashResourceUsable(GunVisualResource resource, ushort hash, ushort baseSprite)
        {
            return resource.collection != null && CollectionHash(resource.collection) == hash
                && resource.collection.spriteDefinitions != null
                && baseSprite < resource.collection.spriteDefinitions.Length
                && resource.collection.spriteDefinitions[baseSprite] != null;
        }

        // A native gun can be drawn from another atlas without its pickup id changing:
        // TransformGunSynergyProcessor switches the live gun's sprite collection to the target gun's
        // atlas and back (decompiled/TransformGunSynergyProcessor.cs:44-61; Gun.TransformToTargetGun
        // keeps the id, decompiled/Gun.cs:1032-1057).  The shooter's descriptor already names the
        // atlas it is really drawing, so the missing receiver-side step is *proof* that this atlas is
        // one of the same gun's own native transform edges.  The proof reads only that gun's own
        // processors - never the global catalog - so an unrelated atlas (or a 16-bit CollectionHash
        // collision with one) can never be selected by this path; two of the gun's own edges that
        // would both explain the hash are ambiguous and refused, matching ResolveGunVisualByHash.
        // A missing type/member (offline stand-ins) or any exception is a refusal, never a crash.
        private GunVisualResource ResolveProvenFormGunVisual(ushort gunId, ushort atlasHash, ushort baseSprite)
        {
            if (gunId == NoRemoteGun || atlasHash == 0) return null;
            ulong key = ((ulong)gunId << 16) | atlasHash;
            if (provenFormGunVisualMisses.Contains(key)) return null;
            try
            {
                GunVisualResource cached;
                if (provenFormGunVisuals.TryGetValue(key, out cached))
                {
                    if (cached != null && cached.collection != null
                        && CollectionHash(cached.collection) == atlasHash
                        && cached.collection.spriteDefinitions != null
                        && baseSprite < cached.collection.spriteDefinitions.Length
                        && cached.collection.spriteDefinitions[baseSprite] != null)
                    {
                        cached.spriteId = baseSprite;
                        return cached;
                    }
                    provenFormGunVisuals.Remove(key);
                }
                Gun template = PickupObjectDatabase.GetById(gunId) as Gun;
                // The offline extraction compiles against a Gun stand-in that is not a
                // UnityEngine.Component; going through object keeps the native downcast and
                // still compiles there (the guard below then refuses).
                object templateObject = template;
                UnityEngine.Component templateComponent = templateObject as UnityEngine.Component;
                if (templateComponent == null) return null;
                System.Reflection.MethodInfo getComponents = typeof(UnityEngine.Component).GetMethod(
                    "GetComponents", new System.Type[] { typeof(System.Type) });
                if (getComponents == null) return null;
                UnityEngine.Component[] components =
                    getComponents.Invoke(templateComponent, new object[] { typeof(UnityEngine.Component) })
                        as UnityEngine.Component[];
                if (components == null) return null;
                // Visit every transform-capable component attached to the template gun:
                // TransformGunSynergyProcessor (only edges starting at gunId), EvolverGunController,
                // GunderfuryController, ChamberGunProcessor, GunFormeSynergyProcessor,
                // ArmoredGunModifier (may hold -1 pre-Awake on one side) and TransformingGunModifier.
                List<int> candidateIds = new List<int>();
                string[] directIntFields = null;
                string listFieldName = null;
                string itemIntFieldName = null;
                for (int i = 0; i < components.Length; i++)
                {
                    object component = components[i];
                    if (component == null) continue;
                    System.Type compType = component.GetType();
                    string typeName = compType.Name;
                    if (typeName == "TransformGunSynergyProcessor")
                    {
                        System.Reflection.FieldInfo nonSynergyField = compType.GetField("NonSynergyGunId");
                        System.Reflection.FieldInfo synergyField = compType.GetField("SynergyGunId");
                        if (nonSynergyField == null || synergyField == null) continue;
                        object nonSynergyValue = nonSynergyField.GetValue(component);
                        object synergyValue = synergyField.GetValue(component);
                        if (!(nonSynergyValue is int) || !(synergyValue is int)) continue;
                        int nonSynergyId = (int)nonSynergyValue;
                        int synergyId = (int)synergyValue;
                        if (nonSynergyId == gunId && synergyId > 0 && synergyId != gunId
                            && !candidateIds.Contains(synergyId))
                            candidateIds.Add(synergyId);
                        continue;
                    }
                    directIntFields = null;
                    listFieldName = null;
                    itemIntFieldName = null;
                    if (typeName == "EvolverGunController")
                        directIntFields = new string[] { "Form01ID", "Form02ID", "Form03ID", "Form04ID", "Form05ID", "Form06ID" };
                    else if (typeName == "ChamberGunProcessor")
                        directIntFields = new string[] {
                            "CastleGunID", "GungeonGunID", "MinesGunID", "HollowGunID", "ForgeGunID",
                            "HellGunID", "OublietteGunID", "AbbeyGunID", "RatgeonGunID", "OfficeGunID"
                        };
                    else if (typeName == "ArmoredGunModifier")
                        directIntFields = new string[] { "ArmoredId", "UnarmoredId" };
                    else if (typeName == "GunderfuryController")
                    {
                        listFieldName = "tiers";
                        itemIntFieldName = "GunID";
                    }
                    else if (typeName == "GunFormeSynergyProcessor")
                    {
                        listFieldName = "Formes";
                        itemIntFieldName = "FormeID";
                    }
                    else if (typeName == "TransformingGunModifier")
                    {
                        directIntFields = new string[] { "BaseGunID" };
                        listFieldName = "AmmoThresholdTransformations";
                        itemIntFieldName = "TargetGunID";
                    }
                    else
                    {
                        continue;
                    }
                    if (directIntFields != null)
                    {
                        for (int f = 0; f < directIntFields.Length; f++)
                        {
                            System.Reflection.FieldInfo idField = compType.GetField(directIntFields[f]);
                            if (idField == null) continue;
                            object val = idField.GetValue(component);
                            if (!(val is int)) continue;
                            int targetId = (int)val;
                            if (targetId >= 0 && targetId != gunId && !candidateIds.Contains(targetId))
                                candidateIds.Add(targetId);
                        }
                    }
                    if (listFieldName != null && itemIntFieldName != null)
                    {
                        System.Reflection.FieldInfo listField = compType.GetField(listFieldName);
                        if (listField == null) continue;
                        System.Collections.IEnumerable entries = listField.GetValue(component) as System.Collections.IEnumerable;
                        if (entries == null) continue;
                        System.Reflection.FieldInfo itemField = null;
                        System.Type lastItemType = null;
                        foreach (object entry in entries)
                        {
                            if (entry == null) continue;
                            System.Type entryType = entry.GetType();
                            if (entryType != lastItemType)
                            {
                                lastItemType = entryType;
                                itemField = entryType.GetField(itemIntFieldName);
                            }
                            if (itemField == null) continue;
                            object val = itemField.GetValue(entry);
                            if (!(val is int)) continue;
                            int targetId = (int)val;
                            if (targetId >= 0 && targetId != gunId && !candidateIds.Contains(targetId))
                                candidateIds.Add(targetId);
                        }
                    }
                }
                tk2dSpriteCollectionData formCollection = null;
                Gun formGun = null;
                for (int i = 0; i < candidateIds.Count; i++)
                {
                    Gun candidate = PickupObjectDatabase.GetById(candidateIds[i]) as Gun;
                    tk2dBaseSprite candidateSprite = candidate != null ? candidate.GetSprite() : null;
                    tk2dSpriteCollectionData collection = candidateSprite != null ? candidateSprite.Collection : null;
                    if (collection == null || CollectionHash(collection) != atlasHash
                        || collection.spriteDefinitions == null
                        || baseSprite >= collection.spriteDefinitions.Length
                        || collection.spriteDefinitions[baseSprite] == null) continue;
                    if (formCollection != null && !object.ReferenceEquals(formCollection, collection))
                        return null;
                    formCollection = collection;
                    if (formGun == null || candidate.DefaultSpriteID == baseSprite)
                        formGun = candidate;
                }
                if (formCollection == null)
                {
                    if (provenFormGunVisualMisses.Count >= GunVisualCacheCapacity)
                        provenFormGunVisualMisses.Clear();
                    provenFormGunVisualMisses.Add(key);
                    return null;
                }
                GunVisualResource resource = new GunVisualResource {
                    spriteSource = formGun,
                    nativeGun = pickupWireMap != null && pickupWireMap.ShadowGun(gunId) == template
                        && pickupWireMap.ShadowGun(formGun.PickupObjectId) == formGun ? formGun : null,
                    collection = formCollection, spriteId = baseSprite };
                if (provenFormGunVisuals.Count >= GunVisualCacheCapacity) provenFormGunVisuals.Clear();
                provenFormGunVisuals[key] = resource;
                return resource;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Bodies are rebuilt or destroyed from several paths (identity change, timeout, floor
        // change, ghost clear).  This sweep is the one place that guarantees a gun never outlives
        // the body it was drawn for, whatever removed that body.
        private void PruneRemoteGunVisuals()
        {
            scratchGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunVisual> kv in remoteGunVisuals)
            {
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null
                    || !ReferenceEquals(kv.Value.body, ghost)
                    || !WeaponDescriptorOriginCurrent(WeaponOwnerForSlot(kv.Key), kv.Value.origin))
                    scratchGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < scratchGunSlots.Count; i++)
                DisposeRemoteGunVisual(scratchGunSlots[i], "body-gone");
            // The visual may already be gone while the ordering record still belongs to a departed peer.
            scratchGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunPresentation> kv in remoteGunPresentations)
                if (!GunPresentationOwnerCurrent(kv.Value, WeaponOwnerForSlot(kv.Key))) scratchGunSlots.Add(kv.Key);
            for (int i = 0; i < scratchGunSlots.Count; i++) ReleaseRemoteGunPresentation(scratchGunSlots[i]);
            // #225: the secondary visuals and their samples are pruned by the same body rule.  A
            // peer that left, or a ghost that was rebuilt, must not leave a second gun behind.
            scratchSecondaryGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunVisual> kv in remoteSecondaryGunVisuals)
            {
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null
                    || !ReferenceEquals(kv.Value.body, ghost)
                    || !WeaponDescriptorOriginCurrent(WeaponOwnerForSlot(kv.Key), kv.Value.origin))
                    scratchSecondaryGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < scratchSecondaryGunSlots.Count; i++)
            {
                DisposeRemoteSecondaryGunVisual(scratchSecondaryGunSlots[i], "body-gone");
                remoteSecondarySamples.Remove(scratchSecondaryGunSlots[i]);
            }
            // Lane #221: body-gone also retires a charge state whose visual record is already gone.
            scratchChargeSlots.Clear();
            foreach (KeyValuePair<int, RemoteChargeState> kv in remoteChargeStates)
                if (!remoteGunVisuals.ContainsKey(kv.Key)) scratchChargeSlots.Add(kv.Key);
            for (int i = 0; i < scratchChargeSlots.Count; i++)
                ReleaseRemoteCharge(scratchChargeSlots[i], "body-gone");
            PruneRemoteGunOperations();
        }

        // The same lease rule the visual prune applies, for records that never got an object:
        // an operation without a live body (or with a replaced owner/session/binding) is an
        // orphan and must not survive its slot.
        private void PruneRemoteGunOperations()
        {
            scratchGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunOperation> kv in remoteGunOperations)
            {
                Peer owner = WeaponOwnerForSlot(kv.Key);
                GameObject ghost;
                if (owner == null || !ghosts.TryGetValue(kv.Key, out ghost) || ghost == null
                    || !ReferenceEquals(kv.Value.owner, owner)
                    || kv.Value.wireSession != wireSessionId || kv.Value.epoch != sessionEpoch
                    || kv.Value.originBinding != owner.originBinding) scratchGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < scratchGunSlots.Count; i++)
                if (remoteGunOperations.Remove(scratchGunSlots[i])) remoteGunOperationResets++;
        }

        private string DescribeRemoteGuns()
        {
            int visible = 0;
            foreach (KeyValuePair<int, RemoteGunVisual> kv in remoteGunVisuals)
                if (kv.Value.go != null) visible++;
            int secondaryVisible = 0;
            foreach (KeyValuePair<int, RemoteGunVisual> kv in remoteSecondaryGunVisuals)
                if (kv.Value.go != null) secondaryVisible++;
            return "guns=vis" + visible + "/made" + remoteGunVisualsCreated + ":dis" + remoteGunVisualsDisposed
                + ":miss" + remoteGunFooterMisses + ":spr" + remoteGunSpriteUpdates + ":fb" + remoteGunSpriteFallbacks
                + ":sw" + localGunSwitches + ":ooh" + remoteGunOutOfHandFrames
                + ":ops" + remoteGunOperations.Count + ":seg" + remoteGunOperationSegments
                + ":rst" + remoteGunOperationResets + ":stale" + remoteGunOperationStale
                + ":rld" + remoteGunReloadWindows + ":empty" + remoteGunEmptyGuardedSamples
                + ":outline0"
                + ":sec=vis" + secondaryVisible + "/made" + remoteSecondaryVisualsCreated
                + ":dis" + remoteSecondaryVisualsDisposed + ":await" + remoteSecondaryAwaitingDescriptor
                + ":ret" + remoteSecondaryRetired + ":sw2" + localSecondarySwitches
                + ":smp" + secondaryPresenceSamples + "/" + remoteSecondarySamplesReceived
                + ":sfb" + remoteSecondarySpriteFallbacks + ":smis" + remoteSecondaryCollectionMismatches
                + ":smiss" + secondaryFooterMisses
                + " desc=ok" + descriptorAccepted + ":stale" + descriptorStale + ":hash"
                + descriptorHashMismatch + ":gate" + descriptorGated + ":req" + descriptorRequestsSent
                + "/" + descriptorRequestsAnswered + ":ref" + descriptorRefused
                + ":unres" + descriptorCollectionUnresolved + ":byhash" + descriptorResolvedByHash
                + ":drawnhash" + descriptorDrawnFromHash + ":idx" + collectionIndexBuilds
                + " gvfx=cap" + gunVfxCaptured + ":sp" + gunVfxSpawned + ":fin" + gunVfxFinalSpawned
                + ":crit" + gunVfxCriticalSpawned + ":rel" + gunVfxReloadSpawned
                + ":emp" + gunVfxEmptySpawned + ":ret" + gunVfxRetired + ":drop" + gunVfxDropped
                + ":over" + gunVfxOverCap
                // #228 reload-scene evidence (sender capture + receiver rebuild counters; the
                // pending pair shows an event still waiting for a non-fire sample).
                + " rscene=cap" + reloadSceneCaptured + ":coa" + reloadSceneCoalesced
                + ":def" + reloadSceneDeferred + ":pend" + reloadScenePendingBits
                + ":pd" + reloadScenePendingDropped
                + ":recv" + reloadSceneRecv + ":sp" + reloadSceneSpawned
                + ":repl" + reloadSceneReplaced + ":keep" + reloadSceneKept
                + ":ho" + reloadSceneHandoff + ":noref" + reloadSceneNoRef
                + ":dedup" + reloadSceneDedup + ":drop" + reloadSceneDropped
                + ":ret" + reloadSceneRetired
                // lane #229: the LifeOrb diag rides on the same bounded report line, once.
                + ":last[" + descriptorLastRefusal.ToString() + "]" + DescribeLifeOrb()
                // lane #221 charge consumer diagnostics: starts / level changes / spawns /
                // retires / N-A resources, last flags seen, and the last anchor local offset
                // (the descriptor-anchor residual for the native chargeOffset).
                + " chg=st" + remoteChargeStarts + ":lvl" + remoteChargeLevelChanges
                + ":spawn" + remoteChargeSpawns + ":ret" + remoteChargeRetires
                + ":na" + remoteChargeUnresolved + ":flags" + remoteChargeLastFlags
                + ":aoff" + remoteChargeLastAnchorOffset.x.ToString("F2", CultureInfo.InvariantCulture)
                + "," + remoteChargeLastAnchorOffset.y.ToString("F2", CultureInfo.InvariantCulture)
                + ":err" + remoteChargeErrors + ":last[" + remoteChargeLastRetire + "]";
        }

        // Plan 11.3 phase witness: what the receiver believes the held weapon is doing, and the
        // operation id that belief belongs to.  Read by the fixture as independent evidence.
        internal string DescribeRemotePhase(int slot)
        {
            Peer peer;
            int id = -1;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                if (kv.Value.assignedSlot != slot) continue;
                peer = kv.Value;
                id = kv.Key;
                return "phase=" + peer.remotePhase + " op=" + peer.remoteOperationId + " flags="
                    + peer.remoteOperationFlags + DescribeRemoteGunOperation(slot);
            }
            return "phase=none peer=" + id;
        }

        // Plan #215 C2.3 observer surface: the operation segment this end rebuilt from the
        // footer's phase/opId/flags, plus the locally derived reload window and the diagnostic
        // counters.  Read by the fixture as independent evidence; no product gate reads it.
        private string DescribeRemoteGunOperation(int slot)
        {
            RemoteGunOperation operation;
            if (!remoteGunOperations.TryGetValue(slot, out operation) || operation == null)
                return " opstate=none";
            float progress = 0f;
            if (operation.reloadStartedAt > 0f)
            {
                float end = operation.reloadEndedAt >= operation.reloadStartedAt
                    ? operation.reloadEndedAt : Time.unscaledTime;
                progress = operation.reloadDuration > 0f
                    ? Mathf.Clamp01((end - operation.reloadStartedAt) / operation.reloadDuration) : 0f;
            }
            return " opstate=seg" + operation.segments
                + ":op" + operation.operationId + ":phase" + operation.phase + ":flags" + operation.flags
                + ":rld" + operation.reloads + ":" + progress.ToString("F2", CultureInfo.InvariantCulture)
                + ":fire" + (operation.firePending ? 1 : 0)
                + ":empty" + operation.emptyGuarded + ":stale" + operation.staleDrops
                + ":at" + (operation.ingestedAt > 0f
                    ? Mathf.RoundToInt((Time.unscaledTime - operation.ingestedAt) * 1000f) : -1);
        }

        // ---- lane #217: gun presentation VFX (plan §2.1/§7) ------------------------------
        //
        // The footer's phase byte already carries UpdateOperation's bits 0/1 and nothing ever set
        // bits 2-7, so those bits now name the *native VFXPool calls* the shooter's own Gun made
        // in this sample (sisyphus approved the reuse: packet length, message, revision and opcode
        // are unchanged, and an older receiver ignores them and simply draws no extra VFX).
        // Capture is a postfix on the exact overload Gun.HandleShootEffects and Gun.Reload call
        // (decompiled/VFXPool.cs:46) and is classified by pool *reference* against the local
        // player's current gun: enemy/scene effects, our own synthetic calls (they use the
        // database template's pools) and every other VFXPool instance cannot match.
        //
        // Replay is local reconstruction on the receiver: the template gun of the same gun id
        // supplies the same-named pool, the template muzzle/barrel/reload offsets supply the
        // anchors (mirrored exactly like Gun.HandleSpriteFlip:1876-1909), and the native call
        // arguments are repeated one for one (decompiled/Gun.cs:3315/4981).  Every spawned root is
        // leased to the slot and retired through SpawnManager.Despawn by the existing gun-visual
        // teardown paths.
        //
        // The native work below is deliberately not part of the extracted weapon-presentation
        // product subset (tests/test_weapon_presentation.ps1 compiles a whitelist of members
        // against stand-in native types that do not model VFXPool/SpawnManager/Harmony): the two
        // seams the extracted members call are wired here, and everything the extracted members
        // need on their own is the flag encoder/drainer plus the counters.

        private const byte FlagFireCaptured = 4;      // plan §2.1: real muzzle-pool call(s) this sample
        private const byte FlagFinalPool = 8;         // ... the finalMuzzleFlashEffects pool was used
        private const byte FlagCriticalPool = 16;     // ... the CriticalMuzzleFlashEffects pool was used
        private const byte FlagEmptyReload = 32;      // ... the emptyReloadEffects pool was used
        private const byte FlagShotCountMask = 192;   // shot count - 1 in bits 6-7 (up to 4 per sample)

        private const byte GunVfxFireNormal = 1;
        private const byte GunVfxFireFinal = 2;
        private const byte GunVfxFireCritical = 3;
        private const byte GunVfxReloadNormal = 4;
        private const byte GunVfxReloadEmpty = 5;
        private const byte GunVfxLifeOrbRelease = 6;
        private const byte GunVfxFireOverride = 8;
        private const byte FlagLifeOrbRelease = 128;

        // #228 reload-scene events.  The native reload of the three ticket cases spawns objects
        // outside the VFXPool path (SpawnObjectOnReloadPressed on 196/550, ShovelGunModifier's
        // hole on 550, Gun.ObjectToInstantiateOnReload on 149/380/702/737), so a receiver that
        // only replays VFXPool calls never draws them.  The sender captures the native trigger
        // and publishes a single event bit; the receiver rebuilds the object from its own
        // template gun (never rerunning the controller, never creating a reward, never
        // recreating a Projectile).
        //
        // phaseFlags (WeaponPhaseOffset+3) bit table -- the whole byte, one owner per meaning:
        //   bit0/1 = operation start/end edges                              (#215, existing)
        //   bit2   = FlagFireCaptured (a muzzle-pool call this sample)      (#217, existing)
        //   bit3/4 = final/critical; both set on a fire sample name the charge muzzle address
        //   bit5   = FlagEmptyReload (the empty reload pool was used)       (#217, existing)
        //   bit6/7 = FIRE sample: shot count - 1 (0..3)                     (#217, existing, strict)
        //   bit6   = NON-fire sample: spawn-on-reload event                 (#228, this ticket)
        //   bit7   = NON-fire sample: LifeOrb release for gun 595, otherwise shovel-dig
        // A sample is a "fire sample" exactly when FlagFireCaptured is set.  On such a sample
        // bit6/7 keep the #217 shot-count meaning and MUST NOT be decoded as events; the sender
        // never encodes an event there and keeps it pending for the next non-fire sample.
        //
        // state byte (WeaponFooterOffset+7): bits 0-5 are the #215 gun state; bit6 belongs to
        // #229 (Life Orb) and bit7 stays unassigned. Release uses phaseFlags, not this state byte.
        //
        // Compatibility 290 assigns non-fire bit7 to LifeOrb release on gun 595. Footer lengths,
        // operation fields and wire byte255 stay unchanged; pre-290 peers lack this meaning
        // and are excluded by the existing compatibility admission check.
        private const byte GunVfxReloadSceneSpawnOnReload = 6;   // published as bit6 on a non-fire sample
        private const byte GunVfxReloadSceneShovelDig = 7;       // published as bit7 on a non-fire sample
        // Pending bit values used by the two native capture hooks (not part of the wire byte).
        private const byte ReloadSceneSpawnPending = 1;
        private const byte ReloadSceneDigPending = 2;

        private const int GunVfxEventQueueCapacity = 16;
        private const int GunVfxEventsPerSample = 4;
        private const int GunVfxLeaseCapacity = 64;

        private struct GunVfxEvent
        {
            public Gun gun;
            public byte kind;
            public uint overrideAddress;
        }

        private readonly Queue<GunVfxEvent> gunVfxEvents = new Queue<GunVfxEvent>();
        private readonly Queue<GunVfxEvent> secondaryGunVfxEvents = new Queue<GunVfxEvent>();
        private uint gunVfxOverrideAddress;
        // Bounded diagnostics: every count is written here and printed by DescribeRemoteGuns.
        private long gunVfxCaptured;
        private long gunVfxSpawned;
        private long gunVfxFinalSpawned;
        private long gunVfxCriticalSpawned;
        private long gunVfxReloadSpawned;
        private long gunVfxEmptySpawned;
        private long gunVfxRetired;
        private long gunVfxDropped;
        private long gunVfxOverCap;
        // #228 reload-scene wire pending slot.  The native trigger hooks only set these two
        // fields; DrainGunVfxEvents (extracted product subset) publishes them into the footer
        // on the first non-fire sample and clears them.  Only one gun can be pending at a time:
        // a pending event for a gun that has already left the hand is dropped, because the
        // footer cannot name a gun that is not the current one.
        private Gun reloadScenePendingGun;
        private byte reloadScenePendingBits;
        // #228 reload-scene evidence counters.  Sender side: captured (native trigger hook) and
        // coalesced (a second event of the same kind while one is still pending).  Receiver
        // side: received events, template/prefab misses, spawned copies, replacements, kept
        // live shields, handoffs to the projectile channel, deduplicated re-samples, dropped
        // and retired copies.  None of these is referenced from extracted code (the offline
        // product subset only sees the two pending fields above).
        private long reloadSceneCaptured;
        // RF-2 deferred count is incremented inside DrainGunVfxEvents, so this name must be part
        // of the extracted member whitelist together with the two pending fields (3 names total).
        private long reloadSceneDeferred;
        private long reloadSceneCoalesced;
        private long reloadScenePendingDropped;
        private long reloadSceneRecv;
        private long reloadSceneSpawned;
        private long reloadSceneReplaced;
        private long reloadSceneKept;
        private long reloadSceneHandoff;
        private long reloadSceneNoRef;
        private long reloadSceneDedup;
        private long reloadSceneDropped;
        private long reloadSceneRetired;
        private long reloadSceneLogs;
        // #228 receiver peers: transient VFX copies live with the gun visual lease, placed
        // object copies (Amp/Shield) are per-slot and outlive a gun switch, so they use their
        // own bounded list per slot.
        private readonly Dictionary<int, List<RemoteReloadSceneEntry>> remoteReloadScenes =
            new Dictionary<int, List<RemoteReloadSceneEntry>>();
        private const int RemoteReloadSceneCapacity = 32;

        // The extracted members call only these two seams; InstallGunPresentationHooks wires them
        // to the native implementations below (the module that owns the offline product subset has
        // no VFXPool/SpawnManager stand-ins, so the native calls cannot live in extracted code).
        private Action<int> remoteGunVfxReplay;
        private Action<int> remoteGunVfxRetire;

        // Drains at most GunVfxEventsPerSample captured calls into the footer's flag bits; the
        // rest stay queued for the next sample.  Calls captured for a gun that is no longer in
        // hand are dropped - their pools/anchors belong to a gun the receiver has already retired.
        private byte DrainGunVfxEvents(Gun gunInHand, byte phase)
        {
            byte flags = 0;
            gunVfxOverrideAddress = 0u;
            if (gunInHand == null)
            {
                if (gunVfxEvents.Count > 0)
                {
                    gunVfxDropped += gunVfxEvents.Count;
                    gunVfxEvents.Clear();
                }
                // #228 G-1: an empty hand cannot name a gun, so a pending reload-scene event for
                // the previous gun must never survive into the next gun's footer sample.
                if (reloadScenePendingBits != 0)
                {
                    gunVfxDropped++;
                    reloadScenePendingGun = null;
                    reloadScenePendingBits = 0;
                }
                return 0;
            }
            int fireCount = 0, reloadCount = 0, emptyReloadCount = 0;
            bool final = false, critical = false;
            byte fireKind = 0;
            bool deferFire = false;
            bool lifeOrbRelease = false;
            bool queuedFire = false;
            foreach (GunVfxEvent captured in gunVfxEvents)
                if (object.ReferenceEquals(captured.gun, gunInHand)
                    && (captured.kind == GunVfxFireNormal || captured.kind == GunVfxFireFinal
                        || captured.kind == GunVfxFireCritical || captured.kind == GunVfxFireOverride))
                { queuedFire = true; break; }
            int drained = 0;
            int pending = gunVfxEvents.Count;
            while (pending-- > 0)
            {
                GunVfxEvent captured = gunVfxEvents.Dequeue();
                if (!object.ReferenceEquals(captured.gun, gunInHand))
                {
                    gunVfxDropped++;
                    continue;
                }
                bool isFire = captured.kind == GunVfxFireNormal || captured.kind == GunVfxFireFinal
                    || captured.kind == GunVfxFireCritical || captured.kind == GunVfxFireOverride;
                if (drained >= GunVfxEventsPerSample
                    || (captured.kind == GunVfxLifeOrbRelease && (phase == PhaseFire || queuedFire || lifeOrbRelease))
                    || (isFire && (deferFire || (fireCount > 0 && (captured.kind != fireKind
                        || captured.overrideAddress != gunVfxOverrideAddress)))))
                {
                    if (isFire) deferFire = true;
                    gunVfxEvents.Enqueue(captured);
                    continue;
                }
                drained++;
                if (isFire)
                {
                    fireKind = captured.kind;
                    gunVfxOverrideAddress = captured.overrideAddress;
                }
                switch (captured.kind)
                {
                    case GunVfxFireNormal: fireCount++; break;
                    case GunVfxFireFinal: fireCount++; final = true; break;
                    case GunVfxFireCritical: fireCount++; critical = true; break;
                    case GunVfxFireOverride: fireCount++; final = true; critical = true; break;
                    case GunVfxReloadNormal: reloadCount++; break;
                    case GunVfxReloadEmpty: reloadCount++; emptyReloadCount++; break;
                    case GunVfxLifeOrbRelease: lifeOrbRelease = true; break;
                }
            }
            if (lifeOrbRelease) flags |= FlagLifeOrbRelease;
            if (fireCount > 0)
            {
                flags |= FlagFireCaptured;
                if (final) flags |= FlagFinalPool;
                if (critical) flags |= FlagCriticalPool;
                int count = fireCount > GunVfxEventsPerSample ? GunVfxEventsPerSample : fireCount;
                flags |= (byte)(((count - 1) & 3) << 6);
                // "event sample first, native phase second" (plan §6): a receiver dedupes fire
                // events by (operation id, flag bits), and a shot fired between two samples does
                // not always change the native phase the footer reads (a fast gun can be sampled
                // idle every time).  Advancing the operation id on every event-bearing sample
                // keeps two real shots from being mistaken for one repeated sample; bits 0/1 are
                // still written only by UpdateOperation, so their meaning is unchanged.
                if (phase != PhaseReload)
                {
                    localOperationId++;
                    if (localOperationId == 0) localOperationId = 1;
                }
            }
            // bit5 only says "this reload used the empty pool": a normal reload (or the empty-pool
            // fallback to reloadEffects) leaves it clear (plan §2.1); the receiver triggers the
            // reload replay from the phase/opId the footer already carries and uses this bit only
            // to pick the pool.
            if (reloadCount > 0 && emptyReloadCount == reloadCount) flags |= FlagEmptyReload;
            // #228: publish the pending reload-scene event bits on the first sample that the
            // receiver can read as an event sample.  A fire sample keeps bit6/7 as shotCount, so
            // the event waits for a later sample instead of corrupting the count.  Only the two
            // pending fields are referenced here; the bit arithmetic uses literals because this
            // member is part of the extracted offline product subset (whitelist stays minimal).
            if (reloadScenePendingBits != 0)
            {
                if (!object.ReferenceEquals(reloadScenePendingGun, gunInHand))
                {
                    // #228 G-1: the captured gun left the hand before its event could be written;
                    // the footer cannot name it any more, so the event is dropped (counted on the
                    // existing bounded drop counter) instead of being drawn on the wrong gun.
                    gunVfxDropped++;
                    reloadScenePendingGun = null;
                    reloadScenePendingBits = 0;
                }
                else if (phase == PhaseFire || fireCount > 0)
                {
                    // RF-2: a fire sample owns bit6/7 as the #217 shot count.  The event keeps
                    // waiting (counted via the extracted-visible deferred counter) for the next
                    // non-fire sample instead of corrupting the count.
                    reloadSceneDeferred++;
                }
                else
                {
                    // bit0 -> bit6 (spawn-on-reload), bit1 -> bit7 (shovel-dig).  RF-3(i): both
                    // bits may be set on the same sample by design (independent bits, independent
                    // receiver dispatch); the old "both bits = anomaly / only bit6" wording is
                    // void and must not be reintroduced.
                    flags |= (byte)(reloadScenePendingBits << 6);
                    reloadScenePendingGun = null;
                    reloadScenePendingBits = 0;
                }
            }
            return flags;
        }

        private byte DrainSecondaryGunVfxEvents(Gun secondaryInHand, byte phase)
        {
            byte flags = 0;
            if (secondaryInHand == null)
            {
                if (secondaryGunVfxEvents.Count > 0)
                {
                    gunVfxDropped += secondaryGunVfxEvents.Count;
                    secondaryGunVfxEvents.Clear();
                }
                return 0;
            }
            int fireCount = 0, reloadCount = 0, emptyReloadCount = 0;
            bool final = false, critical = false;
            byte fireKind = 0;
            bool deferFire = false;
            int drained = 0;
            int pending = secondaryGunVfxEvents.Count;
            while (pending-- > 0)
            {
                GunVfxEvent captured = secondaryGunVfxEvents.Dequeue();
                if (!object.ReferenceEquals(captured.gun, secondaryInHand))
                {
                    gunVfxDropped++;
                    continue;
                }
                bool isFire = captured.kind == GunVfxFireNormal || captured.kind == GunVfxFireFinal
                    || captured.kind == GunVfxFireCritical || captured.kind == GunVfxFireOverride;
                if (drained >= GunVfxEventsPerSample
                    || (isFire && (deferFire || (fireCount > 0 && captured.kind != fireKind))))
                {
                    if (isFire) deferFire = true;
                    secondaryGunVfxEvents.Enqueue(captured);
                    continue;
                }
                drained++;
                if (isFire) fireKind = captured.kind;
                switch (captured.kind)
                {
                    case GunVfxFireNormal: fireCount++; break;
                    case GunVfxFireFinal: fireCount++; final = true; break;
                    case GunVfxFireCritical: fireCount++; critical = true; break;
                    case GunVfxFireOverride: fireCount++; final = true; critical = true; break;
                    case GunVfxReloadNormal: reloadCount++; break;
                    case GunVfxReloadEmpty: reloadCount++; emptyReloadCount++; break;
                }
            }
            if (fireCount > 0)
            {
                flags |= FlagFireCaptured;
                if (final) flags |= FlagFinalPool;
                if (critical) flags |= FlagCriticalPool;
                int count = fireCount > GunVfxEventsPerSample ? GunVfxEventsPerSample : fireCount;
                flags |= (byte)(((count - 1) & 3) << 6);
                if (phase != PhaseReload)
                {
                    localSecondaryOperationId++;
                    if (localSecondaryOperationId == 0) localSecondaryOperationId = 1;
                }
            }
            if (reloadCount > 0 && emptyReloadCount == reloadCount) flags |= FlagEmptyReload;
            return flags;
        }

        // ---- capture side ----------------------------------------------------------------

        private void InstallGunPresentationHooks(Harmony harmony)
        {
            if (harmony == null) return;
            remoteGunVfxReplay = ReplayRemoteGunVfx;
            remoteGunVfxRetire = RetireRemoteGunVfx;
            try
            {
                var poolCall = AccessTools.Method(typeof(VFXPool), "SpawnAtPosition", new Type[] {
                    typeof(Vector3), typeof(float), typeof(Transform), typeof(Vector2?), typeof(Vector2?),
                    typeof(float?), typeof(bool), typeof(VFXComplex.SpawnMethod), typeof(tk2dBaseSprite),
                    typeof(bool) });
                if (poolCall != null)
                    harmony.Patch(poolCall,
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CaptureGunPoolCall"));
                else LogBoth("gun presentation: VFXPool.SpawnAtPosition(Vector3) not found");
            }
            catch (Exception e) { LogBoth("gun presentation: pool capture patch failed: " + e); }
            foreach (Type[] signature in new[] {
                new Type[] { typeof(GameObject) },
                new Type[] { typeof(GameObject), typeof(PathologicalGames.PrefabPool) } })
                harmony.Patch(AccessTools.Method(typeof(SpawnManager), "Despawn", signature),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EndGunVfxLease"));
            harmony.Patch(AccessTools.Method(typeof(PathologicalGames.PrefabPool), "DespawnInstance",
                new Type[] { typeof(Transform), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GunVfxPooledDespawned"));
            // #1994: RailgunChargeEffectController.m_childLines is only allocated in Start();
            // if a pooled/shadow railgun charge VFX is despawned before Start() runs on a client,
            // native OnDespawned() dereferences m_childLines.Count and throws NullReferenceException.
            try
            {
                System.Reflection.MethodInfo railgunDespawn = AccessTools.Method(typeof(RailgunChargeEffectController), "OnDespawned", new Type[0]);
                if (railgunDespawn != null)
                    harmony.Patch(railgunDespawn,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuardRailgunChargeDespawn"));
            }
            catch (Exception e) { LogBoth("gun presentation: RailgunChargeEffectController.OnDespawned guard failed: " + e); }
            // Batch 2 (#5): KBM self-aim Schmitt deadzone on Gun.HandleAimRotation & PlayerController.HandleFlipping
            try
            {
                var aimRot = AccessTools.Method(typeof(Gun), "HandleAimRotation",
                    new Type[] { typeof(Vector3), typeof(bool), typeof(float) });
                if (aimRot != null)
                    harmony.Patch(aimRot,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "LocalGunAimDeadzonePrefix"));
                var handleFlip = AccessTools.Method(typeof(PlayerController), "HandleFlipping",
                    new Type[] { typeof(float) });
                if (handleFlip != null)
                    harmony.Patch(handleFlip,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "LocalPlayerHandleFlippingPrefix"));
            }
            catch (Exception e) { LogBoth("gun presentation: KBM aim deadzone patch failed: " + e); }
            // #228: the native reload triggers of the ticket guns.  Both are iterator methods, so a
            // prefix runs when StartCoroutine receives them (the scheduling frame); the spawn
            // itself happens DelayTime/0.75s later inside the coroutine.  A missing method only
            // disables its event (counted, logged) and never blocks the #217 patches above.
            try
            {
                var spawnScheduled = AccessTools.Method(typeof(SpawnObjectOnReloadPressed), "DoSpawn",
                    new Type[] { typeof(PlayerController), typeof(float) });
                if (spawnScheduled != null)
                    harmony.Patch(spawnScheduled,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CaptureReloadSceneDoSpawn"));
                else LogBoth("reload scene: SpawnObjectOnReloadPressed.DoSpawn not found");
            }
            catch (Exception e) { LogBoth("reload scene: DoSpawn capture patch failed: " + e); }
            try
            {
                var digScheduled = AccessTools.Method(typeof(ShovelGunModifier), "HandleDig",
                    new Type[] { typeof(Gun) });
                if (digScheduled != null)
                    harmony.Patch(digScheduled,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CaptureReloadSceneDig"));
                else LogBoth("reload scene: ShovelGunModifier.HandleDig not found");
            }
            catch (Exception e) { LogBoth("reload scene: HandleDig capture patch failed: " + e); }
        }

        private static readonly System.Reflection.FieldInfo RailgunChildLinesField =
            AccessTools.Field(typeof(RailgunChargeEffectController), "m_childLines");

        private static bool GuardRailgunChargeDespawn(RailgunChargeEffectController __instance)
        {
            if (__instance == null) return false;
            if (RailgunChildLinesField == null) return true;
            System.Collections.IList lines = RailgunChildLinesField.GetValue(__instance) as System.Collections.IList;
            if (lines == null)
            {
                __instance.StopAllCoroutines();
                return false;
            }
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                tk2dTiledSprite line = lines[i] as tk2dTiledSprite;
                if (line == null || line.gameObject == null) lines.RemoveAt(i);
            }
            return true;
        }

        // Postfix of the overload the gun itself calls.  Only the local player's own gun pools are
        // wire events; replay scopes exclude synthetic calls before comparing native pool references.
        private static void CaptureGunPoolCall(VFXPool __instance)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted || __instance == null || gunVfxSpawnScope.pool != null) return;
                if (!GameManager.HasInstance) return;
                GameManager gm = GameManager.Instance;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                if (player == null) return;
                Gun gun = player.CurrentGun;
                if (gun != null)
                {
                    byte kind = ClassifyGunVfxPool(gun, __instance);
                    if (kind != 0)
                    {
                        uint address = 0u;
                        if (kind == GunVfxFireOverride && !plugin.TryGunVfxOverrideAddress(gun, __instance, out address))
                        {
                            plugin.gunVfxDropped++;
                            return;
                        }
                        plugin.QueueGunVfxEvent(gun, kind, address);
                        return;
                    }
                }
                Gun secondary = player.CurrentSecondaryGun;
                if (secondary != null && !object.ReferenceEquals(secondary, gun))
                {
                    byte secondaryKind = ClassifyGunVfxPool(secondary, __instance);
                    if (secondaryKind == 0) return;
                    if (secondaryKind == GunVfxFireOverride) secondaryKind = GunVfxFireNormal;
                    plugin.QueueSecondaryGunVfxEvent(secondary, secondaryKind);
                }
            }
            catch (Exception) { }
        }

        private static byte ClassifyGunVfxPool(Gun gun, VFXPool pool)
        {
            if (gun == null || pool == null || pool.type == VFXPoolType.None) return 0;
            if (pool.effects == null || pool.effects.Length == 0) return 0;
            if (object.ReferenceEquals(pool, gun.muzzleFlashEffects))
            {
                // #222 owns continuous Beam loops. Non-Beam loops use the captured pool below
                // and retire only their own roots when this hand leaves Fire.
                bool continuousBeam = false;
                try
                {
                    continuousBeam = gun.usesContinuousMuzzleFlash && gun.DefaultModule != null
                        && gun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Beam;
                }
                catch (Exception) { }
                if (continuousBeam) return 0;
                return GunVfxFireNormal;
            }
            if (object.ReferenceEquals(pool, gun.finalMuzzleFlashEffects)) return GunVfxFireFinal;
            if (object.ReferenceEquals(pool, gun.CriticalMuzzleFlashEffects)) return GunVfxFireCritical;
            if (object.ReferenceEquals(pool, gun.reloadEffects)) return GunVfxReloadNormal;
            if (object.ReferenceEquals(pool, gun.emptyReloadEffects)) return GunVfxReloadEmpty;
            if (GunVfxChargeMuzzlePool(gun, pool)) return GunVfxFireOverride;
            return 0;
        }

        private static bool GunVfxChargeMuzzlePool(Gun gun, VFXPool pool)
        {
            if (gun.Volley != null && gun.Volley.projectiles != null)
            {
                for (int i = 0; i < gun.Volley.projectiles.Count; i++)
                    if (GunVfxChargeModulePool(gun.Volley.projectiles[i], pool)) return true;
                return false;
            }
            return GunVfxChargeModulePool(gun.DefaultModule, pool);
        }

        private static bool GunVfxChargeModulePool(ProjectileModule module, VFXPool pool)
        {
            if (module == null || module.chargeProjectiles == null) return false;
            for (int i = 0; i < module.chargeProjectiles.Count; i++)
            {
                ProjectileModule.ChargeProjectile charge = module.chargeProjectiles[i];
                if (charge != null && charge.UsesOverrideMuzzleFlashVfxPool
                    && object.ReferenceEquals(charge.OverrideMuzzleFlashVfxPool, pool)) return true;
            }
            return false;
        }

        private bool TryGunVfxOverrideAddress(Gun gun, VFXPool pool, out uint address)
        {
            address = 0u;
            List<int> merged = gun.DuctTapeMergedGunIDs;
            int candidates = 1 + (merged != null ? merged.Count : 0);
            for (int candidate = 0; candidate < candidates; candidate++)
            {
                int gunId = candidate == 0 ? gun.PickupObjectId : merged[candidate - 1];
                ushort wireId = ToWireGunId(gunId);
                if (wireId == NoRemoteGun) continue;
                Gun source = PickupObjectDatabase.GetById(gunId) as Gun;
                if (source == null) continue;
                for (int moduleIndex = 0; moduleIndex <= byte.MaxValue; moduleIndex++)
                {
                    ProjectileModule module;
                    if (!TryGunShotModule(source, moduleIndex, out module)) break;
                    if (module == null || module.chargeProjectiles == null) continue;
                    for (int chargeIndex = 0; chargeIndex < module.chargeProjectiles.Count
                        && chargeIndex <= byte.MaxValue; chargeIndex++)
                    {
                        ProjectileModule.ChargeProjectile charge = module.chargeProjectiles[chargeIndex];
                        if (charge == null || !charge.UsesOverrideMuzzleFlashVfxPool
                            || !GunVfxPoolConfigurationEqual(pool, charge.OverrideMuzzleFlashVfxPool)) continue;
                        address = wireId | ((uint)moduleIndex << 16) | ((uint)chargeIndex << 24);
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool GunVfxPoolConfigurationEqual(VFXPool first, VFXPool second)
        {
            if (object.ReferenceEquals(first, second)) return true;
            if (first == null || second == null || first.type != second.type) return false;
            if (first.effects == null || second.effects == null) return first.effects == second.effects;
            if (first.effects.Length != second.effects.Length) return false;
            for (int group = 0; group < first.effects.Length; group++)
            {
                VFXComplex left = first.effects[group], right = second.effects[group];
                if (object.ReferenceEquals(left, right)) continue;
                if (left == null || right == null) return false;
                if (left.effects == null || right.effects == null)
                {
                    if (left.effects != right.effects) return false;
                    continue;
                }
                if (left.effects.Length != right.effects.Length) return false;
                for (int index = 0; index < left.effects.Length; index++)
                {
                    VFXObject leftEffect = left.effects[index], rightEffect = right.effects[index];
                    if (object.ReferenceEquals(leftEffect, rightEffect)) continue;
                    if (leftEffect == null || rightEffect == null || leftEffect.effect != rightEffect.effect
                        || leftEffect.orphaned != rightEffect.orphaned || leftEffect.attached != rightEffect.attached
                        || leftEffect.persistsOnDeath != rightEffect.persistsOnDeath
                        || leftEffect.usesZHeight != rightEffect.usesZHeight || leftEffect.zHeight != rightEffect.zHeight
                        || leftEffect.alignment != rightEffect.alignment || leftEffect.destructible != rightEffect.destructible)
                        return false;
                }
            }
            return true;
        }

        private void QueueGunVfxEvent(Gun gun, byte kind, uint overrideAddress = 0u)
        {
            if (gun == null || kind == 0) return;
            while (gunVfxEvents.Count >= GunVfxEventQueueCapacity)
            {
                gunVfxEvents.Dequeue();
                gunVfxDropped++;
                gunVfxOverCap++;
            }
            gunVfxEvents.Enqueue(new GunVfxEvent { gun = gun, kind = kind, overrideAddress = overrideAddress });
            gunVfxCaptured++;
        }

        private void QueueSecondaryGunVfxEvent(Gun gun, byte kind)
        {
            if (gun == null || kind == 0) return;
            while (secondaryGunVfxEvents.Count >= GunVfxEventQueueCapacity)
            {
                secondaryGunVfxEvents.Dequeue();
                gunVfxDropped++;
                gunVfxOverCap++;
            }
            secondaryGunVfxEvents.Enqueue(new GunVfxEvent { gun = gun, kind = kind, overrideAddress = 0u });
            gunVfxCaptured++;
        }

        // ---- #228 reload-scene capture ----------------------------------------------------
        //
        // The two native triggers are captured at their coroutine scheduling call: the prefix of
        // an iterator method runs before StartCoroutine receives the state machine, i.e. on the
        // frame the native game decided to spawn.  The spawn itself happens later (DelayTime for
        // SpawnObjectOnReloadPressed, 0.75s for ShovelGunModifier); the receiver repeats that
        // delay from its own template, so the event means "this gun will spawn object X", not
        // "an object already appeared".
        //
        // Which native gates already ran before the capture is the point of the capture: 196's
        // SpawnObjectOnReloadPressed has RequiresActualReload=false/RequiresSynergy=false, so a
        // full-clip press (no reload phase) is captured exactly like a real reload; 550's dig
        // coroutine only starts on an auto reload (OnlyOnEmptyReload=1), so a half-clip manual
        // reload is *not* captured and the receiver cannot invent a hole for it.
        private const int ReloadSceneLogLimit = 512;

        private static string ReloadSceneCaseFor(int gunId)
        {
            switch (gunId)
            {
                case 196: return "reload-fossil";
                case 550: return "reload-shovel";
                case 149: case 380: case 702: case 737: return "reload-object";
                default: return "reload-unknown";
            }
        }

        private static void CaptureReloadSceneDoSpawn(SpawnObjectOnReloadPressed __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                plugin.QueueReloadSceneEvent(__instance.GetComponent<Gun>(), ReloadSceneSpawnPending,
                    "spawn-on-reload");
            }
            catch (Exception e)
            {
                plugin.reloadSceneDropped++;
                if (plugin.reloadSceneLogs++ < ReloadSceneLogLimit)
                    plugin.LogBoth("RELOADSCENE capture-failed kind=spawn-on-reload error=" + e.Message);
            }
        }

        private static void CaptureReloadSceneDig(ShovelGunModifier __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                plugin.QueueReloadSceneEvent(__instance.GetComponent<Gun>(), ReloadSceneDigPending,
                    "shovel-dig");
            }
            catch (Exception e)
            {
                plugin.reloadSceneDropped++;
                if (plugin.reloadSceneLogs++ < ReloadSceneLogLimit)
                    plugin.LogBoth("RELOADSCENE capture-failed kind=shovel-dig error=" + e.Message);
            }
        }

        private void QueueReloadSceneEvent(Gun gun, byte pendingBit, string kind)
        {
            if (!sessionStarted || gun == null) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null) return;
            if (!object.ReferenceEquals(gun, player.CurrentGun))
            {
                // RF-8(ii): the footer's primary block is the only place the event bits ride;
                // a secondary hand's reload scene is not covered by this ticket.
                if (object.ReferenceEquals(gun, player.CurrentSecondaryGun)) reloadSceneDropped++;
                return;
            }
            if (!gun.IsReloading)
            {
                localOperationId++;
                if (localOperationId == 0) localOperationId = 1;
            }
            if (reloadScenePendingGun != null && !object.ReferenceEquals(reloadScenePendingGun, gun))
            {
                // The previous pending event belongs to a gun that is no longer in hand; the
                // footer cannot name it, so it is dropped instead of drawn on the wrong gun.
                reloadScenePendingDropped++;
                reloadScenePendingGun = null;
                reloadScenePendingBits = 0;
            }
            if ((reloadScenePendingBits & pendingBit) != 0)
            {
                reloadSceneCoalesced++;
            }
            else
            {
                reloadScenePendingBits |= pendingBit;
                reloadScenePendingGun = gun;
                reloadSceneCaptured++;
            }
            // RF-6: both ends stamp the same machine clock so the fixture can join the source
            // capture and the receiver spawn by utcTicks.
            if (reloadSceneLogs++ < ReloadSceneLogLimit)
                LogBoth("RELOADSCENE side=sender utcTicks=" + DateTime.UtcNow.Ticks
                    + " t=" + Time.unscaledTime.ToString("F3", CultureInfo.InvariantCulture)
                    + " case=" + ReloadSceneCaseFor(gun.PickupObjectId)
                    + " gun=" + gun.PickupObjectId + " kind=" + kind
                    + " reloading=" + gun.IsReloading + " anchor=native opId=" + localOperationId
                    + " pending=" + reloadScenePendingBits);
        }

        // ---- replay side -----------------------------------------------------------------

        private struct RemoteGunVfxRoot
        {
            public GameObject instance;
            public bool continuous;
        }

        private sealed class RemoteGunVfxLease
        {
            public GameObject go;
            public Transform muzzleAnchor;
            public Transform reloadAnchor;
            public readonly List<RemoteGunVfxRoot> spawned = new List<RemoteGunVfxRoot>(GunVfxLeaseCapacity);
            public int continuousRoots;
            public ushort muzzleOperation;
            public bool muzzleEnded;
            public bool alternateMuzzle;
            public ushort lastFireOperationId;
            public byte lastFireFlags;
            public uint lastFireOverrideAddress;
            public ushort lastReloadOperationId;
            public uint? lastReloadSceneSpawnPoseSequence;
            public uint? lastReloadSceneDigPoseSequence;
            // #228: the placed-object reload scene (Gun.ObjectToInstantiateOnReload) triggers on
            // its own reload operation id, independently of the VFXPool replay above.
            public ushort lastReloadScenePlacedOperationId;
            // #228 barrel anchor for the reload-scene spawn (the same Template-gun barrel the
            // native spawn uses); a child of the gun visual so it dies with it.
            public Transform barrelAnchor;
        }

        // Every replay validates its pool before entry. A null pool denotes the default,
        // inactive value; saving/restoring the struct also preserves nested replays.
        private struct GunVfxSpawnScope
        {
            public int slot;
            public VFXPool pool;
            public bool continuous;
        }

        [ThreadStatic] private static GunVfxSpawnScope gunVfxSpawnScope;
        private readonly Dictionary<int, RemoteGunVfxLease> remoteGunVfxLeases =
            new Dictionary<int, RemoteGunVfxLease>();
        private readonly Dictionary<GameObject, RemoteGunVfxLease> remoteGunVfxOwners =
            new Dictionary<GameObject, RemoteGunVfxLease>();
        private long gunVfxLogs;

        // VFXComplex invokes this delegate for each selected effect. Own the actual returned
        // root, not arbitrary nested SpawnVFX calls or a shared template's spawned-object list.
        private static readonly VFXComplex.SpawnMethod GunVfxRootSpawn = SpawnGunVfxRoot;

        private static GameObject SpawnGunVfxRoot(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
        {
            GunVfxSpawnScope scope = gunVfxSpawnScope;
            GameObject root = SpawnManager.SpawnVFX(prefab, position, rotation, ignoresPools);
            if (root == null) return null;
            EtgMultiplayerPlugin plugin = Instance;
            RemoteGunVfxLease lease = plugin.remoteGunVfxLeases[scope.slot];
            EndGunVfxLease(root); // a recycled instance starts a new borrow
            plugin.PruneGunVfxRoots(lease);
            while (lease.spawned.Count >= GunVfxLeaseCapacity)
            {
                int oldest = 0;
                // Do not evict a held loop for a burst of one-shot effects.
                if (lease.continuousRoots < lease.spawned.Count)
                    while (lease.spawned[oldest].continuous) oldest++;
                plugin.RemoveGunVfxRoot(lease, oldest, true);
                plugin.gunVfxOverCap++;
            }
            lease.spawned.Add(new RemoteGunVfxRoot { instance = root, continuous = scope.continuous });
            if (scope.continuous) lease.continuousRoots++;
            plugin.remoteGunVfxOwners[root] = lease;
            return root;
        }

        private static void EndGunVfxLease(GameObject instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            RemoteGunVfxLease lease;
            if (plugin == null || instance == null || !plugin.remoteGunVfxOwners.TryGetValue(instance, out lease)) return;
            for (int i = lease.spawned.Count - 1; i >= 0; i--)
                if (ReferenceEquals(lease.spawned[i].instance, instance))
                {
                    plugin.RemoveGunVfxRoot(lease, i, false);
                    return;
                }
        }

        private void RemoveGunVfxRoot(RemoteGunVfxLease lease, int index, bool despawn)
        {
            RemoteGunVfxRoot root = lease.spawned[index];
            lease.spawned.RemoveAt(index);
            if (root.continuous) lease.continuousRoots--;
            // Unlink first: Despawn itself invokes the pool boundary hooks.
            remoteGunVfxOwners.Remove(root.instance);
            if (despawn && root.instance != null && root.instance.activeSelf) DespawnGunVfx(root.instance);
        }

        private void PruneGunVfxRoots(RemoteGunVfxLease lease)
        {
            for (int i = lease.spawned.Count - 1; i >= 0; i--)
            {
                GameObject root = lease.spawned[i].instance;
                if (root == null || !root.activeSelf) RemoveGunVfxRoot(lease, i, false);
            }
        }

        private void StopContinuousMuzzle(RemoteGunVfxLease lease)
        {
            lease.alternateMuzzle = false;
            while (lease.continuousRoots > 0)
            {
                // A pool callback can remove another root as part of the same despawn.
                int i = lease.spawned.Count - 1;
                while (!lease.spawned[i].continuous) i--;
                RemoveGunVfxRoot(lease, i, true);
            }
        }

        private bool UpdateMuzzlePhase(RemoteGunVfxLease lease, byte phase, ushort operation)
        {
            // A shot pulse can advance the ID without ending Fire. Only a current stop wins.
            if (operation != lease.muzzleOperation)
            {
                if (lease.muzzleOperation != 0 && unchecked((short)(operation - lease.muzzleOperation)) < 0)
                    return false;
                lease.muzzleOperation = operation;
                lease.muzzleEnded = false;
            }
            if (phase != PhaseFire)
            {
                lease.muzzleEnded = true;
                StopContinuousMuzzle(lease);
            }
            return !lease.muzzleEnded;
        }

        private void ObserveRemoteMuzzlePhases(Peer peer, RemoteSecondarySample secondary)
        {
            int slot = peer.assignedSlot;
            if (remoteGunVfxLeases.Count == 0 || !ReferenceEquals(peer, WeaponOwnerForSlot(slot))) return;
            RemoteGunVfxLease lease;
            RemoteGunVisual visual;
            if (remoteGunVfxLeases.TryGetValue(slot, out lease) && (lease.continuousRoots != 0 || lease.alternateMuzzle))
            {
                if (!remoteGunVisuals.TryGetValue(slot, out visual) || visual.gunId != peer.remoteGunId
                    || (peer.remoteGunState & (16 | 32)) != 0 || !WeaponDescriptorOriginCurrent(peer, visual.origin))
                    StopContinuousMuzzle(lease);
                else UpdateMuzzlePhase(lease, peer.remotePhase, peer.remoteOperationId);
            }
            if (remoteGunVfxLeases.TryGetValue(~slot, out lease) && lease.continuousRoots != 0)
            {
                if (!secondary.present || !remoteSecondaryGunVisuals.TryGetValue(slot, out visual)
                    || !WeaponDescriptorOriginCurrent(peer, visual.origin)
                    || (secondary.versioned && !secondary.Matches(visual.origin)))
                    StopContinuousMuzzle(lease);
                // A primary charge override leaves the offhand untagged. Its tick pairs with the
                // latest descriptor, not necessarily the one from when this visual was created.
                else if (secondary.versioned || secondary.Matches(DescriptorFor(slot)))
                    UpdateMuzzlePhase(lease, secondary.phase, secondary.operationId);
            }
        }

        private static void GunVfxPooledDespawned(Transform xform)
        {
            EndGunVfxLease(xform.gameObject);
        }

        private static bool GunVfxPoolUsable(VFXPool pool)
        {
            return pool != null && pool.type != VFXPoolType.None
                && pool.effects != null && pool.effects.Length > 0;
        }

        // Called once per drawn gun visual.  Replays the sample's fire events (captured count and
        // pool class) and the reload start (phase/opId already in the footer; bit5 picks the empty
        // pool).  Dedupe tokens live on the slot lease: fire uses (operation id, flag bits, address) so a
        // deferred sample with a different count is still replayed, reload uses the operation id so
        // a lost "reload started" sample is recovered by the following samples of the same reload.
        private void ReplayRemoteGunVfx(int slot)
        {
            try
            {
                if (!sessionStarted) return;
                Peer peer = WeaponOwnerForSlot(slot);
                if (peer == null) return;
                RemoteGunVisual visual;
                if (!remoteGunVisuals.TryGetValue(slot, out visual) || visual.go == null || visual.body == null) return;
                // #227: rebuild the gun's native child presentation (Tachyon 562 idle VFX,
                // Gunderfury 732 tier idle VFX, Planet 597 particle system) from the receiver's
                // own gun template.  This per-drawn-frame hook runs after the :1854-1865 sprite
                // swap and must not require drawReady (set at :1916, later).  Zero wire.
                try { TickRemoteGunChildPresentation(slot); }
                catch (Exception e) { LogGunVfxFailure("child", e); }
                RemoteGunVfxLease lease = RemoteGunVfxLeaseFor(slot, visual.go);
                if (lease == null) return;
                float angle = visual.aimAngle * 360f / 65535f;
                bool firing = UpdateMuzzlePhase(lease, peer.remotePhase, peer.remoteOperationId);
                byte flags = peer.remoteOperationFlags;
                byte fireFlags = (byte)(flags & (FlagFireCaptured | FlagFinalPool | FlagCriticalPool
                    | FlagShotCountMask));
                if ((flags & FlagFireCaptured) != 0
                    && (peer.remoteOperationId != lease.lastFireOperationId
                        || fireFlags != lease.lastFireFlags
                        || peer.remoteMuzzleOverrideAddress != lease.lastFireOverrideAddress
                        || (peer.remotePhase == PhaseReload
                            && peer.poseGate.Watermark.PoseSeq != visual.lastFirePoseSequence)))
                {
                    lease.lastFireOperationId = peer.remoteOperationId;
                    lease.lastFireFlags = fireFlags;
                    lease.lastFireOverrideAddress = peer.remoteMuzzleOverrideAddress;
                    visual.lastFirePoseSequence = peer.poseGate.Watermark.PoseSeq;
                    remoteGunVisuals[slot] = visual;
                    ReplayRemoteGunFire(peer, lease, slot, angle, visual.footerMirrored, fireFlags, firing);
                }
                // A continuous native pool fires once. A later accepted pose can overwrite that
                // edge before the next draw. Recover only a held non-beam loop, never a shot:
                // both Fire and state bit 0 come from GunFireActive, not the shadow pulse.
                else if (firing && peer.remoteOperationId != 0 && (peer.remoteGunState & 1) != 0
                    && (flags & FlagFireCaptured) == 0 && lease.continuousRoots == 0 && !lease.alternateMuzzle)
                {
                    GunVisualResource resource;
                    Gun template = gunVisualResources.TryGetValue(peer.remoteGunId, out resource) ? resource.nativeGun : null;
                    if (template != null && template.usesContinuousMuzzleFlash
                        && ClassifyGunVfxPool(template, template.muzzleFlashEffects) == GunVfxFireNormal)
                        ReplayRemoteGunFire(peer, lease, slot, angle, visual.footerMirrored, 0, true, template);
                }
                if (peer.remotePhase == PhaseReload && peer.remoteOperationId != 0
                    && peer.remoteOperationId != lease.lastReloadOperationId)
                {
                    lease.lastReloadOperationId = peer.remoteOperationId;
                    ReplayRemoteGunReload(peer, lease, slot, angle, visual.footerMirrored, flags);
                }
                // #228: reload-scene event bits (non-fire samples only) and the placed-object
                // reload scene.  One line keeps the #217 fire/reload replay above untouched.
                ReplayRemoteReloadScene(peer, lease, slot, visual, flags);
                ReplayRemoteLifeOrb(slot, peer, visual);
            }
            catch (Exception e) { LogGunVfxFailure("replay", e); }
        }

        private void ReplayRemoteHandGunVfx(int slot)
        {
            if (slot < 0) ReplayRemoteSecondaryGunVfx(~slot);
            else ReplayRemoteGunVfx(slot);
        }

        // #1512: consumer for the secondary gun's wire phase/operationId/operationFlags.  Uses its
        // own lease key (~slot) and template (visual.gunId) so primary and secondary dedupe and
        // pool ownership never collide.
        private void ReplayRemoteSecondaryGunVfx(int slot)
        {
            try
            {
                if (!sessionStarted) return;
                Peer peer = WeaponOwnerForSlot(slot);
                if (peer == null) return;
                RemoteGunVisual visual;
                if (!remoteSecondaryGunVisuals.TryGetValue(slot, out visual) || visual.go == null || visual.body == null) return;
                RemoteSecondarySample sample;
                if (!remoteSecondarySamples.TryGetValue(slot, out sample) || !sample.Matches(DescriptorFor(slot))) return;
                int leaseKey = ~slot;
                RemoteGunVfxLease lease = RemoteGunVfxLeaseFor(leaseKey, visual.go);
                if (lease == null) return;
                float angle = visual.aimAngle * 360f / 65535f;
                GunVisualResource resource = visual.gunId != NoRemoteGun ? ResolveGunVisual(visual.gunId) : null;
                Gun template = resource != null ? resource.nativeGun : null;
                bool firing = UpdateMuzzlePhase(lease, sample.phase, sample.operationId);
                if ((sample.phase == PhaseFire || (sample.operationFlags & FlagFireCaptured) != 0)
                    && sample.operationId != 0
                    && (lease.lastFireOperationId == 0
                        || unchecked((short)(sample.operationId - lease.lastFireOperationId)) > 0))
                {
                    lease.lastFireOperationId = sample.operationId;
                    if (template != null)
                        ReplayRemoteGunFire(peer, lease, leaseKey, angle, visual.mirrored, sample.operationFlags, firing, template);
                    else gunVfxDropped++;
                }
                if (sample.phase == PhaseReload && sample.operationId != 0
                    && (lease.lastReloadOperationId == 0
                        || unchecked((short)(sample.operationId - lease.lastReloadOperationId)) > 0))
                {
                    lease.lastReloadOperationId = sample.operationId;
                    if (template != null)
                        ReplayRemoteGunReload(peer, lease, leaseKey, angle, visual.mirrored, sample.operationFlags, template);
                    else gunVfxDropped++;
                    try { StartRemoteReloadCasings(slot, peer, true, visual.gunId, sample.operationId); }
                    catch (Exception error)
                    {
                        remoteReloadCancelSkips++;
                        if (TakeRemoteReloadLog())
                            LogBoth("[casing] reload cancel slot=" + slot + " op=" + sample.operationId
                                + " gun=" + visual.gunId + " cancel=" + remoteReloadCancelSkips
                                + " cause=exception " + error.Message);
                    }
                }
            }
            catch (Exception e) { LogGunVfxFailure("secondary-replay", e); }
        }

        private void ReplayRemoteGunFire(Peer peer, RemoteGunVfxLease lease, int slot, float angle,
            bool mirrored, byte flags, bool firing, Gun templateOverride = null)
        {
            Gun template = templateOverride != null ? templateOverride : GunTemplateFor(peer);
            if (template == null) { gunVfxDropped++; return; }
            bool final = (flags & FlagFinalPool) != 0;
            bool critical = (flags & FlagCriticalPool) != 0;
            VFXPool pool = template.muzzleFlashEffects;
            // The native selection gates (:3297/:3301) only pick a non-None pool; the receiver
            // repeats the same condition against the template's pools.
            if (final && critical && templateOverride == null)
            {
                uint address = peer.remoteMuzzleOverrideAddress;
                Gun source = pickupWireMap != null ? pickupWireMap.ShadowGun(FromWireGunId((ushort)address)) : null;
                ProjectileModule module;
                int chargeIndex = (byte)(address >> 24);
                if (source == null || !TryGunShotModule(source, (byte)(address >> 16), out module)
                    || module == null || module.chargeProjectiles == null
                    || chargeIndex >= module.chargeProjectiles.Count)
                { gunVfxDropped++; return; }
                ProjectileModule.ChargeProjectile charge = module.chargeProjectiles[chargeIndex];
                if (charge == null || !charge.UsesOverrideMuzzleFlashVfxPool) { gunVfxDropped++; return; }
                pool = charge.OverrideMuzzleFlashVfxPool;
            }
            else if (critical && GunVfxPoolUsable(template.CriticalMuzzleFlashEffects))
                pool = template.CriticalMuzzleFlashEffects;
            else if (!critical && final && GunVfxPoolUsable(template.finalMuzzleFlashEffects))
                pool = template.finalMuzzleFlashEffects;
            if (!GunVfxPoolUsable(pool)) { gunVfxDropped++; return; }
            bool continuous = template.usesContinuousMuzzleFlash && ReferenceEquals(pool, template.muzzleFlashEffects);
            // A selected final/critical/charge pool owns this hold even as shot IDs advance.
            if (firing && template.usesContinuousMuzzleFlash) lease.alternateMuzzle = !continuous;
            if (continuous)
            {
                // A captured flash and Idle/Reload can share a footer. Its loop has already ended.
                if (!firing) return;
                if (lease.continuousRoots != 0) PruneGunVfxRoots(lease);
                if (lease.continuousRoots != 0) return;
            }
            Transform anchor = RemoteGunVfxMuzzleAnchor(lease, template, mirrored);
            if (anchor == null) { gunVfxDropped++; return; }
            int count = continuous ? 1 : ((flags & FlagShotCountMask) >> 6) + 1;
            if (count < 1) count = 1;
            if (count > GunVfxEventsPerSample) count = GunVfxEventsPerSample;
            float signedAngle = angle > 180f ? angle - 360f : angle;
            float zRotation = template.preventRotation ? 0f : signedAngle;
            GunVfxSpawnScope previous = gunVfxSpawnScope;
            gunVfxSpawnScope = new GunVfxSpawnScope { slot = slot, pool = pool, continuous = continuous };
            try
            {
                for (int i = 0; i < count; i++)
                {
                    // decompiled/Gun.cs:3294-3315: position = muzzle/barrel world position with
                    // z -0.1, zRotation = gun angle (0 when preventRotation), parent = the offset
                    // transform, zero normals, heightOffGround -0.05. The hand, not the shared
                    // template's spawned-object list, owns the continuous roots.
                    Vector3 position = anchor.position - new Vector3(0f, 0f, 0.1f);
                    pool.SpawnAtPosition(position, zRotation, anchor, Vector2.zero, Vector2.zero,
                        -0.05f, keepReferences: !continuous, spawnMethod: GunVfxRootSpawn);
                    gunVfxSpawned++;
                    if (critical && !final) gunVfxCriticalSpawned++;
                    else if (final && !critical) gunVfxFinalSpawned++;
                }
                try { pool.RemoveDespawnedVfx(); } catch (Exception) { }
            }
            finally
            {
                gunVfxSpawnScope = previous;
            }
        }

        private void ReplayRemoteGunReload(Peer peer, RemoteGunVfxLease lease, int slot, float angle,
            bool mirrored, byte flags, Gun templateOverride = null)
        {
            Gun template = templateOverride != null ? templateOverride : GunTemplateFor(peer);
            if (template == null) { gunVfxDropped++; return; }
            bool empty = (flags & FlagEmptyReload) != 0;
            // decompiled/Gun.cs:4980: emptyReloadEffects only when the clip is empty *and* the pool
            // is not None; otherwise reloadEffects (the receiver repeats the same fallback).
            VFXPool pool = template.reloadEffects;
            if (empty && GunVfxPoolUsable(template.emptyReloadEffects))
                pool = template.emptyReloadEffects;
            if (pool == null || pool.type == VFXPoolType.None) return;
            if (!GunVfxPoolUsable(pool)) { gunVfxDropped++; return; }
            Transform templateAnchor = template.reloadOffset;
            if (templateAnchor == null) { gunVfxDropped++; return; }
            Transform anchor = RemoteGunVfxReloadAnchor(lease, templateAnchor, mirrored);
            if (anchor == null) { gunVfxDropped++; return; }
            // decompiled/Gun.cs:4978-4985: zRotation = gun angle + the offset's own z rotation, or
            // gun angle - 180 - it when the player sprite is flipped; the offset is unscaled for
            // the spawn and mirrored on x afterwards.
            float localZ = templateAnchor.localEulerAngles.z;
            float signedAngle = angle > 180f ? angle - 360f : angle;
            float zRotation = mirrored ? signedAngle - 180f - localZ : signedAngle + localZ;
            while (zRotation > 180f) zRotation -= 360f;
            while (zRotation <= -180f) zRotation += 360f;
            anchor.localScale = Vector3.one;
            GunVfxSpawnScope previous = gunVfxSpawnScope;
            gunVfxSpawnScope = new GunVfxSpawnScope { slot = slot, pool = pool };
            try
            {
                pool.SpawnAtPosition(anchor.position, zRotation, anchor, Vector2.zero, Vector2.zero,
                    0.0375f, keepReferences: true, spawnMethod: GunVfxRootSpawn);
                if (mirrored) anchor.localScale = new Vector3(-1f, 1f, 1f);
                gunVfxSpawned++;
                gunVfxReloadSpawned++;
                if (empty) gunVfxEmptySpawned++;
                try { pool.RemoveDespawnedVfx(); } catch (Exception) { }
            }
            finally
            {
                gunVfxSpawnScope = previous;
            }
        }

        // ---- #228 reload-scene replay ------------------------------------------------------
        //
        // The receiver only rebuilds the presentation object from its own template gun:
        //   bit6 spawn-on-reload -> SpawnObjectOnReloadPressed.SpawnObject (+DelayTime)
        //   bit7 shovel-dig      -> ShovelGunModifier.HoleVFX (+0.75s, barrel + (0,-1.125))
        //   reload op edge       -> Gun.ObjectToInstantiateOnReload (Amp replaced / Shield kept)
        // It never reruns a controller, never creates a reward and never recreates a Projectile:
        // the Projectile branch is only counted as a handoff to the projectile channel (#23).
        // RF-3(i): the spawn-on-reload bit (6) and the shovel-dig bit (7) are independent and
        // may coexist on one sample (550 bound-synergy shield + dig); there is no "both bits =
        // anomaly / only bit6" rule any more.

        private struct ReloadSceneSnapshot
        {
            public bool valid;
            public bool mirrored;
            public Vector3 localPosition;
            public Quaternion localRotation;
            public Vector3 localScale;
            public Vector3 ghostRelative;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
        }

        private sealed class RemoteReloadSceneEntry
        {
            public int slot;
            public bool placed;               // Amp/Shield copy (kept across a gun switch)
            public bool shield;               // BreakableShieldController copy: kept while alive
            public bool pooled;               // spawned through SpawnManager (despawn, not destroy)
            public GameObject holder;
            public GameObject prefab;
            public GameObject ghost;
            public ushort gunId;
            public Guid wireSession;
            public uint epoch;
            public uint originBinding;
            public int floor;
            public string introClip;
            public string idleClip;
        }

        private static Vector3 ReloadSceneQuantize(Vector3 value, float grid)
        {
            if (grid <= 0f) return value;
            return new Vector3(Mathf.Round(value.x / grid) * grid, Mathf.Round(value.y / grid) * grid,
                Mathf.Round(value.z / grid) * grid);
        }

        private bool ReloadSceneEventFresh(ref uint? lastPoseSequence, uint poseSequence)
        {
            if (lastPoseSequence == poseSequence)
            {
                reloadSceneDedup++;
                return false;
            }
            lastPoseSequence = poseSequence;
            return true;
        }

        private void ReplayRemoteReloadScene(Peer peer, RemoteGunVfxLease lease, int slot,
            RemoteGunVisual visual, byte flags)
        {
            if (peer == null || lease == null || visual.go == null) return;
            // RF-2: the receiver decodes exactly where the sender may encode -- a non-fire phase
            // sample that did not capture a fire pool call.  A fire sample keeps bit6/7 as the
            // #217 shot count and is never read as an event here.
            if (peer.remotePhase != PhaseFire && (flags & FlagFireCaptured) == 0)
            {
                if ((flags & (1 << GunVfxReloadSceneSpawnOnReload)) != 0)
                    ReplayRemoteReloadSceneSpawn(peer, lease, slot, visual);
                if (peer.remoteGunId != LifeOrbGunId && (flags & (1 << GunVfxReloadSceneShovelDig)) != 0)
                    ReplayRemoteReloadSceneDig(peer, lease, slot, visual);
            }
            // Gun.CreateAmp runs at the reload start: its own operation edge (independent of the
            // VFXPool replay above, which is a no-op for these guns) rebuilds the template's
            // ObjectToInstantiateOnReload.
            if (peer.remotePhase == PhaseReload && peer.remoteOperationId != 0
                && peer.remoteOperationId != lease.lastReloadScenePlacedOperationId)
            {
                lease.lastReloadScenePlacedOperationId = peer.remoteOperationId;
                ReplayRemoteReloadScenePlacedObject(peer, slot, visual);
            }
        }

        private void ReplayRemoteReloadSceneSpawn(Peer peer, RemoteGunVfxLease lease, int slot,
            RemoteGunVisual visual)
        {
            if (!ReloadSceneEventFresh(ref lease.lastReloadSceneSpawnPoseSequence,
                peer.poseGate.Watermark.PoseSeq)) return;
            reloadSceneRecv++;
            Gun template = GunTemplateFor(peer);
            SpawnObjectOnReloadPressed trigger = template != null
                ? template.GetComponent<SpawnObjectOnReloadPressed>() : null;
            if (trigger == null || trigger.SpawnObject == null)
            {
                reloadSceneNoRef++;
                LogReloadScene("receiver", slot, template != null ? template.PickupObjectId : 0,
                    "spawn-on-reload", "none", null);
                return;
            }
            GameObject prefab = trigger.SpawnObject;
            int gunId = template.PickupObjectId;
            if (prefab.GetComponent<Projectile>() != null)
            {
                // Native branch: Object.Instantiate on a Projectile prefab.  Everything after the
                // shot boundary belongs to the projectile channel (#23); this ticket only records
                // the handoff and never duplicates the projectile on the receiver.
                reloadSceneHandoff++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "handoff", prefab);
                return;
            }
            if (trigger.tossForce > 0f)
            {
                // Debris/toss branch (not bound on the three ticket guns): no visual replay.
                reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "unsupported-toss", prefab);
                return;
            }
            ReloadSceneSnapshot snapshot = CaptureReloadSceneSnapshot(lease, template, visual);
            if (!snapshot.valid)
            {
                reloadSceneNoRef++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "no-anchor", prefab);
                return;
            }
            StartCoroutine(ReplayRemoteReloadSceneSpawnRoutine(slot, (ushort)gunId, prefab, snapshot,
                visual.body, trigger.DelayTime, trigger.preventRotation));
            LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "scheduled", prefab);
        }

        private void ReplayRemoteReloadSceneDig(Peer peer, RemoteGunVfxLease lease, int slot,
            RemoteGunVisual visual)
        {
            if (!ReloadSceneEventFresh(ref lease.lastReloadSceneDigPoseSequence,
                peer.poseGate.Watermark.PoseSeq)) return;
            reloadSceneRecv++;
            Gun template = GunTemplateFor(peer);
            ShovelGunModifier dig = template != null ? template.GetComponent<ShovelGunModifier>() : null;
            if (dig == null || dig.HoleVFX == null)
            {
                reloadSceneNoRef++;
                LogReloadScene("receiver", slot, template != null ? template.PickupObjectId : 0,
                    "shovel-dig", "none", null);
                return;
            }
            ReloadSceneSnapshot snapshot = CaptureReloadSceneSnapshot(lease, template, visual);
            StartCoroutine(ReplayRemoteReloadSceneDigRoutine(slot, (ushort)template.PickupObjectId,
                dig.HoleVFX, snapshot, visual.body));
            LogReloadScene("receiver", slot, template.PickupObjectId, "shovel-dig", "scheduled",
                dig.HoleVFX);
        }

        private ReloadSceneSnapshot CaptureReloadSceneSnapshot(RemoteGunVfxLease lease, Gun template,
            RemoteGunVisual visual)
        {
            ReloadSceneSnapshot snapshot = new ReloadSceneSnapshot();
            if (lease == null || lease.go == null || template == null || template.barrelOffset == null)
                return snapshot;
            Transform anchor = RemoteReloadSceneBarrelAnchor(lease, template.barrelOffset,
                visual.mirrored);
            if (anchor == null) return snapshot;
            snapshot.valid = true;
            snapshot.mirrored = visual.mirrored;
            snapshot.localPosition = anchor.localPosition;
            snapshot.localRotation = anchor.localRotation;
            snapshot.localScale = anchor.localScale;
            snapshot.position = anchor.position;
            snapshot.rotation = anchor.rotation;
            snapshot.scale = anchor.lossyScale;
            if (visual.body != null)
                snapshot.ghostRelative = snapshot.position - visual.body.transform.position;
            return snapshot;
        }

        private Transform RemoteReloadSceneBarrelAnchor(RemoteGunVfxLease lease, Transform templateAnchor,
            bool mirrored)
        {
            if (lease == null || lease.go == null || templateAnchor == null) return null;
            Transform anchor = lease.barrelAnchor;
            if (anchor == null)
            {
                GameObject go = new GameObject("EtgmRemoteGunReloadSceneBarrel");
                anchor = go.transform;
                anchor.parent = lease.go.transform;
                lease.barrelAnchor = anchor;
            }
            Vector3 local = templateAnchor.localPosition;
            if (mirrored) local.y = 0f - local.y;   // same mirroring口径 as the #217 muzzle anchor
            anchor.localPosition = local;
            anchor.localRotation = templateAnchor.localRotation;
            anchor.localScale = templateAnchor.localScale;
            return anchor;
        }

        private bool ResolveReloadSceneAnchor(int slot, ushort gunId, ReloadSceneSnapshot snapshot,
            GameObject ghost, out Vector3 position, out Quaternion rotation, out Vector3 scale,
            out string anchorKind)
        {
            position = snapshot.position;
            rotation = snapshot.rotation;
            scale = snapshot.scale;
            anchorKind = "none";
            // Addendum (b) tier 1: the same gun's visual/lease is still there -> live barrel
            // anchor (exact, follows the moving ghost).
            RemoteGunVisual liveVisual;
            RemoteGunVfxLease liveLease;
            if (remoteGunVisuals.TryGetValue(slot, out liveVisual) && liveVisual.go != null
                && liveVisual.gunId == gunId
                && remoteGunVfxLeases.TryGetValue(slot, out liveLease) && liveLease != null
                && liveLease.go != null && object.ReferenceEquals(liveLease.go, liveVisual.go)
                && liveLease.barrelAnchor != null)
            {
                Transform anchor = liveLease.barrelAnchor;
                anchor.localPosition = snapshot.localPosition;
                anchor.localRotation = snapshot.localRotation;
                anchor.localScale = snapshot.localScale;
                position = anchor.position;
                rotation = anchor.rotation;
                scale = anchor.lossyScale;
                anchorKind = "live";
                return true;
            }
            // Tier 2: gun switched away (196 reload-interrupt): the event-time ghost-relative
            // barrel offset + the current ghost position.  Movement during the delay is the
            // documented UNCOVERED tolerance (transport delay + 1 sample).
            if (snapshot.valid && ghost != null)
            {
                position = ghost.transform.position + snapshot.ghostRelative;
                rotation = snapshot.rotation;
                scale = snapshot.scale;
                anchorKind = "snapshot-ghost";
                return true;
            }
            // Tier 3: no live anchor and no ghost -> counted miss, nothing fabricated.
            if (snapshot.valid)
            {
                anchorKind = "snapshot-world";
                return true;
            }
            return false;
        }

        private void ReplayRemoteReloadScenePlacedObject(Peer peer, int slot, RemoteGunVisual visual)
        {
            Gun template = GunTemplateFor(peer);
            if (template == null) { reloadSceneNoRef++; return; }
            GameObject prefab = template.ObjectToInstantiateOnReload;
            if (prefab == null) return;
            // Native CreateAmp (:3714-3743): a live BreakableShieldController copy is kept, a
            // ShootProjectileOnGunfireDoer copy is deactivated and rebuilt on every reload.
            bool shield = prefab.GetComponent<BreakableShieldController>() != null;
            if (shield && FindRemoteReloadScenePlaced(slot, template.PickupObjectId, true) != null)
            {
                reloadSceneKept++;
                LogReloadScene("receiver", slot, template.PickupObjectId, "placed-object", "kept", prefab);
                return;
            }
            RemoteReloadSceneEntry previous = FindRemoteReloadScenePlaced(slot,
                template.PickupObjectId, false);
            if (previous != null)
            {
                RetireRemoteReloadSceneEntry(slot, previous);
                reloadSceneReplaced++;
            }
            GameObject ghost = visual.body;
            Vector3 position = ReloadScenePlacedPosition(slot, ghost, shield);
            string introClip;
            string idleClip;
            GameObject holder = null;
            try
            {
                holder = CreateRemoteReloadSceneClone(prefab, position, shield,
                    out introClip, out idleClip);
            }
            catch (Exception e)
            {
                reloadSceneDropped++;
                if (reloadSceneLogs++ < ReloadSceneLogLimit)
                    LogBoth("RELOADSCENE clone-failed gun=" + template.PickupObjectId
                        + " error=" + e.Message);
                return;
            }
            if (holder == null) { reloadSceneDropped++; return; }
            RemoteReloadSceneEntry entry = new RemoteReloadSceneEntry();
            entry.slot = slot;
            entry.placed = true;
            entry.shield = shield;
            entry.pooled = false;
            entry.holder = holder;
            entry.prefab = prefab;
            entry.ghost = ghost;
            entry.gunId = (ushort)template.PickupObjectId;
            entry.wireSession = wireSessionId;
            entry.epoch = sessionEpoch;
            entry.floor = IsClient ? myFloor : hostFloorCounter;
            Peer placedOwner = WeaponOwnerForSlot(slot);
            entry.originBinding = placedOwner != null ? placedOwner.originBinding : 0u;
            entry.introClip = introClip;
            entry.idleClip = idleClip;
            TrackRemoteReloadScene(slot, entry);
            StartCoroutine(DriveRemoteReloadScenePlaced(entry));
            reloadSceneSpawned++;
            LogReloadScene("receiver", slot, template.PickupObjectId, "placed-object",
                shield ? "shield" : "amp", prefab);
        }

        private Vector3 ReloadScenePlacedPosition(int slot, GameObject ghost, bool shield)
        {
            Vector3 center = ReloadSceneGhostCenter(slot, ghost);
            if (shield)
            {
                // BreakableShieldController.Initialize moves the shield to the owner's center.
                return ReloadSceneQuantize(center, 0.0625f);
            }
            try
            {
                Dungeon dungeon = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
                if (dungeon != null)
                {
                    IntVector2 cell = new Vector2(center.x, center.y).ToIntVector2(
                        VectorConversions.Floor);
                    RoomHandler room = dungeon.GetRoomFromPosition(cell);
                    if (room != null)
                    {
                        // Native CreateAmp skill: CurrentRoom.GetBestRewardLocation(One,
                        // RewardLocationStyle.PlayerCenter, giveChestBuffer:false); the receiver
                        // has no PlayerController for the remote body, so the ghost center is the
                        // ideal point.  Position is a documented approximation (UNCOVERED).
                        IntVector2 reward = room.GetBestRewardLocation(IntVector2.One,
                            new Vector2(center.x, center.y), false);
                        return ReloadSceneQuantize(reward.ToVector3(), 0.0625f);
                    }
                }
            }
            catch (Exception) { }
            return ReloadSceneQuantize(center, 0.0625f);
        }

        private Vector3 ReloadSceneGhostCenter(int slot, GameObject ghost)
        {
            if (ghost == null) return Vector3.zero;
            try
            {
                tk2dBaseSprite body = BodySpriteFor(slot, ghost);
                if (body != null) return body.WorldCenter;
            }
            catch (Exception) { }
            return ghost.transform.position;
        }

        private IEnumerator ReplayRemoteReloadSceneSpawnRoutine(int slot, ushort gunId,
            GameObject prefab, ReloadSceneSnapshot snapshot, GameObject ghost, float delay,
            bool preventRotation)
        {
            uint startEpoch = sessionEpoch;
            Guid startWire = wireSessionId;
            int startFloor = IsClient ? myFloor : hostFloorCounter;
            Peer startOwner = WeaponOwnerForSlot(slot);
            uint startBinding = startOwner != null ? startOwner.originBinding : 0u;
            // R2/native timebase: decompiled/SpawnObjectOnReloadPressed.cs:100-108 counts the
            // delay with BraveTime.DeltaTime, so the receiver uses the same clock (slow-motion
            // aware) instead of unscaled time.
            float elapsed = 0f;
            float wait = Mathf.Max(0f, delay);
            while (elapsed < wait)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                {
                    reloadSceneDropped++;
                    yield break;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
            {
                reloadSceneDropped++;
                yield break;
            }
            Vector3 position;
            Quaternion rotation;
            Vector3 scale;
            string anchorKind;
            if (!ResolveReloadSceneAnchor(slot, gunId, snapshot, ghost, out position, out rotation,
                out scale, out anchorKind))
            {
                reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "missing-anchor", prefab);
                yield break;
            }
            GameObject instance = null;
            try
            {
                // decompiled/SpawnObjectOnReloadPressed.cs:120-145 (tossForce==0 branch):
                // Instantiate at the barrel position, PlaceAtPositionByAnchor(MiddleCenter), then
                // the orphaned branch applies the barrel rotation/scale and re-applies the
                // position.  The native ghost-collision registration does not apply here (this
                // process has no collider for the remote body).
                instance = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
                tk2dBaseSprite sprite = instance.GetComponent<tk2dBaseSprite>();
                if (sprite != null)
                {
                    sprite.PlaceAtPositionByAnchor(position, tk2dBaseSprite.Anchor.MiddleCenter);
                    sprite.transform.position = ReloadSceneQuantize(sprite.transform.position, 0.0625f);
                }
                instance.transform.rotation = preventRotation ? Quaternion.identity : rotation;
                instance.transform.localScale = scale;
                instance.transform.position = position;
            }
            catch (Exception e)
            {
                reloadSceneDropped++;
                if (reloadSceneLogs++ < ReloadSceneLogLimit)
                    LogBoth("RELOADSCENE spawn-failed gun=" + gunId + " error=" + e.Message);
                if (instance != null) UnityEngine.Object.Destroy(instance);
                yield break;
            }
            reloadSceneSpawned++;
            RemoteReloadSceneEntry entry = new RemoteReloadSceneEntry();
            entry.slot = slot;
            entry.placed = false;
            entry.pooled = false;
            entry.holder = instance;
            entry.prefab = prefab;
            entry.ghost = ghost;
            entry.gunId = gunId;
            entry.wireSession = startWire;
            entry.epoch = startEpoch;
            entry.floor = startFloor;
            entry.originBinding = startOwner != null ? startOwner.originBinding : 0u;
            TrackRemoteReloadScene(slot, entry);
            LogReloadScene("receiver", slot, gunId, "spawn-on-reload", anchorKind, prefab);
            while (instance != null && instance.activeInHierarchy)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                    break;
                yield return null;
            }
            if (instance != null) RetireRemoteReloadSceneEntry(slot, entry);
            else RemoveRemoteReloadSceneEntry(slot, entry);
        }

        private IEnumerator ReplayRemoteReloadSceneDigRoutine(int slot, ushort gunId,
            GameObject holeVfx, ReloadSceneSnapshot snapshot, GameObject ghost)
        {
            uint startEpoch = sessionEpoch;
            Guid startWire = wireSessionId;
            int startFloor = IsClient ? myFloor : hostFloorCounter;
            Peer startOwner = WeaponOwnerForSlot(slot);
            uint startBinding = startOwner != null ? startOwner.originBinding : 0u;
            // Same clock as the native dig coroutine: BraveTime.DeltaTime
            // (decompiled/ShovelGunModifier.cs:94-101).
            float elapsed = 0f;
            while (elapsed < 0.75f)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                {
                    reloadSceneDropped++;
                    yield break;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
            {
                reloadSceneDropped++;
                yield break;
            }
            Vector3 position;
            Quaternion rotation;
            Vector3 scale;
            string anchorKind;
            if (!ResolveReloadSceneAnchor(slot, gunId, snapshot, ghost, out position, out rotation,
                out scale, out anchorKind))
            {
                reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "shovel-dig", "missing-anchor", holeVfx);
                yield break;
            }
            GameObject instance = null;
            try
            {
                // decompiled/ShovelGunModifier.cs:86-146: 0.75s after the empty reload starts,
                // SpawnManager.SpawnVFX(HoleVFX, barrel.position + XY(0,-1.125), identity).
                instance = SpawnManager.SpawnVFX(holeVfx,
                    position + new Vector3(0f, -1.125f, 0f), Quaternion.identity);
            }
            catch (Exception e)
            {
                reloadSceneDropped++;
                if (reloadSceneLogs++ < ReloadSceneLogLimit)
                    LogBoth("RELOADSCENE dig-failed gun=" + gunId + " error=" + e.Message);
                yield break;
            }
            if (instance == null)
            {
                reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "shovel-dig", "spawn-returned-null", holeVfx);
                yield break;
            }
            reloadSceneSpawned++;
            RemoteReloadSceneEntry entry = new RemoteReloadSceneEntry();
            entry.slot = slot;
            entry.placed = false;
            entry.pooled = true;
            entry.holder = instance;
            entry.prefab = holeVfx;
            entry.ghost = ghost;
            entry.gunId = gunId;
            entry.wireSession = startWire;
            entry.epoch = startEpoch;
            entry.floor = startFloor;
            entry.originBinding = startOwner != null ? startOwner.originBinding : 0u;
            TrackRemoteReloadScene(slot, entry);
            LogReloadScene("receiver", slot, gunId, "shovel-dig", anchorKind, holeVfx);
            while (entry.holder != null)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                    break;
                yield return null;
            }
            if (instance != null) RetireRemoteReloadSceneEntry(slot, entry);
            else RemoveRemoteReloadSceneEntry(slot, entry);
        }

        private IEnumerator DriveRemoteReloadScenePlaced(RemoteReloadSceneEntry entry)
        {
            // Let the deferred Destroy of the stripped authority components flush before the
            // clone is activated, so no Awake/OnEnable of a gameplay component ever runs.
            yield return null;
            if (entry == null || entry.holder == null) yield break;
            if (!ReloadSceneIdentityCurrent(entry))
            {
                RetireRemoteReloadSceneEntry(entry.slot, entry);
                yield break;
            }
            tk2dSpriteAnimator animator = null;
            bool introPending = false;
            try
            {
                entry.holder.SetActive(true);
                animator = entry.holder.GetComponentInChildren<tk2dSpriteAnimator>(true);
                if (animator != null && !string.IsNullOrEmpty(entry.introClip))
                {
                    animator.Play(entry.introClip);
                    introPending = true;
                }
                else if (animator != null && !string.IsNullOrEmpty(entry.idleClip))
                {
                    animator.Play(entry.idleClip);
                }
            }
            catch (Exception) { }
            while (entry != null && entry.holder != null)
            {
                if (!ReloadSceneIdentityCurrent(entry))
                {
                    RetireRemoteReloadSceneEntry(entry.slot, entry);
                    yield break;
                }
                if (introPending && animator != null && !animator.IsPlaying(entry.introClip))
                {
                    introPending = false;
                    try
                    {
                        if (!string.IsNullOrEmpty(entry.idleClip))
                            animator.Play(entry.idleClip);
                    }
                    catch (Exception) { }
                }
                yield return null;
            }
        }

        private bool ReloadSceneRoutineCurrent(uint epoch, Guid wire, int floor, int slot,
            uint originBinding)
        {
            if (!sessionStarted || sessionEpoch != epoch || wireSessionId != wire
                || (IsClient ? myFloor : hostFloorCounter) != floor) return false;
            // The scheduled spawn/hole may arrive after the slot's body was replaced: a changed
            // origin binding means a different peer body, so the stale coroutine is discarded
            // and counted (RF-9: only a session/epoch change discards a scheduled trigger).
            Peer owner = WeaponOwnerForSlot(slot);
            if (owner == null) return false;
            if (originBinding != 0u && owner.originBinding != originBinding) return false;
            return true;
        }

        private bool ReloadSceneIdentityCurrent(RemoteReloadSceneEntry entry)
        {
            if (entry == null) return false;
            if (!sessionStarted || sessionEpoch != entry.epoch || wireSessionId != entry.wireSession)
                return false;
            if ((IsClient ? myFloor : hostFloorCounter) != entry.floor) return false;
            if (entry.ghost == null) return false;
            // Peer exit / body replacement retires the slot's placed copies too: the same slot
            // with a new origin binding is a different body, not the one that spawned the object.
            Peer owner = WeaponOwnerForSlot(entry.slot);
            if (owner == null) return false;
            if (entry.originBinding != 0 && owner.originBinding != entry.originBinding) return false;
            return true;
        }

        private GameObject CreateRemoteReloadSceneClone(GameObject prefab, Vector3 position,
            bool shield, out string introClip, out string idleClip)
        {
            introClip = null;
            idleClip = null;
            // The clone is a pure visual: only rendering/animation components survive.  The
            // template prefab's own controller supplies the clip names; Initialize is never
            // called (RF-8(iii): intro/Deactivate animation semantics stay UNCOVERED).
            BreakableShieldController shieldTemplate = prefab.GetComponent<BreakableShieldController>();
            ShootProjectileOnGunfireDoer ampTemplate = prefab.GetComponent<ShootProjectileOnGunfireDoer>();
            if (shield && shieldTemplate != null)
            {
                introClip = shieldTemplate.introAnimation;
                idleClip = shieldTemplate.idleAnimation;
            }
            else if (ampTemplate != null)
            {
                introClip = ampTemplate.inAnimation;
                idleClip = ampTemplate.idleAnimation;
            }
            GameObject holder = new GameObject("EtgmRemoteReloadScene_" + (shield ? "shield" : "amp"));
            holder.SetActive(false);
            holder.transform.position = position;
            // Same parent-overload pattern as the existing visual staging code
            // (EtgMultiplayerBashelliskDeathVisual.cs:246, EtgMultiplayerDragunIntroVisual.cs:163).
            // The holder is inactive, so the clone's Awake/OnEnable stays deferred until the
            // driving coroutine activates it after the stripped components are destroyed.
            GameObject clone = UnityEngine.Object.Instantiate(prefab, holder.transform);
            if (clone == null)
            {
                UnityEngine.Object.Destroy(holder);
                return null;
            }
            clone.transform.localPosition = Vector3.zero;
            StripReloadSceneAuthority(clone);
            return holder;
        }

        private static bool ReloadSceneComponentKept(Component component)
        {
            if (component == null) return false;
            if (component is Transform) return true;
            if (component is Renderer) return true;
            if (component is MeshFilter) return true;
            if (component is ParticleSystem) return true;
            if (component is tk2dSpriteAnimator) return true;
            if (component is tk2dBaseSprite) return true;
            if (component is tk2dSpriteAttachPoint) return true;
            return false;
        }

        private static void StripReloadSceneAuthority(GameObject root)
        {
            if (root == null) return;
            // Everything that could run gameplay authority (Projectile, SpeculativeRigidbody,
            // HealthHaver, MajorBreakable, BreakableShieldController, ShootProjectileOnGunfireDoer,
            // PickupObject, Gun, AIActor, colliders, rigidbodies, Wwise/AudioSource, PlayMaker ...)
            // is disabled first and then destroyed; only renderers/animators/particles survive.
            Component[] components = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null || ReloadSceneComponentKept(component)) continue;
                try
                {
                    Collider collider = component as Collider;
                    if (collider != null) collider.enabled = false;
                    Collider2D collider2d = component as Collider2D;
                    if (collider2d != null) collider2d.enabled = false;
                    Behaviour behaviour = component as Behaviour;
                    if (behaviour != null) behaviour.enabled = false;
                    UnityEngine.Object.Destroy(component);
                }
                catch (Exception) { }
            }
        }

        private void TrackRemoteReloadScene(int slot, RemoteReloadSceneEntry entry)
        {
            if (entry == null) return;
            List<RemoteReloadSceneEntry> list;
            if (!remoteReloadScenes.TryGetValue(slot, out list) || list == null)
            {
                list = new List<RemoteReloadSceneEntry>();
                remoteReloadScenes[slot] = list;
            }
            while (list.Count >= RemoteReloadSceneCapacity)
            {
                RemoteReloadSceneEntry oldest = list[0];
                list.RemoveAt(0);
                RetireRemoteReloadSceneEntry(slot, oldest);
            }
            list.Add(entry);
        }

        private void RemoveRemoteReloadSceneEntry(int slot, RemoteReloadSceneEntry entry)
        {
            if (entry == null) return;
            List<RemoteReloadSceneEntry> list;
            if (remoteReloadScenes.TryGetValue(slot, out list) && list != null) list.Remove(entry);
        }

        private void RetireRemoteReloadSceneEntry(int slot, RemoteReloadSceneEntry entry)
        {
            if (entry == null) return;
            List<RemoteReloadSceneEntry> list;
            if (remoteReloadScenes.TryGetValue(slot, out list) && list != null) list.Remove(entry);
            if (entry.holder != null)
            {
                try
                {
                    if (entry.pooled) DespawnGunVfx(entry.holder);
                    else UnityEngine.Object.Destroy(entry.holder);
                }
                catch (Exception) { }
                reloadSceneRetired++;
            }
            entry.holder = null;
        }

        private RemoteReloadSceneEntry FindRemoteReloadScenePlaced(int slot, int gunId, bool shield)
        {
            List<RemoteReloadSceneEntry> list;
            if (!remoteReloadScenes.TryGetValue(slot, out list) || list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                RemoteReloadSceneEntry entry = list[i];
                if (entry == null || !entry.placed || entry.holder == null) continue;
                if (shield != entry.shield) continue;
                if (gunId != 0 && entry.gunId != gunId) continue;
                return entry;
            }
            return null;
        }

        // RF-9 placement: transient replay copies (flame/hole) belong to the slot's gun visual
        // lease/session and are retired with it; placed Amp/Shield copies keep their own per-slot
        // bounded list and are cleaned by session/epoch/floor/capacity in their driver routine.
        private void RetireRemoteReloadSceneTransient(int slot)
        {
            List<RemoteReloadSceneEntry> list;
            if (!remoteReloadScenes.TryGetValue(slot, out list) || list == null) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                RemoteReloadSceneEntry entry = list[i];
                if (entry != null && !entry.placed) RetireRemoteReloadSceneEntry(slot, entry);
            }
        }

        private void LogReloadScene(string side, int slot, int gunId, string kind, string anchor,
            GameObject prefab)
        {
            if (reloadSceneLogs++ >= ReloadSceneLogLimit) return;
            // RF-6: both ends stamp DateTime.UtcNow.Ticks (same machine clock in the fixture), so
            // the source capture line and the receiver spawn line can be joined across processes.
            LogBoth("RELOADSCENE side=" + side + " utcTicks=" + DateTime.UtcNow.Ticks
                + " t=" + Time.unscaledTime.ToString("F3", CultureInfo.InvariantCulture)
                + " slot=" + slot + " case=" + ReloadSceneCaseFor(gunId) + " gun=" + gunId
                + " kind=" + kind + " anchor=" + anchor
                + " prefab=" + (prefab != null ? prefab.name : "<none>"));
        }

        private Gun GunTemplateFor(Peer peer)
        {
            if (peer == null) return null;
            try
            {
                GunVisualResource resource = ResolveGunVisual(peer.remoteGunId);
                return resource != null ? resource.nativeGun : null;
            }
            catch (Exception) { return null; }
        }

        private Transform RemoteGunVfxMuzzleAnchor(RemoteGunVfxLease lease, Gun template, bool mirrored)
        {
            // decompiled/Gun.cs:3294: muzzleOffset when present, barrelOffset otherwise.
            Transform templateAnchor = template.muzzleOffset != null ? template.muzzleOffset : template.barrelOffset;
            if (templateAnchor == null) return null;
            Transform anchor = lease.muzzleAnchor;
            if (anchor == null)
            {
                GameObject go = new GameObject("EtgmRemoteGunMuzzle");
                anchor = go.transform;
                anchor.parent = lease.go.transform;
                lease.muzzleAnchor = anchor;
            }
            Vector3 local = templateAnchor.localPosition;
            if (mirrored) local.y = 0f - local.y;    // Gun.HandleSpriteFlip:1876-1880
            anchor.localPosition = local;
            anchor.localRotation = templateAnchor.localRotation;
            anchor.localScale = templateAnchor.localScale;
            return anchor;
        }

        private Transform RemoteGunVfxReloadAnchor(RemoteGunVfxLease lease, Transform templateAnchor,
            bool mirrored)
        {
            Transform anchor = lease.reloadAnchor;
            if (anchor == null)
            {
                GameObject go = new GameObject("EtgmRemoteGunReload");
                anchor = go.transform;
                anchor.parent = lease.go.transform;
                lease.reloadAnchor = anchor;
            }
            Vector3 local = templateAnchor.localPosition;
            if (mirrored) local.y = 0f - local.y;    // Gun.HandleSpriteFlip:1885-1888
            anchor.localPosition = local;
            anchor.localRotation = templateAnchor.localRotation;
            anchor.localScale = Vector3.one;
            return anchor;
        }

        private RemoteGunVfxLease RemoteGunVfxLeaseFor(int slot, GameObject go)
        {
            RemoteGunVfxLease lease;
            if (remoteGunVfxLeases.TryGetValue(slot, out lease) && lease != null)
            {
                if (object.ReferenceEquals(lease.go, go)) return lease;
                // The visual was rebuilt without a dispose of its predecessor: no old lease may
                // follow the new object.
                RetireGunVfxLease(lease);
            }
            if (remoteGunVfxLeases.Count >= GunVisualCacheCapacity)
            {
                foreach (KeyValuePair<int, RemoteGunVfxLease> kv in remoteGunVfxLeases)
                {
                    if (kv.Key >= 0) RetireRemoteReloadSceneTransient(kv.Key);
                    RetireGunVfxLease(kv.Value);
                }
                remoteGunVfxLeases.Clear();
            }
            lease = new RemoteGunVfxLease { go = go };
            remoteGunVfxLeases[slot] = lease;
            return lease;
        }

        private void RetireRemoteGunVfx(int slot)
        {
            if (slot >= 0)
            {
                // #227: the rebuilt native child presentation (idle VFX/particle system) belongs to
                // this gun visual lease; every teardown path reaches this funnel.
                RetireRemoteGunChildPresentation(slot);
                // #228 RF-9: transient reload-scene copies (flame jet/hole VFX) belong to the gun
                // visual lease and are retired with it.  A scheduled interrupt spawn is NOT cancelled
                // here (native keeps spawning after the gun left the hand); only a session/epoch
                // change discards it, and the new visual's own lease retires later copies.
                RetireRemoteReloadSceneTransient(slot);
                // lane #229: the LifeOrb overhead lease is retired with the gun visual it belongs to.
                RetireRemoteLifeOrb(slot);
            }
            RemoteGunVfxLease lease;
            if (!remoteGunVfxLeases.TryGetValue(slot, out lease)) return;
            remoteGunVfxLeases.Remove(slot);
            RetireGunVfxLease(lease);
        }

        private void RetireGunVfxLease(RemoteGunVfxLease lease)
        {
            if (lease == null) return;
            while (lease.spawned.Count != 0) RemoveGunVfxRoot(lease, lease.spawned.Count - 1, true);
            // The anchors are children of the gun visual object, which the teardown path destroys.
            lease.muzzleAnchor = null;
            lease.reloadAnchor = null;
            lease.go = null;
        }

        // The same retirement VFXComplex.DestroyAll performs (decompiled/VFXComplex.cs:93-107):
        // the pooled instance is handed back to SpawnManager, which cannot see it while it still
        // hangs under our anchor.
        private void DespawnGunVfx(GameObject instance)
        {
            if (instance == null) return;
            try
            {
                if (SpawnManager.Instance != null) instance.transform.parent = SpawnManager.Instance.VFX;
                SpawnManager.Despawn(instance);
                gunVfxRetired++;
            }
            catch (Exception) { }
        }

        private void LogGunVfxFailure(string where, Exception error)
        {
            gunVfxDropped++;
            if (++gunVfxLogs > 12) return;
            LogBoth("gun vfx " + where + " failed: " + (error != null ? error.Message : "unknown"));
        }

        // ---- lane #229: Life Orb (gun 595) soul level, OverheadVFX and OnBurstGunVFX ---------
        //
        // GUN_STATE_FLAGS - the footer's state byte at WeaponFooterOffset + 7 (WeaponFooterOffset
        // is PacketSize + 8, the byte is written right after the aim angle):
        //   bit0 0x01 firing               (GunStateFlags)
        //   bit1 0x02 reloading            (GunStateFlags)
        //   bit2 0x04 charging             (GunStateFlags)
        //   bit3 0x08 dodge-rolling        (GunStateFlags)
        //   bit4 0x10 holstered / no gun   (GunStateFlags)
        //   bit5 0x20 gun not in hand      (GunStateFlags)
        //   bit6 0x40 LifeOrb soul level   1 = a soul is stored (full idle), 0 = none
        //                                  (*this ticket*; set/cleared only by the local
        //                                  LifeOrbGunModifier observation hooks in
        //                                  EtgMultiplayerActiveEffects.cs, written here)
        //   bit7 0x80 actual projectile shot (operation ID), never a held trigger or a VFX pool
        //
        // The level describes the sender's own local gun at this sample. Compatibility 290
        // carries the independent release pulse in phaseFlags bit7; this state byte and all
        // footer offsets retain their layout.
        private byte lifeOrbStateBits;
        private const byte LifeOrbSoulStateBit = 0x40;
        private const ushort LifeOrbGunId = 595;
        private sealed class RemoteLifeOrbState
        {
            public bool level;
            public GameObject overhead;
            public tk2dBaseSprite overheadSprite;
            public Transform barrelAnchor;
            public long samples;
            public long shown;
            public long released;
            public long retired;
            public long missed;
        }
        private readonly Dictionary<int, RemoteLifeOrbState> remoteLifeOrbStates =
            new Dictionary<int, RemoteLifeOrbState>();
        private long lifeOrbShown, lifeOrbReleased, lifeOrbRetired, lifeOrbMissed, lifeOrbSamples;
        private long lifeOrbLogs;
        private bool lifeOrbTemplateMissingLogged;

        private LifeOrbGunModifier LifeOrbTemplateFor(Peer peer)
        {
            Gun template = GunTemplateFor(peer);
            if (template == null) return null;
            try { return template.GetComponent<LifeOrbGunModifier>(); }
            catch (Exception) { return null; }
        }

        private RemoteLifeOrbState LifeOrbStateFor(int slot)
        {
            RemoteLifeOrbState state;
            if (remoteLifeOrbStates.TryGetValue(slot, out state) && state != null) return state;
            if (remoteLifeOrbStates.Count > MaxPeers)
            {
                List<int> stale = new List<int>(remoteLifeOrbStates.Keys);
                for (int i = 0; i < stale.Count; i++)
                {
                    RemoteLifeOrbState old;
                    if (!remoteLifeOrbStates.TryGetValue(stale[i], out old)) continue;
                    RetireLifeOrbState(old);
                    remoteLifeOrbStates.Remove(stale[i]);
                }
            }
            state = new RemoteLifeOrbState();
            remoteLifeOrbStates[slot] = state;
            return state;
        }

        // Local reconstruction of the two Life Orb effects: the template gun of the same id owns the
        // same modifier and therefore the same OverheadVFX/OnBurstGunVFX prefab references (no name
        // is hardcoded), exactly like #217 rebuilds the gun's own muzzle/reload pools.
        private void ReplayRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual)
        {
            if (peer == null || peer.remoteGunId != LifeOrbGunId || visual.go == null || visual.body == null) return;
            RemoteLifeOrbState state = LifeOrbStateFor(slot);
            bool level = (peer.remoteGunState & LifeOrbSoulStateBit) != 0;
            bool release = peer.remotePhase != PhaseFire && (peer.remoteOperationFlags & FlagFireCaptured) == 0
                && (peer.remoteOperationFlags & FlagLifeOrbRelease) != 0 && peer.poseGate.Watermark.HasPoseSeq
                && (!peer.hasLifeOrbReleasePose || peer.lastLifeOrbReleasePose != peer.poseGate.Watermark.PoseSeq);
            state.samples++;
            lifeOrbSamples++;
            if (release)
            {
                peer.hasLifeOrbReleasePose = true;
                peer.lastLifeOrbReleasePose = peer.poseGate.Watermark.PoseSeq;
                ReleaseRemoteLifeOrb(slot, peer, visual, state);
            }
            if (level && state.overhead == null)
                ShowRemoteLifeOrb(slot, peer, visual, state);
            else if (!level && state.overhead != null)
            {
                RetireLifeOrbOverhead(state);
                LogLifeOrb("retire", slot, state);
            }
            state.level = level;
        }

        private void ShowRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual, RemoteLifeOrbState state)
        {
            LifeOrbGunModifier modifier = LifeOrbTemplateFor(peer);
            if (modifier == null || modifier.OverheadVFX == null)
            {
                state.missed++;
                lifeOrbMissed++;
                if (!lifeOrbTemplateMissingLogged)
                {
                    lifeOrbTemplateMissingLogged = true;
                    LogBoth("lifeorb template unavailable: gun=" + peer.remoteGunId
                        + " modifier=" + (modifier != null)
                        + " (template prefab/modifier not resolved on this process)");
                }
                return;
            }
            tk2dBaseSprite body = BodySpriteFor(slot, visual.body);
            if (body == null) { state.missed++; lifeOrbMissed++; return; }
            GameObject spawned = null;
            try
            {
                // decompiled/GameActor.cs:920-952 (PlayEffectOnActor with attached: true): spawn
                // from the pool, place the sprite by the MiddleCenter anchor at the body's world
                // center plus the offset, parent it to the actor, lift it 0.2, attach the renderer
                // to the body sprite for depth and quantise the local position to 1/16.
                spawned = SpawnManager.SpawnVFX(modifier.OverheadVFX);
                if (spawned == null) { state.missed++; lifeOrbMissed++; return; }
                tk2dBaseSprite vfx = spawned.GetComponent<tk2dBaseSprite>();
                Vector3 position = body.WorldCenter.ToVector3ZUp() + Vector3.up;
                if (vfx != null) vfx.PlaceAtPositionByAnchor(position, tk2dBaseSprite.Anchor.MiddleCenter);
                else spawned.transform.position = position;
                spawned.transform.parent = visual.body.transform;
                if (vfx != null) vfx.HeightOffGround = 0.2f;
                if (vfx != null) body.AttachRenderer(vfx);
                spawned.transform.localPosition =
                    spawned.transform.localPosition.QuantizeFloor(0.0625f);
                // The native call also hands a SmartOverheadVFXController its real PlayerController.
                // A ghost is a sprite-only object with no PlayerController, so that initialisation is
                // N/A on this side (recorded as an uncovered boundary, never faked with the wrong
                // player).  Its Update only works once initialised (decompiled/
                // SmartOverheadVFXController.cs:27-33), so without it the component is a no-op and
                // the lease's own placement stands; the component is left untouched so the pooled
                // instance returns to SpawnManager exactly as it was despawned.
                state.overhead = spawned;
                state.overheadSprite = vfx;
                state.shown++;
                lifeOrbShown++;
                LogLifeOrb("show", slot, state);
            }
            catch (Exception error)
            {
                if (spawned != null) DespawnLifeOrbVfx(spawned);
                state.missed++;
                lifeOrbMissed++;
                if (++lifeOrbLogs <= 20)
                    LogBoth("lifeorb show failed: " + (error != null ? error.Message : "unknown"));
            }
        }

        private void ReleaseRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual,
            RemoteLifeOrbState state)
        {
            LifeOrbGunModifier modifier = LifeOrbTemplateFor(peer);
            if (modifier != null && modifier.OnBurstGunVFX != null)
            {
                Gun template = GunTemplateFor(peer);
                Transform anchor = RemoteLifeOrbBarrelAnchor(state, visual, template);
                if (anchor == null)
                {
                    state.missed++;
                    lifeOrbMissed++;
                }
                else
                {
                    try
                    {
                        // decompiled/LifeOrbGunModifier.cs:39-46: the native burst is
                        // SpawnManager.SpawnVFX(OnBurstGunVFX, owner.CurrentGun.barrelOffset.position,
                        // Quaternion.identity) - unparented, unrotated, and always the *barrel*
                        // offset (never the muzzle offset #217's fire anchor prefers).
                        SpawnManager.SpawnVFX(modifier.OnBurstGunVFX, anchor.position, Quaternion.identity);
                        state.released++;
                        lifeOrbReleased++;
                    }
                    catch (Exception error)
                    {
                        state.missed++;
                        lifeOrbMissed++;
                        if (++lifeOrbLogs <= 20)
                            LogBoth("lifeorb burst failed: " + (error != null ? error.Message : "unknown"));
                    }
                }
            }
            RetireLifeOrbOverhead(state);
            LogLifeOrb("release", slot, state);
        }

        // A dedicated barrel anchor on the remote gun visual, built from the template gun's own
        // barrelOffset with the same mirroring rule #217 uses for its offsets
        // (Gun.HandleSpriteFlip:1876-1880 flips the local y when the sprite is mirrored).
        private Transform RemoteLifeOrbBarrelAnchor(RemoteLifeOrbState state, RemoteGunVisual visual,
            Gun template)
        {
            if (state == null || visual.go == null || template == null
                || template.barrelOffset == null)
                return null;
            try
            {
                Transform anchor = state.barrelAnchor;
                if (anchor == null || anchor.parent == null)
                {
                    GameObject go = new GameObject("EtgmRemoteGunBarrel");
                    anchor = go.transform;
                    anchor.parent = visual.go.transform;
                    state.barrelAnchor = anchor;
                }
                Vector3 local = template.barrelOffset.localPosition;
                if (visual.mirrored) local.y = 0f - local.y;
                anchor.localPosition = local;
                anchor.localRotation = template.barrelOffset.localRotation;
                anchor.localScale = template.barrelOffset.localScale;
                return anchor;
            }
            catch (Exception) { return null; }
        }

        private void RetireRemoteLifeOrb(int slot)
        {
            RemoteLifeOrbState state;
            if (!remoteLifeOrbStates.TryGetValue(slot, out state)) return;
            remoteLifeOrbStates.Remove(slot);
            RetireLifeOrbState(state);
        }

        private void RetireLifeOrbState(RemoteLifeOrbState state)
        {
            if (state == null) return;
            RetireLifeOrbOverhead(state);
            // The barrel anchor is a child of the gun visual object, which the teardown path destroys.
            state.barrelAnchor = null;
            state.level = false;
        }

        private void RetireLifeOrbOverhead(RemoteLifeOrbState state)
        {
            if (state == null) return;
            if (state.overhead != null)
            {
                try
                {
                    tk2dBaseSprite vfx = state.overheadSprite;
                    if (vfx != null && vfx.attachParent != null) vfx.attachParent.DetachRenderer(vfx);
                }
                catch (Exception) { }
                DespawnLifeOrbVfx(state.overhead);
                state.retired++;
                lifeOrbRetired++;
            }
            state.overhead = null;
            state.overheadSprite = null;
        }

        private void DespawnLifeOrbVfx(GameObject instance)
        {
            if (instance == null) return;
            try
            {
                if (SpawnManager.Instance != null) instance.transform.parent = SpawnManager.Instance.VFX;
                if (!SpawnManager.Despawn(instance)) UnityEngine.Object.Destroy(instance);
            }
            catch (Exception)
            {
                try { UnityEngine.Object.Destroy(instance); }
                catch (Exception) { }
            }
        }

        private void LogLifeOrb(string what, int slot, RemoteLifeOrbState state)
        {
            if (++lifeOrbLogs > 40) return;
            LogBoth("lifeorb slot=" + slot + " level=" + (state != null && state.level ? 1 : 0)
                + " show=" + (state != null ? state.shown : 0)
                + " release=" + (state != null ? state.released : 0)
                + " retire=" + (state != null ? state.retired : 0)
                + " miss=" + (state != null ? state.missed : 0)
                + " sample=" + (state != null ? state.samples : 0)
                + " what=" + what);
        }

        private string DescribeLifeOrb()
        {
            return " lifeorb=show" + lifeOrbShown + ":rel" + lifeOrbReleased + ":ret" + lifeOrbRetired
                + ":miss" + lifeOrbMissed + ":smp" + lifeOrbSamples + ":st" + remoteLifeOrbStates.Count;
        }
    }
}
