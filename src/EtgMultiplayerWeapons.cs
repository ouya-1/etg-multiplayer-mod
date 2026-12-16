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

        // Repeat the event ID, not the trigger level. If another native operation owns the ID,
        // its reload/charge/VFX must never be relabelled as a retransmission of this shot.
        private const byte ShadowShotBit = 0x80;
        private ShadowShotPulse primaryShot, secondaryShot;
        private ushort localOperationId;
        private ushort localSecondaryOperationId;
        private byte lastLocalPhase = PhaseIdle;
        private byte lastSecondaryPhase = PhaseIdle;
        private bool gunSwitchedThisSample;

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

        private float localPhaseStartedAt, secondaryPhaseStartedAt;

        private const float DescriptorResendSeconds = 2f;

        private static bool WeaponFooterValid(byte[] data)
        {
            return WeaponRefactorRules.FooterMatches(data, WeaponFooterOffset, WeaponFooterSize,
                ProtocolRevision);
        }

        // ---- receive side ----------------------------------------------------------------

        private void IngestWeaponFooter(Peer peer, byte[] data)
        {
            if (peer == null) return;
            if (!WeaponFooterValid(data))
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
            IngestDeathPresentation(peer, data);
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
        }
        private readonly RemoteReloadOrigin[] remoteReloadOrigins = new RemoteReloadOrigin[MaxPeers + 1];
        private const int RemoteReloadLogLimit = 60;
        private const float RemoteReloadLogSeconds = 1f;
        private int remoteReloadLogs;
        private float remoteReloadLogAt;
        private long remoteReloadShells, remoteReloadClips, remoteReloadCancelSkips, remoteReloadNoConfig;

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
            try
            {
                var spawn = AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new Type[] {
                    typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
                if (spawn != null)
                    harmony.Patch(spawn,
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CaptureGunVfxSpawned"));
                else LogBoth("gun presentation: SpawnManager.SpawnVFX not found");
            }
            catch (Exception e) { LogBoth("gun presentation: spawned-VFX capture patch failed: " + e); }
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

        [ThreadStatic] private static GunVfxSpawnScope gunVfxSpawnScope;
        private readonly Dictionary<int, RemoteGunVfxLease> remoteGunVfxLeases =
            new Dictionary<int, RemoteGunVfxLease>();
        private readonly Dictionary<GameObject, RemoteGunVfxLease> remoteGunVfxOwners =
            new Dictionary<GameObject, RemoteGunVfxLease>();
        private long gunVfxLogs;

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
        private readonly Dictionary<int, RemoteLifeOrbState> remoteLifeOrbStates =
            new Dictionary<int, RemoteLifeOrbState>();
        private long lifeOrbShown, lifeOrbReleased, lifeOrbRetired, lifeOrbMissed, lifeOrbSamples;
        private long lifeOrbLogs;
        private bool lifeOrbTemplateMissingLogged;
    }
}
