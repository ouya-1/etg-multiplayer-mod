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
    using Plugin = EtgMultiplayerPlugin;
    using Port = EtgMultiplayerPlugin.WeaponDescriptorPort;
    using Peer = EtgMultiplayerPlugin.Peer;
    using RemoteWeaponDescriptor = EtgMultiplayerPlugin.RemoteWeaponDescriptor;
    using GunVisualResource = EtgMultiplayerPlugin.GunVisualResource;

    internal static class WeaponDescriptorFlow
    {
        // #225: the same reading for either hand.  Comparing a second gun against player.CurrentGun
        // would report it as thrown out on every sample, so the hand the caller is sampling decides
        // which slot names "in hand now".
        internal static byte GunPhase(Gun gun, PlayerController player, bool secondary)
        {
            try
            {
                // Same reading as the state bits: the phase describes the *hand*, so a gun that
                // is back under the player's attach point is not "thrown out" even while its
                // CurrentOwner is still null and its IsInWorld flag is still set from the throw.
                if (!Port.InHand(gun, player)
                    || (secondary ? player.CurrentSecondaryGun != gun : player.CurrentGun != gun))
                    return Port.PhaseThrownOut;
                if (gun.CurrentOwner == null && gun.IsPreppedForThrow) return Port.PhaseThrownOut;
                if (gun.IsPreppedForThrow) return Port.PhaseThrowPrep;
                if (gun.IsCharging) return Port.PhaseCharge;
                if (gun.IsReloading || (gun.IsHeroSword && gun.spriteAnimator != null
                    && !string.IsNullOrEmpty(gun.reloadAnimation)
                    && gun.spriteAnimator.IsPlaying(gun.reloadAnimation))) return Port.PhaseReload;
                if (Port.FireActive(gun)) return Port.PhaseFire;
                if (gun.DidTransformGunThisFrame) return Port.PhaseTransform;
            }
            catch (Exception) { }
            return Port.PhaseIdle;
        }

        // Operation semantics, exactly as far as they can be read natively: a new operation id
        // means "a new fire/reload/charge/throw started at this sample", and the stop flag means
        // "the previous operation phase ended here, with or without a completion packet".  The
        // receiver therefore never depends on a single End event surviving.
        internal static byte UpdateOperation(byte phase, Gun gun, ref ushort operationId,
            ref byte lastPhase, ref float phaseStartedAt)
        {
            byte flags = 0;
            bool starting = phase != Port.PhaseIdle
                && (phase != lastPhase || (phase == Port.PhaseFire && !gun.IsFiring));
            if (starting && phase != lastPhase)
            {
                operationId++;
                if (operationId == 0) operationId = 1;
                flags |= 1;
                phaseStartedAt = Time.unscaledTime;
            }
            if (lastPhase != Port.PhaseIdle && phase != lastPhase)
                flags |= 2;                       // the previous operation phase ended here
            if (phase == Port.PhaseTransform && lastPhase == Port.PhaseTransform)
                phase = Port.PhaseIdle;                // the transform latch is consumed once
            lastPhase = phase;
            return flags;
        }

        // The writer's phase with the Hero Sword swing witness folded in: Port.PhaseSlash while the
        // sword's own shoot clip is playing (or within the latch), otherwise the given phase.
        internal static byte SlashPhase(Port host, EtgMultiplayerWeaponsState weaponsState, byte phase, Gun gun)
        {
            try
            {
                if (weaponsState.localSwordGun != gun)
                {
                    weaponsState.localSwordGun = gun;
                    weaponsState.localSwordAnimWasPlaying = false;
                    weaponsState.localSlashLatchUntil = 0f;
                }
                if (gun == null || !gun.IsHeroSword || phase == Port.PhaseReload
                    || phase == Port.PhaseThrowPrep || phase == Port.PhaseThrownOut)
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
                        host.Log("hero sword slash witness unavailable: gun=" + gun.PickupObjectId
                            + " anim=" + (anim != null) + " clip=" + (clip == null ? "null" : clip));
                    }
                    weaponsState.localSwordAnimWasPlaying = false;
                    weaponsState.localSlashLatchUntil = 0f;
                    return phase;
                }
                bool playing = anim.IsPlaying(clip);
                float now = Time.unscaledTime;
                if (playing && !weaponsState.localSwordAnimWasPlaying) weaponsState.localSlashLatchUntil = now + Port.SlashLatchSeconds;
                weaponsState.localSwordAnimWasPlaying = playing;
                if (playing || now < weaponsState.localSlashLatchUntil) return Port.PhaseSlash;
            }
            catch (Exception) { }
            return phase;
        }

        internal static void WriteQuantised(byte[] pkt, int offset, float value)
        {
            int quantised = Mathf.Clamp(Mathf.RoundToInt(value * Port.HandOffsetScale), -32768, 32767);
            ProjectileWire.WriteUInt16(pkt, offset, unchecked((ushort)quantised));
        }

        internal static float ReadQuantised(byte[] data, int offset)
        {
            return (float)BitConverter.ToInt16(data, offset) / Port.HandOffsetScale;
        }

        // #225: the state bits are per hand for the same reason as GunPhase; bit 16 still describes
        // the body's primary hand only, so a secondary sample never invents a "holstered" reading.
        internal static byte GunStateFlags(Gun gun, PlayerController player, bool secondary)
        {
            byte flags = 0;
            try
            {
                // DriveShadowGun also reads bit 0 as a hold independently of the phase.
                if (Port.FireActive(gun)) flags |= 1;
                if (gun.IsReloading) flags |= 2;
                if (gun.IsCharging) flags |= 4;
                if (player.IsDodgeRolling) flags |= 8;
                if (!secondary && player.CurrentGun == null) flags |= 16;   // holstered / no gun in hand
                // 32 = this gun is not attached to the player's hand right now.  It is read from
                // the parent the game itself moves (see Port.InHand): CurrentGun keeps naming a
                // thrown gun and Gun.IsInWorld stays true after the gun has come back, so neither
                // of those says whether it is in hand.
                if (!Port.InHand(gun, player)
                    || (secondary ? player.CurrentSecondaryGun != gun : player.CurrentGun != gun))
                    flags |= 32;
                EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
                if (gun != null && gun.IsTrickGun && plugin != null && plugin.IsLocalTrickGunAlternate(gun))
                    flags |= 64;
            }
            catch (Exception) { }
            return flags;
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

        // Two value samples, filled synchronously from the native primary/secondary hands.
        internal struct EquipmentHand
        {
            internal ushort gunId, baseSprite, collectionHash, contentHash;
            internal byte clipCount;
            internal Vector2 hand, muzzle;
        }

        // The anchors the plan asks for: where the game holds this gun and where it shoots from,
        // measured live at this sample because both are per gun *and* per character.
        internal static void BuildWeaponDescriptor(Port host, EtgMultiplayerWeaponsState weaponsState, byte[] pkt)
        {
            Array.Clear(pkt, 0, pkt.Length);
            ProjectileWire.WriteUInt32(pkt, 0, Port.Magic);
            pkt[4] = Port.MsgWeaponDescriptor;
            pkt[5] = host.Slot;
            pkt[6] = Port.ProtocolRevision;
            EquipmentHand primary, secondary;
            byte variant;
            host.ReadEquipment(out primary, out secondary, out variant);
            pkt[7] = primary.gunId == Plugin.NoRemoteGun
                ? Plugin.WeaponDescriptorKindEmpty : Plugin.WeaponDescriptorKindGun;
            ProjectileWire.WriteUInt16(pkt, 8, weaponsState.localEquipmentRevision);
            ProjectileWire.WriteUInt16(pkt, 10, primary.gunId);
            ProjectileWire.WriteUInt16(pkt, 12, primary.baseSprite);
            ProjectileWire.WriteUInt16(pkt, 14, primary.collectionHash);
            ProjectileWire.WriteUInt16(pkt, 16, primary.contentHash);
            WriteQuantised(pkt, 18, primary.hand.x);
            WriteQuantised(pkt, 20, primary.hand.y);
            WriteQuantised(pkt, 22, primary.muzzle.x);
            WriteQuantised(pkt, 24, primary.muzzle.y);
            pkt[26] = primary.clipCount;
            pkt[27] = variant;
            ProjectileWire.WriteUInt32(pkt, 28, (uint)(Time.unscaledTime * 1000f));
            ProjectileWire.WriteUInt32(pkt, 32, (uint)host.CurrentFloor());
            // protocol 18: the binding this process's datagrams actually carry.  The
            // `localOriginBinding` *field* is written only by the client's slot assignment
            // (src/EtgMultiplayerSession.cs:186), so on a host it is 0 for the whole run
            // (src/EtgMultiplayerIdentity.cs:42) - every host descriptor then named originBinding 0
            // and the client refused it at WeaponDescriptorOriginCurrent (`descriptor.originBinding != 0`).
            // The envelope these descriptors ride already uses LocalOriginBinding()
            // (src/EtgMultiplayerWorld.cs:468, :478), and on a client that method returns the very same
            // field, so naming it here changes nothing on the client and fixes the host.
            ProjectileWire.WriteUInt32(pkt, 36, host.LocalBinding());
            // #225: append-only secondary identity block.  An absent pair is the sentinel gun id plus
            // an all-zero tail, so a receiver that reused a record's bytes cannot see a stale pair.
            ProjectileWire.WriteUInt16(pkt, 40, secondary.gunId);
            ProjectileWire.WriteUInt16(pkt, 42, secondary.baseSprite);
            ProjectileWire.WriteUInt16(pkt, 44, secondary.collectionHash);
            ProjectileWire.WriteUInt16(pkt, 46, secondary.contentHash);
            WriteQuantised(pkt, 48, secondary.hand.x);
            WriteQuantised(pkt, 50, secondary.hand.y);
            WriteQuantised(pkt, 52, secondary.muzzle.x);
            WriteQuantised(pkt, 54, secondary.muzzle.y);
            pkt[56] = secondary.clipCount;
            pkt[57] = secondary.gunId != Plugin.NoRemoteGun ? (byte)1 : (byte)0;
        }

        internal static bool SameWeaponIdentity(byte[] a, byte[] b)
        {
            return a[7] == b[7] && a[10] == b[10] && a[11] == b[11]
                && a[14] == b[14] && a[15] == b[15] && a[16] == b[16] && a[17] == b[17]
                && a[26] == b[26] && a[27] == b[27]
                && a[40] == b[40] && a[41] == b[41]
                && a[44] == b[44] && a[45] == b[45] && a[46] == b[46] && a[47] == b[47]
                && a[56] == b[56] && a[57] == b[57];
        }

        internal static bool SameWeaponSample(byte[] a, byte[] b)
        {
            for (int i = 0; i < Plugin.WeaponDescriptorSize; i++) if (a[i] != b[i]) return false;
            return true;
        }

        internal static bool IngestWeaponDescriptor(Port host, EtgMultiplayerWeaponsState weaponsState, Peer peer, byte[] data)
        {
            if (peer == null || data == null || data.Length != Plugin.WeaponDescriptorSize
                || BitConverter.ToInt32(data, 0) != Port.Magic || data[4] != Port.MsgWeaponDescriptor
                || data[5] != peer.assignedSlot || data[6] != Port.ProtocolRevision
                || (data[7] != Plugin.WeaponDescriptorKindGun && data[7] != Plugin.WeaponDescriptorKindEmpty)
                || BitConverter.ToUInt16(data, 8) == 0
                || (data[7] == Plugin.WeaponDescriptorKindEmpty) != (BitConverter.ToUInt16(data, 10) == Plugin.NoRemoteGun)
                || data[57] > 1)
            {
                weaponsState.RefuseDescriptor();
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
                if (data[7] != Plugin.WeaponDescriptorKindGun || incomingSecondaryGunId == Plugin.NoRemoteGun)
                {
                    weaponsState.RefuseDescriptor();
                    return false;
                }
            }
            else
            {
                if (incomingSecondaryGunId != Plugin.NoRemoteGun) { weaponsState.RefuseDescriptor(); return false; }
                for (int i = 42; i < Plugin.WeaponDescriptorSize; i++)
                    if (data[i] != 0) { weaponsState.RefuseDescriptor(); return false; }
            }
            ushort incomingGunId = host.FromWireGunId(BitConverter.ToUInt16(data, 10));
            ushort localSecondaryGunId = secondaryPresent ? host.FromWireGunId(incomingSecondaryGunId) : Plugin.NoRemoteGun;
            if ((data[7] == Plugin.WeaponDescriptorKindGun && incomingGunId == Plugin.NoRemoteGun)
                || (secondaryPresent && localSecondaryGunId == Plugin.NoRemoteGun))
            { weaponsState.RefuseDescriptor(); return false; }
            ushort revision = BitConverter.ToUInt16(data, 8);
            int slot = peer.assignedSlot;
            int floor = BitConverter.ToInt32(data, 32);
            uint binding = BitConverter.ToUInt32(data, 36), tick = BitConverter.ToUInt32(data, 28);
            // Classify repeats before materializing the descriptor. A catalog
            // retry can reuse the retained sample but must not relay it twice.
            RemoteWeaponDescriptor current;
            bool fresh = true;
            if (weaponsState.remoteWeaponDescriptorHeads.TryGetValue(slot, out current)
                && host.OriginCurrent(peer, current))
            {
                if (binding != current.originBinding || floor != current.floor)
                { weaponsState.RefuseDescriptor(); return false; }
                if (revision != current.equipmentRevision)
                {
                    if (unchecked((short)(revision - current.equipmentRevision)) <= 0)
                    { weaponsState.descriptorStale++; return false; }
                }
                else
                {
                    if (!SameWeaponIdentity(current.sample, data)) { weaponsState.RefuseDescriptor(); return false; }
                    if (tick == current.sourceTick)
                    {
                        if (!SameWeaponSample(current.sample, data)) { weaponsState.RefuseDescriptor(); return false; }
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
                owner = peer, wireSession = host.WireSession, epoch = host.Epoch,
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
                secondaryFlags = localSecondaryGunId != Plugin.NoRemoteGun ? data[57] : (byte)0
            } : current;
            if (fresh)
            {
                if (!host.OriginCurrent(peer, descriptor)) { weaponsState.RefuseDescriptor(); return false; }
                descriptor.sample = (byte[])data.Clone();
                weaponsState.remoteWeaponDescriptorHeads[slot] = descriptor;
            }
            // The record is only installed when this process can actually resolve what it names.
            // Installing first and refusing later at draw time means one unresolvable record stays
            // "current": the receiver stops drawing, re-counts the same mismatch every frame, and
            // the last good record is gone.  So an atlas this process does not have is refused here
            // (counted, with the two numbers and the gun), and the previous record stays in place.
            ushort incomingHash = descriptor.collectionHash;
            if (descriptor.kind == Plugin.WeaponDescriptorKindGun)
            {
                GunVisualResource known = host.ResolveGun(incomingGunId);
                if (known != null && known.collection != null)
                {
                    ushort localHash = CollectionHash(known.collection);
                    if (localHash != incomingHash)
                    {
                        // A gun whose id is the base form can legitimately be drawn from another
                        // atlas after a native transform.  Accept only an atlas this same gun's own
                        // processor edges prove; otherwise the original refusal stands unchanged.
                        GunVisualResource form = host.ResolveForm(incomingGunId, incomingHash,
                            BitConverter.ToUInt16(data, 12));
                        if (form == null)
                        {
                            weaponsState.RefuseReceivedHash(incomingGunId, incomingHash, localHash, descriptor.baseSpriteId);
                            return fresh;
                        }
                    }
                }
                else if (host.ResolveAtlas(incomingHash, BitConverter.ToUInt16(data, 12)) == null)
                {
                    // Neither the id nor the atlas is available here: nothing could ever be drawn
                    // from it, so it does not become the current record either.
                    weaponsState.RefuseReceivedCollection(incomingGunId, incomingHash);
                    return fresh;
                }
            }
            weaponsState.remoteGunDescriptors[slot] = descriptor;
            weaponsState.descriptorAccepted++;
            // The equipment change that gated the gun is answered as soon as the record lands.
            peer.remoteGunGated = false;
            return fresh;
        }

        internal static void RequestWeaponDescriptor(Port host, EtgMultiplayerWeaponsState weaponsState, Peer peer)
        {
            if (!host.Ready()) return;
            if (peer == null || Time.unscaledTime - peer.lastDescriptorRequestAt < 1f) return;
            peer.lastDescriptorRequestAt = Time.unscaledTime;
            byte[] pkt = new byte[12];
            ProjectileWire.WriteUInt32(pkt, 0, Port.Magic);
            pkt[4] = Port.MsgWeaponDescriptorRequest;
            pkt[5] = (byte)peer.assignedSlot;
            pkt[6] = Port.ProtocolRevision;
            pkt[7] = 1;                                     // reason: a gun is present without a descriptor
            ProjectileWire.WriteUInt16(pkt, 8, weaponsState.localEquipmentRevision);
            if (host.Broadcast(pkt)) weaponsState.descriptorRequestsSent++;
        }

        // ---- descriptor plumbing on the receiving and relaying ends ------------------------

        // Client side: the host (or a relayed teammate) published a descriptor.  The authoring
        // slot is in the packet, so the record is attributed to the player it describes.
        internal static void AcceptWeaponDescriptorPacket(Port host, EtgMultiplayerWeaponsState weaponsState, byte[] data)
        {
            if (data == null || data.Length != Plugin.WeaponDescriptorSize) { weaponsState.RefuseDescriptor(); return; }
            int slot = data[5];
            // The descriptor describes a player, so it is installed on that player's slot record -
            // the record the gun gate and the ghost drive read (see WeaponOwnerForSlot).  Slot 0 is
            // the host: PeerForSlot(0) answers with the connection record, whose originBinding a
            // client never learns, which is why a null/foreign answer here is a refusal and not a
            // silent fallback.
            Peer peer = host.OwnerForSlot(slot);
            if (peer == null) { weaponsState.RefuseDescriptor(); return; }
            IngestWeaponDescriptor(host, weaponsState, peer, data);
        }

        internal static void HandleWeaponDescriptorRequestFromHost(Port host, EtgMultiplayerWeaponsState weaponsState, byte[] data)
        {
            if (data == null || data.Length < 12) { weaponsState.RefuseDescriptor(); return; }
            if (!host.Ready()) return;
            // A request about this process's own gun is answered directly; anything else is the
            // host's business and is ignored here.
            if (data[5] == host.Slot && data[6] == Port.ProtocolRevision)
            {
                weaponsState.descriptorRequestsAnswered++;
                host.Publish();
            }
        }

        // Host side: a client's descriptor.  It must describe the sender's own slot (a client
        // cannot publish someone else's equipment), is ingested for the host's view of that peer,
        // and is then relayed to the other clients.
        internal static void HandleClientWeaponDescriptor(Port host, EtgMultiplayerWeaponsState weaponsState, byte[] data, Peer connection)
        {
            if (data == null || data.Length != Plugin.WeaponDescriptorSize || data[6] != Port.ProtocolRevision
                || !host.SenderCurrent(connection))
            {
                weaponsState.RefuseDescriptor();
                return;
            }
            if (data[5] != connection.assignedSlot)
            {
                // Someone else's slot in the authoring field: refused, not relayed.
                weaponsState.RefuseDescriptor();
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
            Peer peer = host.OwnerForSlot(data[5]);
            if (peer == null || peer.originBinding != connection.originBinding
                || !peer.handle.Equals(connection.handle)) { weaponsState.RefuseDescriptor(); return; }
            // Resource availability is local to each renderer. Relay only a fresh,
            // authenticated sample even when this host cannot draw its atlas.
            if (!IngestWeaponDescriptor(host, weaponsState, peer, data)) return;
            host.RelayDescriptor(data, connection);
        }

        internal static void HandleClientWeaponDescriptorRequest(Port host, EtgMultiplayerWeaponsState weaponsState, byte[] data, Peer connection)
        {
            if (data == null || data.Length < 12 || data[6] != Port.ProtocolRevision
                || !host.SenderCurrent(connection)) { weaponsState.RefuseDescriptor(); return; }
            if (!host.Ready()) return;
            if (data[5] == host.Slot)
            {
                weaponsState.descriptorRequestsAnswered++;
                host.Publish();
                return;
            }
            Peer wanted = host.PeerForSlot(data[5]);
            if (wanted == null || wanted.handle.IsValid == false) { weaponsState.RefuseDescriptor(); return; }
            byte[] relay = (byte[])data.Clone();
            host.Send(relay, wanted.handle);
        }
    }
}
