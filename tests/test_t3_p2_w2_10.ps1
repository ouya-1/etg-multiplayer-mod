#requires -Version 7
# Offline only. Parse every source; run the actual Spice owner and packet/tick paths in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src'
$owner = Join-Path $src 'Gameplay/ItemsAndOther/Items/EtgMultiplayerSpice.cs'
$combat = Join-Path $src 'Gameplay/Combat/EtgMultiplayerCombat.cs'
$refs = @('System.Linq', 'System.Collections.Immutable', 'System.Runtime',
    [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class SpiceAudit
{
    static SyntaxNode Parse(string code)
    {
        return CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }

    // Allow only the independent Peer field and receivers explicitly typed Peer.
    static bool PeerStage(SyntaxToken token, TypeDeclarationSyntax type)
    {
        if (token.ValueText != "spiceStage") return false;
        if (type != null && type.Identifier.ValueText == "Peer" && token.Parent is VariableDeclaratorSyntax)
            return true;
        var access = token.Parent.Parent as MemberAccessExpressionSyntax;
        if (access == null || access.Name != token.Parent) return false;
        string receiver = access.Expression.ToString();
        return access.Ancestors().OfType<ForEachStatementSyntax>().Any(f =>
            f.Type.ToString() == "Peer" && f.Identifier.ValueText == receiver)
            || access.Ancestors().OfType<MethodDeclarationSyntax>().Any(m =>
                m.ParameterList.Parameters.Any(p => p.Type.ToString() == "Peer" && p.Identifier.ValueText == receiver));
    }

    // Stronger than checking assignment kinds: even a raw read outside the owner fails.
    public static string Leak(string code, bool ownerFile)
    {
        foreach (var t in Parse(code).DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken)) continue;
            string n = t.ValueText;
            if (n != "spiceStage" && n != "spiceReportSequence" &&
                n != "spiceStateSequence" && n != "spiceSendTimer") continue;
            var type = t.Parent.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (ownerFile && type != null && type.Identifier.ValueText == "SpiceStageSyncCore") continue;
            if (!PeerStage(t, type)) return n + " at line " + (1 + t.GetLocation().GetLineSpan().StartLinePosition.Line);
        }
        return null;
    }

    static string Tokens(SyntaxNode n)
    {
        return string.Concat(n.DescendantTokens().Select(t => t.Text));
    }

    public static string Project(string source, string combat)
    {
        var plugin = Parse(source).DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin");
        var core = plugin.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "SpiceStageSyncCore");
        var reset = core.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ResetSession");
        if (Tokens(reset.Body) != "{spiceStage=0;spiceReportSequence=spiceStateSequence=0;spiceSendTimer=0f;}")
            throw new Exception("stage/sequences/timer reset order");
        var receive = core.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ReceiveHostState");
        if (!Tokens(receive.Body).EndsWith("spiceStateSequence=sequence;spiceStage=stage;}"))
            throw new Exception("receive must advance sequence before stage");
        var session = Parse(combat).DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "ResetCombatSession");
        var statements = session.Body.Statements.ToArray();
        int i = Array.FindIndex(statements, s => Tokens(s) == "spiceStageSync.ResetSession();");
        if (i < 1 || Tokens(statements[i-1]) != "ResetVitalsSession();" ||
            Tokens(statements[i+1]) != "foreach(Peerpeerinpeers.Values){peer.spiceStage=0;peer.spiceSequence=0;}")
            throw new Exception("combat reset integration");
        string[] methods = { "SpiceLootCount", "PublishSpiceState", "HandleSpiceState", "TickSpice" };
        return string.Join("\n", plugin.Members.Where(m => m == core || m is StructDeclarationSyntax ||
            m is FieldDeclarationSyntax || (m is MethodDeclarationSyntax &&
            methods.Contains(((MethodDeclarationSyntax)m).Identifier.ValueText))).Select(m => m.ToString()))
            + "\nvoid ResetProjected() {" + statements[i] + "\n" + statements[i+1] + "}";
    }
}
'@

$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs' -Force)
foreach ($file in $files) {
    $leak = [SpiceAudit]::Leak([IO.File]::ReadAllText($file.FullName), $file.FullName -eq $owner)
    if ($leak) { throw "$file : $leak" }
}
$bad = @('this.spiceStage = 2;', '++spiceReportSequence;', 'x.spiceSendTimer -= dt;',
    'Call(ref x.spiceStateSequence);', 'Call(out spiceStage);')
foreach ($statement in $bad) {
    if (![SpiceAudit]::Leak("class Other { void F() { $statement } }", $false)) { throw "Missed: $statement" }
}
$members = [SpiceAudit]::Project([IO.File]::ReadAllText($owner), [IO.File]::ReadAllText($combat))

$harness = @'
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class EtgMultiplayerPlugin
{
    /*PROJECT*/
    public class PlayerController { public int spiceCount; }
    class GameManager
    {
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class Peer
    {
        public int assignedSlot = 1;
        public float lastRx = 0f;
        public bool recoveryRequired = false;
        public byte spiceStage;
        public uint spiceSequence;
    }
    static EtgMultiplayerPlugin Instance;
    const uint Magic = 0x01234567;
    const byte ProtocolRevision = 255, mySlot = 2;
    const float PeerTimeout = 5f;
    readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
    bool sessionStarted, generationAssemblyOpen, IsClient, applyingRecovery;
    bool ClientRecoveryBlocked = false;
    object manualPeer = null, clientInventoryPreparation = null;
    bool LocalVitalsReady() { return true; }
    byte[] last;
    int sent;
    void SendWorldPacket(byte[] packet, object to) { sent++; last = packet; }
    void BroadcastWorldPacket(byte[] packet)
    {
        Check(spiceStageSync.Stage == packet[6], "host stage before broadcast");
        sent++; last = packet;
    }

    static int checks;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        checks++;
    }
    static FieldInfo Field(string name)
    {
        return typeof(SpiceStageSyncCore).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
    }
    void Expect(byte stage, uint report, uint state, float timer, string label)
    {
        Check(spiceStageSync.Stage == stage &&
            (uint)Field("spiceReportSequence").GetValue(spiceStageSync) == report &&
            (uint)Field("spiceStateSequence").GetValue(spiceStageSync) == state &&
            (float)Field("spiceSendTimer").GetValue(spiceStageSync) == timer, label);
    }
    static byte[] State(byte slot, uint seq, byte stage)
    {
        byte[] p = new byte[12];
        p[5] = slot; p[6] = stage;
        BitConverter.GetBytes(seq).CopyTo(p, 8);
        return p;
    }
    public static int Run()
    {
        var type = typeof(SpiceStageSyncCore);
        foreach (var name in new[] { "spiceStage", "spiceReportSequence", "spiceStateSequence", "spiceSendTimer" })
            Check(Field(name).IsPrivate && Field(name).FieldType.IsPrimitive, "private scalar " + name);
        foreach (var m in type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            Check(!m.IsStatic && (m.ReturnType == typeof(void) || m.ReturnType.IsPrimitive), "no mutable escape");
        Check(!type.GetProperty("Stage").CanWrite, "read-only Stage");
        var a = new EtgMultiplayerPlugin { IsClient = true };
        var b = new EtgMultiplayerPlugin();
        Instance = a;
        a.Expect(0,0,0,0,"defaults");
        a.TickSpice(2f);
        Check(a.sent == 0, "idle");
        a.sessionStarted = true;
        GameManager.Instance.PrimaryPlayer.spiceCount = 8;
        a.TickSpice(0f);
        a.Expect(0,1,0,0.5f,"first report");
        Check(a.sent == 1 && a.last.Length == 12 && BitConverter.ToUInt32(a.last,0) == Magic &&
            a.last[4] == 0xEB && a.last[5] == 2 && a.last[6] == 4 && a.last[7] == 255 &&
            BitConverter.ToUInt32(a.last,8) == 1, "wire");
        a.TickSpice(0.375f);
        a.Expect(0,1,0,0.125f,"not yet");
        a.TickSpice(0.125f);
        a.Expect(0,2,0,0.5f,"exact half second");
        a.applyingRecovery = true;
        a.TickSpice(1.5f);
        a.Expect(0,2,0,0.5f,"blocked publish consumes tick");
        a.applyingRecovery = false;
        a.HandleSpiceState(State(1,4,1));
        a.HandleSpiceState(State(0,0,3));
        a.HandleSpiceState(State(0,0x80000000u,2));
        a.Expect(0,2,0,0.5f,"slot, duplicate zero, signed half");
        a.HandleSpiceState(State(0,3,4));
        a.HandleSpiceState(State(0,3,1));
        a.HandleSpiceState(State(0,2,1));
        a.Expect(4,2,3,0.5f,"duplicate and old");
        Check(SpiceLootCount(null,false) == 4, "client stage");
        a.generationAssemblyOpen = true;
        a.generationSpiceStage = 2;
        Check(SpiceLootCount(null,false) == 2, "generation precedence");
        a.HandleSpiceState(State(0,0x80000002u,3));
        a.HandleSpiceState(State(0,uint.MaxValue,2));
        a.Expect(2,2,uint.MaxValue,0.5f,"max forward");
        a.HandleSpiceState(State(0,0,1));
        a.HandleSpiceState(State(0,uint.MaxValue,4));
        a.Expect(1,2,0,0.5f,"wrap and stale pre-wrap");
        a.HandleSpiceState(State(0,7,3));
        b.Expect(0,0,0,0,"second instance isolated");
        Instance = b;
        b.sessionStarted = true;
        GameManager.Instance.PrimaryPlayer.spiceCount = 1;
        var peer = new Peer();
        b.peers.Add(1,peer);
        b.HandleSpiceState(State(1,1,2), peer);
        b.Expect(3,0,1,0,"host publish");
        Check(b.last[5] == 0 && b.last[6] == 3 && BitConverter.ToUInt32(b.last,8) == 1, "host wire");
        b.HandleSpiceState(State(1,1,4), peer);
        b.HandleSpiceState(State(1,2,1), peer);
        Check(peer.spiceStage == 2 && peer.spiceSequence == 2 && b.sent == 2, "peer monotonic stage");
        a.Expect(3,2,7,0.5f,"independent report and state");
        a.ResetProjected();
        a.Expect(0,0,0,0,"reset all");
        Check(a.generationSpiceStage == 2, "snapshot retained");
        b.Expect(3,0,2,0,"reset isolation");
        b.ResetProjected();
        Check(peer.spiceStage == 0 && peer.spiceSequence == 0, "peer reset");
        Field("spiceReportSequence").SetValue(a.spiceStageSync, uint.MaxValue);
        Field("spiceStateSequence").SetValue(a.spiceStageSync, uint.MaxValue);
        Check(a.spiceStageSync.NextSequence(true) == 0 && a.spiceStageSync.NextSequence(false) == 0,
            "preincrement wrap");
        return checks;
    }
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($harness.Replace('/*PROJECT*/', $members))
$count = [EtgMultiplayerPlugin]::Run()
Write-Output "PASS #2651 src=$($files.Count) externalWrites=0 ref/out=0 mutableEscapes=0 negatives=$($bad.Count) resetOrder=OK receiveOrder=OK C#5 checks=$count"
