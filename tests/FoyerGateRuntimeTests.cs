using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private bool FoyerGateResult(FoyerGungeonDoor door, out int present, out int required)
    {
        object[] args = new object[] { door, 0, 0 };
        bool result = (bool)Invoke("EvaluateFoyerGate", args);
        present = (int)args[1]; required = (int)args[2];
        return result;
    }

    private void TestFoyerPartyGate()
    {
        FoyerGungeonDoor door = null;
        foreach (FoyerGungeonDoor candidate in UnityEngine.Object.FindObjectsOfType<FoyerGungeonDoor>())
            if ((bool)PickupStaticCall("IsMainFoyerDoor", candidate)) { door = candidate; break; }
        Check(door != null && door.specRigidbody != null, "the native foyer front-door collider is available");
        if (door == null || door.specRigidbody == null) return;
        Dictionary<string, object> saved = new Dictionary<string, object>();
        foreach (string name in new string[] { "manualPeer", "hosting", "sessionStarted", "mySlot" })
            saved[name] = typeof(EtgMultiplayerPlugin).GetField(name, Hidden).GetValue(mod);
        IDictionary players = PickupMap("remotePlayers");
        Hashtable oldPlayers = new Hashtable(players);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 original = player.transform.position;
        Vector2 center = (Vector2)PickupStaticCall("FoyerAssemblyPoint", door);
        bool wasCustom = door.LoadsCustomLevel;
        try
        {
            SetField(mod, "manualPeer", null); SetField(mod, "hosting", true);
            SetField(mod, "sessionStarted", false); SetField(mod, "mySlot", (byte)0);
            players.Clear();
            player.WarpToPoint(center, false, true);
            for (int slot = 1; slot <= 3; slot++)
            {
                object peer = MakeConnection(new IPEndPoint(IPAddress.Loopback, 19000 + slot), slot, Guid.NewGuid());
                SetField(peer, "hasPos", true); SetField(peer, "hasIdentity", true);
                SetField(peer, "floor", (ushort)0); SetField(peer, "lastPacketTime", Time.unscaledTime);
                SetField(peer, "netPos", (Vector3)(center + Vector2.right * 20f));
                players[slot] = peer;
            }
            int present, required;
            Check(!FoyerGateResult(door, out present, out required) && present == 1 && required == 4,
                "one foyer participant cannot start a four-player run");
            PlayerInputState input = player.CurrentInputState;
            typeof(FoyerGungeonDoor).GetMethod("OnTriggered", Hidden).Invoke(door,
                new object[] { player.specRigidbody, door.specRigidbody, null });
            Check(!(bool)typeof(FoyerGungeonDoor).GetField("m_triggered", Hidden).GetValue(door)
                && player.CurrentInputState == input,
                "native front-door collision cannot lock input or schedule a local-only load");
            SetField(players[1], "netPos", (Vector3)center);
            SetField(players[2], "netPos", (Vector3)center);
            Check(!FoyerGateResult(door, out present, out required) && present == 3 && required == 4,
                "three foyer participants still wait for the fourth");
            SetField(players[3], "netPos", (Vector3)center);
            SetField(players[3], "hasPos", false);
            Check(!FoyerGateResult(door, out present, out required) && required == 4,
                "an online player with unknown position remains a required foyer participant");
            SetField(players[3], "hasPos", true);
            Check(FoyerGateResult(door, out present, out required) && present == 4 && required == 4,
                "four current foyer positions satisfy the native-door party gate");
            SetField(players[3], "lastPacketTime", Time.unscaledTime - 2f);
            Check(!FoyerGateResult(door, out present, out required), "stale foyer coordinates cannot start the run");
            door.LoadsCustomLevel = true;
            Check(!(bool)PickupStaticCall("IsMainFoyerDoor", door), "tutorial and custom-level doors are not mistaken for the foyer front door");
        }
        finally
        {
            door.LoadsCustomLevel = wasCustom;
            player.WarpToPoint(original, false, true);
            players.Clear();
            foreach (DictionaryEntry entry in oldPlayers) players[entry.Key] = entry.Value;
            foreach (KeyValuePair<string, object> field in saved) SetField(mod, field.Key, field.Value);
        }
    }
}
