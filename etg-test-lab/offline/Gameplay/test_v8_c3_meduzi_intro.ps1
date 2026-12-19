#requires -Version 7
# C3: pin both sides of the lease transfer and exercise real start/stop methods.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot 'helpers/BossSourceProjection.ps1') -BossProjectionOnly
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path "$PSHOME/$dll.dll" }
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse($text) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$opt)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $tree.GetRoot()
}
function Plugin($node) {
    $node.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
function CountFields($type) {
    $fields=@($type.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    })
    @($fields.Declaration.Variables).Count
}
$boss='src/Gameplay/Combat/EtgMultiplayerBosses.cs'
$body='src/Presentation/EtgMultiplayerMeduziBodyAnimation.cs'
$lease='src/Gameplay/Combat/EtgMultiplayerMeduziIntroCore.cs'
$owner='private readonly MeduziIntroCore meduziIntroCore = new MeduziIntroCore();'
$src=@{}
$nodes=@{}
foreach ($path in $boss,$body,$lease) {
    $src[$path]=(Get-Content -Raw -LiteralPath "$root/$path").Replace([string][char]13,'').TrimEnd()
    if ($path -ceq $lease) { $nodes[$path]=Get-MeduziIntroLease $src[$path] $opt }
    else { $nodes[$path]=Plugin (Parse $src[$path]) }
}
# Reverse only the pinned changes in these two hosts. Every hunk must still
# match the current source uniquely, including surrounding lines. The runtime
# fixture and unauthorized-use scan always receive the original live source.
function Get-C3Consumer($source,$path,$revision,[switch]$Insertion) {
    $patch=@(git --no-lazy-fetch -C $root diff --no-color --no-ext-diff --no-textconv -U3 "${revision}^" $revision -- $path)
    if ($LASTEXITCODE) { throw "Missing owner move: $path" }
    $headers=@(for ($i=0;$i -lt $patch.Count;$i++) { if ($patch[$i].StartsWith('@@ ')) { $i } })
    if (!$headers.Count -or ($Insertion -and $headers.Count -ne 1)) { throw "Missing or split owner change: $path" }
    for ($i=$headers.Count-1;$i -ge 0;$i--) {
        $end=if ($i+1 -lt $headers.Count) { $headers[$i+1]-1 } else { $patch.Count-1 }
        $lines=$patch[($headers[$i]+1)..$end]
        if (@($lines -cnotmatch '^[ +\-]').Count -or ($Insertion -and @($lines -cmatch '^-').Count)) { throw "Unexpected hunk: $path" }
        $live=($lines -cnotmatch '^-' | ForEach-Object { $_.Substring(1) }) -join [char]10
        $old=($lines -cnotmatch '^\+' | ForEach-Object { $_.Substring(1) }) -join [char]10
        $at=$source.IndexOf($live,[StringComparison]::Ordinal)
        if ($at -lt 0 -or $at -ne $source.LastIndexOf($live,[StringComparison]::Ordinal)) { throw "Changed or ambiguous owner hunk: $path ($revision)" }
        $source=$source.Remove($at,$live.Length).Insert($at,$old)
    }
    $source
}
# The cadence holder and implementation are no longer in the same partial.
# Validate the actual holder and the complete current owner bodies before
# expanding their historical Bosses call sites, not a declaration from a fixture.
$roomRev='65876ba6039ec10b116719c066b22dcc38a207ae'
$cadenceRev='ab4eec5e3e8bb6935c525899cdfdc18d4cd525d4'
$viewPath='src/Gameplay/Combat/EtgMultiplayerBossRoomViewLeaseCore.cs'
$repPath='src/Presentation/EtgMultiplayerReplicaParts.cs'
$viewOld=git --no-lazy-fetch -C $root show "${roomRev}:$viewPath"
if ($LASTEXITCODE) { throw 'Missing room-view baseline' }
$view=Parse ([IO.File]::ReadAllText("$root/$viewPath"))
if (($view.DescendantTokens().Text -join [char]10) -cne ((Parse ($viewOld -join [char]10)).DescendantTokens().Text -join [char]10)) { throw 'Room-view owner changed' }
$repOld=git --no-lazy-fetch -C $root show "${cadenceRev}:$repPath"
if ($LASTEXITCODE) { throw 'Missing cadence baseline' }
$oldCadence=@((Plugin (Parse ($repOld -join [char]10))).Members | Where-Object { $_.Identifier.ValueText -ceq 'BossReplicaPartSendCadenceCore' })
$orchestrator=@((Parse ([IO.File]::ReadAllText("$root/$repPath"))).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReplicaPartsOrchestrator' })
$cadence=@($orchestrator.Members | Where-Object { $_.Identifier.ValueText -ceq 'BossReplicaPartSendCadenceCore' })
$hostNode=Plugin (Parse ([IO.File]::ReadAllText("$root/src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterChildren.cs")))
$cadenceHolder=@($hostNode.Members | Where-Object { $_.ToString() -ceq 'private readonly ReplicaPartsOrchestrator.BossReplicaPartSendCadenceCore bossReplicaPartCadence = new ReplicaPartsOrchestrator.BossReplicaPartSendCadenceCore();' })
if ($orchestrator.Count -ne 1 -or $cadenceHolder.Count -ne 1 -or $oldCadence.Count -ne 1 -or $cadence.Count -ne 1 -or
    $cadence[0].Members.Count -ne 3 -or $oldCadence[0].Members.Count -ne 3) { throw 'Replica cadence storage or owner changed' }
for ($i=0;$i -lt 3;$i++) {
    if (($cadence[0].Members[$i].DescendantTokens().Text -join [char]10) -cne ($oldCadence[0].Members[$i].DescendantTokens().Text -join [char]10)) { throw "Changed cadence member $i" }
}
# Compare full consumers against the frozen revision, allowing only the exact C3
# edits. This also pins the Unity comparisons, AI disable, mute, Stop and finally.
foreach ($path in $boss,$body) {
    $old=git --no-lazy-fetch -C $root show "ec20eb532c76b54964375701193ee3deae2860b6:$path"
    if ($LASTEXITCODE) { throw "Missing C3 baseline $path" }
    $expected=($old -join [char]10).TrimEnd()
    $before=CountFields (Plugin (Parse $expected))
    # Compare the full C3-era consumers after checking and expanding only the
    # two later Bosses owners. The runtime probe below still compiles live nodes.
    if ($path -ceq $boss) {
        $comparison=Get-C3Consumer $src[$path] $path '53747c4af228bde4b0094274b124a6658ddeb8fd' -Insertion # LichCosmicsState
        if ((CountFields (Plugin (Parse $comparison))) -ne 46) { throw 'Phase 2 Bosses count' }
        $comparison=Get-C3Consumer $comparison $path $cadenceRev
        $comparison=Get-C3Consumer $comparison $path $roomRev
    } else {
        $comparison=Get-C3Consumer $src[$path] $path 'ef9a767a433c1becb57bcb96d7bf2d061b8d6519' -Insertion # ReplicaPlaybackFlow ports
    }
    $after=CountFields (Plugin (Parse $comparison))
    if ($path -ceq $boss) {
        if ($before -ne 52 -or $after -ne 50) { throw 'Bosses count' }
        # Only these two adjacent declarations in the frozen Bosses file became wire aliases.
        $bossLines=$expected.Split([char]10)
        if ($bossLines[12] -cne '        private const byte MsgBossState = 0x70;' -or
            $bossLines[13] -cne '        private const int BossRecordSize = 104;') { throw 'Unexpected frozen Bosses wire declarations' }
        $bossLines[12]='        private const byte MsgBossState = ActorPacketWire.MsgBossState;'
        $bossLines[13]='        private const int BossRecordSize = ActorPacketWire.BossRecordSize;'
        $expected=$bossLines -join [char]10
        $expected=$expected -creplace 'private bool clientMeduziIntroStarted;\n        private AIActor clientMeduziIntroActor;\n        private int clientMeduziIntroId;', $owner
        $expected=$expected.Replace('clientMeduziIntroStarted && clientMeduziIntroId == frame.id','meduziIntroCore.Matches(frame.id)')
        $expected=$expected.Replace('clientMeduziIntroActor != actor','meduziIntroCore.Actor != actor')
        $expected=$expected -creplace 'clientMeduziIntroActor = actor;\n                clientMeduziIntroId = frame.id;\n                clientMeduziIntroStarted = true;', 'meduziIntroCore.Begin(actor, frame.id);'
    } else {
        if ($before -ne 6 -or $after -ne 6) { throw 'Body count' }
        # The later MeduziMuzzle promotion changed only the owner of these two symbols.
        # Verify both declarations before expanding their exact sites in the full consumer.
        $oldMuzzle=git --no-lazy-fetch -C $root show 'ec20eb532c76b54964375701193ee3deae2860b6:src/Gameplay/ItemsAndOther/EtgMultiplayerMeduziMuzzle.cs'
        if ($LASTEXITCODE) { throw 'Missing C3 muzzle baseline' }
        $oldMembers=(Plugin (Parse ($oldMuzzle -join [char]10))).Members
        $muzzle=(Parse (Get-Content -Raw -LiteralPath "$root/src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMeduziMuzzle.cs")).Members.Members
        if ($muzzle.Identifier.ValueText -cne 'MeduziMuzzle' -or $muzzle.Modifiers.ToString() -cne 'internal static' -or
            $oldMembers.Count -ne 2 -or $muzzle.Members.Count -ne 2) { throw 'Muzzle owner changed' }
        for ($i=0;$i -lt 2;$i++) {
            $tokens=($oldMembers[$i].DescendantTokens().Text -join ' ').Replace('private ','internal ').Replace('MeduziMuzzleGuid','Guid').Replace('MeduziVfxLiveCount','LiveVfxCount')
            if (($muzzle.Members[$i].DescendantTokens().Text -join ' ') -cne $tokens) { throw 'Muzzle helper changed' }
        }
        $expected=$expected.Replace('MeduziMuzzleGuid','MeduziMuzzle.Guid').Replace('MeduziVfxLiveCount(animator.OtherVFX[i].vfxPool)','MeduziMuzzle.LiveVfxCount(animator.OtherVFX[i].vfxPool)')
        $take=@(
            'AIActor actor;'
            '            int id;'
            '            if (!meduziIntroCore.TryTake(out actor, out id)) return;'
        ) -join [char]10
        $expected=$expected -creplace 'if \(!clientMeduziIntroStarted\) return;\n            int id = clientMeduziIntroId;\n            AIActor actor = clientMeduziIntroActor;\n            clientMeduziIntroActor = null;\n            clientMeduziIntroId = -1;\n            clientMeduziIntroStarted = false;', $take
        $expected=$expected.Replace('clientMeduziIntroStarted && clientMeduziIntroId == id','meduziIntroCore.Matches(id)')
    }
    $expected=$expected.Replace('clientMeduziIntroStarted','meduziIntroCore.Started')
    if ($comparison -cne $expected) { throw "Unexpected change: $path" }
}
$core=$nodes[$lease]
# Freeze every member, including write order and initializers, against the last nested version.
$oldLease=git --no-lazy-fetch -C $root show "d8c6f3fe46ab721f47dd7dc696bab1e705dba400:$lease"
if ($LASTEXITCODE) { throw 'Missing pre-exit C3 baseline' }
$previous=(Plugin (Parse ($oldLease -join [char]10))).Members[0]
if ($previous.Identifier.ValueText -cne 'MeduziIntroCore' -or $previous.Modifiers.ToString() -cne 'private sealed' -or
    $previous.Members.Count -ne 8 -or $core.Members.Count -ne $previous.Members.Count) { throw 'C3 baseline shape' }
for ($i=0;$i -lt $core.Members.Count;$i++) {
    if (($core.Members[$i].DescendantTokens().Text -join [char]10) -cne
        ($previous.Members[$i].DescendantTokens().Text -join [char]10)) { throw "Changed C3 lease member $i" }
}
if ($core.Members.Count -ne 8 -or
    ($core.Members[0..2] | ForEach-Object { $_.ToString() }) -join ' ' -cne 'private bool started; private AIActor actor; private int id;' -or
    $core.Members[3].ToString() -cne 'internal bool Started { get { return started; } }' -or
    $core.Members[4].ToString() -cne 'internal AIActor Actor { get { return actor; } }') { throw 'Core storage/API' }
$holder=@($nodes[$boss].Members | Where-Object { $_.ToString() -ceq $owner })
if ($holder.Count -ne 1) { throw 'Missing readonly owner' }

# No alias, extra owner, field mirror, or direct write in any other source.
# Scan Roslyn identifier ValueText to catch escaped identifiers as well.
function Unauthorized($text,$allowed) {
    if ($text -cnotmatch 'clientMeduziIntro|[mM]eduziIntroCore|\\[uU]') { return }
    foreach ($token in (Parse $text).DescendantTokens()) {
        if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
        $id=$token.ValueText
        if ($id -cmatch '^clientMeduziIntro(Started|Actor|Id)$' -or
            (!$allowed -and $id -cin 'MeduziIntroCore','meduziIntroCore')) { $id }
    }
}
$files=@(Get-ChildItem "$root/src" -Recurse -File -Filter '*.cs')
$issues=@(foreach ($file in $files) {
    $path=[IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
    $text=[IO.File]::ReadAllText($file.FullName)
    if ($src.ContainsKey($path) -and $text.Replace([string][char]13,'').TrimEnd() -cne $src[$path]) { throw "Source changed: $path" }
    Unauthorized $text ($src.ContainsKey($path))
})
$bad=@(Unauthorized @'
class Bad {
    MeduziIntroCore mirror;
    void M(){
        clientMeduziIntroStarted=true; clientMeduziIntroActor=null; clientMeduziIntro\u0049d=1;
        meduziIntroCore.Actor=null; this.meduziIntroCore=null; var alias=meduziIntroCore;
        Call(ref meduziIntroCore, out meduziIntroCore.Started);
    }
}
'@ $false)
if ($bad.Count -ne 9 -or $issues.Count) { throw "controls=$($bad.Count); violations=$issues" }

# Compile the actual holder, core, replay and both sides of the intro lease.
$members=foreach ($path in $boss,$body) {
    foreach ($member in $nodes[$path].Members) {
        if ($member.Identifier.ValueText -cin @('TryStartClientMeduziIntro','MeduziBodyReplay','MeduziBodyReplayFor',
            'ReleaseMeduziRootAudio','EndClientMeduziIntro','DropMeduziRoot','ResetClientMeduziIntroEpisode')) { $member.ToString() }
    }
}
$code=@"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
$($src[$lease])

    class AIActor {
        public AIAnimator aiAnimator=new AIAnimator();
        public tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
        public T GetComponent<T>() where T:new() { return new T(); }
    }
    class AIAnimator { public bool enabled=true; public bool IsIdle(){return true;} }
    class MeduziIntroDoer {}
    class BossFrame { public int id=1, flags=1; }
    class EnemyState { public AIActor actor; public bool clientTerminal; public int frameIndex,clipIndex; public float clipFps=10; }
    class tk2dSpriteAnimationClip { public string name="intro"; public int[] frames=new int[8]; }
    class tk2dSpriteAnimator {
        public tk2dSpriteAnimator Library { get { return this; } }
        public tk2dSpriteAnimationClip[] clips={new tk2dSpriteAnimationClip()};
        public tk2dSpriteAnimationClip CurrentClip;
        public bool ignoreTimeScale, enabled, MuteAudio, failStop, failPlay;
        public int stops, plays;
        public Action callback;
        public void Stop(){
            stops++;
            if(callback!=null) callback();
            if(failStop) throw new InvalidOperationException();
            CurrentClip=null;
        }
        public void Play(tk2dSpriteAnimationClip clip,float start,float fps,bool reset) {
            if(failPlay) throw new InvalidOperationException();
            plays++; CurrentClip=clip;
        }
    }
public class IntroFixture {
    $($holder[0].ToString())
    $($members -join [char]10)
    class Mathf { public static int Clamp(int x,int a,int b){return Math.Min(b,Math.Max(a,x));} }
    class EnemyChildPlayback { public static void Seek(tk2dSpriteAnimator root,int frame,bool fire){} }
    class OtherReplay { public void Drop(int id){} }
    OtherReplay meduziReplayCore=new OtherReplay();
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    Dictionary<int,MeduziBodyReplay> meduziBodyReplays=new Dictionary<int,MeduziBodyReplay>();
    HashSet<int> meduziPendingBody=new HashSet<int>();
    bool hosting,clientBossIntro=true;
    int errors,checks;
    void LogBoth(string s){ if(s.Contains("failed")) errors++; }
    void Check(bool ok,string name){ if(!ok) throw new Exception(name); checks++; }
    public int Run(){
        AIActor oldActor; int oldId;
        MeduziIntroCore c=meduziIntroCore;
        Check(!c.TryTake(out oldActor,out oldId) && oldActor==null && oldId==0 && !c.Matches(0),"initial");
        AIActor a=new AIActor(), b=new AIActor();
        c.Begin(a,0);
        Check(c.Started && c.Actor==a && c.Matches(0) && !c.Matches(1),"zero identity");
        Check(!new IntroFixture().meduziIntroCore.Started,"instance isolation");
        Check(c.TryTake(out oldActor,out oldId) && oldActor==a && oldId==0,"copy out");
        Check(!c.TryTake(out oldActor,out oldId) && oldActor==null && oldId==-1 && !c.Matches(-1),"released sentinel");
        BossFrame f=new BossFrame();
        enemyStates[1]=new EnemyState{actor=a};
        enemyStates[2]=new EnemyState{actor=b};
        tk2dSpriteAnimator x=a.spriteAnimator,y=b.spriteAnimator;
        bool committed=false;
        x.callback=delegate { committed=c.Matches(1) && c.Actor==a && !a.aiAnimator.enabled && x.MuteAudio && x.ignoreTimeScale; };
        TryStartClientMeduziIntro(f,a);
        Check(committed && x.plays==1 && meduziBodyReplays[1].introConsumed,"lease before native playback");
        TryStartClientMeduziIntro(f,a);
        TryStartClientMeduziIntro(new BossFrame{id=2},b);
        DropMeduziRoot(2);
        Check(c.Actor==a && x.plays==1 && x.stops==1 && y.plays==0,"dedup, wrong id and single owner");
        TryStartClientMeduziIntro(f,b);
        Check(c.Actor==a && x.stops==1,"stale roster");
        bool detached=false;
        x.callback=delegate {
            x.callback=null;
            detached=!c.Started && c.Actor==null && !c.Matches(1) && !x.ignoreTimeScale && a.aiAnimator.enabled;
            EndClientMeduziIntro();
        };
        enemyStates[1].actor=b;
        TryStartClientMeduziIntro(f,b);
        Check(detached && x.stops==2 && !x.MuteAudio,"detached before reentrant Stop");
        Check(c.Actor==b && y.MuteAudio && y.plays==1 && !b.aiAnimator.enabled,"actor replacement");
        y.CurrentClip=new tk2dSpriteAnimationClip{name="dive"};
        EndClientMeduziIntro(); EndClientMeduziIntro();
        Check(y.stops==1 && y.CurrentClip.name=="dive" && !y.MuteAudio && !y.ignoreTimeScale,"replacement clip, duplicate end");
        TryStartClientMeduziIntro(f,b);
        Check(y.plays==1 && !c.Started,"episode retained after end");
        f.flags=0; TryStartClientMeduziIntro(f,b);
        f.flags=1; TryStartClientMeduziIntro(f,b);
        Check(y.plays==2 && c.Matches(1),"new episode");
        y.failStop=true;
        f.flags=0; TryStartClientMeduziIntro(f,b);
        Check(errors==1 && !c.Started && !y.MuteAudio && !y.ignoreTimeScale && b.aiAnimator.enabled,"throwing stop");
        y.failStop=false; y.failPlay=true; y.MuteAudio=true; y.ignoreTimeScale=true;
        f.flags=1; TryStartClientMeduziIntro(f,b);
        Check(errors==2 && !c.Started && y.MuteAudio && y.ignoreTimeScale && b.aiAnimator.enabled && !meduziBodyReplays.ContainsKey(1),"throwing play restores prior values");
        y.failPlay=false; TryStartClientMeduziIntro(f,b);
        ResetClientMeduziIntroEpisode();
        Check(!c.Started && !meduziBodyReplays[1].introConsumed && y.MuteAudio && y.ignoreTimeScale,"episode reset");
        return checks;
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$count=[IntroFixture]::new().Run()
if ($count -ne 16) { throw "Unexpected check count $count" }
"PASS C3: $($files.Count) sources, C3 Bosses 52->50 (live $(CountFields $nodes[$boss])), Body 6->6 (live $(CountFields $nodes[$body])), 0 external writes, 9 controls, $count C#5 checks"
