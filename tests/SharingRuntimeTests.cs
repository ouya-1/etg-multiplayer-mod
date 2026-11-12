using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private static bool ContainsWorldType(List<byte[]> packets, byte type)
    {
        foreach (byte[] packet in packets)
            if (packet.Length > 16 && packet[4] == 0x0F && packet[16] == type) return true;
        return false;
    }

    private void TestPrivatePickupSharing()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 original = player.transform.position;
        using (UdpClient transport = NewTestSocket())
        using (UdpClient ownerSocket = NewTestSocket())
        using (UdpClient otherSocket = NewTestSocket())
        using (UdpClient fourthSocket = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Invoke("ResetPickupSession");
                Vector2? clear = FindBigClearCell();
                Check(clear.HasValue, "private sharing uses a native clear floor patch");
                if (!clear.HasValue) return;
                player.WarpToPoint(clear.Value, false, true);
                Vector2 point = clear.Value + Vector2.right * 1.5f;
                IPEndPoint ownerEndpoint = (IPEndPoint)ownerSocket.Client.LocalEndPoint;
                IPEndPoint otherEndpoint = (IPEndPoint)otherSocket.Client.LocalEndPoint;
                Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
                object peer = AddLifePeer(ownerEndpoint, 1, owner, point);
                AddLifePeer(otherEndpoint, 2, other, point);
                AddLifePeer((IPEndPoint)fourthSocket.Client.LocalEndPoint, 3, Guid.NewGuid(), point);
                object state = MakePickupState(38);
                object entry = Invoke("CreateOwnedSharedPickup", 9100, state, point, owner);
                Check(entry != null, "a personal gun has one host authority record");
                if (entry == null) return;
                Gun gun = GateValue<PickupObject>(entry, "pickup") as Gun;
                Invoke("PublishPickupDefinition", entry);
                Check(ContainsWorldType(ReadDatagrams(ownerSocket), 0x51)
                    && !ContainsWorldType(ReadDatagrams(otherSocket), 0x51)
                    && !ContainsWorldType(ReadDatagrams(fourthSocket), 0x51),
                    "private definitions travel only to their actual owner over UDP");
                Check(gun != null && !gun.gameObject.activeInHierarchy,
                    "even the host cannot see or interact with a remote owner's private gun");
                byte[] share = (byte[])PickupStaticCall("BuildPickupControl", (byte)0x58, 9100);
                Check(IsComplete(share) && !IsComplete(Packet(0x58, 23))
                    && IsComplete(Packet(0x59, 24)) && !IsComplete(Packet(0x59, 23)),
                    "sharing request and result packets reject truncation");
                Invoke("HandlePickupShare", share, otherEndpoint);
                Check(GateValue<Guid>(entry, "owner") == owner, "a different endpoint cannot publish another participant's item");
                SetField(peer, "netPos", (Vector3)(point + Vector2.right * 10f));
                Invoke("HandlePickupShare", share, ownerEndpoint);
                Check(GateValue<Guid>(entry, "owner") == owner, "a far-away owner cannot publish a private item");
                SetField(peer, "netPos", (Vector3)point);
                SetField(peer, "lastPacketTime", Time.unscaledTime - 2f);
                Invoke("HandlePickupShare", share, ownerEndpoint);
                Check(GateValue<Guid>(entry, "owner") == owner, "stale owner coordinates cannot publish a private item");
                SetField(peer, "lastPacketTime", Time.unscaledTime);
                Invoke("ObserveCoopVitals", 1, 1, true, point, 10f);
                Invoke("HandlePickupShare", share, ownerEndpoint);
                Check(GateValue<Guid>(entry, "owner") == owner, "a downed owner cannot publish private equipment");
                PickupMap("coopLives").Clear();
                long commits = (long)typeof(EtgMultiplayerPlugin).GetField("pickupSharesCommitted", Hidden).GetValue(mod);
                ReadDatagrams(ownerSocket); ReadDatagrams(otherSocket);
                Invoke("HandlePickupShare", share, ownerEndpoint);
                Check(GateValue<Guid>(entry, "owner") == Guid.Empty && gun.gameObject.activeInHierarchy
                    && ReferenceEquals(PickupMap("netPickupsById")[9100], entry),
                    "a nearby owner publishes the original record and native ground object");
                Check(ContainsWorldType(ReadDatagrams(otherSocket), 0x51), "publication makes the same gun available to other participants");
                Invoke("HandlePickupShare", share, ownerEndpoint);
                Check(PickupMap("netPickupsById").Count == 1
                    && (long)typeof(EtgMultiplayerPlugin).GetField("pickupSharesCommitted", Hidden).GetValue(mod) == commits + 1
                    && gun.ammo == 17 && GateValue<int>(state, "clip") == 2,
                    "duplicate sharing preserves one item, its ammunition and its magazine state");
                byte[] publicSpawn = (byte[])PickupStaticCall("BuildPickupMessage", (byte)0x51, 9101, state, point, Guid.Empty, (byte)0);
                Guid localId = (Guid)typeof(EtgMultiplayerPlugin).GetField("participantId", Hidden).GetValue(mod);
                byte[] privateSpawn = (byte[])PickupStaticCall("BuildPickupMessage", (byte)0x51, 9101, state, point, localId, (byte)0);
                Invoke("HandlePickupSpawn", publicSpawn);
                Invoke("HandlePickupSpawn", privateSpawn);
                byte[] queued = (byte[])PickupMap("pendingPickupSpawns")[9101];
                Check(queued != null && new Guid(CopyBytes(queued, 24, 16)) == Guid.Empty,
                    "a late private spawn cannot rewind publication before native creation");
                byte[] claim = (byte[])PickupStaticCall("BuildPickupControl", (byte)0x52, 9100);
                Invoke("HandlePickupClaim", claim, otherEndpoint);
                Invoke("HandlePickupClaim", claim, ownerEndpoint);
                object outcome = PickupMap("pickupOutcomes")[9100];
                Check(outcome != null && GateValue<Guid>(outcome, "winner") == other
                    && !PickupMap("netPickupsById").Contains(9100),
                    "published equipment still has exactly one authoritative claimant");

                PickupObject key = null;
                foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
                    if (candidate is KeyBulletPickup && !((KeyBulletPickup)candidate).IsRatKey)
                    { key = candidate; break; }
                Check(key != null, "ordinary personal rewards use an actual native consumable template");
                if (key == null) return;
                PickupObject originalKey = UnityEngine.Object.Instantiate(key.gameObject, point, Quaternion.identity).GetComponent<PickupObject>();
                object keyState = PickupStaticCall("CapturePickupState", originalKey);
                Invoke("RegisterPersonalWorldLoot", originalKey, keyState, false);
                HashSet<Guid> owners = new HashSet<Guid>();
                bool privateOnly = true;
                foreach (object item in PickupMap("netPickupsById").Values)
                {
                    owners.Add(GateValue<Guid>(item, "owner"));
                    PickupObject native = GateValue<PickupObject>(item, "pickup");
                    privateOnly &= native != null && native.PickupObjectId == key.PickupObjectId
                        && native.gameObject.activeInHierarchy == (GateValue<Guid>(item, "owner") == localId);
                }
                Check(PickupMap("netPickupsById").Count == 4 && owners.Count == 4
                    && !owners.Contains(Guid.Empty) && privateOnly,
                    "an ordinary reward gives all four stable identities separately owned native copies");
                Check((bool)PickupStaticCall("IsWorldPayload", (byte)0x58)
                    && (bool)PickupStaticCall("IsWorldPayload", (byte)0x59),
                    "sharing requests and results remain session and floor isolated");
            }
            finally
            {
                foreach (object item in new ArrayList(PickupMap("netPickupsById").Values))
                    Invoke("DestroyGroundPickup", GateValue<PickupObject>(item, "pickup"));
                Invoke("ResetPickupSession");
                player.WarpToPoint(original, false, true);
                RestoreLifeFixture(fields, maps);
            }
        }
    }

    private static byte[] CopyBytes(byte[] packet, int offset, int length)
    {
        byte[] result = new byte[length];
        Array.Copy(packet, offset, result, 0, length);
        return result;
    }
}
