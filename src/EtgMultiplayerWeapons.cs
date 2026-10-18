using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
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
        private const int WeaponFooterSize = 24;
        private const int WeaponFooterOffset = PacketSize + 8;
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
        private const byte PhaseThrowPrep = 4, PhaseThrownOut = 5, PhaseTransform = 6;

        // Plan 11.3 descriptor (message 0x14): the low-frequency equipment record.  Fixed size so
        // a truncated or padded datagram is refused instead of misread.
        internal const int WeaponDescriptorSize = 40;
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
            public long created;
        }

        private sealed class GunVisualResource
        {
            public Gun nativeGun;
            public tk2dSpriteCollectionData collection;
            public int spriteId;
            // A record resolved from the atlas hash rather than from a gun the database knows:
            // there is no native gun to take an idle sprite from, so the descriptor's own base
            // sprite is the picture (plan 11.3: "mod 资产走协商 descriptor").
            public bool fromHash;
            // 原生只给没声明 PreventOutlines 的枪加描边；这条是从本进程自己那份 Gun 上读的。
            public bool preventOutlines;
        }

        // Bounded diagnostic: one line per slot per RemoteGunLogSeconds that answers, from the objects
        // this process actually draws against, whether the teammate's gun exists and from which native
        // sprite.  It is throttled per slot so a gated/unresolved gun cannot flood the log.
        private const float RemoteGunLogSeconds = 5f;
        private readonly Dictionary<int, float> remoteGunLogAt = new Dictionary<int, float>();

        private void LogRemoteGun(int slot, Peer peer, string reason)
        {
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
        private readonly Dictionary<ushort, GunVisualResource> gunVisualResources = new Dictionary<ushort, GunVisualResource>();
        // Offset quantisation: 1/256 of a world unit is far below one screen pixel at the game's
        // camera scale, and it keeps the two axes inside one int16 each.
        private const float HandOffsetScale = 256f;
        private ushort lastLocalGunId = NoRemoteGun;
        private tk2dSpriteCollectionData lastLocalGunCollection;
        private long localGunSwitches;
        private long remoteGunVisualsCreated, remoteGunVisualsDisposed, remoteGunFooterMisses;
        private long remoteGunOutOfHandFrames;
        private long remoteGunSpriteUpdates, remoteGunSpriteFallbacks;
        // Descriptor accounting: what the receiver actually did with the low-frequency record.
        private string descriptorLastRefusal = "";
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
        private bool collectionIndexReady;
        private const int GunVisualCacheCapacity = 128;
        private const float GunAtlasRetrySeconds = 1f;
        private float gunAtlasRetryAt;
        private ushort localEquipmentRevision = 1;
        private float descriptorResendAt;
        private readonly Dictionary<int, RemoteWeaponDescriptor> remoteGunDescriptors =
            new Dictionary<int, RemoteWeaponDescriptor>();
        private readonly Dictionary<int, RemoteWeaponDescriptor> remoteWeaponDescriptorHeads =
            new Dictionary<int, RemoteWeaponDescriptor>();
        private byte[] lastBuiltWeaponDescriptor;
        private readonly List<int> scratchGunSlots = new List<int>();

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
        private void WriteWeaponFooter(byte[] pkt)
        {
            pkt[WeaponFooterOffset] = ProtocolRevision;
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
            try
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                Gun gun = player != null ? player.CurrentGun : null;
                if (gun != null)
                {
                    gunId = (ushort)gun.PickupObjectId;
                    Vector3 center = player.CenterPosition;
                    Vector2 aimPoint = player.unadjustedAimPoint;
                    Vector2 aim = aimPoint - new Vector2(center.x, center.y);
                    float degrees = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
                    if (degrees < 0f) degrees += 360f;
                    angle = (ushort)Mathf.Clamp(Mathf.RoundToInt(degrees * 65535f / 360f), 0, 65535);
                    state = GunStateFlags(gun, player);
                    // The hand position the game itself is drawing at this sample, measured against
                    // the character *root* - the same transform the pose carries and the receiver
                    // positions the ghost with.  It moves with the animation and with the aim (the
                    // hand reaches out along the aim), so it has to travel per sample.
                    Vector3 gunPos = gun.transform.position;
                    Vector3 rootPos = player.transform.position;
                    handOffset = new Vector2(gunPos.x - rootPos.x, gunPos.y - rootPos.y);
                    try { overrideColor = player.CurrentOverrideColor; }
                    catch (Exception) { }
                    try { flatColor = LocalFlatColor(player.sprite); }
                    catch (Exception) { }
                    tk2dBaseSprite gunSprite = gun.sprite;
                    if (gunSprite != null)
                    {
                        collection = gunSprite.Collection;
                        spriteId = gunSprite.spriteId;
                    }
                    phase = GunPhase(gun, player);
                    phaseFlags = UpdateOperation(phase, gun);
                }
            }
            catch (Exception) { }
            gunSwitchedThisSample = false;
            if (gunId != lastLocalGunId || collection != lastLocalGunCollection)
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
            Array.Copy(BitConverter.GetBytes(gunId), 0, pkt, WeaponFooterOffset + 1, 2);
            Array.Copy(BitConverter.GetBytes((ushort)Mathf.Clamp(spriteId, 0, 65535)), 0, pkt, WeaponFooterOffset + 3, 2);
            Array.Copy(BitConverter.GetBytes(angle), 0, pkt, WeaponFooterOffset + 5, 2);
            pkt[WeaponFooterOffset + 7] = state;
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
            Array.Copy(BitConverter.GetBytes(localOperationId), 0, pkt, WeaponPhaseOffset + 1, 2);
            pkt[WeaponPhaseOffset + 3] = phaseFlags;
            // A descriptor rides the same equipment change that starts a new gun: the receiver
            // cannot draw before it arrives, so it must not be left to a slow periodic tick alone.
            if (Time.unscaledTime >= descriptorResendAt || gunSwitchedThisSample)
                SendWeaponDescriptor();
        }

        // The native phase of the held weapon, as far as this process can read it.  A phase is
        // reported only when the native state actually says so; anything unreadable stays Idle.
        private static byte GunPhase(Gun gun, PlayerController player)
        {
            try
            {
                // Same reading as the state bits: the phase describes the *hand*, so a gun that
                // is back under the player's attach point is not "thrown out" even while its
                // CurrentOwner is still null and its IsInWorld flag is still set from the throw.
                if (!GunInHand(gun, player) || player.CurrentGun != gun) return PhaseThrownOut;
                if (gun.CurrentOwner == null && gun.IsPreppedForThrow) return PhaseThrownOut;
                if (gun.IsPreppedForThrow) return PhaseThrowPrep;
                if (gun.IsCharging) return PhaseCharge;
                if (gun.IsReloading) return PhaseReload;
                if (gun.IsFiring) return PhaseFire;
                if (gun.DidTransformGunThisFrame) return PhaseTransform;
            }
            catch (Exception) { }
            return PhaseIdle;
        }

        private ushort localOperationId;
        private byte lastLocalPhase = PhaseIdle;
        private bool gunSwitchedThisSample;

        // Operation semantics, exactly as far as they can be read natively: a new operation id
        // means "a new fire/reload/charge/throw started at this sample", and the stop flag means
        // "the previous operation phase ended here, with or without a completion packet".  The
        // receiver therefore never depends on a single End event surviving.
        private byte UpdateOperation(byte phase, Gun gun)
        {
            byte flags = 0;
            bool starting = phase != PhaseIdle
                && (phase != lastLocalPhase || (phase == PhaseFire && !gun.IsFiring));
            if (starting && phase != lastLocalPhase)
            {
                localOperationId++;
                if (localOperationId == 0) localOperationId = 1;
                flags |= 1;
                localPhaseStartedAt = Time.unscaledTime;
            }
            if (lastLocalPhase != PhaseIdle && phase != lastLocalPhase)
                flags |= 2;                       // the previous operation phase ended here
            if (phase == PhaseTransform && lastLocalPhase == PhaseTransform)
                phase = PhaseIdle;                // the transform latch is consumed once
            lastLocalPhase = phase;
            return flags;
        }

        private float localPhaseStartedAt;

        private static void WriteQuantised(byte[] pkt, int offset, float value)
        {
            int quantised = Mathf.Clamp(Mathf.RoundToInt(value * HandOffsetScale), -32768, 32767);
            Array.Copy(BitConverter.GetBytes((short)quantised), 0, pkt, offset, 2);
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
            byte flags = 0;
            try
            {
                if (gun.IsFiring) flags |= 1;
                if (gun.IsReloading) flags |= 2;
                if (gun.IsCharging) flags |= 4;
                if (player.IsDodgeRolling) flags |= 8;
                if (player.CurrentGun == null) flags |= 16;      // holstered / no gun in hand
                // 32 = this gun is not attached to the player's hand right now.  It is read from
                // the parent the game itself moves (see GunInHand): CurrentGun keeps naming a
                // thrown gun and Gun.IsInWorld stays true after the gun has come back, so neither
                // of those says whether it is in hand.
                if (!GunInHand(gun, player) || player.CurrentGun != gun) flags |= 32;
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
        internal static ushort GunContentHash(Gun gun)
        {
            if (gun == null) return 0;
            uint hash = 2166136261u;
            hash ^= (uint)gun.PickupObjectId; hash *= 16777619u;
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
            byte[] pkt = new byte[WeaponDescriptorSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, pkt, 0, 4);
            pkt[4] = MsgWeaponDescriptor;
            pkt[5] = mySlot;
            pkt[6] = ProtocolRevision;
            ushort gunId = NoRemoteGun;
            ushort baseSprite = 0, collectionHash = 0, contentHash = 0, clipCount = 0;
            Vector2 hand = Vector2.zero, muzzle = Vector2.zero;
            byte variant = 0;
            try
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                Gun gun = player != null ? player.CurrentGun : null;
                variant = player != null ? (byte)player.characterIdentity : (byte)0;
                if (gun != null)
                {
                    gunId = (ushort)gun.PickupObjectId;
                    tk2dBaseSprite gunSprite = gun.sprite;
                    if (gunSprite != null)
                    {
                        baseSprite = (ushort)Mathf.Clamp(gunSprite.spriteId, 0, 65535);
                        collectionHash = CollectionHash(gunSprite.Collection);
                        clipCount = (byte)Mathf.Clamp(
                            gunSprite.Collection != null && gunSprite.Collection.spriteDefinitions != null
                                ? gunSprite.Collection.spriteDefinitions.Length : 0, 0, 255);
                    }
                    contentHash = GunContentHash(gun);
                    Vector3 root = player.transform.position;
                    Vector3 gunPos = gun.transform.position;
                    hand = new Vector2(gunPos.x - root.x, gunPos.y - root.y);
                    if (gun.barrelOffset != null)
                    {
                        Vector3 barrel = gun.barrelOffset.position;
                        muzzle = new Vector2(barrel.x - root.x, barrel.y - root.y);
                    }
                }
            }
            catch (Exception) { }
            pkt[7] = gunId == NoRemoteGun ? WeaponDescriptorKindEmpty : WeaponDescriptorKindGun;
            Array.Copy(BitConverter.GetBytes(localEquipmentRevision), 0, pkt, 8, 2);
            Array.Copy(BitConverter.GetBytes(gunId), 0, pkt, 10, 2);
            Array.Copy(BitConverter.GetBytes(baseSprite), 0, pkt, 12, 2);
            Array.Copy(BitConverter.GetBytes(collectionHash), 0, pkt, 14, 2);
            Array.Copy(BitConverter.GetBytes(contentHash), 0, pkt, 16, 2);
            WriteQuantised(pkt, 18, hand.x);
            WriteQuantised(pkt, 20, hand.y);
            WriteQuantised(pkt, 22, muzzle.x);
            WriteQuantised(pkt, 24, muzzle.y);
            pkt[26] = (byte)clipCount;
            pkt[27] = variant;
            Array.Copy(BitConverter.GetBytes((uint)(Time.unscaledTime * 1000f)), 0, pkt, 28, 4);
            BitConverter.GetBytes(IsClient ? myFloor : hostFloorCounter).CopyTo(pkt, 32);
            // protocol 18: the binding this process's datagrams actually carry.  The
            // `localOriginBinding` *field* is written only by the client's slot assignment
            // (src/EtgMultiplayerSession.cs:186), so on a host it is 0 for the whole run
            // (src/EtgMultiplayerIdentity.cs:42) - every host descriptor then named originBinding 0
            // and the client refused it at WeaponDescriptorOriginCurrent (`descriptor.originBinding != 0`).
            // The envelope these descriptors ride already uses LocalOriginBinding()
            // (src/EtgMultiplayerWorld.cs:468, :478), and on a client that method returns the very same
            // field, so naming it here changes nothing on the client and fixes the host.
            BitConverter.GetBytes(LocalOriginBinding()).CopyTo(pkt, 36);
            // Native content/character changes can occur without a gun or atlas switch.
            if (lastBuiltWeaponDescriptor != null && !SameWeaponIdentity(lastBuiltWeaponDescriptor, pkt)
                && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 8) == localEquipmentRevision)
            {
                if (++localEquipmentRevision == 0) localEquipmentRevision++;
                BitConverter.GetBytes(localEquipmentRevision).CopyTo(pkt, 8);
            }
            lastBuiltWeaponDescriptor = (byte[])pkt.Clone();
            return pkt;
        }

        private void SendWeaponDescriptor()
        {
            descriptorResendAt = Time.unscaledTime + DescriptorResendSeconds;
            try { BroadcastWorldPacket(BuildWeaponDescriptor()); }
            catch (Exception) { }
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
                && a[26] == b[26] && a[27] == b[27];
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
                || (data[7] == WeaponDescriptorKindEmpty) != (BitConverter.ToUInt16(data, 10) == NoRemoteGun))
            {
                descriptorRefused++;
                return false;
            }
            ushort revision = BitConverter.ToUInt16(data, 8);
            int slot = peer.assignedSlot;
            var descriptor = new RemoteWeaponDescriptor {
                owner = peer, wireSession = wireSessionId, epoch = sessionEpoch,
                floor = BitConverter.ToInt32(data, 32), originBinding = BitConverter.ToUInt32(data, 36),
                present = true, kind = data[7], equipmentRevision = revision,
                gunId = BitConverter.ToUInt16(data, 10), baseSpriteId = BitConverter.ToUInt16(data, 12),
                collectionHash = BitConverter.ToUInt16(data, 14), contentHash = BitConverter.ToUInt16(data, 16),
                handAnchor = new Vector2(ReadQuantised(data, 18), ReadQuantised(data, 20)),
                muzzleAnchor = new Vector2(ReadQuantised(data, 22), ReadQuantised(data, 24)),
                clipCount = data[26], variant = data[27], sourceTick = BitConverter.ToUInt32(data, 28),
                receivedAt = (long)(Time.unscaledTime * 1000f)
            };
            if (!WeaponDescriptorOriginCurrent(peer, descriptor)) { descriptorRefused++; return false; }
            RemoteWeaponDescriptor current;
            bool fresh = true;
            if (remoteWeaponDescriptorHeads.TryGetValue(slot, out current)
                && WeaponDescriptorOriginCurrent(peer, current))
            {
                if (revision != current.equipmentRevision)
                {
                    if (unchecked((short)(revision - current.equipmentRevision)) <= 0)
                    { descriptorStale++; return false; }
                }
                else
                {
                    if (!SameWeaponIdentity(current.sample, data)) { descriptorRefused++; return false; }
                    if (descriptor.sourceTick == current.sourceTick)
                    {
                        if (!SameWeaponSample(current.sample, data)) { descriptorRefused++; return false; }
                        RemoteWeaponDescriptor installed;
                        if (remoteGunDescriptors.TryGetValue(slot, out installed) && ReferenceEquals(installed, current))
                        { descriptorStale++; return false; }
                        descriptor = current;
                        fresh = false; // A newly available catalog may resolve the identical retained sample.
                    }
                    else if (unchecked((int)(descriptor.sourceTick - current.sourceTick)) <= 0)
                    { descriptorStale++; return false; }
                }
            }
            if (fresh) descriptor.sample = (byte[])data.Clone();
            remoteWeaponDescriptorHeads[slot] = descriptor;
            // The record is only installed when this process can actually resolve what it names.
            // Installing first and refusing later at draw time means one unresolvable record stays
            // "current": the receiver stops drawing, re-counts the same mismatch every frame, and
            // the last good record is gone.  So an atlas this process does not have is refused here
            // (counted, with the two numbers and the gun), and the previous record stays in place.
            ushort incomingGunId = BitConverter.ToUInt16(data, 10);
            ushort incomingHash = BitConverter.ToUInt16(data, 14);
            if (data[7] == WeaponDescriptorKindGun)
            {
                GunVisualResource known = ResolveGunVisual(incomingGunId);
                if (known != null && known.collection != null)
                {
                    ushort localHash = CollectionHash(known.collection);
                    if (localHash != incomingHash)
                    {
                        descriptorHashMismatch++;
                        descriptorRefused++;
                        descriptorLastRefusal = "gun" + incomingGunId + " remote" + incomingHash
                            + " local" + localHash + " sprite" + BitConverter.ToUInt16(data, 12);
                        return fresh;
                    }
                }
                else if (ResolveGunVisualByHash(incomingHash, BitConverter.ToUInt16(data, 12)) == null)
                {
                    // Neither the id nor the atlas is available here: nothing could ever be drawn
                    // from it, so it does not become the current record either.
                    descriptorCollectionUnresolved++;
                    descriptorRefused++;
                    descriptorLastRefusal = "gun" + incomingGunId + " atlas" + incomingHash + " unresolved";
                    return fresh;
                }
            }
            remoteGunDescriptors[slot] = descriptor;
            descriptorAccepted++;
            // The equipment change that gated the gun is answered as soon as the record lands.
            peer.remoteGunGated = false;
            return fresh;
        }

        private void IngestWeaponDescriptorRequest(Peer peer, byte[] data)
        {
            if (peer == null || data.Length < 12) { descriptorRefused++; return; }
            if (data[5] != mySlot) return;                  // not about us
            if (data[6] != ProtocolRevision) { descriptorRefused++; return; }
            descriptorRequestsAnswered++;
            SendWeaponDescriptor();
        }

        private void RequestWeaponDescriptor(Peer peer)
        {
            if (peer == null || Time.unscaledTime - peer.lastDescriptorRequestAt < 1f) return;
            peer.lastDescriptorRequestAt = Time.unscaledTime;
            byte[] pkt = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), 0, pkt, 0, 4);
            pkt[4] = MsgWeaponDescriptorRequest;
            pkt[5] = (byte)peer.assignedSlot;
            pkt[6] = ProtocolRevision;
            pkt[7] = 1;                                     // reason: a gun is present without a descriptor
            Array.Copy(BitConverter.GetBytes(localEquipmentRevision), 0, pkt, 8, 2);
            BroadcastWorldPacket(pkt);
            descriptorRequestsSent++;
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
            // A request about this process's own gun is answered directly; anything else is the
            // host's business and is ignored here.
            if (data[5] == mySlot && data[6] == ProtocolRevision) SendWeaponDescriptor();
        }

        // Host side: a client's descriptor.  It must describe the sender's own slot (a client
        // cannot publish someone else's equipment), is ingested for the host's view of that peer,
        // and is then relayed to the other clients.
        private void HandleClientWeaponDescriptor(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || data == null || data.Length != WeaponDescriptorSize || connection == null
                || data[6] != ProtocolRevision)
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
            Peer authenticated;
            Peer peer = WeaponOwnerForSlot(data[5]);
            if (peer == null || !peers.TryGetValue(connection.handle, out authenticated)
                || !ReferenceEquals(authenticated, connection)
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
            if (data == null || data.Length < 12) { descriptorRefused++; return; }
            if (data[5] == mySlot) { SendWeaponDescriptor(); return; }
            Peer wanted = PeerForSlot(data[5]);
            if (wanted == null || wanted.handle.IsValid == false) { descriptorRefused++; return; }
            byte[] relay = (byte[])data.Clone();
            if (wanted.assignedSlot == 0 || data[5] == 0)
            {
                // The host's own descriptor is sent by the host, not relayed.
                SendWeaponDescriptor();
                return;
            }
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
            if (!WeaponFooterValid(data))
            {
                // A build with a different pose layout: keep the body pose (which is validated
                // separately) and show no gun rather than a wrong one.
                remoteGunFooterMisses++;
                peer.remoteGunId = NoRemoteGun;
                return;
            }
            peer.remoteGunId = BitConverter.ToUInt16(data, WeaponFooterOffset + 1);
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
            }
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

        // Called from the ghost drive with the body the receiver already interpolates, so the gun
        // uses the same sample time as the body it belongs to.
        private void UpdateRemoteGunVisual(Peer peer, GameObject ghost)
        {
            if (peer == null || ghost == null) return;
            int slot = peer.assignedSlot;
            RemoteGunVisual visual;
            bool exists = remoteGunVisuals.TryGetValue(slot, out visual) && visual.go != null;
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
                if (exists) DisposeRemoteGunVisual(slot, byPhase ? "out-of-hand-phase" : "no-gun");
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
                if (exists) DisposeRemoteGunVisual(slot, "no-descriptor");
                if (!peer.remoteGunGated)
                {
                    peer.remoteGunGated = true;
                    descriptorGated++;
                }
                RequestWeaponDescriptor(peer);
                LogRemoteGun(slot, peer, "no-descriptor");
                return;
            }
            peer.remoteGunGated = false;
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
                descriptorLastRefusal = "gun" + peer.remoteGunId + " atlas" + descriptor.collectionHash
                    + " unresolved at draw";
                if (exists) DisposeRemoteGunVisual(slot, "resource-missing");
                LogRemoteGun(slot, peer, "resource-missing");
                return;
            }
            // The descriptor names the atlas it was drawn from: if this process resolves a
            // different one for that gun id, the picture would be a different gun's, so the gun is
            // not drawn from it and the mismatch is counted instead of hidden.
            ushort localCollectionHash = CollectionHash(resource.collection);
            if (descriptor.collectionHash != localCollectionHash)
            {
                descriptorHashMismatch++;
                // Which gun, and the two numbers: a bare count cannot be told apart from a real
                // content difference, and this one gates drawing entirely.
                descriptorLastRefusal = "draw gun" + peer.remoteGunId + " remote" + descriptor.collectionHash
                    + " local" + localCollectionHash + " sprite" + descriptor.baseSpriteId;
                if (exists) DisposeRemoteGunVisual(slot, "collection-mismatch");
                LogRemoteGun(slot, peer, "collection-mismatch");
                return;
            }
            if (!GunSpriteDrawable(resource, peer.remoteGunSprite))
            {
                remoteGunSpriteFallbacks++;
                if (exists) DisposeRemoteGunVisual(slot, "sprite-unavailable");
                LogRemoteGun(slot, peer, "sprite-unavailable");
                return;
            }
            if (!exists || visual.gunId != peer.remoteGunId
                || !object.ReferenceEquals(visual.body, ghost)
                || !WeaponDescriptorOriginCurrent(peer, visual.origin))
            {
                if (exists) DisposeRemoteGunVisual(slot, "switch");
                visual = CreateRemoteGunVisual(slot, peer, resource, ghost, descriptor);
                if (visual.go == null) { LogRemoteGun(slot, peer, "create-failed"); return; }
            }
            else if (visual.sprite == null || visual.spriteId != peer.remoteGunSprite
                || !object.ReferenceEquals(visual.sprite.Collection, resource.collection))
            {
                // Same gun, a different sprite: the shooter's own gun is drawing a new form
                // (recoil frame, muzzle flash, or a morph).  Re-sprite the object that already
                // exists - building one per animation frame is what produced thousands of objects
                // a minute and a slow frame inside the soak.
                if (!ApplyRemoteGunSprite(slot, ref visual, resource, peer.remoteGunSprite)) return;
            }
            // The gun is placed against the ghost root (the pose's own transform), not the body
            // sprite: the sampled offset above is relative to the character root, and mixing the two
            // frames is what moves a remote gun off the hand.
            Vector2 centre = ghost.transform.position;
            float angle = peer.remoteGunAngle * 360f / 65535f;
            // The offset is the hand the shooter's own game is drawing at this sample, measured
            // against the same character root the ghost is positioned with, so it is applied as
            // it arrives - no re-mirroring, which would double the shooter's own facing.
            Vector2 offset = peer.remoteGunOffset;
            // A sample that carries no hand of its own (the very first after a switch) falls back
            // to the anchor the descriptor published, so the gun never appears at the body centre.
            if (offset.sqrMagnitude < 1e-6f) offset = descriptor.handAnchor;
            bool mirrored = MirrorGun(visual.mirrored, angle);
            try
            {
                visual.go.transform.position = new Vector3(centre.x + offset.x, centre.y + offset.y,
                    ghost.transform.position.z - 0.01f);
                // The game's own rule: the gun's attach point rotates to the aim and the sprite is
                // mirrored vertically past 105 degrees (back below 75), so a left-aiming gun is
                // drawn as the same sprite rather than as its upside-down twin.
                visual.go.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
                tk2dBaseSprite gunSprite = visual.sprite;
                if (gunSprite != null)
                {
                    gunSprite.FlipY = mirrored;
                    gunSprite.renderer.enabled = true;
                    gunSprite.UpdateZDepth();
                }
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++remoteGunSpriteFallbacks <= 8) LogBoth("remote gun placement failed: " + e.Message);
                LogRemoteGun(slot, peer, "placement-failed");
                return;
            }
            visual.mirrored = mirrored;
            visual.aimAngle = peer.remoteGunAngle;
            visual.stateFlags = peer.remoteGunState;
            visual.drawReady = true;
            remoteGunVisuals[slot] = visual;
            LogRemoteGun(slot, peer, "drawn");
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
            RemoteGunVisual visual;
            if (!remoteGunVisuals.TryGetValue(slot, out visual)) return;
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
            List<int> slots = new List<int>(remoteGunVisuals.Keys);
            for (int i = 0; i < slots.Count; i++) DisposeRemoteGunVisual(slots[i], reason);
            InvalidateGunVisualResources();
            remoteGunLogAt.Clear();
            remoteGunDescriptors.Clear();
            remoteWeaponDescriptorHeads.Clear();
        }

        private void InvalidateGunVisualResources()
        {
            gunVisualResources.Clear();
            gunVisualResourcesByHash.Clear();
            collectionIndex.Clear();
            collectionIndexReady = false;
            gunAtlasRetryAt = 0f;
        }

        // Database access is a typed lookup, not a component scan. Validate the
        // native reference so pooled/replaced templates cannot keep an old atlas.
        private GunVisualResource ResolveGunVisual(ushort gunId)
        {
            try
            {
                Gun gun = PickupObjectDatabase.GetById(gunId) as Gun;
                tk2dBaseSprite gunSprite = gun != null ? gun.GetSprite() : null;
                if (gun != null && gunSprite != null && gunSprite.Collection != null)
                {
                    GunVisualResource cached;
                    if (gunVisualResources.TryGetValue(gunId, out cached) && cached != null
                        && object.ReferenceEquals(cached.nativeGun, gun)
                        && object.ReferenceEquals(cached.collection, gunSprite.Collection)) return cached;
                    GunVisualResource resource = new GunVisualResource {
                        nativeGun = gun, collection = gunSprite.Collection };
                    // 与原版死亡页和本机运行时路径保持一致；模板刚载入时 DefaultSpriteID
                    // 可能仍是 0，此时才退回模板 sprite id，不能把它当成当前枪的唯一来源。
                    resource.spriteId = gun.DefaultSpriteID;
                    if (resource.spriteId <= 0 && gunSprite.spriteId > 0)
                        resource.spriteId = gunSprite.spriteId;
                    resource.preventOutlines = gun.PreventOutlines;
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
        private GunVisualResource ResolveGunVisualByHash(ushort hash, ushort baseSprite)
        {
            if (hash == 0) return null;
            try
            {
                if (!collectionIndexReady || Time.unscaledTime >= gunAtlasRetryAt)
                {
                    collectionIndexReady = true;
                    gunAtlasRetryAt = Time.unscaledTime + GunAtlasRetrySeconds;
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
                GunVisualResource cached;
                if (gunVisualResourcesByHash.TryGetValue(hash, out cached))
                {
                    if (cached == null) return null;
                    if (cached.collection != null && CollectionHash(cached.collection) == hash
                        && cached.collection.spriteDefinitions != null
                        && baseSprite < cached.collection.spriteDefinitions.Length
                        && cached.collection.spriteDefinitions[baseSprite] != null)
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

        // Bodies are rebuilt or destroyed from several paths (identity change, timeout, floor
        // change, ghost clear).  This sweep is the one place that guarantees a gun never outlives
        // the body it was drawn for, whatever removed that body.
        private void PruneRemoteGunVisuals()
        {
            scratchGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunVisual> kv in remoteGunVisuals)
            {
                bool alive = false;
                foreach (KeyValuePair<int, Peer> p in remotePlayers)
                {
                    if (p.Value.assignedSlot != kv.Key) continue;
                    GameObject ghost;
                    if (ghosts.TryGetValue(p.Key, out ghost) && ghost != null
                        && object.ReferenceEquals(kv.Value.body, ghost)
                        && WeaponDescriptorOriginCurrent(p.Value, kv.Value.origin)) alive = true;
                    break;
                }
                if (!alive) scratchGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < scratchGunSlots.Count; i++)
                DisposeRemoteGunVisual(scratchGunSlots[i], "body-gone");
        }

        private string DescribeRemoteGuns()
        {
            int visible = 0;
            foreach (KeyValuePair<int, RemoteGunVisual> kv in remoteGunVisuals)
                if (kv.Value.go != null) visible++;
            return "guns=vis" + visible + "/made" + remoteGunVisualsCreated + ":dis" + remoteGunVisualsDisposed
                + ":miss" + remoteGunFooterMisses + ":spr" + remoteGunSpriteUpdates + ":fb" + remoteGunSpriteFallbacks
                + ":sw" + localGunSwitches + ":ooh" + remoteGunOutOfHandFrames
                + ":outline0"
                + " desc=ok" + descriptorAccepted + ":stale" + descriptorStale + ":hash"
                + descriptorHashMismatch + ":gate" + descriptorGated + ":req" + descriptorRequestsSent
                + "/" + descriptorRequestsAnswered + ":ref" + descriptorRefused
                + ":unres" + descriptorCollectionUnresolved + ":byhash" + descriptorResolvedByHash
                + ":drawnhash" + descriptorDrawnFromHash + ":idx" + collectionIndexBuilds
                + ":last[" + descriptorLastRefusal + "]";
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
                    + peer.remoteOperationFlags;
            }
            return "phase=none peer=" + id;
        }
    }
}
