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
    private Dictionary<FieldInfo, object> SaveLifeFields()
    {
        Dictionary<FieldInfo, object> saved = new Dictionary<FieldInfo, object>();
        foreach (string name in new string[] { "udp", "manualPeer", "hosting", "sessionStarted", "sessionEpoch",
            "mySlot", "hostFloorCounter", "myFloor", "participantId", "statsRevision", "hasReceivedStats",
            "receivedStatsRevision", "panelOpen", "localVitals", "vitalsRevision", "receivedVitalsRevision",
            "hasReceivedVitals", "followLoadTimer", "pendingStartSeen" })
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
            saved[field] = field.GetValue(mod);
        }
        return saved;
    }

    private Dictionary<string, Hashtable> SaveLifeMaps()
    {
        Dictionary<string, Hashtable> saved = new Dictionary<string, Hashtable>();
        foreach (string name in new string[] { "peers", "remotePlayers", "participants", "runStats",
            "playerVitals", "coopLives" })
            saved[name] = new Hashtable(PickupMap(name));
        return saved;
    }

    private void RestoreLifeFixture(Dictionary<FieldInfo, object> fields, Dictionary<string, Hashtable> maps)
    {
        Invoke("ResetCoopSession");
        foreach (KeyValuePair<string, Hashtable> pair in maps)
        {
            IDictionary map = PickupMap(pair.Key);
            map.Clear();
            foreach (DictionaryEntry entry in pair.Value) map[entry.Key] = entry.Value;
        }
        foreach (KeyValuePair<FieldInfo, object> pair in fields) pair.Key.SetValue(mod, pair.Value);
    }

    private void PrepareLifeFixture(UdpClient transport)
    {
        Invoke("ResetCoopSession");
        Invoke("ResetVitalsSession");
        foreach (string name in new string[] { "peers", "remotePlayers", "participants", "runStats" })
            PickupMap(name).Clear();
        SetField(mod, "udp", transport);
        SetField(mod, "manualPeer", null);
        SetField(mod, "hosting", true);
        SetField(mod, "sessionStarted", true);
        SetField(mod, "sessionEpoch", 700u);
        SetField(mod, "mySlot", (byte)0);
        SetField(mod, "hostFloorCounter", 1);
        SetField(mod, "myFloor", 1);
        SetField(mod, "followLoadTimer", -1f);
        SetField(mod, "pendingStartSeen", false);
        SetField(mod, "panelOpen", false);
    }

    private object AddLifePeer(IPEndPoint endpoint, int slot, Guid identity, Vector3 position)
    {
        object peer = MakeConnection(endpoint, slot, identity);
        SetField(peer, "hasPos", true);
        SetField(peer, "netPos", position);
        SetField(peer, "floor", (ushort)1);
        SetField(peer, "lastPacketTime", Time.unscaledTime);
        PickupMap("peers")[endpoint] = peer;
        PickupMap("participants")[identity] = peer;
        PickupMap("remotePlayers")[slot] = peer;
        return peer;
    }

    private void TestCoopProtocol()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        using (UdpClient transport = NewTestSocket())
        using (UdpClient receiver = NewTestSocket())
        using (UdpClient other = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Guid rescuerId = new Guid("00000000-0000-0000-0000-000000000082");
                Guid targetId = new Guid("00000000-0000-0000-0000-000000000083");
                IPEndPoint receiverEndpoint = (IPEndPoint)receiver.Client.LocalEndPoint;
                AddLifePeer(receiverEndpoint, 2, rescuerId, new Vector3(10f, 10f));
                AddLifePeer((IPEndPoint)other.Client.LocalEndPoint, 3, targetId, new Vector3(11f, 10f));
                Invoke("ObserveCoopVitals", 3, 1, true, new Vector2(11f, 10f), 10f);
                byte[] down = (byte[])Invoke("BuildCoopLifePacket");
                Check(IsComplete(down) && !IsComplete(Packet(0x60, down.Length - 1)),
                    "cooperative life snapshots require four complete fixed-size records");
                Check(IsComplete(Packet(0x61, 24)) && !IsComplete(Packet(0x61, 23))
                    && IsComplete(Packet(0x62, 24)) && IsComplete(Packet(0x63, 24)),
                    "rescue, final-report and result acknowledgements validate their wire sizes");
                Check((bool)PickupStaticCall("RescueInRange", Vector2.zero, new Vector2(2.5f, 0f), 2.5f)
                    && !(bool)PickupStaticCall("RescueInRange", Vector2.zero, new Vector2(2.501f, 0f), 2.5f)
                    && !(bool)PickupStaticCall("RescueInRange", Vector2.zero, new Vector2(float.NaN, 0f), 2.5f),
                    "rescue range includes the boundary and rejects distant or non-finite positions");
                byte[] pulse = Packet(0x61, 24);
                Put(pulse, 8, BitConverter.GetBytes(1u));
                pulse[12] = 3;
                Put(pulse, 16, BitConverter.GetBytes(1));
                Invoke("AcceptRescuePulse", 2, pulse);
                Check(PickupMap("rescueChannels").Contains(2), "a living nearby participant can start a rescue channel");
                byte[] released = (byte[])pulse.Clone();
                Put(released, 8, BitConverter.GetBytes(3u));
                released[12] = 255;
                Invoke("AcceptRescuePulse", 2, released);
                Put(pulse, 8, BitConverter.GetBytes(2u));
                Invoke("AcceptRescuePulse", 2, pulse);
                Check(!PickupMap("rescueChannels").Contains(2),
                    "a delayed hold packet cannot undo a newer release");
                object ordinaryRevival = Enum.Parse(typeof(EtgMultiplayerPlugin)
                    .GetMethod("CommitCoopRevival", Hidden).GetParameters()[4].ParameterType, "Ordinary");
                Check((bool)Invoke("CommitCoopRevival", 3, 1, 2, 1, ordinaryRevival),
                    "the host commits a matching downing exactly once");
                Check(!(bool)Invoke("CommitCoopRevival", 3, 1, 2, 1, ordinaryRevival)
                    && (int)Invoke("GetRunStats", 2).GetType().GetField("revives")
                        .GetValue(Invoke("GetRunStats", 2)) == 1,
                    "duplicate revival commits cannot award a second rescue");
                Invoke("ObserveCoopVitals", 3, 1, true, new Vector2(11f, 10f), 10f);
                Check(!(bool)PickupMap("coopLives")[3].GetType().GetField("downed").GetValue(PickupMap("coopLives")[3]),
                    "a late death report cannot undo the already committed revival");
                byte[] revived = (byte[])Invoke("BuildCoopLifePacket");
                SetField(mod, "manualPeer", receiverEndpoint);
                SetField(mod, "mySlot", (byte)1);
                PickupMap("coopLives").Clear();
                Invoke("HandleCoopLife", revived);
                Invoke("HandleCoopLife", down);
                Check(!(bool)PickupMap("coopLives")[3].GetType().GetField("downed").GetValue(PickupMap("coopLives")[3]),
                    "older life snapshots cannot roll a revived teammate back to downed");
                byte[] malformed = (byte[])revived.Clone();
                Put(malformed, 8, BitConverter.GetBytes(uint.MaxValue / 2));
                Put(malformed, 16 + 3 * 36 + 12, BitConverter.GetBytes(float.NaN));
                object prior = PickupMap("coopLives")[3];
                Invoke("HandleCoopLife", malformed);
                Check(PickupMap("coopLives")[3] == prior, "malformed life snapshots are rejected atomically");

                SetField(mod, "manualPeer", null);
                SetField(mod, "mySlot", (byte)0);
                for (int slot = 0; slot < 4; slot++)
                {
                    object stats = Invoke("GetRunStats", slot);
                    SetField(stats, "damageDealt", (double)(slot + 1) * 2d);
                    SetField(stats, "damageTaken", 1d);
                    SetField(stats, "deaths", 1);
                }
                SetField(mod, "settlementReason", (byte)1);
                Invoke("FreezeSettlement");
                byte[] result = (byte[])typeof(EtgMultiplayerPlugin).GetField("finalSettlementPacket", Hidden).GetValue(mod);
                Check(IsComplete(result) && !IsComplete(Packet(0x54, result.Length - 1)),
                    "settlement packets require complete statistics and identities for all four slots");
                object mutable = PickupMap("runStats")[2];
                SetField(mutable, "damageDealt", 999d);
                object frozen = PickupMap("settlementStats")[2];
                Check((double)frozen.GetType().GetField("damageDealt").GetValue(frozen) == 6d,
                    "final statistics are a deep snapshot, not aliases of the live ledger");
                Invoke("ResetSettlement");
                SetField(mod, "manualPeer", receiverEndpoint);
                SetField(mod, "mySlot", (byte)2);
                byte[] badResult = (byte[])result.Clone();
                Put(badResult, 16 + 3 * 48 + 16, BitConverter.GetBytes(double.NaN));
                Invoke("HandleSettlement", badResult);
                Check(PickupMap("settlementStats").Count == 0,
                    "a malformed final row cannot partially publish a settlement");
                Invoke("HandleSettlement", result);
                Check(PickupMap("settlementStats").Count == 4
                    && (double)PickupMap("settlementStats")[2].GetType().GetField("damageDealt")
                        .GetValue(PickupMap("settlementStats")[2]) == 6d,
                    "the client freezes the exact authoritative final table");
                Invoke("HideSettlement");
                ReadDatagrams(receiver);
                Invoke("HandleSettlement", result);
                Check(!(bool)typeof(EtgMultiplayerPlugin).GetField("settlementVisible", Hidden).GetValue(mod)
                    && ReadDatagrams(receiver).Count > 0,
                    "a duplicate settlement re-acknowledges without reopening a dismissed result");
                Invoke("ToggleNetworkUi");
                Check((bool)typeof(EtgMultiplayerPlugin).GetField("settlementVisible", Hidden).GetValue(mod),
                    "the real panel-toggle command can reopen the frozen result");
            }
            finally { RestoreLifeFixture(fields, maps); }
        }
    }

    private IEnumerator TestNativeCoopDeath()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        HealthHaver health = player.healthHaver;
        float oldHealth = health.GetCurrentHealth(), oldArmor = health.Armor;
        bool oldPrevent = health.PreventAllDamage, oldVulnerable = health.IsVulnerable;
        bool oldInput = player.IsInputOverridden;
        PlayerInputState oldInputState = player.CurrentInputState;
        int deaths = player.DeathsThisRun;
        int guns = player.inventory.AllGuns.Count, passives = player.passiveItems.Count, actives = player.activeItems.Count;
        using (UdpClient transport = NewTestSocket())
        using (UdpClient friend = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                AddLifePeer((IPEndPoint)friend.Client.LocalEndPoint, 1,
                    new Guid("00000000-0000-0000-0000-000000000091"), player.transform.position);
                health.PreventAllDamage = false;
                health.Armor = 0f;
                health.ForceSetCurrentHealth(0.5f);
                health.IsVulnerable = true;
                Action<Vector2> extraLife = delegate { health.FullHeal(); };
                health.OnPreDeath += extraLife;
                try
                {
                    health.ApplyDamage(100f, Vector2.zero, "etgm-extra-life-fixture",
                        CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                }
                finally { health.OnPreDeath -= extraLife; }
                Check(!health.IsDead && !(bool)typeof(EtgMultiplayerPlugin).GetField("localDowned", Hidden).GetValue(mod)
                    && player.DeathsThisRun == deaths,
                    "native OnPreDeath extra-life recovery runs before cooperative downing");
                health.ForceSetCurrentHealth(1f);
                health.IsVulnerable = true;
                health.ApplyDamage(100f, Vector2.zero, "etgm-downing-fixture",
                    CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                Check(health.IsDead && (bool)typeof(EtgMultiplayerPlugin).GetField("localDowned", Hidden).GetValue(mod),
                    "a native lethal health hit becomes one cooperative downing");
                Check(!GameManager.Instance.IsPaused && Time.timeScale > 0f,
                    "cooperative downing never enters the native single-player pause");
                Check(player.IsInputOverridden && player.inventory.AllGuns.Count == guns
                    && player.passiveItems.Count == passives && player.activeItems.Count == actives,
                    "the downed native player retains all inventory and cannot act");
                typeof(PlayerController).GetMethod("Die", Hidden).Invoke(player, new object[] { Vector2.zero });
                Check(player.DeathsThisRun == deaths + 1,
                    "repeated native death callbacks cannot count the same downing twice");
                yield return null;
                Check(!(bool)Invoke("RosterAllDead"),
                    "an online teammate with no accepted death report prevents a premature team wipe");
                object ordinaryRevival = Enum.Parse(typeof(EtgMultiplayerPlugin)
                    .GetMethod("CommitCoopRevival", Hidden).GetParameters()[4].ParameterType, "Ordinary");
                bool committed = (bool)Invoke("CommitCoopRevival", 0, 1, 1, 1, ordinaryRevival);
                Check(committed && !health.IsDead
                    && health.GetCurrentHealth() == 1f && player.IsInputOverridden == oldInput
                    && player.CurrentInputState == oldInputState,
                    "a committed rescue restores actual native health and the original input state"
                    + " (commit=" + committed + " hp=" + health.GetCurrentHealth()
                    + " input=" + player.CurrentInputState + "/" + oldInputState
                    + " override=" + player.IsInputOverridden + "/" + oldInput + ")");
                health.ForceSetCurrentHealth(0.5f);
                Check(!(bool)Invoke("CommitCoopRevival", 0, 1, 1, 1, ordinaryRevival) && health.GetCurrentHealth() == 0.5f,
                    "a duplicate rescue never heals a revived player for a second time");
                float until = Time.unscaledTime + 2.2f;
                while (Time.unscaledTime < until) yield return null;
            }
            finally
            {
                RestoreLifeFixture(fields, maps);
                health.ForceSetCurrentHealth(oldHealth);
                health.Armor = oldArmor;
                health.PreventAllDamage = oldPrevent;
                health.IsVulnerable = oldVulnerable;
                player.DeathsThisRun = deaths;
            }
        }
    }
}
