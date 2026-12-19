#requires -Version 7.0
# Isolated Framework64 C# 5 projection: production binding and real PeerHandle;
# AIActor is an identity-only stand-in. No game, network or repository output.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$routes = Join-Path $root 'src/Runtime/EtgDomainRoutes.cs'
$transport = Join-Path $root 'src/Networking/EtgMultiplayerTransport.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Framework64 csc.exe is required' }
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($transport), $opts)
$peer = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PeerHandle' })
if ($peer.Count -ne 1) { throw 'Expected the single production PeerHandle struct' }
$harness = @'
using System;
using System.Net;
internal class AIActor { }
namespace EtgMultiplayer
{
    PEER_HANDLE_DECLARATION

    internal sealed class Probe : IEtgCleanupRoute, IEtgWorldPacketRoute, IEtgEnemyLifecycleRoute
    {
        internal readonly byte[] Packet = new byte[8];
        internal readonly AIActor Actor = new AIActor();
        internal readonly PeerHandle Peer;
        internal readonly bool BroadcastResult;
        internal readonly int[] Order = new int[12];
        internal int Calls, Last;
        internal bool Record, FailRebind;

        internal Probe(int id, bool result) { Peer = new PeerHandle { id = id }; BroadcastResult = result; }
        private void Mark(int tag)
        {
            if (Record) { if (Calls >= Order.Length) throw new Exception("route order or count"); Order[Calls] = tag; }
            Calls++; Last = tag;
        }
        private void PacketIs(byte[] p) { if (!object.ReferenceEquals(p, Packet)) throw new Exception("wrong buffer"); }
        private void PeerIs(PeerHandle p) { if (!p.Equals(Peer)) throw new Exception("wrong peer"); }
        public void OnDisconnect() { Mark(1); }
        public void OnRebind() { Mark(2); if (FailRebind) throw new ApplicationException("rebind fault"); }
        public void OnFloorTransition() { Mark(3); }
        public void OnDestroy() { Mark(4); }
        public void SendWorldPacket(byte[] p, PeerHandle target) { PacketIs(p); PeerIs(target); Mark(5); }
        public bool BroadcastWorldPacket(byte[] p) { PacketIs(p); Mark(6); return BroadcastResult; }
        public void HandleAdmittedUpstream(byte[] p, PeerHandle source) { PacketIs(p); PeerIs(source); Mark(7); }
        public void HandleAdmittedDownstream(byte[] p, PeerHandle source) { PacketIs(p); PeerIs(source); Mark(8); }
        public void TickEnemy(float dt) { if (dt != 0.125f) throw new Exception("wrong dt"); Mark(9); }
        public void EnableEnemy(AIActor actor) { if (!object.ReferenceEquals(actor, Actor)) throw new Exception("wrong actor"); Mark(10); }
        public void SpawnEnemy(byte[] p) { PacketIs(p); Mark(11); }
        public void RetireEnemy(byte[] p) { PacketIs(p); Mark(12); }
    }

    internal static class RouteTest
    {
        static void Check(bool v, string msg) { if (!v) throw new Exception(msg); }
        static void Cycle(EtgDomainRouteBinding b, Probe p)
        {
            b.Cleanup(EtgCleanupReason.Disconnect);
            b.Cleanup(EtgCleanupReason.Rebind);
            b.Cleanup(EtgCleanupReason.FloorTransition);
            b.Cleanup(EtgCleanupReason.Destroy);
            b.SendWorldPacket(p.Packet,p.Peer);
            Check(b.BroadcastWorldPacket(p.Packet) == p.BroadcastResult, "broadcast result");
            b.HandleAdmittedUpstream(p.Packet,p.Peer);
            b.HandleAdmittedDownstream(p.Packet,p.Peer);
            b.TickEnemy(0.125f); b.EnableEnemy(p.Actor); b.SpawnEnemy(p.Packet); b.RetireEnemy(p.Packet);
        }
        static void CheckOrder(EtgDomainRouteBinding b, Probe p)
        {
            p.Calls = 0; p.Record = true;
            Cycle(b,p); p.Record = false;
            Check(p.Calls == 12, "route order or count");
            for (int i = 0; i < 12; i++) Check(p.Order[i] == i+1, "route order or count");
        }
        static void Run()
        {
            EtgDomainRouteBinding a = null, b = null;
            Probe x = new Probe(71,true), y = new Probe(19,false);
            for (int i = 0; i < 3; i++)
            {
                try { EtgDomainRouteBinding.BindOnce(ref a, i == 0 ? null : x, i == 1 ? null : x, i == 2 ? null : x); }
                catch (ArgumentNullException e)
                {
                    Check(a == null && e.ParamName == (i == 0 ? "cleanup" : i == 1 ? "world" : "enemies"), "null publication");
                    continue;
                }
                throw new Exception("null bind accepted");
            }
            EtgDomainRouteBinding.BindOnce(ref a,x,x,x);
            EtgDomainRouteBinding.BindOnce(ref b,y,y,y);
            EtgDomainRouteBinding before = a;
            bool duplicate = false;
            try { EtgDomainRouteBinding.BindOnce(ref a,y,y,y); } catch (InvalidOperationException) { duplicate=true; }
            Check(duplicate && object.ReferenceEquals(a,before) && !object.ReferenceEquals(a,b), "duplicate bind or shared slot");
            CheckOrder(a,x); Check(y.Calls == 0, "cross-instance dispatch");
            CheckOrder(b,y); Check(x.Calls == 12, "cross-instance dispatch");
            bool failed = false;
            x.FailRebind=true;
            try { a.Cleanup(EtgCleanupReason.Rebind); } catch (ApplicationException e) { failed=e.Message=="rebind fault"; }
            Check(failed && x.Calls == 13 && x.Last == 2 && y.Calls == 12, "reason isolation");
            a.Cleanup(EtgCleanupReason.Destroy); x.FailRebind=false;
            Check(x.Last == 4 && x.Calls == 14, "cleanup after fault");
            bool invalid = false;
            try { a.Cleanup((EtgCleanupReason)99); } catch (ArgumentOutOfRangeException) { invalid = true; }
            Check(invalid && x.Calls == 14, "unknown reason");
            for (int i=0; i<8192; i++) Cycle(a,x);
            x.Calls=0; GC.GetAllocatedBytesForCurrentThread();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i=0; i<100000; i++) Cycle(a,x);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(x.Calls==1200000 && y.Calls==12, "hot dispatch count");
            Check(bytes==0, "dispatch allocated: " + bytes);
            Console.WriteLine("Framework64 C#5: 2 instances; 4 cleanup reasons; 1200000 dispatches, 0 B");
        }
        static int Main() { try { Run(); return 0; } catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; } }
    }
}
'@
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('etg-p3b02-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tmp
try {
    $fixture = Join-Path $tmp 'Fixture.cs'
    [IO.File]::WriteAllText($fixture,$harness.Replace('PEER_HANDLE_DECLARATION',$peer[0].ToString()))
    $original = [IO.File]::ReadAllText($routes)
    function Exercise([string]$label,[string]$source,[bool]$negative) {
        $cs = Join-Path $tmp ($label + '.cs')
        $exe = Join-Path $tmp ($label + '.exe')
        [IO.File]::WriteAllText($cs,$source)
        & $csc '/nologo' '/langversion:5' '/optimize+' '/warnaserror+' "/out:$exe" $cs $fixture
        if ($LASTEXITCODE -ne 0) { throw "$label failed to compile: $LASTEXITCODE" }
        $output = & $exe 2>&1 | Out-String
        $ec = $LASTEXITCODE
        if ($negative) {
            if ($ec -ne 1 -or $output.Trim() -cne 'route order or count') { throw "$label wrong rejection ($ec): $output" }
            Write-Output "NEGATIVE rejected: $label"
        } elseif ($ec -ne 0) { throw "$label failed ($ec): $output" } else { $output.Trim() }
    }
    Exercise 'actual' $original $false
    $disconnect = 'case EtgCleanupReason.Disconnect: cleanup.OnDisconnect(); return;'
    $rebind = 'case EtgCleanupReason.Rebind: cleanup.OnRebind(); return;'
    foreach ($anchor in $disconnect,$rebind) {
        if ([regex]::Matches($original,[regex]::Escape($anchor)).Count -ne 1) { throw "Mutation anchor: $anchor" }
    }
    $swapped = $original.Replace($disconnect,$disconnect.Replace('OnDisconnect','OnRebind')).Replace($rebind,$rebind.Replace('OnRebind','OnDisconnect'))
    Exercise 'swapped' $swapped $true
    Exercise 'doubled' ($original.Replace($disconnect,$disconnect.Replace('return;', 'cleanup.OnDisconnect(); return;'))) $true
} finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force
}
