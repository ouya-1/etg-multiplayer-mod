# Exercise the production final-ready exchange and resource codec without loading Unity.
$ErrorActionPreference = 'Stop'
$combat = Join-Path $PSScriptRoot '../../../src/Gameplay/Combat'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$methods = foreach ($file in 'EtgMultiplayerDeathSummaryRegistry.cs', 'EtgMultiplayerCombat.cs') {
    $source = [IO.File]::ReadAllText((Join-Path $combat $file))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($member in $plugin.Members) {
        if ($member.Identifier.ValueText -cin @('BuildFinalStatsReady', 'HandleFinalStatsReady',
            'LocalCollectedMoney', 'RecordSettlementMoney', 'WriteCardText', 'ReadCardText') -or
            ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $member.Declaration.Variables[0].Identifier.ValueText -cin @('MsgFinalStatsReady', 'StatsCardResourceBytes'))) {
            $member.ToString()
        }
    }
}
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Text;
using PeerHandle = System.Int32;

public class DeathSummaryMoneyTest
{
    enum TrackedStats { TOTAL_MONEY_COLLECTED }
    class GameStatsManager
    {
        public static GameStatsManager Instance = new GameStatsManager();
        public static bool HasInstance = true;
        public float collected;
        public float GetSessionStatValue(TrackedStats stat) { return collected; }
    }
    struct Vector3 { public static Vector3 zero = new Vector3(); }
    class Peer { public int assignedSlot = 2; }
    class PlayerRunStats { public string cardResources = ""; }
    class Vitals { public uint sequence = 1; }
    class Scoreboard { public float closingStableSince = 0; }
    readonly Vitals localVitals = new Vitals();
    readonly Scoreboard scoreboardState = new Scoreboard();
    readonly Dictionary<int, uint> finalReadyVitals = new Dictionary<int, uint>();
    readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer> { { 45, new Peer() } };
    readonly PlayerRunStats[] rows = { new PlayerRunStats(), new PlayerRunStats(), new PlayerRunStats() };
    bool settlementPending = true, settlementFinalized = false;
    byte mySlot = 2;
    PlayerRunStats GetRunStats(int slot) { return rows[slot]; }
    static byte[] BuildPacket(byte type, byte slot, Vector3 position)
    {
        byte[] packet = new byte[24];
        packet[4] = type;
        packet[5] = slot;
        return packet;
    }
    static void WriteSettlementValue(byte[] bytes, int offset, int value)
    {
        BitConverter.GetBytes(value).CopyTo(bytes, offset);
    }
    static void WriteSettlementValue(byte[] bytes, int offset, uint value)
    {
        BitConverter.GetBytes(value).CopyTo(bytes, offset);
    }

    $($methods -join [Environment]::NewLine)

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
    static void CheckRow(PlayerRunStats stats, string expected)
    {
        byte[] frozen = new byte[StatsCardResourceBytes];
        WriteCardText(frozen, 0, frozen.Length, stats.cardResources);
        string actual = ReadCardText(frozen, 0, frozen.Length);
        Check(actual == expected, "expected=" + expected + " actual=" + actual);
    }
    public static void Run()
    {
        var host = new DeathSummaryMoneyTest();
        var client = new DeathSummaryMoneyTest();
        var local = host.rows[0];
        var remote = host.rows[2];
        local.cardResources = "3|2|1|4|2";
        GameStatsManager.Instance.collected = 17;
        RecordSettlementMoney(local, LocalCollectedMoney());
        CheckRow(local, "3|2|1|4|2|17");

        GameStatsManager.HasInstance = false;
        host.HandleFinalStatsReady(client.BuildFinalStatsReady(), 45);
        Check(host.finalReadyVitals[2] == 1, "a report without money must still count as ready");
        CheckRow(remote, "");
        GameStatsManager.HasInstance = true;
        GameStatsManager.Instance.collected = 0;
        client.localVitals.sequence = 2;
        byte[] zero = client.BuildFinalStatsReady();
        zero[5] = 1;
        host.HandleFinalStatsReady(zero, 45);
        CheckRow(host.rows[1], "");
        CheckRow(remote, "?|?|?|?|?|0");

        GameStatsManager.Instance.collected = 352;
        client.localVitals.sequence = 3;
        host.HandleFinalStatsReady(client.BuildFinalStatsReady(), 45);
        host.HandleFinalStatsReady(zero, 45);
        CheckRow(remote, "?|?|?|?|?|352");
        CheckRow(local, "3|2|1|4|2|17");
        client.localVitals.sequence = 4;
        byte[] invalid = client.BuildFinalStatsReady();
        WriteSettlementValue(invalid, 16, -1);
        host.HandleFinalStatsReady(invalid, 45);
        Check(host.finalReadyVitals[2] == 4, "missing money cannot block the final sequence");
        CheckRow(remote, "?|?|?|?|?|352");
        host.settlementFinalized = true;
        client.localVitals.sequence = 5;
        GameStatsManager.Instance.collected = 600;
        host.HandleFinalStatsReady(client.BuildFinalStatsReady(), 45);
        CheckRow(remote, "?|?|?|?|?|352");

        const string full = "12345|12345|12345|12345|12345";
        local.cardResources = full;
        RecordSettlementMoney(local, 123);
        CheckRow(local, full);
    }
}
"@
[DeathSummaryMoneyTest]::Run()
'Death summary money: local and remote snapshots, zero, missing, peer binding, stale, frozen and capacity checks passed'
