#requires -Version 7
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../../../tools/test_input_index.ps1"

# Shared C# 5 compiler for the two offline, file-free fixture modes.
function New-N2Compilation([string[]]$Sources, [switch]$Exe) {
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = foreach ($s in $Sources) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $options) }
    $refs = foreach ($dll in [IO.Directory]::GetFiles("$PSHOME/ref",'*.dll')) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll)
    }
    $kind = if ($Exe) { 'ConsoleApplication' } else { 'DynamicallyLinkedLibrary' }
    [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('N2', [Microsoft.CodeAnalysis.SyntaxTree[]]$trees,
        [Microsoft.CodeAnalysis.MetadataReference[]]$refs, [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]$kind))
}
function Import-N2Assembly($Compilation) {
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $Compilation.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 10) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}
if ($MyInvocation.InvocationName -eq '.') { return }

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourceFile in Get-EtgmSourceFile (Join-Path $root 'src')) { $byLeaf.Add($sourceFile.Name, $sourceFile.FullName) }
$plan = [ordered]@{
    CannonbalrogSmokeHost = 13,13,'CannonbalrogSmokeHostState'
    CannonbalrogSmokeTransport = 7,7,'CannonbalrogSmokeTransportState'
    DemonWallDeathCapture = 9,8,'DemonWallDeathCaptureState'
    DragunIntroCapture = 3,3,'DragunIntroCaptureState'
    BashelliskDeathCapture = 4,2,'BashelliskDeathCaptureState'
    BashelliskDeathTransport = 4,3,'BashelliskDeathTransportState'
    RatBossRooms = 21,19,'RatRoomCacheState'
}
function Plugin([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,
        [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5))
    if ($tree.GetRoot().ContainsDiagnostics) { throw "Syntax: $name" }
    $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
function Fields($type) {
    $type.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    }
}
. "$PSScriptRoot/restored/test_t3_p3_w7_06.ps1"
. "$PSScriptRoot/test_t3_p3_w11_06.ps1"
function Get-W1308LegacyProjection([string]$name,[string]$capture,[string]$service) {
    $capture=$capture.Replace("`r`n","`n"); $service=$service.Replace("`r`n","`n")
    $a=$capture.IndexOf('        // W13-08: per-plugin transport state and capture publication.'); $b=$capture.IndexOf('        // W13-08: narrow transport port and entry points.'); $e=$capture.IndexOf('        // End W13-08 transport bindings.')
    if($a -lt 0 -or $b -le $a -or $e -le $b -or $service -match 'partial\s+class\s+EtgMultiplayerPlugin') {throw 'W13-08 production ownership'}
    $bindings=$capture.Substring($b+'        // W13-08: narrow transport port and entry points.'.Length,$e-$b-'        // W13-08: narrow transport port and entry points.'.Length)
    $expectedBindings=@'
        internal struct BashelliskTransportPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal BashelliskTransportPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal byte ProtocolRevision { get { return EtgMultiplayerPlugin.ProtocolRevision; } }
            internal Dictionary<ushort, BashelliskDeathStream> bashelliskDeathStreams { get { return owner.bashelliskDeathStreams; } }
            internal BashelliskDeathTransportState bashelliskDeathTransportState { get { return owner.bashelliskDeathTransportState; } }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal AIActor ResolveEnemyResourcePrefab(string guid) { return EtgMultiplayerPlugin.ResolveEnemyResourcePrefab(guid); }
            internal bool TryPosition(int id, AIActor actor, out Vector2 net)
            {
                EnemyState state;
                if (!owner.enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor))
                { net = default(Vector2); return false; }
                net = state.net; return true;
            }
        }
        private void HandleBashelliskDeath(byte[] packet)
        { BashelliskDeathTransport.HandleBashelliskDeath(new BashelliskTransportPort(this), packet); }
        private void TickBashelliskDeathStreams()
        { BashelliskDeathTransport.TickBashelliskDeathStreams(new BashelliskTransportPort(this)); }
        private void ClearBashelliskDeathStreams()
        { BashelliskDeathTransport.ClearBashelliskDeathStreams(new BashelliskTransportPort(this)); }
        private bool TryBeginBashelliskDeathView(int id, AIActor actor)
        { return BashelliskDeathTransport.TryBeginBashelliskDeathView(new BashelliskTransportPort(this), id, actor); }
'@
    if((W1106Tokens ("class Host{"+$bindings+"}")) -cne (W1106Tokens ("class Host{"+$expectedBindings+"}"))) {throw 'W13-08 adapter contracts'}
    if($name -ceq 'BashelliskDeathCapture'){ return $capture.Remove($a,$e+'        // End W13-08 transport bindings.'.Length-$a) }
    $hostMembers=$capture.Substring($a+'        // W13-08: per-plugin transport state and capture publication.'.Length,$b-$a-'        // W13-08: per-plugin transport state and capture publication.'.Length).Replace('internal sealed class','private sealed class')
    $typ=W1106Type $service 'BashelliskDeathTransport'
    if($typ.Modifiers.ToString() -cne 'internal static' -or $typ.Members.Count -ne 6){throw 'W13-08 service shape'}
    $body=($typ.Members | ForEach-Object {$_.ToString()}) -join "`n"
    $body=$body.Replace('internal static void HandleBashelliskDeath(EtgMultiplayerPlugin.BashelliskTransportPort port, byte[] packet)','private void HandleBashelliskDeath(byte[] packet)')
    $body=$body.Replace('internal static void TickBashelliskDeathStreams(EtgMultiplayerPlugin.BashelliskTransportPort port)','private void TickBashelliskDeathStreams()')
    $body=$body.Replace('internal static void ClearBashelliskDeathStreams(EtgMultiplayerPlugin.BashelliskTransportPort port)','private void ClearBashelliskDeathStreams()')
    $body=$body.Replace('internal static bool BashelliskViewRefused(EtgMultiplayerPlugin.BashelliskTransportPort port, int id, string reason)','private bool BashelliskViewRefused(int id, string reason)')
    $body=$body.Replace('internal static bool TryBeginBashelliskDeathView(EtgMultiplayerPlugin.BashelliskTransportPort port, int id, AIActor actor)','private bool TryBeginBashelliskDeathView(int id, AIActor actor)')
    $body=$body.Replace('BashelliskViewRefused(port, ','BashelliskViewRefused(').Replace('EtgMultiplayerPlugin.BashelliskDeathStream','BashelliskDeathStream')
    $body=$body.Replace('Vector2 net;','EnemyState state;').Replace('!port.TryPosition(id, actor, out net)','!enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor)').Replace('FloorToInt(net.','FloorToInt(state.net.')
    $body=$body.Replace('port.','')
    return "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { `n"+$hostMembers+"`n"+$body+"`n} }"
}
# Reverse the W16 move for the historical field/member check only; the runtime
# smoke fixture below compiles the unprojected flow and actual native bindings.
function Get-W1602N2Host($flow,$eyes) {
    $native=W1106Type $eyes EtgMultiplayerPlugin
    $service=W1106Type $flow CannonbalrogSmokeHostFlow
    $bases=': CannonbalrogSmokeTransport.IHost, CannonbalrogSmokeCaptureService.IHost'
    if ($native.BaseList.ToString() -cne ($bases+', CannonbalrogSmokeHostFlow.IHost') -or $service.Members.Count -ne 5) {throw 'W16-02 smoke topology'}
    $a=$eyes.IndexOf('        // CacheCensus enumerates'); $b=$eyes.IndexOf('        object CannonbalrogSmokeHostFlow.IHost.CaptureWorld()')
    if($a -lt 0 -or $b -le $a){throw 'Missing W16-02 smoke holders'}
    $holders=$eyes.Substring($a,$b-$a).Replace('System.Collections.Generic.','').Replace('internal sealed class CannonbalrogSmokeHostState','private sealed class CannonbalrogSmokeHostState')
    $ports=@{}
    foreach($m in $native.Members){if($m.ExplicitInterfaceSpecifier -and $m.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'CannonbalrogSmokeHostFlow.IHost'){ $ports.Add($m.Identifier.ValueText,$m) }}
    $map=[ordered]@{}
    foreach($key in 'Now','FrameId','Epoch','Session','Floor','Revision'){
        $ret=$ports[$key].AccessorList.Accessors[0].Body.Statements
        if($ret.Count -ne 1){throw "Changed smoke $key getter"}
        $map["port.$key"]=$ret[0].Expression.ToString()
    }
    # Only fold this exact De Morgan equivalent. Any native predicate change must fail.
    $capture=$ports['CaptureWorld'].Body.Statements
    if($capture.Count -ne 2 -or $capture[0].ToString() -cne 'var gm = GameManager.Instance;' -or $capture[1].ToString() -cne 'return CanCaptureCannonbalrogSmoke() && gm != null && !gm.IsLoadingLevel && gm.Dungeon != null ? gm.Dungeon : null;'){throw 'Changed smoke world admission'}
    $map['object world = port.CaptureWorld();']=$capture[0].ToString()
    $map['world == null']='!CanCaptureCannonbalrogSmoke() || gm == null || gm.IsLoadingLevel || gm.Dungeon == null'
    $map['state.cannonbalrogSmokeWorld, world']='state.cannonbalrogSmokeWorld, gm.Dungeon'
    $map['state.cannonbalrogSmokeWorld = world;']='state.cannonbalrogSmokeWorld = gm.Dungeon;'
    $loop=$ports['CollectPeers'].Body.Statements
    if($loop.Count -ne 1){throw 'Changed peer admission'}
    $map['port.CollectPeers(state.cannonbalrogSmokePeers);']=$loop[0].ToString().Replace('result.Add(','state.cannonbalrogSmokePeers.Add(')
    foreach($key in 'ClearCaptures','Enter','Exit','Reserve','Settle','Send','Log'){
        $m=$ports[$key]; $stat=$m.Body.Statements
        if($stat.Count -ne 1){throw "Changed smoke $key forwarding"}
        $invoke=$stat[0].Expression
        if($key -cin 'ClearCaptures','Enter','Exit'){$map["port.$key()"]=$invoke.ToString()}
        else{
            if(($invoke.ArgumentList.Arguments.ToString() -replace '\bout ','') -cne (($m.ParameterList.Parameters|ForEach-Object {$_.Identifier.ValueText}) -join ', ')){throw "Changed smoke $key argument order"}
            $map["port.$key"]=$invoke.Expression.ToString()
        }
    }
    if($ports.Count -ne 15){throw "Changed smoke flow port count $($ports.Count)"}
    $checks=@{TickCannonbalrogSmokeSender='CannonbalrogSmokeHostFlow.Tick(this, cannonbalrogSmokeHostState);';ClearCannonbalrogSmokeSender='CannonbalrogSmokeHostFlow.Clear(cannonbalrogSmokeHostState);';LogCannonbalrogSmokeHost='CannonbalrogSmokeHostFlow.Log(this, cannonbalrogSmokeHostState, now);'}
    foreach($key in $checks.Keys){if((W1106Member $native $key).Body.Statements.ToString() -cne $checks[$key]){throw "W16-02 native shell $key"}}
    $map['Clear(state)']='ClearCannonbalrogSmokeSender()'
    $map['Pump(port, state, now)']='PumpCannonbalrogSmokeSender(now)'
    $map['Log(port, state, now)']='LogCannonbalrogSmokeHost(now)'
    $map['state.Capture.']='SmokeCaptureService.'; $map['state.']='cannonbalrogSmokeHostState.'
    $headers=@{Tick='private void TickCannonbalrogSmokeSender()';Pump='private void PumpCannonbalrogSmokeSender(float now)';Log='private void LogCannonbalrogSmokeHost(float now)';Clear='private void ClearCannonbalrogSmokeSender()'}
    $pieces=foreach($key in 'Tick','Pump','Log','ReserveCannonbalrogSmokeWork','SettleCannonbalrogSmokeWork','SendCannonbalrogSmokePacket','Clear'){
        if(!$headers.ContainsKey($key)){(W1106Member $native $key).ToString();continue}
        $body=(W1106Member $service $key).Body.ToString()
        foreach($e in $map.GetEnumerator()){$body=$body.Replace($e.Key,$e.Value)}
        $headers[$key]+' '+$body
    }
    return 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin '+$bases+' {'+[char]10+$holders+($pieces -join [Environment]::NewLine)+'} }'
}
$members = @()
foreach ($name in $plan.Keys) {
    $before, $count, $kind = $plan[$name]
    $folder = if ($name.EndsWith('Transport')) { 'Networking' } elseif ($name -eq 'RatBossRooms') { 'Gameplay/Combat' } else { 'Gameplay/ItemsAndOther' }
    $path = "src/$folder/EtgMultiplayer$name.cs"
    $oldText = git --no-optional-locks -C $root show "f505da08:$path"
    if ($LASTEXITCODE) { throw "Missing baseline: $path" }
    $old = Plugin ($oldText -join [Environment]::NewLine)
    $currentPath = $byLeaf.get_Item("EtgMultiplayer$name.cs")
    $live = [IO.File]::ReadAllText($currentPath)
    if ($name -ceq 'DragunIntroCapture') {
        # The transport controller and its capture-loop IHost now have different owners.
        $transport = [IO.File]::ReadAllText($byLeaf['EtgMultiplayerDragunIntroTransport.cs'])
        $bridge = [IO.File]::ReadAllText($byLeaf['EtgMultiplayerDragunBridge.cs'])
        $live = Get-W1106LegacyProjection -source $live -transport $transport -bridge $bridge
    }
    if ($name -cin 'BashelliskDeathCapture','BashelliskDeathTransport') {
        $live=Get-W1308LegacyProjection $name ([IO.File]::ReadAllText($byLeaf['EtgMultiplayerBashelliskDeathCapture.cs'])) ([IO.File]::ReadAllText($byLeaf['EtgMultiplayerBashelliskDeathTransport.cs']))
    }
    if($name -ceq 'CannonbalrogSmokeHost' -and $live.Contains('internal static class CannonbalrogSmokeHostFlow')){
        $hostFlow=$live; $nativeEyes=[IO.File]::ReadAllText($byLeaf['EtgMultiplayerCannonbalrogEyes.cs'])
        $n2ProjectedHost=Get-W1602N2Host $hostFlow $nativeEyes
        $live=$n2ProjectedHost
    }
    $new = Plugin (Get-W706LegacyProjection $name $live)
    $box = $new.Members | Where-Object { $_.Identifier.ValueText -ceq $kind }
    $direct = @(Fields $new)
    $owner = @($direct | Where-Object { $_.Declaration.Type.ToString() -ceq $kind })
    $id = $kind.Substring(0,1).ToLowerInvariant() + $kind.Substring(1)
    $kept = 'demonWallDeathCaptures','bashelliskCaptureGeneration','bashelliskDeathCaptures','bashelliskDeathStreams','ratBossRoomsState','clientMechCameraApplied'
    $original = @(Fields $old)
    $moved = @($original | Where-Object { $_.Declaration.Variables[0].Identifier.ValueText -cnotin $kept })
    if (@($original.Declaration.Variables).Count -ne $before -or @($direct.Declaration.Variables).Count -ne ($before-$count+1) -or
        $box.Modifiers.ToString() -cne 'private sealed' -or @($box.Members.Declaration.Variables).Count -ne $count -or
        $owner.Count -ne 1 -or $owner[0].Modifiers.ToString() -cne 'private readonly' -or
        $owner[0].Declaration.Variables.ToString() -cne "$id = new $kind()") { throw "Ownership: $name" }
    $expected = $moved | ForEach-Object { $_.ToString() -creplace '^private ', 'public ' }
    if ((($expected -join '') -replace '\s','') -cne (($box.Members.ToString()) -replace '\s','')) { throw "Field order or defaults: $name" }
    $beforeMembers = foreach ($m in $old.Members) {
        if ($m -eq $moved[0]) { $owner[0].ToString() }
        if ($m -notin $moved) {
            $expectedMember=$m.ToString()
            if ($name -ceq 'RatBossRooms') {
                if ($expectedMember -ceq 'private bool clientMechCameraApplied;') {
                    $leaseCore=$new.Members | Where-Object { $_.Identifier.ValueText -ceq 'RatMechCameraLeaseCore' }
                    $leaseView=$new.Members | Where-Object { $_.Identifier.ValueText -ceq 'clientMechCameraApplied' }
                    $leaseField=$direct | Where-Object { $_.Declaration.Type.ToString() -ceq 'RatMechCameraLeaseCore' }
                    if (($leaseCore.DescendantTokens().Text -join '') -cne 'privatesealedclassRatMechCameraLeaseCore{privateboolclientMechCameraApplied;internalboolApplied{get{returnclientMechCameraApplied;}}internalboolTryAcquire(){if(clientMechCameraApplied)returnfalse;clientMechCameraApplied=true;returntrue;}internalboolTryRelease(){if(!clientMechCameraApplied)returnfalse;clientMechCameraApplied=false;returntrue;}internalvoidReset(){clientMechCameraApplied=false;}}' -or
                        $leaseField.ToString() -cne 'private readonly RatMechCameraLeaseCore ratMechCameraLease = new RatMechCameraLeaseCore();' -or
                        ($leaseView.DescendantTokens().Text -join '') -cne 'privateboolclientMechCameraApplied{get{returnratMechCameraLease.Applied;}}') {throw 'Rat mech camera lease contract'}
                    $leaseCore.ToString(); $leaseField.ToString(); $leaseView.ToString(); continue
                }
                $expectedMember=$expectedMember.Replace('if (!clientMechCameraApplied)'+[Environment]::NewLine+'                {'+[Environment]::NewLine+'                    clientMechCameraApplied = true;', 'if (ratMechCameraLease.TryAcquire())'+[Environment]::NewLine+'                {')
                $expectedMember=$expectedMember.Replace('if (!clientMechCameraApplied) return;'+[Environment]::NewLine+'            clientMechCameraApplied = false;', 'if (!ratMechCameraLease.TryRelease()) return;')
            }
            $expectedMember
        }
    }
    $afterMembers = foreach ($m in $new.Members) { if ($m -ne $box) { $m.ToString().Replace("$id.",'') } }
    if ($name -cin 'CannonbalrogSmokeHost','DragunIntroCapture','BashelliskDeathCapture','BashelliskDeathTransport') {
        # Members now span two files; compare every C# token, independently of the new indentation.
        $beforeMembers = W1106Tokens ("class Legacy {" + ($beforeMembers -join [Environment]::NewLine) + "}")
        $afterMembers = W1106Tokens ("class Legacy {" + ($afterMembers -join [Environment]::NewLine) + "}")
    }
    if (($beforeMembers -join "\n") -cne ($afterMembers -join "\n")) { throw "Non-state diff: $name" }
    $members += $box.ToString(), $owner[0].ToString()
    if ($name -eq 'RatBossRooms') {
        foreach ($m in $new.Members) {
            if ($m.Identifier.ValueText -cin 'RatMechCameraLeaseCore','clientMechCameraApplied','RatBossRoomsState','PendingRatMouseTrap','HandleRatBossRoomPacket','ReleaseClientMechCamera','ClearRatBossRooms' -or
                ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Declaration.Variables[0].Identifier.ValueText -cin 'ratBossRoomsState','ratMechCameraLease','MaxSyncedMouseTraps')) { $members += $m.ToString() }
        }
    }
}
$fixture = @"
using System;
using System.Collections.Generic;
namespace UnityEngine { class Object { public static void Destroy(object x) {} } }
public class N2 {
$($members -join [Environment]::NewLine)
    class CannonbalrogSmokeSender {} class CannonbalrogSmokeReplay {} class CannonbalrogSmokeStream {}
    struct PeerHandle {} enum SendResult {} class Coroutine {} class Dungeonator { public class Dungeon {} }
    class DragunIntroCapture {} class BasicTrapController {} class ResourcefulRatController {} class RoomHandler {}
    class ResourcefulRatBossRoomController {} class MetalGearRatRoomController {} class GameObject {}
    class ResourcefulRatRewardRoomController {} class BulletPastRoomController {}
    struct RatBossRoomFrame { public uint Sequence; public byte Operation, FlagsOrVariant; }
    static class RatBossRoomWire {
        public const int OperationState=1, OperationMouseTrap=2;
        public static bool TryRead(byte[] data, int magic, int rev, out RatBossRoomFrame frame) {
            frame = new RatBossRoomFrame { Operation=2, Sequence=data[0] }; return true;
        }
    }
    const int Magic=0, ProtocolRevision=255, ZoomLeaseRatMech=1;
    bool IsClient=true, sessionStarted=true, applicationQuitting, clientBossIntro;
    bool EnvironmentSceneReady() { return false; }
    bool TrySpawnClientRatMouseTrap(RatBossRoomFrame f) { throw new Exception("premature spawn"); }
    class Camera { public bool LockToRoom=true; }
    class GameManager { public static GameManager Instance=new GameManager(); public static bool HasInstance=true; public bool IsLoadingLevel; public Camera MainCameraController=new Camera(); }
    class Authority { public bool IsActive; }
    Authority minigameAuthority=new Authority();
    List<int> clientBossFocus=new List<int>();
    bool IsParallelPunchoutActive() { return false; }
    int releases;
    void ReleaseZoomLease(int lease,Camera camera,bool immediate,bool yielded) { if(yielded) throw new Exception("lease"); releases++; }
    static class Projectile { public static void ResetGlobalProjectileDepth() {} }
    static class BasicBeamController { public static void ResetGlobalBeamHeight() {} }
    public static void Run() {
        var a=new N2(); var b=new N2();
        foreach(var f in typeof(N2).GetFields(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance))
            if(f.Name.EndsWith("State") && (f.GetValue(a)==null || f.GetValue(a)==f.GetValue(b))) throw new Exception(f.Name);
        for(byte i=1; i<=65; ++i) { a.HandleRatBossRoomPacket(new byte[]{i}); a.HandleRatBossRoomPacket(new byte[]{i}); }
        var r=a.ratRoomCacheState;
        if(r.clientPendingRatMouseTraps.Count!=65 || r.clientRatMouseTrapSequences.Count!=64 || r.clientRatMouseTrapSequences.Contains(1) ||
            b.ratRoomCacheState.clientRatMouseTrapSequences.Count!=0) throw new Exception("trap dedup");
        if(!a.ratMechCameraLease.TryAcquire() || a.ratMechCameraLease.TryAcquire() || b.clientMechCameraApplied) throw new Exception("camera acquire/isolation");
        a.clientBossFocus.Add(1);
        a.ClearRatBossRooms(); a.ClearRatBossRooms();
        if(a.releases!=1 || a.clientMechCameraApplied || a.clientBossFocus.Count!=0 || GameManager.Instance.MainCameraController.LockToRoom ||
           r.clientPendingRatMouseTraps.Count+r.clientRatMouseTrapSequences.Count+a.ratBossRoomsState.clientRatMouseTrapOrder.Count!=0)
            throw new Exception("camera/trap cleanup");
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/warn:0'
[N2]::Run()
'PASS N2 f505da08: 61 -> 13, 55 fields, 7 boxes, unchanged non-state members, isolation, trap dedup, camera release'

# Compile the exact smoke fixture inputs without the disk harness or engine references.
$smoke = Get-Content "$PSScriptRoot/../../support/game-dll/Gameplay/test_cannonbalrog_smoke.ps1" -Raw
$ast = [scriptblock]::Create($smoke).Ast
function SmokeNode($pattern) {
    $hits = @($ast.EndBlock.Statements | Where-Object { $_.Extent.Text -cmatch $pattern })
    if ($hits.Count -ne 1) { throw "Smoke fixture statement: $pattern" }
    . ([scriptblock]::Create($hits[0].Extent.Text))
}
$project = $root
foreach ($pattern in '^function Resolve-EtgmSrc','^\$paths =','^\$caseIndices =','^\$clockMsCanon =','^\$clockMsText =','^\$clockSecCanon =','^\$mutants =') {
    . SmokeNode $pattern
}
# The smoke source list is data here; resolve relocated fixtures without invoking its game-DLL wrapper.
$fixtureOwners = @{
    'etg-test-lab/offline/Infrastructure/CannonbalrogSmokeCaptureRealApi.cs' = 'etg-test-lab/support/restored-companions/CannonbalrogSmokeCaptureRealApi.cs'
    'etg-test-lab/contracts/CannonbalrogSmokeCodecTests.cs' = 'etg-test-lab/support/CannonbalrogSmokeCodecTests.cs'
    'etg-test-lab/contracts/CannonbalrogSmokeWireTests.cs' = 'etg-test-lab/support/CannonbalrogSmokeWireTests.cs'
    'etg-test-lab/contracts/CannonbalrogSmokeTransportTests.cs' = 'etg-test-lab/support/CannonbalrogSmokeTransportTests.cs'
    'etg-test-lab/offline/Infrastructure/CannonbalrogSmokeCaptureTests.cs' = 'etg-test-lab/support/CannonbalrogSmokeCaptureTests.cs'
}
$sources = foreach ($p in $paths) {
    $live = if ($fixtureOwners.ContainsKey($p)) { $fixtureOwners[$p] } else { $p }
    $inputFile = Get-TestInputPlainItem (Join-Path $root $live)
    [IO.File]::ReadAllText($inputFile.FullName)
}
if($n2ProjectedHost){
    $native=Plugin $nativeEyes; $mark=$nativeEyes.IndexOf('// W16-02: native smoke ports and per-instance storage.')
    if($mark -lt 0){throw 'Smoke adapter boundary'}
    $bindings=$native.Members|Where-Object {$_.SpanStart -gt $mark}|ForEach-Object {$_.ToFullString()}
    $nativeHost='using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin '+$native.BaseList.ToString()+' { '+($bindings -join [Environment]::NewLine)+'} }'
    $sources[23]=$n2ProjectedHost
}
$targets = @($mutants | Where-Object { $_[1] -in 19,23 })
foreach ($mutation in $targets) {
    if ([regex]::Matches($sources[$mutation[1]],[regex]::Escape($mutation[2])).Count -ne 1) { throw "Anchor: $($mutation[0])" }
}
$case = foreach ($i in $caseIndices) {
    if($i -eq 23 -and $n2ProjectedHost){$nativeHost.Replace($clockMsCanon,$clockMsText); $hostFlow}
    else{$sources[$i].Replace($clockMsCanon,$clockMsText)}
}
$asm = Import-N2Assembly (New-N2Compilation $case -Exe)
if ($asm.EntryPoint.Invoke($null,$null)) { throw 'Smoke baseline failed' }
"PASS smoke baseline, $($targets.Count) N2 anchors (mutants not executed)"
