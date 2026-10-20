using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private static byte[] PlayerShotMessage(byte slot, uint id, uint sequence, Vector2 position)
    {
        Gun gun = PickupObjectDatabase.GetById(38) as Gun;
        if (gun == null || gun.DefaultModule == null || gun.DefaultModule.projectiles.Count == 0)
            throw new InvalidOperationException("Native gun 38 has no default projectile module.");
        Projectile source = gun.DefaultModule.projectiles[0];
        tk2dBaseSprite sprite = (tk2dBaseSprite)PickupStaticCall("PlayerShotSprite", source);
        if (source == null || sprite == null || sprite.Collection == null)
            throw new InvalidOperationException("Native gun 38 projectile sprite unavailable: source="
                + (source != null ? source.name : "null") + " sprite=" + sprite);
        // #246（Revision 135）：0x77 头 20→24B（sourceMillis@20），记录 52B 自 24 起。
        // native smoke 只用当前布局语义；未跑 native，不作证据。
        byte[] packet = Packet(0x77, 76);
        packet[5] = slot; packet[6] = 1;
        packet[7] = (byte)typeof(EtgMultiplayerPlugin).GetField("ProtocolRevision", PickupStatic).GetRawConstantValue();
        Put(packet, 8, BitConverter.GetBytes(sequence));
        Put(packet, 20, BitConverter.GetBytes(0u));
        Put(packet, 24, BitConverter.GetBytes(id));
        Put(packet, 28, BitConverter.GetBytes((ushort)38));
        packet[30] = 1; packet[31] = 0;
        packet[32] = 1;
        packet[33] = (byte)(1 | (sprite.IsPerpendicular ? 8 : 0));
        Put(packet, 34, BitConverter.GetBytes((ushort)sprite.spriteId));
        Put(packet, 36, BitConverter.GetBytes(position.x));
        Put(packet, 40, BitConverter.GetBytes(position.y));
        Put(packet, 44, BitConverter.GetBytes(-1f));
        Put(packet, 48, BitConverter.GetBytes(0f));
        Put(packet, 52, BitConverter.GetBytes(0f));
        Put(packet, 56, BitConverter.GetBytes(3f));
        Put(packet, 60, BitConverter.GetBytes(1f));
        Put(packet, 64, BitConverter.GetBytes(1f));
        Put(packet, 68, BitConverter.GetBytes(sprite.HeightOffGround));
        packet[72] = packet[73] = packet[74] = packet[75] = 255;
        return packet;
    }

    private void TestPlayerShotVisualProtocol()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        using (UdpClient transport = NewTestSocket())
        using (UdpClient shooter = NewTestSocket())
        using (UdpClient observer = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Invoke("ClearPlayerShotState");
                IPEndPoint shooterEndpoint = (IPEndPoint)shooter.Client.LocalEndPoint;
                AddLifePeer(shooterEndpoint, 1, Guid.NewGuid(), GameManager.Instance.PrimaryPlayer.transform.position);
                AddLifePeer((IPEndPoint)observer.Client.LocalEndPoint, 2, Guid.NewGuid(), GameManager.Instance.PrimaryPlayer.transform.position);
                byte[] packet = PlayerShotMessage(3, 25u, 1u, GameManager.Instance.PrimaryPlayer.CenterPosition + Vector2.right * 2f);
                Check(IsComplete(packet) && !IsComplete(Packet(0x77, 63)), "teammate projectile snapshots enforce a complete bounded layout");
                Invoke("RelayPlayerShotPacket", packet, shooterEndpoint, false);
                IDictionary shots = PickupMap("teammateShots");
                ulong key = (1ul << 32) | 25u;
                Check(shots.Contains(key) && !shots.Contains((3ul << 32) | 25u)
                    && ContainsWorldType(ReadDatagrams(observer), 0x77) && ReadDatagrams(shooter).Count == 0,
                    "the host assigns shooter ownership from the connection and relays only to other clients");
                int nativeProjectiles = StaticReferenceManager.AllProjectiles.Count;
                float health = GameManager.Instance.PrimaryPlayer.healthHaver.GetCurrentHealth();
                Invoke("TickPlayerShots", 0.1f);
                object shot = shots[key];
                tk2dSprite visual = GateValue<tk2dSprite>(shot, "visual");
                Check(visual != null && visual.renderer.enabled && visual.GetComponent<Projectile>() == null
                    && visual.GetComponent<SpeculativeRigidbody>() == null
                    && StaticReferenceManager.AllProjectiles.Count == nativeProjectiles
                    && GameManager.Instance.PrimaryPlayer.healthHaver.GetCurrentHealth() == health,
                    "teammate sprites render without adding a damaging projectile, hitbox or health mutation");
                Projectile source = ((Gun)PickupObjectDatabase.GetById(38)).DefaultModule.projectiles[0];
                tk2dBaseSprite sourceSprite = (tk2dBaseSprite)PickupStaticCall("PlayerShotSprite", source);
                Check(visual != null && sourceSprite != null
                    && visual.Collection == sourceSprite.Collection && visual.spriteId == sourceSprite.spriteId,
                    "the visual uses the exact native gun projectile sprite asset");
                byte[] malformed = new byte[116];
                Array.Copy(packet, malformed, packet.Length);
                Array.Copy(packet, 12, malformed, 64, 52);
                malformed[5] = 1; malformed[6] = 2;
                Put(malformed, 8, BitConverter.GetBytes(2u));
                Put(malformed, 64, BitConverter.GetBytes(26u));
                Put(malformed, 76, BitConverter.GetBytes(float.NaN));
                Check(!(bool)Invoke("HandlePlayerShots", malformed) && ReferenceEquals(shots[key], shot) && shots.Count == 1,
                    "a malformed second projectile rejects the entire snapshot atomically");
                byte[] newer = (byte[])packet.Clone(); newer[5] = 1;
                Put(newer, 8, BitConverter.GetBytes(3u));
                Put(newer, 44, BitConverter.GetBytes(90f));
                Invoke("HandlePlayerShots", newer);
                packet[5] = 1;
                Invoke("HandlePlayerShots", packet);
                Check(GateValue<float>(GateValue<object>(shots[key], "frame"), "angle") == 90f,
                    "late teammate projectile state cannot rewind a newer direction");
                byte[] ending = Packet(0x78, 12);
                ending[5] = 1; ending[6] = 1; ending[7] = packet[7];
                Put(ending, 8, BitConverter.GetBytes(25u));
                Check(IsComplete(ending) && !IsComplete(Packet(0x78, 11)), "teammate projectile endings enforce their full id list");
                Invoke("HandlePlayerShotEnds", ending);
                Invoke("HandlePlayerShots", newer);
                Check(!shots.Contains(key), "late flight snapshots cannot recreate a destroyed teammate projectile");
                Put(ending, 8, BitConverter.GetBytes(26u));
                Invoke("HandlePlayerShotEnds", ending);
                Invoke("HandlePlayerShots", PlayerShotMessage(1, 26u, 4u, GameManager.Instance.PrimaryPlayer.CenterPosition));
                Check(shots.Count == 0, "an ending received before the first flight packet prevents late resurrection");
                Check(!(bool)Invoke("HandlePlayerShots", PlayerShotMessage(0, 30u, 1u, Vector2.zero)),
                    "a local player never receives a second visual of their own shot");
                Check((bool)PickupStaticCall("IsWorldPayload", (byte)0x77)
                    && (bool)PickupStaticCall("IsWorldPayload", (byte)0x78),
                    "teammate projectile flight and endings are session and floor isolated");
            }
            catch (Exception e) { Check(false, "teammate projectile fixture: " + e); }
            finally
            {
                Invoke("ClearPlayerShotState");
                RestoreLifeFixture(fields, maps);
            }
        }
    }
}
