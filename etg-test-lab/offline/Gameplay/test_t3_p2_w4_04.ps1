#requires -Version 7
# #2669: source-wide ownership audit and runnable projections, without game assemblies.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$leaseFile = Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBigShotgun.cs'
$combat = Join-Path $src 'Gameplay/Combat'
$names = 'localPlayerShotOwner','sourceClockNetGaps','sourceClockSourceStalls','sourceClockAnomalies','sourceClockRelocations'
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt).GetRoot() }
function Need($ok,$why) { if (!$ok) { throw $why } }
function One($xs,$why) { $v = @($xs); Need ($v.Count -eq 1) "$why : $($v.Count)"; $v[0] }
function Plugin($p) {
    $root = Parse ([IO.File]::ReadAllText($p))
    Need (!$root.ContainsDiagnostics) "$p syntax: $($root.GetDiagnostics())"
    $owners=@($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if($p -ceq $leaseFile){$owners=@($owners | Where-Object { @($_.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerShotSourceClockCore' }).Count -eq 1 })}
    One $owners "plugin owner in $p"
}
function Named($c,$n) { One @($c.Members | Where-Object { $_.Identifier.ValueText -ceq $n }) $n }
$plugin = Plugin $leaseFile
$core = Named $plugin 'PlayerShotSourceClockCore'
$lease = Named $plugin 'PlayerShotOwnerLease'
$view = Named $plugin 'localPlayerShotOwner'
$storage = One @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'playerShotSourceClock' }) 'core per plugin'
Need ($storage.ToString() -ceq 'private readonly PlayerShotSourceClockCore playerShotSourceClock = new PlayerShotSourceClockCore();') 'not one readonly instance per plugin'
Need ($view.ToString() -ceq 'private PlayerShotOwnerLease localPlayerShotOwner { get { return playerShotSourceClock.LocalLease; } }') 'lease facade must only read'
$fields = @(foreach ($m in $core.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        Need (($m.Modifiers.Text -join ' ') -ceq 'private') "non-private or shared: $m"
        foreach ($v in $m.Declaration.Variables) { $v.Identifier.ValueText }
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        Need ($m.Type.ToString() -cin 'long','PlayerShotOwnerLease' -and $m.AccessorList.Accessors.Count -eq 1 -and $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "mutable view: $m"
    } else {
        Need ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $m.ReturnType.ToString() -ceq 'void' -and $m.ParameterList.ToString() -cnotmatch '\b(ref|out)\b') "mutable return or reference: $m"
    }
})
Need (!(Compare-Object $names $fields -CaseSensitive)) 'five private fields'
function Violations($tree,$path) {
    foreach ($tok in $tree.DescendantTokens()) {
        if ($tok.ValueText -cnotin $names) { continue }
        $n = $tok.Parent
        $inside = $path -eq $leaseFile -and $core.Span.Contains($tok.Span)
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and !$inside) { "external declaration $tok"; continue }
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
            if (!($path -eq $leaseFile -and $view.Span -eq $n.Span)) { "unexpected property $tok" }; continue
        }
        if ($n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
        $e = $n
        while ($e.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
            $e.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
            ($e.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax] -and $e.Parent.Expression -eq $e)) { $e = $e.Parent }
        $p = $e.Parent
        if (($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.RefKindKeyword.Text -cin 'ref','out') -or $p -is [Microsoft.CodeAnalysis.CSharp.Syntax.RefExpressionSyntax]) { "ref/out $tok"; continue }
        if (!$inside -and (($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left -eq $e) -or $p.OperatorToken.Text -cin '++','--')) { "external write $tok" }
    }
}
$tools = Join-Path $PSScriptRoot '../../../tools'
. (Join-Path $tools 'test_input_index.ps1')
$files = @(Get-EtgmSourceFile $src)
$pattern = '\b(' + ($names -join '|') + ')\b|\\[uU]'
foreach ($file in $files) {
    $text = [IO.File]::ReadAllText($file.FullName)
    if ($text -cnotmatch $pattern) { continue } # cannot contain an identifier, including a Unicode escape
    $bad = @(Violations (Parse $text) $file.FullName)
    Need (!$bad.Count) "$file : $bad"
}
$neg = 'p.localPlayerShotOwner=null;','++p.sourceClockNetGaps;','p.sourceClockSourceStalls--;','p.sourceClockAnomalies+=1;',
    'F(ref p.sourceClockRelocations);','F(out p.localPlayerShotOwner);','p.localPlayerShotOwner.floor=3;'
foreach ($s in $neg) {
    Need (@(Violations (Parse "class Bad {void M() {$s}}") 'negative').Count -eq 1) "missed negative control: $s"
}
$shots = Plugin (Join-Path $combat 'EtgMultiplayerPlayerShots.cs')
$projectiles = Plugin (Join-Path $combat 'EtgMultiplayerProjectiles.cs')
$selector = @{ Source=$src; Domain='Projectiles'; TypeName='EtgMultiplayer.ProjectileSnapshotRouter'; TypeFile='EtgMultiplayerProjectileSnapshotRoute.cs' }
$route = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration(
    (& (Join-Path $tools 'extract_product_members.ps1') @selector))
$routerNames = 'RecordAnomaly','RecordGap','RecordRelocation'
$interface = Named $route 'IRuntime'
$targets = Plugin (Join-Path $combat 'EtgMultiplayerPlayerProjectileTargets.cs')
$routerContract = $(foreach ($n in $routerNames) { (Named $interface $n).ToString() }) -join [Environment]::NewLine
$routerAdapter = $(foreach ($n in $routerNames) {
    $m = Named $targets $n
    Need ($m.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'ProjectileSnapshotRouter.IRuntime' -and
        $m.Body.Statements.Count -eq 1 -and $m.Body.Statements[0].ToString() -cmatch "^playerShotSourceClock\.$n\(") "wrong router adapter $n"
    $m.ToString()
}) -join [Environment]::NewLine
function ResetStep($method,$call,$prev,$next) {
    $stmts = @($method.Body.Statements | ForEach-Object { $_.ToString() })
    $steps = @($stmts | Where-Object { $_.Contains('playerShotSourceClock.') })
    Need ($steps.Count -eq 1 -and $steps[0] -ceq $call) "$($method.Identifier) wrong reset command"
    $i = [array]::IndexOf($stmts,$call)
    Need ($i -gt 0 -and $stmts[$i-1].Contains($prev) -and $stmts[$i+1] -ceq $next) "$call reset ordering"
    $call
}
$drop = ResetStep (Named $shots 'ClearPlayerShotState') 'playerShotSourceClock.RevokeLocalLease();' 'playerShotSourceOffset[i].Reset();' 'localPlayerShots.Clear();'
$zero = ResetStep (Named $projectiles 'ClearProjectileState') 'playerShotSourceClock.ResetCounters();' 'captureLedger.ResetShapeRejections();' 'sourceClockDiagnostics.Reset();'
$prepare = Named $plugin 'PrepareLocalPlayerShotOwner'
$port = Named $plugin 'PlayerShotLeasePort'
$portMembers = @(
    (One @($port.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'p' }) 'lease port owner').ToString()
    foreach ($n in 'PlayerShotLeasePort','Started','Session','Epoch','Lifetime','Client','Host','Floor','Slot','Blocked','Local','LocalBinding','Bind') {
        (Named $port $n).ToString()
    }
) -join [Environment]::NewLine
$portMembers = $portMembers.Replace('EtgMultiplayerPlugin','ShotClock04')
$leasePolicyFile = One @($files | Where-Object Name -ceq 'EtgMultiplayerPlayerShotLease.cs') 'lease policy'
$counterFile = One @($files | Where-Object Name -ceq 'EtgMultiplayerPlayerShotLifecycleCountersCore.cs') 'lease timer'
$leaseIndex = New-TestInputIndex -SourceFiles @($leaseFile,$leasePolicyFile.FullName,$counterFile.FullName)
$preparePolicy = (Get-TestMember -Index $leaseIndex -TypeName 'EtgMultiplayer.PlayerShotLeasePolicy' -Kind Method -Name PrepareLocalPlayerShotOwner).Source
$preparePolicy = $preparePolicy.Replace('Port p','PlayerShotLeasePort p').Replace('Lease lease','PlayerShotOwnerLease lease')
$timer = (Get-TestMember -Index $leaseIndex -Id 'T:EtgMultiplayer.PlayerShotLifecycleCountersCore').Source
$portAccessor = Named $plugin 'ShotLeasePort'
$ps = One @($shots.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandlePlayerShots' -and $_.ParameterList.Parameters.Count -eq 3 -and $_.ParameterList.Parameters[1].Identifier.ValueText -ceq 'acceptedRows' }) 'player snapshot'
$pr = Named $route 'Receive'
function Branch($method,$condition) {
    $ifs = @($method.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq $condition })
    Need ($ifs.Count -ge 1) "missing branch: $condition"
    $ifs[0].ToString()
}
$pb = Branch $ps '!SourceClock.Legacy'
$rb = Branch $pr '!SourceClock.Legacy'
$prow = Branch $ps '!firstSample && SourceClock.IsFutureSampleAnomaly(mappedSource, shot.clock.DisplayTime, receivedAt)'
$rrow = Branch $pr 'relocated'
foreach ($pair in @(@($ps,$pb,$prow,'playerShotSourceClock\.\w+\('),@($pr,$rb,$rrow,'runtime\.Record(?:Anomaly|Gap|Relocation)\('))) {
    $all = [regex]::Matches($pair[0].ToString(),$pair[3]).Value -join ','
    $used = [regex]::Matches(($pair[1]+$pair[2]),$pair[3]).Value -join ','
    Need ($all -and $all -ceq $used) 'projection skipped a clock accounting site'
}
$code = @"
using System;
using System.Collections.Generic;
static class ProjectileSnapshotRouter { internal interface IRuntime { $routerContract } }
public class ShotClock04 : ProjectileSnapshotRouter.IRuntime {
    $routerAdapter
    internal struct PlayerShotLeasePort { $portMembers }
    static class PlayerShotLeasePolicy { $preparePolicy }
    $portAccessor
    $timer
    readonly PlayerShotLifecycleCountersCore playerShotLifecycleCounters=new PlayerShotLifecycleCountersCore();
    internal class Peer {}
    internal struct PeerHandle { public int id; }
    $lease
    $core
    $storage
    $view
    bool sessionStarted, IsClient, ClientRecoveryBlocked;
    Guid wireSessionId = Guid.NewGuid(); uint sessionEpoch = 1, binding = 9;
    int myFloor=2,hostFloorCounter=3,mySlot=1;
    object playerShotLifetime = new object(); PeerHandle manualPeer;
    float playerShotTimer { get { return playerShotLifecycleCounters.SnapshotDelay; } set { playerShotLifecycleCounters.ArmSnapshots(value); } }
    List<int> localPlayerShots=new List<int>(),pendingPlayerShotReplays=new List<int>(),pendingPlayerShotEnds=new List<int>();
    uint LocalOriginBinding() { return binding; }
    $prepare
    void ClearShots() { $drop }
    void ClearProjectiles() { $zero }
    class Offset {
        public bool ok=true; public byte gap; public int classified;
        public bool Observe(uint s,float a,uint seq){return ok;}
        public byte Classify(uint s,float a){classified++;return gap;}
        public float Map(uint s){return s;}
    }
    class ProjectileState { public Offset projectileSourceOffset=new Offset(); }
    ProjectileState projectilesState=new ProjectileState();
    Offset[] playerShotSourceOffset={new Offset()};
    static class SourceClock {
        public static bool Legacy;
        public static bool IsFutureSampleAnomaly(float t,float d,float a){return t>10;}
    }
    static class Time {public const float unscaledTime=10;}
    static class ProjectileMotionHistory {public const float Delay=1;}
    class Clock {public float DisplayTime;public void Relocate(float t){} public void Anomaly(){} }
    class Sample {public Clock clock=new Clock();public bool relocateFrame;}
    int projectileAccepted;
    bool PlayerBatch(){uint sourceMillis=0,sequence=1;float receivedAt=0,mappedSource=0;int slot=0; $pb return true;}
    void ProjectileBatch(){ProjectileSnapshotRouter.IRuntime runtime=this;uint sourceMillis=0,sequence=1;float arrivedAt=0,mappedTime=0; $rb projectileAccepted++;}
    bool PlayerRow(bool firstSample,bool future){var shot=new Sample();float mappedSource=future?20:0,receivedAt=0;
        for(int i=0;i<1;i++){ $prow return true; } return false;}
    bool ProjectileRow(bool relocated,bool firstSample,bool future){ProjectileSnapshotRouter.IRuntime runtime=this;var state=new Sample();float mappedTime=future?20:0,arrivedAt=0;
        for(int i=0;i<1;i++){ $rrow return true; } return false;}
    static int checks;
    static void Check(bool b,string reason){checks++;if(!b)throw new Exception(reason);}
    void Counts(long n,long s,long a,long r){var c=playerShotSourceClock;
        Check(c.NetGaps==n && c.SourceStalls==s && c.Anomalies==a && c.Relocations==r,
            "counts: "+c.NetGaps+"/"+c.SourceStalls+"/"+c.Anomalies+"/"+c.Relocations+" expected "+n+"/"+s+"/"+a+"/"+r);}
    void Renew(){var old=localPlayerShotOwner;
        localPlayerShots.Add(0);pendingPlayerShotReplays.Add(0);pendingPlayerShotEnds.Add(0);playerShotTimer=2;
        Check(PrepareLocalPlayerShotOwner(),"valid lease rejected");var l=localPlayerShotOwner;
        Check(l!=null && !Object.ReferenceEquals(l,old) && l.session==wireSessionId && l.epoch==sessionEpoch &&
            l.floor==(IsClient?myFloor:hostFloorCounter) && l.slot==(IsClient?mySlot:0) && l.binding==binding &&
            l.lifetime==playerShotLifetime && l.client==IsClient && l.host.Equals(manualPeer),"lease identity");
        Check(localPlayerShots.Count==0 && pendingPlayerShotReplays.Count==0 && pendingPlayerShotEnds.Count==0 && playerShotTimer==0,"replacement cleanup");}
    void LeaseCases(){ Check(!PrepareLocalPlayerShotOwner(),"session not started");sessionStarted=true;
        var s=wireSessionId;wireSessionId=Guid.Empty;Check(!PrepareLocalPlayerShotOwner(),"empty session");wireSessionId=s;
        sessionEpoch=0;Check(!PrepareLocalPlayerShotOwner(),"zero epoch");sessionEpoch=1;
        binding=0;Check(!PrepareLocalPlayerShotOwner(),"zero binding");binding=1;
        hostFloorCounter=-1;Check(!PrepareLocalPlayerShotOwner(),"invalid floor");hostFloorCounter=3; Renew();
        var old=localPlayerShotOwner;localPlayerShots.Add(1);playerShotTimer=1;
        Check(PrepareLocalPlayerShotOwner() && old==localPlayerShotOwner && localPlayerShots.Count==1 && playerShotTimer==1,"reuse");
        wireSessionId=Guid.NewGuid();Renew();sessionEpoch++;Renew();hostFloorCounter++;Renew();binding++;Renew();
        playerShotLifetime=new object();Renew();IsClient=true;Renew();myFloor++;Renew();mySlot++;Renew();
        manualPeer.id++;Renew();old=localPlayerShotOwner;mySlot=0;Check(!PrepareLocalPlayerShotOwner() && old==localPlayerShotOwner,"client seat zero");
        mySlot=2;ClientRecoveryBlocked=true;Check(!PrepareLocalPlayerShotOwner() && old==localPlayerShotOwner,"blocked client");ClientRecoveryBlocked=false;}
    void SnapshotCases(){var p=playerShotSourceOffset[0];var r=projectilesState.projectileSourceOffset;
        SourceClock.Legacy=true;p.ok=false;r.ok=false;Check(PlayerBatch(),"legacy shot");ProjectileBatch();Counts(0,0,0,0);
        Check(projectileAccepted==1 && p.classified==0 && r.classified==0,"legacy bypass");SourceClock.Legacy=false;
        Check(!PlayerBatch(),"shot clock rejection");Counts(0,0,1,0);ProjectileBatch();Counts(0,0,2,0);
        Check(projectileAccepted==1 && p.classified==0 && r.classified==0,"rejected before classification");p.ok=r.ok=true;
        p.gap=1;r.gap=2;Check(PlayerBatch(),"shot net gap");Counts(1,0,2,0);ProjectileBatch();Counts(1,1,2,0);
        p.gap=2;r.gap=1;Check(PlayerBatch(),"shot stall");Counts(1,2,2,0);ProjectileBatch();Counts(2,2,2,0);
        p.gap=0;r.gap=255;Check(PlayerBatch(),"ordinary gap");ProjectileBatch();Counts(2,2,2,0);
        Check(PlayerRow(true,true) && PlayerRow(false,false) && !PlayerRow(false,true),"player future anomaly");Counts(2,2,3,0);
        Check(ProjectileRow(false,true,true) && ProjectileRow(false,false,false) && !ProjectileRow(false,false,true),"projectile future anomaly");Counts(2,2,4,0);
        Check(ProjectileRow(true,false,true),"relocation precedes future check");Counts(2,2,4,1);}
    public static int Run(){var a=new ShotClock04();var b=new ShotClock04();a.Counts(0,0,0,0);b.Counts(0,0,0,0);
        Check(a.localPlayerShotOwner==null && b.localPlayerShotOwner==null,"initial lease");
        a.LeaseCases();a.SnapshotCases();b.Counts(0,0,0,0);Check(b.localPlayerShotOwner==null,"lease isolation");
        b.sessionStarted=true;b.Renew();var bl=b.localPlayerShotOwner;b.playerShotSourceClock.RecordRelocation();
        var al=a.localPlayerShotOwner;a.ClearProjectiles();a.Counts(0,0,0,0);Check(a.localPlayerShotOwner==al,"projectile reset revoked lease");
        a.SnapshotCasesAfterReset();a.ClearShots();Check(a.localPlayerShotOwner==null,"shot reset didn't revoke");a.Counts(1,1,1,1);
        a.ClearProjectiles();a.Counts(0,0,0,0);b.Counts(0,0,0,1);Check(bl==b.localPlayerShotOwner,"other lease mutated");
        return checks;}
    void SnapshotCasesAfterReset(){playerShotSourceClock.RecordGap(1);playerShotSourceClock.RecordGap(2);
        playerShotSourceClock.RecordAnomaly();playerShotSourceClock.RecordRelocation();}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0219,0162'
$n = [ShotClock04]::Run()
"PASS T3-P2-W4-04: src=$($files.Count) fields=$($fields.Count) externalWrites=0 refOut=0 mutableCollectionEscapes=0 negative=$($neg.Count) C#5 runtimeChecks=$n (CoreCLR; no game)"
