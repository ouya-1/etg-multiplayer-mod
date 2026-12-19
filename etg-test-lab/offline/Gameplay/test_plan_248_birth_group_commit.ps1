# Exercise the production ledger and tick/admission loops, replacing only Unity operations.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$policy = Get-Content -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBirthGroupPolicy.cs') -Raw -Encoding UTF8
# Rebind the same receiver loops to their standalone production owner.
# Normalize only the fixture's existing native prepare/commit and lease-send seams.
$live = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileBirthRuntime.cs'))
$hostSource = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerEnemyProjectileSpeed.cs'))
if ($live -cnotmatch 'internal static class ProjectileBirthGroupFlow\b' -or
    $hostSource -cnotmatch 'ProjectileBirthGroupFlow\.CommitBirthGroupBatch\(this, key, now, releaseUnprepared, ref frameCommitted\)' -or
    $hostSource -cnotmatch 'internal bool CreatePrepared\(NetworkProjectile state\) \{ return owner\.CreateRemoteProjectileCore\(state, true\); \}') {
    throw 'Birth receive service or native boundary changed'
}
$a = $live.IndexOf('internal static void TickBirthGroups(BirthHost host)',[StringComparison]::Ordinal)
$b = $live.IndexOf('private static bool CommitPreparedGroupMember(BirthHost host, NetworkProjectile state, float now)',[StringComparison]::Ordinal)
if ($a -lt 0 -or $b -le $a) { throw 'Expected birth receiver operation span' }
$tick = $live.Substring($a,$b-$a)
$tick = $tick.Replace('EtgMultiplayerProjectilesState projectilesState = host.State;', '').Replace('projectilesState.', '').
    Replace('BirthHost.NowMs()', 'Time.unscaledTime * 1000.0').Replace('BirthHost.Now', 'Time.unscaledTime').
    Replace('host.CommitWithLeaseDeferral(', 'CommitBirthGroupBatch(').Replace('host.CreatePrepared(state)', 'CreateRemoteProjectileCore(state, true)').
    Replace('host.ReturnState(', 'ReturnClientNetworkProjectile(').Replace('AbandonPreparedProjectile(host, ', 'AbandonPreparedProjectile(').
    Replace('CommitPreparedGroupMember(host, ', 'CommitPreparedGroupMember(').
    Replace('CommitBirthGroupMembers(host, ', 'CommitBirthGroupMembers(').Replace('PrepareBirthGroupMembers(host, ', 'PrepareBirthGroupMembers(').
    Replace('PrepareRemoteProjectile(host, ', 'PrepareRemoteProjectile(').
    Replace('BirthGroupTraceRecord(projectilesState, ', 'BirthGroupTraceRecord(').
    Replace('ReleaseBirthGroupMember(projectilesState, ', 'ReleaseBirthGroupMember(').
    Replace('EtgMultiplayerProjectilesState projectilesState, ', '').
    Replace('(BirthHost host, ', '(').Replace('(BirthHost host)', '()').
    Replace('private static ', 'private ').Replace('internal static ', 'private ')
$ledgerSource=[IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileCaptureLedgerCore.cs'))
$ledgerParts = foreach($name in @('birthGroupLastCreateDeferred','birthGroupPrepareFailures','CreationDeferred','BeginPrepare','DeferCreation','RecordPrepareFailure')){
    $hit=@([regex]::Matches($ledgerSource,'(?m)^        (?:private|internal)\s+[^\r\n]*?\b'+$name+'\b[^\r\n]*').Value |
        Where-Object {$_ -cmatch ('^\s*(private|internal)\s+\w+\s+(?:[\w,\s]+,\s+)?'+$name+'\b')})
    if($hit.Count -ne 1){throw "Expected one real capture ledger member: $name"}
    $hit[0]
}
$tick += "private sealed class ProjectileCaptureLedgerCore { $($ledgerParts -join [Environment]::NewLine) }"
$router=[IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileSnapshotRoute.cs'))
function Select-FirstBirthBranch([string]$source) {
    $options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $node=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options).GetRoot()
    $method=@($node.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'Receive' -and $_.Parent.Identifier.ValueText -ceq 'ProjectileSnapshotRouter' })
    if($method.Count -ne 1) { throw 'Expected one production snapshot receiver' }
    $declaration=@($method[0].DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
        $_.Identifier.ValueText -ceq 'groupAction' -and $_.Initializer.Value.ToString() -cmatch '^\s*explicitBirth\s*\?' })
    if($declaration.Count -ne 1) { throw 'Expected one birth membership classification' }
    $block=$declaration[0].Parent.Parent.Parent
    $branch=$block.Parent
    if($branch -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or $branch.Statement -ne $block -or
        ($branch.Condition.DescendantTokens().Text -join '') -cne '!existed'){
        throw 'Production first-birth outer guard is absent or changed'
    }
    $branch
}
$branch=Select-FirstBirthBranch $router
foreach($changed in @(
    $router.Remove($branch.Condition.SpanStart,$branch.Condition.Span.Length).Insert($branch.Condition.SpanStart,'existed'),
    $router.Remove($branch.SpanStart,$branch.Span.Length).Insert($branch.SpanStart,($branch.Statement.Statements -join [Environment]::NewLine))
)){
    $rejected=$false
    try{[void](Select-FirstBirthBranch $changed)}catch{
        if($_.Exception.Message -cne 'Production first-birth outer guard is absent or changed'){throw};$rejected=$true
    }
    if(!$rejected){throw 'Altered/removed production outer guard escaped'}
}
$next=$branch.Parent.Statements[$branch.Parent.Statements.IndexOf($branch)+1]
if($next -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or
   ($next.Condition.DescendantTokens().Text -join '') -cne 'state.projectile==null'){throw 'Unexpected pending publication after the real guard'}
$receive=($branch.ToString() + [Environment]::NewLine + $next.WithElse($null).ToString()).Replace('projectilesState.','').
    Replace('runtime.TraceBirth(id, sourceMillis)', 'BirthGroupTraceRecord(BirthGroupTraceRow.StageReceive, id, sourceMillis, 0, 0, 0)')
$fixture = @'
namespace EtgMultiplayer {
public sealed class BirthGroupCommit248 {
    static class Time { public static float unscaledTime; }
    class NetworkProjectile { public uint id, birthGroupKey; public object projectile; }
    readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
    readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
    readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
    readonly Dictionary<uint, float> visible = new Dictionary<uint, float>();
    readonly List<uint> removedProjectileIds = new List<uint>();
    readonly List<uint> scratchBirthGroupKeys = new List<uint>(), scratchBirthGroupMemberIds = new List<uint>(),
        scratchEvictedMemberIds = new List<uint>();
    int birthGroupOrphanPreparedNullStates, birthGroupOrphanPreparedMissingProjectiles, birthGroupPrepareSpreadFrames;
    int allowance = 512;
    readonly ProjectileCaptureLedgerCore captureLedger=new ProjectileCaptureLedgerCore();
    uint birthGroupCommitBatchKey;
    int birthGroupCommitBatchMembers;
    double birthGroupCommitBatchLastMs,birthGroupCommitBatchMaxMs;
    void ReturnClientNetworkProjectile(NetworkProjectile s) { throw new Exception("unexpected drop"); }
    void AbandonPreparedProjectile(NetworkProjectile s, bool destroy) { throw new Exception("unexpected abandon"); }
    bool CreateRemoteProjectileCore(NetworkProjectile s, bool staged) {
        Check(staged, "prepare requested a visible object");
        if (allowance == 0) { captureLedger.DeferCreation(); return false; }
        allowance--;
        preparedProjectiles.Add(s.id,s);
        s.projectile = new object();
        return true;
    }
    bool CommitPreparedGroupMember(NetworkProjectile s, float now) {
        Check(preparedProjectiles.Remove(s.id), "unprepared member");
        visible.Add(s.id,now);
        birthGroupLedger.NoteCommitted(s.birthGroupKey,s.id,now);
        return true;
    }
    void BirthGroupTraceRecord(byte stage,uint id,uint key,int ordinal,int total,int chunk) {
        if (stage==BirthGroupTraceRow.StageReceive) throw new Exception("late member rejoined group");
    }
    void ReceiveLate(uint sourceMillis,uint id,float now,bool existed=false) {
        Time.unscaledTime=now;
        bool explicitBirth=true;
        NetworkProjectile state=new NetworkProjectile { id=id,birthGroupKey=existed ? 77u : 0u };
        // RECEIVE
        Check(pendingProjectiles[id]==state && state.birthGroupKey==(existed ? 77u : 0u),"late arrival not ordinary pending");
    }
    // PRODUCTION
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    void Add(uint key, int count, int total) {
        Check(birthGroupLedger.NoteSeal(key,total,0f) == BirthGroupLedger.SealAction.Accepted,"seal");
        for (uint i=1; i<=count; i++) {
            uint id=key*1000u+i;
            Check(birthGroupLedger.NoteMember(key,id,0f,true)==BirthGroupLedger.MemberAction.Claim,"claim");
            pendingProjectiles.Add(id,new NetworkProjectile { id=id,birthGroupKey=key });
        }
    }
    void Tick(float now) { Time.unscaledTime=now; TickBirthGroups(); }
    public static void Run() {
        var update=new BirthGroupCommit248();
        update.ReceiveLate(22u,45000u,.01f,true);
        Check(update.birthGroupLedger.OpenGroupCount==0,"existing sample did not enter birth membership");
        foreach (int size in new int[] {1, 64, 128, 129, 160, 512}) {
            BirthGroupCommit248 f=new BirthGroupCommit248();
            f.Add(1,size,size);
            f.Tick(.01f);
            Check(f.visible.Count==size && f.birthGroupLedger.OpenGroupCount==0,"atomic "+size);
            for (uint i=1;i<=size;i++) Check(f.visible[1000+i]==.01f,"frame");
            Check(f.birthGroupLedger.SplitMembers==0 && f.birthGroupLedger.SplitFrames==0,"false split");
        }
        BirthBatchPlan sender=new BirthBatchPlan();
        Check(sender.TryAdd(1,100,true),"source 1");
        uint firstKey=sender.BatchKey;
        sender.ResetBatch();
        Check(sender.TryAdd(2,100,true) && BirthGroupPolicy.IsNewer(sender.BatchKey,firstKey)
            && sender.Count==1,"equal timestamps on distinct source frames");
        BirthGroupCommit248 spread=new BirthGroupCommit248();
        spread.Add(1,160,160);
        for (int tick=1;tick<=4;tick++) {
            spread.allowance=40;
            spread.Tick(tick*.05f);
            Check(spread.visible.Count==(tick==4 ? 160 : 0),"no early presentation");
        }
        BirthGroupCommit248 g=new BirthGroupCommit248();
        g.Add(1,80,80); g.Add(2,60,60); g.Add(3,160,160); g.Add(4,1,1);
        g.Tick(.01f);
        Check(g.visible.Count==80 && g.preparedProjectiles.Count==60,"partial budget");
        g.Tick(.02f);
        Check(g.visible.Count==140 && g.visible[2001]==.02f,"second source frame");
        g.Tick(.03f);
        Check(g.visible.Count==300 && g.visible[3160]==.03f,"exclusive large frame");
        g.Tick(.04f);
        Check(g.visible.Count==301 && g.visible[4001]==.04f,"post-large frame");
        BirthGroupCommit248 slow=new BirthGroupCommit248();
        slow.Add(1,3,3); slow.allowance=2;
        NetworkProjectile last=slow.pendingProjectiles[1003];
        slow.Tick(.01f); slow.Tick(BirthGroupPolicy.PreparationDeadline-.01f);
        Check(slow.visible.Count==0 && slow.preparedProjectiles.Count==2,"hidden before deadline");
        slow.Tick(BirthGroupPolicy.PreparationDeadline);
        Check(slow.visible.Count==2 && slow.birthGroupLedger.OpenGroupCount==0
            && slow.birthGroupLedger.HeldInPendingCount==0 && slow.birthGroupLedger.UnpreparedAtDeadline==1
            && slow.birthGroupLedger.MissingMembers==0 && last.birthGroupKey==0
            && slow.pendingProjectiles[1003]==last,"deadline fallback preserves identity");
        BirthGroupCommit248 blocked=new BirthGroupCommit248();
        blocked.Add(1,128,128); blocked.Add(2,3,3);
        // Populate both prepared subsets before ticking a budget-constrained deadline.
        for (uint i=1;i<=128;i++) blocked.PrepareRemoteProjectile(blocked.pendingProjectiles[1000+i]);
        blocked.PrepareRemoteProjectile(blocked.pendingProjectiles[2001]);
        blocked.Tick(BirthGroupPolicy.PreparationDeadline);
        Check(blocked.visible.Count==128 && blocked.preparedProjectiles.Count==1
            && blocked.birthGroupLedger.HeldInPendingCount==0 && blocked.pendingProjectiles[2003].birthGroupKey==0,
            "deadline releases despite exhausted commit budget");
        blocked.Tick(BirthGroupPolicy.PreparationDeadline+.01f);
        Check(blocked.visible.Count==129 && blocked.birthGroupLedger.OpenGroupCount==0,"deferred subset drains");
        // Fill the frame at the incomplete group's original deadline. The
        // final member comes before the next tick and must not buy another 500ms.
        BirthGroupCommit248 late=new BirthGroupCommit248();
        late.Add(1,128,128); late.Add(2,2,3);
        for (uint i=1;i<=128;i++) late.PrepareRemoteProjectile(late.pendingProjectiles[1000+i]);
        late.PrepareRemoteProjectile(late.pendingProjectiles[2001]);
        late.Tick(.25f);
        Check(late.visible.Count==128 && late.preparedProjectiles.Count==1
            && late.pendingProjectiles[2002].birthGroupKey==0,"incomplete subset deferred");
        late.ReceiveLate(2,2003,.251f);
        late.birthGroupLedger.NoteTombstonedMember(2,2004,.252f,true);
        Check(late.birthGroupLedger.GroupReceivedCount(2)==2 && late.birthGroupLedger.HeldInPendingCount==0
            && late.birthGroupLedger.DecideGroup(2,.253f)==BirthGroupLedger.GroupDecision.CommitPartial,
            "late member/tombstone restarted deadline");
        late.Tick(.26f);
        Check(late.visible.Count==129 && late.visible[2001]==.26f && late.pendingProjectiles.Count==2
            && late.birthGroupLedger.MissingMembers==1 && late.birthGroupLedger.OpenGroupCount==0,
            "timed-out subset must commit next frame");
        BirthGroupCommit248 missing=new BirthGroupCommit248();
        missing.Add(1,1,2); missing.Tick(.01f); missing.Tick(BirthGroupPolicy.SealDeadline);
        Check(missing.visible.Count==1 && missing.birthGroupLedger.MissingMembers==1,"missing member");
        BirthGroupLedger l=new BirthGroupLedger();
        l.NoteMember(1,1,0f,true); l.NoteSeal(1,1,.20f);
        l.NoteSeal(1,1,.40f);
        Check(l.DecideGroup(1,.60f)==BirthGroupLedger.GroupDecision.ContinuePrepare
            && l.DecideGroup(1,.70f)==BirthGroupLedger.GroupDecision.CommitPartial,"seal last timer");
        l.Reset();
        foreach (int n in new int[] {-1,0,513,Int32.MaxValue})
            Check(l.NoteSeal(1,n,0f)==BirthGroupLedger.SealAction.RejectedTotal,"bad seal");
        Check(!BirthGroupPolicy.CanCommitWholeGroup(0,513)
            && !BirthGroupPolicy.CanCommitWholeGroup(1,Int32.MaxValue),"oversize");
        for(uint i=1;i<=512;i++) l.NoteMember(1,i,0f,true);
        Check(l.NoteMember(1,513,0f,true)==BirthGroupLedger.MemberAction.Late
            && l.GroupReceivedCount(1)==512,"unsealed cap");
        Check(l.DecideGroup(1,.25f)==BirthGroupLedger.GroupDecision.CommitUnsealed,"unsealed timeout");
        l.Reset();
        for (uint key=1;key<=32;key++) l.NoteSeal(key,512,0f);
        Check(l.OpenGroupCount==16 && l.OverflowEvictedGroups==16,"group count cap");
        // Evict two ready sets in one receive burst. The 160-member set
        // cannot spend the tail of the first frame or split across two more.
        BirthGroupCommit248 ev=new BirthGroupCommit248();
        ev.Add(1,1,1); ev.Add(2,160,160); ev.Add(3,1,1);
        Check(ev.PrepareBirthGroupMembers(1,0f)==1 && ev.PrepareBirthGroupMembers(2,0f)==160,"eviction setup");
        for (uint k=4;k<=18;k++) ev.Add(k,0,1);
        Check(ev.birthGroupLedger.OverflowEvictedGroups==2 && ev.birthGroupLedger.OverflowEvictedMembers==161
            && ev.birthGroupLedger.OpenGroupCount==16,"nonempty capacity");
        ev.Tick(.01f);
        Check(ev.visible.Count==1 && ev.visible[1001]==.01f && ev.birthGroupLedger.GroupPreparedOutstanding(2)==160,
            "evicted set must defer intact");
        ev.Tick(.02f);
        Check(ev.visible.Count==161 && ev.birthGroupLedger.CommittedMembers==161
            && ev.birthGroupLedger.CommittedGroups==2 && ev.birthGroupLedger.SplitMembers==0
            && ev.birthGroupLedger.SplitFrames==0,"eviction ledger accounting");
        for (uint i=1;i<=160;i++) Check(ev.visible[2000+i]==.02f,"split eviction");
        ev.Tick(.03f);
        Check(ev.visible.Count==162 && ev.visible[3001]==.03f && ev.preparedProjectiles.Count==0,"shared budget");
        BirthGroupCommit248 pressure=new BirthGroupCommit248();
        for (uint k=1;k<=32;k++) {
            pressure.Add(k,2,2);
            pressure.PrepareRemoteProjectile(pressure.pendingProjectiles[k*1000u+1]);
        }
        Check(pressure.birthGroupLedger.NoteMember(33,33001,0f,true)==BirthGroupLedger.MemberAction.Passthrough
            && pressure.birthGroupLedger.OpenGroupCount==16 && pressure.birthGroupLedger.OverflowEvictedGroups==16,
            "bounded eviction backlog");
        pressure.Tick(.01f);
        Check(pressure.visible.Count==48 && pressure.preparedProjectiles.Count==0
            && pressure.birthGroupLedger.HeldInPendingCount==0 && pressure.pendingProjectiles.Count==16,
            "mixed eviction lost or stranded members");
        foreach (NetworkProjectile state in pressure.pendingProjectiles.Values)
            Check(state.birthGroupKey==0,"evicted pending key");
        l.Reset(); l.NoteMember(1,1,0f,true);
        Check(l.NoteSeal(1,1,.25f)==BirthGroupLedger.SealAction.LateIgnored
            && l.DecideGroup(1,.26f)==BirthGroupLedger.GroupDecision.CommitUnsealed,"late seal before tick");
        l.Reset(); l.NoteSeal(1,2,0f); l.NoteMember(1,1,0f,true);
        Check(l.NoteMember(1,2,.25f,true)==BirthGroupLedger.MemberAction.Late
            && l.DecideGroup(1,.26f)==BirthGroupLedger.GroupDecision.CommitPartial,"late ingress before tick");
        l.Reset(); l.NoteSeal(1,3,0f);
        for (uint i=1;i<=3;i++) {
            l.NoteMember(1,i,0f,true); l.NotePrepared(1,i,0f);
        }
        l.NoteCommitted(1,1,.1f);
        for (uint key=2;key<=17;key++) l.NoteSeal(key,1,.15f);
        l.NoteCommitted(1,2,.2f); l.NoteCommitted(1,3,.2f);
        Check(l.SplitMembers==2 && l.SplitFrames==1 && l.CommittedMembers==3,"true split across eviction");
        Console.WriteLine("#248 checks={0}",checks);
    }
}
}
'@
$code = $policy + [Environment]::NewLine + $fixture.Replace('// PRODUCTION',$tick).Replace('// RECEIVE',$receive)
# Trace rows are normally populated by Unity, outside the fixture.
if ($PSVersionTable.PSVersion.Major -ge 7) {
    Add-Type -TypeDefinition $code -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
} else {
    $parameters = New-Object System.CodeDom.Compiler.CompilerParameters
    $parameters.GenerateInMemory = $true
    $parameters.CompilerOptions = '/langversion:5 /nowarn:0649,0414,0169'
    [void]$parameters.ReferencedAssemblies.Add('System.dll')
    Add-Type -TypeDefinition $code -Language CSharp -CompilerParameters $parameters
}
[EtgMultiplayer.BirthGroupCommit248]::Run()
Write-Output 'PASS #248: atomic 1/64/128/129/160/512; nonempty eviction and split accounting; frozen deadline and late pending; source frames and budget; bounded preparation, missing and unsealed; oversized counts.'
