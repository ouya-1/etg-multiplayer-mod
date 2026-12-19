#requires -Version 7
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) src
function Source($leaf) { [IO.File]::ReadAllText(@(Get-ChildItem $src -Recurse -Filter $leaf)[0].FullName) }
# Import the in-memory C#5 compiler helper, without executing any legacy test.
$compiler = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot '../Gameplay/test_track_n3_state.ps1'),[ref]$null,[ref]$null)
$fn = $compiler.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq 'Invoke-N3Fixture'},$true)
. ([scriptblock]::Create($fn.Extent.Text))
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree($s) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$cs5)
    if (@($t.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Invalid C#5: $($t.GetDiagnostics())" }
    return $t.GetRoot()
}
function Member($tree,$name) {
    $m = @($tree.DescendantNodes() | Where-Object { ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name })
    if ($m.Count -ne 1) { throw "Expected exactly one declaration of $name; got $($m.Count)" }
    return $m[0].ToString()
}
$service = Source EtgMultiplayerGhostShots.cs
$hostCode = Source EtgMultiplayerGhostDamage.cs
$st = Tree $service
$ht = Tree $hostCode
if ($service -notmatch 'internal static class GhostShotReplication' -or $service -match 'partial class EtgMultiplayerPlugin') { throw 'standalone service missing' }
foreach ($must in 'body.OnCollision = GhostShotCollision;', 'finally { ghostDamageTarget = null; }','private readonly GhostShotState ghostShotState','private readonly GhostShotReceiveSequenceCore ghostShotReceiveSequence') {
    if (!$hostCode.Contains($must)) { throw "Lost host anchor: $must" }
}
if (!(Member $st CreateGhostShotView).Contains('host.BindGhostShotCollision(shot.body);')) { throw 'native callback not bound through original host' }
# Project only the Unity prefab/physics boundary; all lifecycle, tick, dispatch, owner checks and wire code are production.
$service = $service.Replace((Member $st CreateGhostShotView),'internal static void CreateGhostShotView(EtgMultiplayerPlugin host, GhostShot shot, bool physical) { host.MakeTestView(shot, physical); }')
$service = $service.Replace((Member $st GhostShotCollision),'')
$service = $service -replace '(?m)^.*private static readonly MethodInfo GhostShotAimMethod.*$',''
foreach ($name in 'BindGhostShotCollision','ApplyGhostShotDamage','GhostShotColor','GhostShotCollision','IsGhostDamage','GhostFinalDamageAllowed','GhostFinalDamageTranspiler') {
    $hostCode=$hostCode.Replace((Member $ht $name),'')
}
$hostCode=$hostCode.Replace('private HealthHaver ghostDamageTarget;','')
$fixture=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Gameplay/GhostShotDeliveryTests.cs'))
$alias='using GhostShot = EtgMultiplayer.GhostShotReplication.GhostShot;'
$fixture=$alias+[Environment]::NewLine+$fixture.Replace('private void CreateGhostShotView(','internal void MakeTestView(').Replace('public const uint Magic','public const byte Revision = 255; public const uint Magic')
$oldInput=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Gameplay/test_plan_2311_w1_g1_ghost_shots.ps1'))
$a=$oldInput.IndexOf('using System;')
$b=$oldInput.IndexOf('namespace EtgMultiplayer',$a)
if ($a -lt 0 -or $b -le $a) { throw 'missing Unity input-only stubs' }
$inputStubs=$oldInput.Substring($a,$b-$a)
$protocol=Tree (Source EtgMultiplayerProtocol.cs)
$seq=($protocol.DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'IsNewer' -and $_.Parent.Identifier.ValueText -ceq 'SourceTickCodec' }).ToString()
$ops=@'
using System;
using System.Collections.Generic;
namespace HarmonyLib { }
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    private bool localDowned=true, CheckpointLocalBlocked=false;
    private CoopLife localVitals=new CoopLife();
    private object manualPeer=new object();
    private BraveInput input=new BraveInput();
    private bool LocalVitalsReady(){return true;}
    private static bool BackgroundInputGuardActive(){return false;}
    private bool TryGetBraveInput(PlayerController p,out BraveInput b){b=input;return true;}
    private uint LocalOriginBinding(){return 1u;}
    private bool CoopSlotConnected(int slot){return coopLives.ContainsKey(slot);}
    private void SendWorldPacket(byte[] p,object target){sentPackets.Add(p);}
    public static int VerifyW19(){
        if(Main()!=0 || checks!=48) throw new Exception("delivery matrix");
        Guid identity = Guid.NewGuid(); var c=Peer(true,identity,1);
        BraveTime.DeltaTime=0f; c.TickGhostShots(0f);
        Check(c.sentPackets.Count==1,"initial emit");
        BraveTime.DeltaTime=.19f; c.TickGhostShots(0f);
        Check(c.sentPackets.Count==1,"0.19 gate");
        BraveTime.DeltaTime=.2f-c.ghostShotState.ghostShotTime; c.TickGhostShots(0f);
        Check(c.ghostShotState.ghostShotTime==.2f && c.sentPackets.Count==2,"exactly 0.2 emits");
        BraveTime.DeltaTime=.001f; c.TickGhostShots(0f);
        Check(c.sentPackets.Count==2,"next cooldown begins immediately");
        var h=Peer(false,identity,1); var i=new GhostShotIntent{Episode=1,RequestSequence=4294967200u,Angle=-17.25f};
        byte[] ib=GhostShotWire.BuildIntent(255,i); var ir=GhostShotWire.ReadIntent(ib);
        Check(ir.Episode==i.Episode && ir.RequestSequence==i.RequestSequence && ir.Angle==i.Angle,"intent bits");
        i.RequestSequence=1; h.AcceptGhostShotIntent(2,i,23);h.coopLives[1].downed=false;h.AcceptGhostShotIntent(1,i,23);
        Check(h.physicalCreates==0,"absent or live cannot author ghost shot");
        h.coopLives[1].downed=true;h.AcceptGhostShotIntent(1,i,23);h.AcceptGhostShotIntent(1,i,23);h.AcceptGhostShotIntent(1,i,24);
        Check(h.physicalCreates==2,"binding changes reset per-seat intent watermark");
        var f=new GhostShotFrame{Id=1234u,Slot=1,Episode=1,RequestSequence=2147483670u,X=-19.5f,Y=7.25f,Angle=-39.75f,Age=.625f};
        var fs=new List<GhostShotFrame>{f}; var p=GhostShotWire.BuildState(255,17,fs); var fr=GhostShotWire.ReadStateFrame(p,0);
        Check(BitConverter.ToUInt32(p,8)==17 && fr.Id==f.Id && fr.Slot==f.Slot && fr.Episode==f.Episode && fr.RequestSequence==f.RequestSequence && fr.X==f.X && fr.Y==f.Y && fr.Angle==f.Angle && fr.Age==f.Age,"all state fields round-trip");
        var end=new GhostShotTerminal{SampleSequence=17,Id=f.Id,Slot=1,X=-101.25f,Y=212.5f,Outcome=GhostShotWire.Blocked};
        byte[] ep=GhostShotWire.BuildEnd(255,end);var er=GhostShotWire.ReadEnd(ep);
        Check(er.Id==end.Id && er.SampleSequence==17 && er.Slot==1 && er.X==end.X && er.Y==end.Y && er.Outcome==end.Outcome,"terminal round-trip");
        c.HandleGhostShotEnd(ep);c.HandleGhostShotState(p);
        Check(c.visualCreates==0,"end-before-frame same sequence tombstone");
        f.Id++;fs[0]=f;c.HandleGhostShotState(GhostShotWire.BuildState(255,16,fs));
        Check(c.visualCreates==0,"older rejected");
        c.HandleGhostShotState(GhostShotWire.BuildState(255,17,fs));
        Check(c.visualCreates==1,"equal distinct shard allowed");c.ClearGhostShots(2);
        Check(c.ghostShotState.ghostShots.Count==1,"other seat unaffected");c.ClearGhostShots(1);
        Check(c.ghostShotState.ghostShots.Count==0,"target seat cleared");
        Console.WriteLine("W19-02 checks="+checks+" failures="+failures);return failures==0?0:1;
    }
}
public static class W19GhostMain {public static int Main(){return EtgMultiplayerPlugin.VerifyW19();}}
}
'@
$code=@($service,$hostCode,$fixture,$inputStubs,$ops,"namespace EtgMultiplayer { public static class SourceTickCodec { $seq } }",(Source EtgMultiplayerGhostShotWire.cs),(Source EtgMultiplayerProjectileWire.cs),(Source EtgMultiplayerPacketSlice.cs))
$r=Invoke-N3Fixture $code 'EtgMultiplayer.W19GhostMain'
$r.Lines
if($r.ExitCode -ne 0){throw 'ghost shot regression'}
