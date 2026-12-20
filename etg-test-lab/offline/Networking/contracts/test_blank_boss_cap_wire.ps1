#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$weapons = Join-Path $root 'src/Gameplay/ItemsAndOther/Weapons'
$index = New-TestInputIndex -SourceFiles @(
    (Join-Path $weapons 'EtgMultiplayerBlankBossCapCore.cs'), (Join-Path $weapons 'EtgMultiplayerBlankBossCap.cs'),
    (Join-Path $weapons 'EtgMultiplayerBlanks.cs'), (Join-Path $root 'src/Networking/EtgMultiplayerProtocol.cs'))
$types = foreach ($name in 'BlankBossEncounterState','BlankBossCapPacket','BlankBossCapWire','BlankBossManualPolicy') {
    (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
}
$constants = foreach ($name in 'Magic','MsgBlankBossCap','BlankBossCapPacketSize','Revision') {
    (Get-TestMember -Index $index -Id "F:EtgMultiplayer.WireProtocol.$name").Source
}
$members = foreach ($id in 'T:BlankWireBits','T:BlankBossCapTailState','F:blankBossCapTailState','F:blankBossCap',
    'F:pendingBlankBossCap','M:ConfigureBlankBossCapRoute(System.Byte)','M:ResetBlankBossCapForNewRun',
    'M:ResetBlankBossCapForNewFloor(System.Int32)','M:WriteBlankBits(System.Byte[],System.Int32,System.UInt32)',
    'M:BuildBlankBossCapPacket(System.Guid)','M:TryHandleBlankBossCapPacketFromHost(System.Byte[],System.Int32,System.Int32)') {
    (Get-TestMember -Index $index -Id ($id.Insert(2,'EtgMultiplayer.EtgMultiplayerPlugin.'))).Source
}
$code = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
    $($types -join "`n")
    public class BlankFixture {
        class AIActor {}
        class RoomHandler {}
        $($constants -join "`n")
        const byte ProtocolRevision = Revision;
        $($members -join "`n")
"@ + @'
        Guid runId = new Guid("f1234567-89ab-cdef-0123-456789abcdef");
        Guid participantId = new Guid("fedcba98-7654-3210-fedc-ba9876543210");
        bool IsClient = true, sessionStarted = true;
        int myFloor = 0x12345678, cap = 2;
        int BlankBossFloorCap() { return cap; }
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
        public static void Run() {
            var host = new BlankFixture { IsClient = false };
            host.ConfigureBlankBossCapRoute(MsgBlankBossCap);
            host.ResetBlankBossCapForNewFloor(host.myFloor);
            host.blankBossCap.BeginOrContinueEncounter("boss", 2);
            host.blankBossCap.ConsumeLocalManualBlank(host.participantId);
            byte[] frame = host.BuildBlankBossCapPacket(host.participantId);
            byte[] payload = BlankBossCapWire.Encode(host.blankBossCap.CreatePacket(host.participantId));
            const string golden = "42-42-43-31-01-03-02-00-67-45-23-F1-AB-89-EF-CD-01-23-45-67-89-AB-CD-EF-" +
                "78-56-34-12-01-00-00-00-98-BA-DC-FE-54-76-10-32-FE-DC-BA-98-76-54-32-10-01-00-00-00";
            Check(frame.Length == BlankBossCapPacketSize && BitConverter.ToString(frame) == "45-54-47-4D-FF-00-00-FF-" + golden, "ETGM frame");
            Check(BitConverter.ToString(payload) == golden, "BBC1 payload");
            BlankBossCapPacket decoded;
            Check(BlankBossCapWire.TryDecode(payload, out decoded) && decoded.RunId == host.runId &&
                decoded.PlayerId == host.participantId && decoded.UsedCount == 1, "public decode");
            Check(!BlankBossCapWire.TryDecode(null, out decoded) && !BlankBossCapWire.TryDecode(new byte[51], out decoded)
                && !BlankBossCapWire.TryDecode(frame, out decoded), "exact public length");
            bool rejected = false;
            try { BlankBossCapWire.Encode(new BlankBossCapPacket()); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "invalid encode");
            var client = new BlankFixture();
            foreach (int field in new int[] {0, 4, 5, 6, 7, 27, 31, 48}) {
                byte[] bad = (byte[])payload.Clone(); bad[field] |= 128;
                Check(!BlankBossCapWire.TryDecode(bad, out decoded) && decoded.RunId == Guid.Empty &&
                    !client.TryHandleBlankBossCapPacketFromHost(bad, 0, 52), "invalid field " + field);
            }
            foreach (int field in new int[] {8, 32}) {
                byte[] bad = (byte[])payload.Clone(); Array.Clear(bad, field, 16);
                Check(!BlankBossCapWire.TryDecode(bad, out decoded), "missing identity");
            }
            Check(!client.TryHandleBlankBossCapPacketFromHost(null, 0, 52) && !client.TryHandleBlankBossCapPacketFromHost(frame, -1, 52)
                && !client.TryHandleBlankBossCapPacketFromHost(frame, int.MaxValue, 52) && !client.TryHandleBlankBossCapPacketFromHost(frame, 9, 52)
                && !client.TryHandleBlankBossCapPacketFromHost(frame, 8, 51) && !client.TryHandleBlankBossCapPacketFromHost(frame, 7, 53), "bounds");
            client.myFloor++;
            Check(!client.TryHandleBlankBossCapPacketFromHost(frame, 8, 52), "wrong floor");
            client.myFloor--; client.cap = 1;
            Check(!client.TryHandleBlankBossCapPacketFromHost(frame, 8, 52), "wrong cap");
            client.cap = 2; client.runId = host.participantId;
            Check(!client.TryHandleBlankBossCapPacketFromHost(frame, 8, 52) && client.blankBossCap == null, "wrong run or early reset");
            client.runId = host.runId;
            Check(!client.TryHandleBlankBossCapPacketFromHost(host.BuildBlankBossCapPacket(host.runId), 8, 52), "other player");
            byte[] padded = new byte[59]; padded[2] = 77; padded[55] = 99; payload.CopyTo(padded, 3);
            Check(client.TryHandleBlankBossCapPacketFromHost(padded, 3, 52) && padded[2] == 77 && padded[55] == 99 &&
                client.blankBossCap.GetRemainingForPlayer(client.participantId) == 1, "bounded slice");
            host.blankBossCap.ConsumeLocalManualBlank(host.participantId);
            Check(client.TryHandleBlankBossCapPacketFromHost(host.BuildBlankBossCapPacket(host.participantId), 8, 52) &&
                client.TryHandleBlankBossCapPacketFromHost(frame, 8, 52) && client.blankBossCap.GetRemainingForPlayer(client.participantId) == 0,
                "old count cannot refund a use");
            host.blankBossCap.EndEncounter();
            Check(client.TryHandleBlankBossCapPacketFromHost(host.BuildBlankBossCapPacket(Guid.Empty), 8, 52) &&
                !client.TryHandleBlankBossCapPacketFromHost(frame, 8, 52) && client.blankBossCap.ActiveEncounterId == 0, "retired encounter");
            host.blankBossCap.BeginOrContinueEncounter("next", 2);
            Check(client.TryHandleBlankBossCapPacketFromHost(host.BuildBlankBossCapPacket(Guid.Empty), 8, 52) &&
                client.blankBossCap.ActiveEncounterId == 2 && !client.TryHandleBlankBossCapPacketFromHost(frame, 8, 52), "new encounter");
            Console.WriteLine("PASS BBC1 golden frame, bounds, invalid inputs, identity and encounter replay");
            for (int pass = 0; pass < 2; pass++) {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int index = 0; index < 8192; index++) frame = host.BuildBlankBossCapPacket(host.participantId);
                long sent = GC.GetAllocatedBytesForCurrentThread();
                for (int index = 0; index < 8192; index++) Check(client.TryHandleBlankBossCapPacketFromHost(frame, 8, 52), "repeat");
                long received = GC.GetAllocatedBytesForCurrentThread() - sent;
                if (pass == 1) {
                    Console.WriteLine("8192 builds: {0} B, warm same-encounter receives: {1} B", sent - before, received);
                    Check(received == 0, "warm receive allocated");
                }
            }
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.BlankFixture]::Run()
