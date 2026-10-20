using System;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void WeaponDescriptorCases()
        {
            Case("actual sender receiver footer renderer chain", delegate {
                var r = new Rig(false); var sender = NativeWeaponSender(r);
                var footer = new byte[WeaponFooterOffset + WeaponFooterSize]; sender.WriteWeaponFooter(footer);
                if (sender.outbound.Count != 1) return false;
                r.p.AcceptWeaponDescriptorPacket(sender.outbound[0]);
                r.p.IngestWeaponFooter(r.peer, footer); r.Draw();
                return r.Present && r.Sprite.spriteId == 3 && Near(r.Sprite.transform.position.x, 22.5f)
                    && tk2dBaseSprite.CollisionBuilds == 0;
            });
            Case("actual sender stamps floor and incarnation", delegate {
                var r = new Rig(false); var sender = NativeWeaponSender(r); sender.myFloor = 9;
                sender.localOriginBinding = 456;
                var packet = sender.BuildWeaponDescriptor();
                return BitConverter.ToInt32(packet, 32) == 9 && BitConverter.ToUInt32(packet, 36) == 456;
            });
            Case("native content change advances equipment revision without gun switch", delegate {
                var r = new Rig(false); var sender = NativeWeaponSender(r); var a = sender.BuildWeaponDescriptor();
                var gun = GameManager.Instance.PrimaryPlayer.CurrentGun;
                gun.DefaultModule = new ProjectileModule { projectile = new GameObject("changed-shot").AddComponent<Projectile>() };
                Time.unscaledTime++; var b = sender.BuildWeaponDescriptor();
                return BitConverter.ToUInt16(b, 8) == BitConverter.ToUInt16(a, 8) + 1
                    && BitConverter.ToUInt16(b, 16) != BitConverter.ToUInt16(a, 16);
            });
            Case("native character variant advances equipment revision", delegate {
                var r = new Rig(false); var sender = NativeWeaponSender(r); var a = sender.BuildWeaponDescriptor();
                GameManager.Instance.PrimaryPlayer.characterIdentity = 2;
                var b = sender.BuildWeaponDescriptor(); return BitConverter.ToUInt16(b, 8) == BitConverter.ToUInt16(a, 8) + 1;
            });
            Case("native motion and animation preserve equipment identity", delegate {
                var r = new Rig(false); var sender = NativeWeaponSender(r); var a = sender.BuildWeaponDescriptor();
                var gun = GameManager.Instance.PrimaryPlayer.CurrentGun;
                gun.sprite.SetSprite(r.atlas, 2); gun.transform.position = new Vector3(9, 9, 0);
                Time.unscaledTime++; var b = sender.BuildWeaponDescriptor();
                return BitConverter.ToUInt16(b, 8) == BitConverter.ToUInt16(a, 8)
                    && BitConverter.ToUInt16(b, 12) == 2 && !Near(ReadQuantised(a, 18), ReadQuantised(b, 18));
            });
            Case("native equipment identity wraps skipping zero", delegate {
                var r = new Rig(false); var sender = NativeWeaponSender(r); sender.localEquipmentRevision = 65535;
                sender.BuildWeaponDescriptor(); GameManager.Instance.PrimaryPlayer.characterIdentity = 2;
                return BitConverter.ToUInt16(sender.BuildWeaponDescriptor(), 8) == 1;
            });
            Case("same sample resolves later catalog without refreshing source time", delegate {
                var r = new Rig(false); PickupObjectDatabase.Guns.Clear(); Resources.Catalog.Clear();
                var packet = Descriptor(999, r.atlas);
                r.p.IngestWeaponDescriptor(r.peer, packet); Time.unscaledTime += 2;
                Resources.Catalog.Add(r.atlas); r.p.IngestWeaponDescriptor(r.peer, packet);
                var d = r.p.DescriptorFor(1); return d != null && d.receivedAt == 10000;
            });
            Case("descriptor revision incompatibility rejected", delegate {
                var r = new Rig(false); var packet = Descriptor(10, r.atlas);
                packet[6] = ProtocolRevision == 121 ? (byte)122 : (byte)121;
                r.p.AcceptWeaponDescriptorPacket(packet); return r.p.DescriptorFor(1) == null;
            });
            Case("host origin slot zero descriptor works on client", delegate {
                var r = new Rig(false); r.p.IsClient = true; r.p.hosting = false; r.p.HasManualPeer = true;
                r.p.manualPeer = new PeerHandle { id = 7 };
                var host = new Peer { assignedSlot = 0, originBinding = 55 };
                r.p.peers[r.p.manualPeer] = host;
                // #216 已把 descriptor 的 owner 改成 slot 记录（src/EtgMultiplayerWeapons.cs 的
                // WeaponOwnerForSlot 注释）；该 case 的 setup 仍按旧的连接记录摆放，断言不变，
                // 这里补上产品现在实际读取的 slot 记录，使既有断言回到当前产品合同。
                r.p.remotePlayers[0] = host; var packet = Descriptor(10, r.atlas);
                packet[5] = 0; BitConverter.GetBytes(55u).CopyTo(packet, 36);
                r.p.AcceptWeaponDescriptorPacket(packet); return r.p.DescriptorFor(0) != null;
            });
            Case("descriptor slot saturation cannot retain unannounced owners", delegate {
                var r = new Rig(false);
                for (int i = 2; i < 1000; i++) {
                    var packet = Descriptor(10, r.atlas); packet[5] = (byte)i;
                    r.p.IngestWeaponDescriptor(new Peer { assignedSlot = i }, packet);
                }
                return r.p.remoteGunDescriptors.Count == 0;
            });
            Case("descriptor equipment sequence wraps", delegate {
                var r = new Rig(false); r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 65535));
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 1, 2));
                return r.p.DescriptorFor(1).equipmentRevision == 1;
            });
            Case("descriptor old prewrap cannot replace new equipment", delegate {
                var r = new Rig(); r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 65535, 3));
                return r.p.DescriptorFor(1).equipmentRevision == 1 && r.p.DescriptorFor(1).baseSpriteId == 0;
            });
            Case("same revision cannot change equipment identity", delegate {
                var r = new Rig(); Register(11, r.atlas);
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(11, r.atlas));
                return r.p.DescriptorFor(1).gunId == 10;
            });
            Case("same revision content conflict rejected even at later tick", delegate {
                var r = new Rig(); Time.unscaledTime++;
                var packet = Descriptor(10, r.atlas); packet[16] = 17;
                r.p.IngestWeaponDescriptor(r.peer, packet); return r.p.DescriptorFor(1).contentHash == 0;
            });
            Case("duplicate does not refresh arrival or replace descriptor", delegate {
                var r = new Rig(); var prior = r.p.DescriptorFor(1); var packet = Descriptor(10, r.atlas);
                Time.unscaledTime++; r.p.IngestWeaponDescriptor(r.peer, packet);
                return ReferenceEquals(prior, r.p.DescriptorFor(1)) && r.p.descriptorAccepted == 1;
            });
            Case("conflicting duplicate sample cannot change base frame", delegate {
                var r = new Rig(); r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 1, 3));
                return r.p.DescriptorFor(1).baseSpriteId == 0;
            });
            Case("later sample same equipment updates native animation and anchors", delegate {
                var r = new Rig(); Time.unscaledTime++;
                var packet = Descriptor(10, r.atlas, 1, 3); WriteQuantised(packet, 18, 1.25f);
                r.p.IngestWeaponDescriptor(r.peer, packet);
                return r.p.DescriptorFor(1).baseSpriteId == 3 && Near(r.p.DescriptorFor(1).handAnchor.x, 1.25f);
            });
            Case("reordered sample cannot rewind animation", delegate {
                var r = new Rig(false); var older = Descriptor(10, r.atlas, 1, 0);
                Time.unscaledTime++; r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 1, 3));
                r.p.IngestWeaponDescriptor(r.peer, older); return r.p.DescriptorFor(1).baseSpriteId == 3;
            });
            Case("sample tick wraps independently from equipment revision", delegate {
                var r = new Rig(false); var first = Descriptor(10, r.atlas);
                BitConverter.GetBytes(uint.MaxValue).CopyTo(first, 28); r.p.IngestWeaponDescriptor(r.peer, first);
                var next = Descriptor(10, r.atlas, 1, 3); BitConverter.GetBytes(1u).CopyTo(next, 28);
                r.p.IngestWeaponDescriptor(r.peer, next); return r.p.DescriptorFor(1).baseSpriteId == 3;
            });
            Case("zero equipment revision rejected", delegate {
                var r = new Rig(false); r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 0));
                return r.p.DescriptorFor(1) == null;
            });
            for (int i = 0; i < 6; i++)
            {
                int variant = i;
                Case("descriptor namespace and shape rejection " + i, delegate {
                    var r = new Rig(false); var data = Descriptor(10, r.atlas);
                    if (variant == 0) BitConverter.GetBytes(2).CopyTo(data, 32);
                    if (variant == 1) BitConverter.GetBytes(78u).CopyTo(data, 36);
                    if (variant == 2) data[5] = 2;
                    if (variant == 3) data[0] ^= 1;
                    if (variant == 4) data[4] ^= 1;
                    if (variant == 5) r.p.sessionStarted = false;
                    r.p.IngestWeaponDescriptor(r.peer, data); return r.p.DescriptorFor(1) == null;
                });
            }
            Case("owner binding changes revoke drawable descriptor before new packet", delegate {
                var r = new Rig(); r.Draw(); r.peer.originBinding = 78; r.Draw();
                return !r.Present && r.p.DescriptorFor(1) == null;
            });
            Case("floor changes revoke drawable descriptor before new packet", delegate {
                var r = new Rig(); r.Draw(); r.p.hostFloorCounter = 2; r.Draw(); return !r.Present;
            });
            Case("session epoch changes revoke drawable descriptor", delegate {
                var r = new Rig(); r.Draw(); r.p.sessionEpoch++; r.Draw(); return !r.Present;
            });
            Case("replacement peer cannot reuse previous identity", delegate {
                var r = new Rig(); r.Draw(); var next = new Peer();
                r.p.remotePlayers[1] = next; r.p.IngestWeaponFooter(next, Footer(10, 2));
                r.p.UpdateRemoteGunVisual(next, r.ghost); return !r.Present;
            });
            Case("new binding accepts fresh sequence and refuses old binding", delegate {
                var r = new Rig(false); r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 20));
                r.peer.originBinding = 78; var next = Descriptor(10, r.atlas, 1, 3);
                BitConverter.GetBytes(78u).CopyTo(next, 36); r.p.IngestWeaponDescriptor(r.peer, next);
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas, 21, 0));
                var d = r.p.DescriptorFor(1); return d != null && d.equipmentRevision == 1 && d.baseSpriteId == 3;
            });
            Case("cleared floor descriptor cannot resurrect without new namespace", delegate {
                var r = new Rig(); r.p.DisposeAllRemoteGunVisuals("floor"); r.p.hostFloorCounter = 2;
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas)); r.Draw(); return !r.Present;
            });
            Case("host relays valid descriptor despite missing local atlas", delegate {
                var r = new Rig(false); r.p.peers[r.peer.handle] = r.peer;
                var other = new Peer { assignedSlot = 2, handle = new PeerHandle { id = 2 } };
                r.p.peers[other.handle] = other;
                var data = Descriptor(999, r.atlas); data[14] ^= 17;
                r.p.HandleClientWeaponDescriptor(data, r.peer); return r.p.relays.Count == 1;
            });
            Case("host refuses stale origin without relay", delegate {
                var r = new Rig(false); r.p.peers[r.peer.handle] = r.peer;
                var other = new Peer { assignedSlot = 2, handle = new PeerHandle { id = 2 } };
                r.p.peers[other.handle] = other;
                var data = Descriptor(10, r.atlas); BitConverter.GetBytes(76u).CopyTo(data, 36);
                r.p.HandleClientWeaponDescriptor(data, r.peer);
                return r.p.relays.Count == 0 && r.p.DescriptorFor(1) == null;
            });
            Case("host refuses old connection object after replacement", delegate {
                var r = new Rig(false); var replacement = new Peer();
                r.p.remotePlayers[1] = replacement; r.p.peers[replacement.handle] = replacement;
                r.p.peers[new PeerHandle { id = 2 }] = new Peer { assignedSlot = 2 };
                r.p.HandleClientWeaponDescriptor(Descriptor(10, r.atlas), r.peer);
                return r.p.relays.Count == 0 && r.p.DescriptorFor(1) == null;
            });
            Case("unknown asset still has immutable relay identity", delegate {
                var r = new Rig(false); r.p.peers[r.peer.handle] = r.peer;
                var other = new Peer { assignedSlot = 2, handle = new PeerHandle { id = 2 } };
                r.p.peers[other.handle] = other;
                var data = Descriptor(999, r.atlas); data[14] ^= 17;
                r.p.HandleClientWeaponDescriptor(data, r.peer);
                data[16] = 9; r.p.HandleClientWeaponDescriptor(data, r.peer);
                return r.p.relays.Count == 1;
            });
            // Negative control for the proven-form helper: a known gun id whose descriptor names an
            // atlas no native transform edge of that gun proves is still refused, exactly as before.
            Case("known gun with unproven atlas still refused", delegate {
                var r = new Rig(false); var other = Atlas("other-atlas");
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, other));
                return r.p.DescriptorFor(1) == null && r.p.descriptorHashMismatch == 1
                    && r.p.descriptorRefused == 1 && r.p.descriptorAccepted == 0;
            });
        }

        private static EtgMultiplayerPlugin NativeWeaponSender(Rig rig)
        {
            var player = new GameObject("native-player").AddComponent<PlayerController>();
            var gun = PickupObjectDatabase.Guns[10];
            player.CurrentGun = gun; player.sprite = player.gameObject.AddComponent<tk2dSprite>();
            player.transform.position = new Vector3(5, 6, 0); player.CenterPosition = player.transform.position;
            player.unadjustedAimPoint = new Vector2(20, 6); gun.CurrentOwner = player;
            gun.transform.parent = player.transform; gun.transform.position = new Vector3(7.5f, 6, 0);
            gun.sprite.SetSprite(rig.atlas, 3);
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            return new EtgMultiplayerPlugin { IsClient = true, hosting = false, mySlot = 1, localOriginBinding = 77 };
        }
    }
}
