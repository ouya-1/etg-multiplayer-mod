#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles @(
    (Join-Path $root 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs'),
    (Join-Path $root 'src/Networking/EtgMultiplayerProtocol.cs'))
$curse = foreach ($id in 'F:EtgMultiplayer.EtgMultiplayerPlugin.curseBySlot',
    'F:EtgMultiplayer.EtgMultiplayerPlugin.curseSlotsScratch',
    'F:EtgMultiplayer.EtgMultiplayerPlugin.curseRevision',
    'M:EtgMultiplayer.EtgMultiplayerPlugin.NotePlayerCurse(System.Int32,System.Byte)',
    'M:EtgMultiplayer.EtgMultiplayerPlugin.AverageCurse') {
    (Get-TestMember -Index $index -Id $id).Source
}
$wire = foreach ($name in 'Magic','Revision','MaxPeers') {
    (Get-TestMember -Index $index -Id "F:EtgMultiplayer.WireProtocol.$name").Source
}
$units = foreach ($path in 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerLordOfTheJammed.cs',
    'Networking/EtgMultiplayerLordOfTheJammedRules.cs','Networking/EtgMultiplayerPacketSlice.cs') {
    $unit = Get-Content -Raw -LiteralPath (Join-Path $root "src/$path")
    "namespace ReaperTest { $unit }"
}
$fixture = @'
using System;
using System.Collections.Generic;
namespace ReaperTest {
    namespace HarmonyLib { public class Harmony {} }
    namespace UnityEngine {
        static class Object { public static void Destroy(object value) {} }
        static class Time { public const float unscaledTime = 1f; }
        static class Mathf { public static float Round(float value) { return (float)Math.Round(value); } }
    }
    namespace Dungeonator {
        public class Dungeon {
            public bool CurseReaperActive;
            public void SpawnCurseReaper() { CurseReaperActive = true; }
        }
    }
    namespace EtgMultiplayer {
        using Dungeonator;
        using UnityEngine;
        static class WireProtocol { __WIRE__ }
        static class PlayerStats {
            public static int Curse;
            public static int GetTotalCurse() { return Curse; }
        }
        class PlayerController { public object CurrentRoom = new object(); }
        class GameManager {
            public static readonly GameManager Instance = new GameManager();
            public const bool HasInstance = true;
            public Dungeon Dungeon = new Dungeon();
            public PlayerController BestActivePlayer = new PlayerController();
        }
        class AIActor {}
        class SuperReaperController {
            public static SuperReaperController Instance { get { return null; } }
            public SuperReaperController gameObject { get { return this; } }
            public int GetInstanceID() { return 1; }
            public T GetComponent<T>() where T : class { return null; }
        }
        public partial class EtgMultiplayerPlugin {
            __CURSE__
            const int MaxPeers = WireProtocol.MaxPeers;
            const byte ProtocolRevision = WireProtocol.Revision;
            static EtgMultiplayerPlugin Instance;
            bool hosting = true, sessionStarted = true, IsClient = false;
            int mySlot = 0, myFloor = 1, hostFloorCounter = 1;
            uint sessionEpoch = 1;
            object manualPeer = new object();
            byte[] pulse, state;
            bool CoopSlotConnected(int slot) { return slot == 0 || slot == 1; }
            void SendWorldPacket(byte[] packet, object peer) { pulse = packet; }
            bool BroadcastWorldPacket(byte[] packet) { state = packet; return true; }
            void InstallTrace(string message) {}
            void InstallPatch(params object[] args) {}
            void LogBoth(string message) {
                if (message.Contains("failed")) throw new Exception(message);
            }
            static void Check(bool ok, string scenario) {
                if (!ok) throw new Exception(scenario);
                Console.WriteLine("PASS " + scenario);
            }

            public static void Run() {
                Dungeon dungeon = GameManager.Instance.Dungeon;
                var host = Instance = new EtgMultiplayerPlugin();
                host.NotePlayerCurse(0, 9);
                host.NotePlayerCurse(1, 9);
                host.NotePlayerCurse(2, 0); // disconnected
                host.LordOfTheJammedTickForTest(0.5f);
                Check(BitConverter.ToSingle(host.state, 16) == 9 && !dungeon.CurseReaperActive,
                    "heartbeat caches the two online players' mean before recalculation");

                // A curse pot adds one. The native spawn hook runs before the next vitals report.
                PlayerStats.Curse = 10;
                bool allowed = LordOfTheJammedSpawnPrefix(dungeon);
                Check(allowed, "9 -> 10 with peer 9 must summon on this recalculation, mean="
                    + host.LordOfTheJammedMeanCurseForTest());
                dungeon.SpawnCurseReaper();
                LordOfTheJammedSpawnPostfix(dungeon);
                Check(LordOfTheJammedRules.IsStateShape(host.state, ProtocolRevision)
                    && (host.state[6] & LordOfTheJammedRules.FlagPresent) != 0
                    && BitConverter.ToSingle(host.state, 16) == 10,
                    "successful spawn broadcasts present with rounded mean 10");
                long revision = host.curseRevision;
                host.NotePlayerCurse(0, 10);
                Check(host.curseRevision == revision, "identical vitals do not change the revision");

                var client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false, mySlot = 1 };
                dungeon = GameManager.Instance.Dungeon = new Dungeon();
                Check(!LordOfTheJammedSpawnPrefix(dungeon) && client.curseRevision == 0
                    && LordOfTheJammedRules.IsPulseShape(client.pulse, ProtocolRevision),
                    "client reports a trigger without deciding or writing host curse");
                client.LordOfTheJammedApplyStateForTest(host.state);
                Check(dungeon.CurseReaperActive, "client replays the authoritative summon");

                dungeon = GameManager.Instance.Dungeon = new Dungeon();
                host = Instance = new EtgMultiplayerPlugin();
                host.NotePlayerCurse(0, 9);
                host.NotePlayerCurse(1, 8);
                host.NotePlayerCurse(2, 99); // disconnected
                Check(!LordOfTheJammedSpawnPrefix(dungeon) && host.LordOfTheJammedMeanCurseForTest() == 9,
                    "10 with peer 8 stays below threshold despite a disconnected high-curse slot");
                host.NotePlayerCurse(1, 10);
                host.LordOfTheJammedTickForTest(0.5f);
                Check(!dungeon.CurseReaperActive && (host.state[6] & LordOfTheJammedRules.FlagPresent) == 0
                    && BitConverter.ToSingle(host.state, 16) == 10,
                    "a qualifying heartbeat alone cannot summon");
                host.sessionStarted = false;
                PlayerStats.Curse = 12;
                Check(LordOfTheJammedSpawnPrefix(dungeon) && host.AverageCurse() == 10,
                    "outside a session the original spawn runs without modifying the table");
            }
        }
    }
}
'@
$source = $fixture.Replace('__CURSE__', ($curse -join [Environment]::NewLine)).Replace('__WIRE__', ($wire -join [Environment]::NewLine))
Add-Type -TypeDefinition ((@($source) + $units) -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
[ReaperTest.EtgMultiplayer.EtgMultiplayerPlugin]::Run()
