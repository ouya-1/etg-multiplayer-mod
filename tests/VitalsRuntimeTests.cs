using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestVitalsProtocol()
    {
        Dictionary<FieldInfo, object> saved = SaveCombatContext();
        IDictionary connections = (IDictionary)GetModField("peers");
        Hashtable oldConnections = new Hashtable(connections);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient sender = NewTestSocket())
        {
            try
            {
                SetField(mod, "udp", transport);
                SetField(mod, "hosting", true);
                SetField(mod, "manualPeer", null);
                SetField(mod, "sessionStarted", true);
                SetField(mod, "sessionEpoch", (uint)555);
                SetField(mod, "hostFloorCounter", 1);
                SetField(mod, "myFloor", 1);
                SetField(mod, "mySlot", (byte)0);
                Invoke("ResetCombatSession");
                connections.Clear();
                AddAssignedConnection(connections, (IPEndPoint)sender.Client.LocalEndPoint, 1);
                byte[] initial = VitalsReport(1, 3f, 1f, 0d);
                SendThroughModSocket(sender, WorldEnvelope(initial, 555, 1));
                IDictionary vitals = (IDictionary)GetModField("playerVitals");
                Check(vitals.Contains(1) && !vitals.Contains(3), "vitals use the connection slot, never the claimed slot");
                byte[] damage = VitalsReport(2, 2.5f, 0f, 1d);
                SendThroughModSocket(sender, WorldEnvelope(damage, 555, 1));
                Check(VitalStat(1, "damageTaken") == 1d, "native cumulative health and shield damage is accepted once");
                SendThroughModSocket(sender, WorldEnvelope(damage, 555, 1));
                SendThroughModSocket(sender, WorldEnvelope(initial, 555, 1));
                Check(VitalStat(1, "damageTaken") == 1d && VitalHealth(1) == 2.5f,
                    "duplicate and older vitals neither inflate statistics nor restore lost health");
                byte[] newer = VitalsReport(3, 2f, 0f, 1.5d);
                SendThroughModSocket(sender, WorldEnvelope(newer, 555, 2));
                SendThroughModSocket(sender, WorldEnvelope(newer, 554, 1));
                Check(VitalHealth(1) == 2.5f, "wrong-floor and old-session vitals are rejected");
                byte[] malformed = (byte[])newer.Clone();
                Put(malformed, 16, BitConverter.GetBytes(float.NaN));
                SendThroughModSocket(sender, WorldEnvelope(malformed, 555, 1));
                Check(VitalHealth(1) == 2.5f, "non-finite vitals cannot poison accepted state");
                SendThroughModSocket(sender, WorldEnvelope(VitalsReport(3, 3f, 2f, 0d), 555, 1));
                Check(VitalHealth(1) == 2.5f, "cumulative damage cannot roll backwards on a newer report");
                SendThroughModSocket(sender, WorldEnvelope(VitalsReport(4, 3f, 2f, 1d), 555, 1));
                Check(VitalHealth(1) == 3f && VitalStat(1, "damageTaken") == 1d,
                    "healing and armor pickups update vitals without becoming damage");
                byte[] truncated = new byte[newer.Length - 1];
                Array.Copy(newer, truncated, truncated.Length);
                Check(!(bool)typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("IsCompletePacket",
                    BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { truncated }),
                    "truncated vitals report is rejected before parsing");
                ReadDatagrams(sender);
                Invoke("BroadcastPlayerVitals");
                byte[] snapshot = null;
                foreach (byte[] packet in ReadDatagrams(sender))
                    if (Unwrap(packet)[4] == 0x35) snapshot = packet;
                Check(snapshot != null && snapshot.Length <= 1220, "host sends bounded canonical vitals over UDP");
                if (snapshot != null)
                {
                    SetField(mod, "manualPeer", sender.Client.LocalEndPoint);
                    SetField(mod, "hosting", false);
                    SetField(mod, "mySlot", (byte)2);
                    vitals.Clear();
                    Receive(snapshot);
                    Check(VitalHealth(1) == 3f, "client reconstructs host-accepted teammate vitals");
                    byte[] corrupt = (byte[])snapshot.Clone();
                    Put(corrupt, 20, BitConverter.GetBytes((uint)999));
                    Put(corrupt, 32, BitConverter.GetBytes(float.NaN));
                    Receive(corrupt);
                    Check(VitalHealth(1) == 3f, "malformed snapshot is rejected atomically");
                }
                SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true);
                byte[] contact = Packet(0x32, 24);
                Put(contact, 8, BitConverter.GetBytes((uint)123456));
                ReadDatagrams(sender);
                SendThroughModSocket(sender, WorldEnvelope(contact, 555, 1));
                SendThroughModSocket(sender, WorldEnvelope(contact, 555, 1));
                int acks = 0;
                foreach (byte[] packet in ReadDatagrams(sender)) if (Unwrap(packet)[4] == 0x33) acks++;
                Check(acks == 2, "an already-absent projectile contact is acknowledged on every retry");
            }
            catch (Exception e) { Check(false, "vitals protocol fixture: " + e); }
            finally
            {
                Invoke("ResetCombatSession");
                foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
                connections.Clear();
                foreach (DictionaryEntry entry in oldConnections) connections.Add(entry.Key, entry.Value);
            }
        }
    }

    private void TestNativeVitalsObservation()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        HealthHaver health = player.healthHaver;
        Dictionary<FieldInfo, object> saved = SaveCombatContext();
        float hp = health.GetCurrentHealth();
        float armor = health.Armor;
        bool prevent = health.PreventAllDamage;
        try
        {
            SetField(mod, "manualPeer", null);
            SetField(mod, "hosting", true);
            SetField(mod, "sessionStarted", true);
            SetField(mod, "mySlot", (byte)0);
            Invoke("ResetCombatSession");
            health.ForceSetCurrentHealth(health.GetMaxHealth());
            health.Armor = 1f;
            health.PreventAllDamage = false;
            health.IsVulnerable = true;
            float initial = health.GetCurrentHealth();
            Invoke("TickPlayerVitals", 1f);
            health.ApplyDamage(0.5f, Vector2.zero, "native armor test",
                CoreDamageTypes.None, DamageCategory.Normal, true);
            Invoke("TickPlayerVitals", 1f);
            Check(health.Armor == 0f && health.GetCurrentHealth() == initial && VitalStat(0, "damageTaken") == 0.5d,
                "native armor loss records one half-heart equivalent without subtracting health");
            health.IsVulnerable = true;
            health.ApplyDamage(0.5f, Vector2.zero, "native health test",
                CoreDamageTypes.None, DamageCategory.Normal, true);
            Invoke("TickPlayerVitals", 1f);
            Check(health.GetCurrentHealth() == initial - 0.5f && VitalStat(0, "damageTaken") == 1d,
                "native health loss adds only the actual health delta");
            health.PreventAllDamage = true;
            health.ApplyDamage(50f, Vector2.zero, "native blocked damage",
                CoreDamageTypes.None, DamageCategory.Normal, true);
            Invoke("TickPlayerVitals", 1f);
            Check(VitalStat(0, "damageTaken") == 1d, "blocked native damage never inflates damage taken");
            health.ForceSetCurrentHealth(initial);
            health.Armor = 2f;
            Invoke("TickPlayerVitals", 1f);
            Check(VitalHealth(0) == initial && VitalStat(0, "damageTaken") == 1d,
                "native healing and shield gain preserve cumulative combat statistics");
        }
        catch (Exception e) { Check(false, "native vitals fixture: " + e); }
        finally
        {
            health.ForceSetCurrentHealth(hp);
            health.Armor = armor;
            health.PreventAllDamage = prevent;
            Invoke("ResetCombatSession");
            foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
        }
    }

    private static byte[] VitalsReport(uint sequence, float health, float armor, double damage)
    {
        byte[] packet = Packet(0x34, 64);
        packet[5] = packet[8] = 3;
        Put(packet, 12, BitConverter.GetBytes(sequence));
        Put(packet, 16, BitConverter.GetBytes(health));
        Put(packet, 20, BitConverter.GetBytes(3f));
        Put(packet, 24, BitConverter.GetBytes(armor));
        Put(packet, 28, BitConverter.GetBytes(damage));
        Put(packet, 48, BitConverter.GetBytes(0.75f));
        Put(packet, 52, BitConverter.GetBytes(0.65f));
        Put(packet, 56, BitConverter.GetBytes(0.5f));
        Put(packet, 60, BitConverter.GetBytes(0.5f));
        return packet;
    }

    private float VitalHealth(int slot)
    {
        object state = ((IDictionary)GetModField("playerVitals"))[slot];
        return state == null ? -1f : (float)state.GetType().GetField("health").GetValue(state);
    }

    private double VitalStat(int slot, string name)
    {
        object stats = ((IDictionary)GetModField("runStats"))[slot];
        return stats == null ? 0d : (double)stats.GetType().GetField(name).GetValue(stats);
    }
}
