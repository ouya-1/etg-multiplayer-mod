using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {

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

        // #225: one pose sample's secondary weapon block, decoded by IngestWeaponFooter.  It is kept
        // here (Weapons-owned) instead of on Peer so the pose path in Mod.cs stays unchanged.
        internal struct RemoteSecondarySample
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

        private void LogWeaponFailure(string operation, Exception error)
        {
            if (Time.unscaledTime < weaponsState.weaponFailureLogAt) return;
            weaponsState.weaponFailureLogAt = Time.unscaledTime + 2f;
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
        internal struct ShadowShotPulse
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

        // The writer's phase with the Hero Sword swing witness folded in: PhaseSlash while the
        // sword's own shoot clip is playing (or within the latch), otherwise the given phase.
        private byte SlashPhase(byte phase, Gun gun)
        {
            try
            {
                if (weaponsState.localSwordGun != gun)
                {
                    weaponsState.localSwordGun = gun;
                    weaponsState.localSwordAnimWasPlaying = false;
                    weaponsState.localSlashLatchUntil = 0f;
                }
                if (gun == null || !gun.IsHeroSword || phase == PhaseReload
                    || phase == PhaseThrowPrep || phase == PhaseThrownOut)
                {
                    weaponsState.localSwordAnimWasPlaying = false;
                    weaponsState.localSlashLatchUntil = 0f;
                    return phase;
                }
                tk2dSpriteAnimator anim = gun.spriteAnimator;
                string clip = gun.shootAnimation;
                if (anim == null || string.IsNullOrEmpty(clip))
                {
                    if (!weaponsState.localSlashUnobservableLogged)
                    {
                        weaponsState.localSlashUnobservableLogged = true;
                        LogBoth("hero sword slash witness unavailable: gun=" + gun.PickupObjectId
                            + " anim=" + (anim != null) + " clip=" + (clip == null ? "null" : clip));
                    }
                    weaponsState.localSwordAnimWasPlaying = false;
                    weaponsState.localSlashLatchUntil = 0f;
                    return phase;
                }
                bool playing = anim.IsPlaying(clip);
                float now = Time.unscaledTime;
                if (playing && !weaponsState.localSwordAnimWasPlaying) weaponsState.localSlashLatchUntil = now + SlashLatchSeconds;
                weaponsState.localSwordAnimWasPlaying = playing;
                if (playing || now < weaponsState.localSlashLatchUntil) return PhaseSlash;
            }
            catch (Exception) { }
            return phase;
        }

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
            byte[] pkt = weaponsState.weaponDescriptorUseB ? weaponsState.weaponDescriptorScratchB : weaponsState.weaponDescriptorScratchA;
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
            ProjectileWire.WriteUInt16(pkt, 8, weaponsState.localEquipmentRevision);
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
            if (weaponsState.lastBuiltWeaponDescriptor != null && !SameWeaponIdentity(weaponsState.lastBuiltWeaponDescriptor, pkt)
                && BitConverter.ToUInt16(weaponsState.lastBuiltWeaponDescriptor, 8) == weaponsState.localEquipmentRevision)
            {
                if (++weaponsState.localEquipmentRevision == 0) weaponsState.localEquipmentRevision++;
                ProjectileWire.WriteUInt16(pkt, 8, weaponsState.localEquipmentRevision);
            }
            weaponsState.lastBuiltWeaponDescriptor = pkt;
            weaponsState.weaponDescriptorUseB = !weaponsState.weaponDescriptorUseB;
            return pkt;
        }

        private void SendWeaponDescriptor(uint? poseTick = null)
        {
            if (!IsWorldSessionEnvelopeReady()) return;
            ushort previousRevision = weaponsState.localEquipmentRevision;
            byte[] previousDescriptor = weaponsState.lastBuiltWeaponDescriptor;
            bool previousUseB = weaponsState.weaponDescriptorUseB;
            float now = Time.unscaledTime;
            float backoff = Mathf.Min(DescriptorRetryMaxSeconds,
                DescriptorRetryMinSeconds * (1 << Math.Min(weaponsState.weaponDescriptorFailStreak, 4)));
            weaponsState.descriptorResendAt = now + backoff;
            try
            {
                byte[] descriptor = BuildWeaponDescriptor();
                if (poseTick.HasValue) ProjectileWire.WriteUInt32(descriptor, 28, poseTick.Value);
                if (BroadcastWorldPacket(descriptor))
                {
                    if (weaponsState.weaponDescriptorHadFailure)
                    {
                        LogBoth("WEAPON: descriptor send recovered after " + weaponsState.weaponDescriptorFailStreak
                            + " failures (suppressed=" + weaponsState.weaponDescriptorFailSuppressed + ")");
                        weaponsState.weaponDescriptorHadFailure = false;
                        weaponsState.weaponDescriptorFailSuppressed = 0;
                    }
                    weaponsState.weaponDescriptorFailStreak = 0;
                    weaponsState.descriptorResendAt = now + DescriptorResendSeconds;
                    return;
                }
                weaponsState.weaponDescriptorFailStreak++;
                weaponsState.weaponDescriptorHadFailure = true;
                if (now >= weaponsState.weaponFailureLogAt)
                {
                    int suppressed = weaponsState.weaponDescriptorFailSuppressed;
                    weaponsState.weaponDescriptorFailSuppressed = 0;
                    weaponsState.weaponFailureLogAt = now + 2f;
                    LogBoth("WEAPON: descriptor failed: send rejected (streak=" + weaponsState.weaponDescriptorFailStreak
                        + (suppressed > 0 ? " suppressed=" + suppressed : "") + ")");
                }
                else
                {
                    weaponsState.weaponDescriptorFailSuppressed++;
                }
            }
            catch (Exception error)
            {
                weaponsState.weaponDescriptorFailStreak++;
                weaponsState.weaponDescriptorHadFailure = true;
                LogWeaponFailure("descriptor", error);
            }
            weaponsState.localEquipmentRevision = previousRevision;
            weaponsState.lastBuiltWeaponDescriptor = previousDescriptor;
            weaponsState.weaponDescriptorUseB = previousUseB;
        }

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
                weaponsState.descriptorRefused++;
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
                    weaponsState.descriptorRefused++;
                    return false;
                }
            }
            else
            {
                if (incomingSecondaryGunId != NoRemoteGun) { weaponsState.descriptorRefused++; return false; }
                for (int i = 42; i < WeaponDescriptorSize; i++)
                    if (data[i] != 0) { weaponsState.descriptorRefused++; return false; }
            }
            ushort incomingGunId = FromWireGunId(BitConverter.ToUInt16(data, 10));
            ushort localSecondaryGunId = secondaryPresent ? FromWireGunId(incomingSecondaryGunId) : NoRemoteGun;
            if ((data[7] == WeaponDescriptorKindGun && incomingGunId == NoRemoteGun)
                || (secondaryPresent && localSecondaryGunId == NoRemoteGun))
            { weaponsState.descriptorRefused++; return false; }
            ushort revision = BitConverter.ToUInt16(data, 8);
            int slot = peer.assignedSlot;
            int floor = BitConverter.ToInt32(data, 32);
            uint binding = BitConverter.ToUInt32(data, 36), tick = BitConverter.ToUInt32(data, 28);
            // Classify repeats before materializing the descriptor. A catalog
            // retry can reuse the retained sample but must not relay it twice.
            RemoteWeaponDescriptor current;
            bool fresh = true;
            if (weaponsState.remoteWeaponDescriptorHeads.TryGetValue(slot, out current)
                && WeaponDescriptorOriginCurrent(peer, current))
            {
                if (binding != current.originBinding || floor != current.floor)
                { weaponsState.descriptorRefused++; return false; }
                if (revision != current.equipmentRevision)
                {
                    if (unchecked((short)(revision - current.equipmentRevision)) <= 0)
                    { weaponsState.descriptorStale++; return false; }
                }
                else
                {
                    if (!SameWeaponIdentity(current.sample, data)) { weaponsState.descriptorRefused++; return false; }
                    if (tick == current.sourceTick)
                    {
                        if (!SameWeaponSample(current.sample, data)) { weaponsState.descriptorRefused++; return false; }
                        RemoteWeaponDescriptor installed;
                        if (weaponsState.remoteGunDescriptors.TryGetValue(slot, out installed) && ReferenceEquals(installed, current))
                        { weaponsState.descriptorStale++; return false; }
                        fresh = false; // A newly available catalog may resolve the identical retained sample.
                    }
                    else if (unchecked((int)(tick - current.sourceTick)) <= 0)
                    { weaponsState.descriptorStale++; return false; }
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
                if (!WeaponDescriptorOriginCurrent(peer, descriptor)) { weaponsState.descriptorRefused++; return false; }
                descriptor.sample = (byte[])data.Clone();
                weaponsState.remoteWeaponDescriptorHeads[slot] = descriptor;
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
                            weaponsState.descriptorHashMismatch++;
                            weaponsState.descriptorRefused++;
                            weaponsState.descriptorLastRefusal = new DescriptorRefusal { label = "gun", gun = incomingGunId,
                                hash = incomingHash, local = localHash, sprite = descriptor.baseSpriteId };
                            return fresh;
                        }
                    }
                }
                else if (ResolveGunVisualByHash(incomingHash, BitConverter.ToUInt16(data, 12)) == null)
                {
                    // Neither the id nor the atlas is available here: nothing could ever be drawn
                    // from it, so it does not become the current record either.
                    weaponsState.descriptorCollectionUnresolved++;
                    weaponsState.descriptorRefused++;
                    weaponsState.descriptorLastRefusal = new DescriptorRefusal { gun = incomingGunId,
                        hash = incomingHash, missing = " unresolved" };
                    return fresh;
                }
            }
            weaponsState.remoteGunDescriptors[slot] = descriptor;
            weaponsState.descriptorAccepted++;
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
            ProjectileWire.WriteUInt16(pkt, 8, weaponsState.localEquipmentRevision);
            if (BroadcastWorldPacket(pkt)) weaponsState.descriptorRequestsSent++;
        }

        // ---- descriptor plumbing on the receiving and relaying ends ------------------------

        // Client side: the host (or a relayed teammate) published a descriptor.  The authoring
        // slot is in the packet, so the record is attributed to the player it describes.
        internal void AcceptWeaponDescriptorPacket(byte[] data)
        {
            if (data == null || data.Length != WeaponDescriptorSize) { weaponsState.descriptorRefused++; return; }
            int slot = data[5];
            // The descriptor describes a player, so it is installed on that player's slot record -
            // the record the gun gate and the ghost drive read (see WeaponOwnerForSlot).  Slot 0 is
            // the host: PeerForSlot(0) answers with the connection record, whose originBinding a
            // client never learns, which is why a null/foreign answer here is a refusal and not a
            // silent fallback.
            Peer peer = WeaponOwnerForSlot(slot);
            if (peer == null) { weaponsState.descriptorRefused++; return; }
            IngestWeaponDescriptor(peer, data);
        }

        internal void HandleWeaponDescriptorRequestFromHost(byte[] data)
        {
            if (data == null || data.Length < 12) { weaponsState.descriptorRefused++; return; }
            if (!IsWorldSessionEnvelopeReady()) return;
            // A request about this process's own gun is answered directly; anything else is the
            // host's business and is ignored here.
            if (data[5] == mySlot && data[6] == ProtocolRevision)
            {
                weaponsState.descriptorRequestsAnswered++;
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
                weaponsState.descriptorRefused++;
                return;
            }
            if (data[5] != connection.assignedSlot)
            {
                // Someone else's slot in the authoring field: refused, not relayed.
                weaponsState.descriptorRefused++;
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
                || !peer.handle.Equals(connection.handle)) { weaponsState.descriptorRefused++; return; }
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
                || !WeaponDescriptorSenderCurrent(connection)) { weaponsState.descriptorRefused++; return; }
            if (!IsWorldSessionEnvelopeReady()) return;
            if (data[5] == mySlot)
            {
                weaponsState.descriptorRequestsAnswered++;
                SendWeaponDescriptor();
                return;
            }
            Peer wanted = PeerForSlot(data[5]);
            if (wanted == null || wanted.handle.IsValid == false) { weaponsState.descriptorRefused++; return; }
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
            return weaponsState.remoteGunDescriptors.TryGetValue(slot, out descriptor)
                && WeaponDescriptorOriginCurrent(WeaponOwnerForSlot(slot), descriptor) ? descriptor : null;
        }
    }
}
