#requires -Version 7.3
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
. "$root/tools/test_input_index.ps1"
$prefix='src/Gameplay/Combat/EtgMultiplayerBoss'
$paths=@("$( $prefix )Music.cs", "$( $prefix )SilentIntro.cs")
$coreFile=Join-Path $root ($prefix+'LocalPlaybackCore.cs')
$index=New-TestInputIndex -SourceDirectory "$root/src"
$plugin='EtgMultiplayer.EtgMultiplayerPlugin'
$core='EtgMultiplayer.EtgMultiplayerBossLocalPlaybackCore'
$storage='bossMusicApplying','hostLocalBossMusicActive','hostLocalBossMusicRoomX','hostLocalBossMusicRoomY','hostLocalBossMusicOwnerId','hostLocalBossMusicTrack'
$cls=Get-TestMember -Index $index -Id "T:$core"
$owner=Get-TestMember -Index $index -Id "F:$plugin.bossLocalPlayback"
if ($cls.Path -ne $coreFile -or $cls.Node.Modifiers.ToString() -cne 'internal sealed' -or
    $owner.Path -ne (Join-Path $root $paths[0]) -or $owner.Node.ToString() -cne 'private readonly EtgMultiplayerBossLocalPlaybackCore bossLocalPlayback = new EtgMultiplayerBossLocalPlaybackCore();') { throw 'Core ownership' }
$members=[Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($index.Compilation.GetTypeByMetadataName($plugin),@())
if (@($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and $_.Type.ToString() -ceq $core }).Count -ne 1) { throw 'Duplicate owner' }
function Fields($type) {
    foreach($f in $type.Members){
        if($f -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $f.Modifiers.ToString() -notmatch '\b(static|const)\b'){
            foreach($v in $f.Declaration.Variables){$v.Identifier.ValueText}
        }
    }
}
if (((Fields $cls.Node) -join ',') -cne ($storage -join ',')) { throw 'Storage' }
foreach($n in $cls.Node.Members){
    if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $n.Modifiers.ToString() -ceq 'private'){continue}
    if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $n.Type.ToString() -cin 'bool','int','string' -and
        $n.AccessorList.Accessors.Count -eq 1 -and $n.AccessorList.Accessors[0].Keyword.Text -ceq 'get'){continue}
    if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $n.ReturnType.ToString() -ceq 'void' -and
       $n.Identifier.Text -cin 'Capture','Stop','ResetSnapshot','BeginApply','EndApply' -and $n.ParameterList.ToString() -cin '()','(int roomX, int roomY, int ownerId, string track)'){continue}
    throw "Unexpected API: $n"
}
# Reject even an alias or read of private storage. All owner accesses in the two
# permitted partials are separately checked against the exact baseline below.
function Has-External($tree,$permitted){
    if($tree.ToString() -cnotmatch 'bossMusicApplying|hostLocalBossMusic|bossLocalPlayback|EtgMultiplayerBossLocalPlaybackCore|\\[uU]|\p{Cf}'){return $false}
    foreach($t in $tree.GetRoot().DescendantTokens()){
        if($t.ValueText -cin $storage -or (!$permitted -and $t.ValueText -cin 'bossLocalPlayback','EtgMultiplayerBossLocalPlaybackCore')){return $true}
    }
    return $false
}
$allowed=$paths|ForEach-Object {Join-Path $root $_}
foreach($tree in $index.Compilation.SyntaxTrees){
    if($tree.FilePath -eq $coreFile){continue}
    if(Has-External $tree ($tree.FilePath -in $allowed)){throw "External access: $($tree.FilePath)"}
}
$negatives='var x=bossLocalPlayback;', 'list.Add(bossLocalPlayback);','hostLocalBossMusicTrack[0]=x;', 'F(ref bossMusicApplying);',
    'F(out hostLocalBossMusicActive);','++hostLocalBossMusicRoomX;', 'hostLocalBossMusicRoomY--;','bossMusic\u0041pplying=true;'
foreach($bad in $negatives){
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class X{void F(){$bad}}")
    if(!(Has-External $t $false)){throw "Missed $bad"}
}
$oldSources=foreach($path in $paths){
    $text=(git --no-optional-locks -C $root show "f505da08:$path") -join [char]10
    if($LASTEXITCODE){throw "Missing $path"}
    @{Path=(Join-Path $root $path); Text=$text}
}
$oldIndex=New-TestInputIndex -VirtualSource $oldSources
foreach($name in $storage){
    $old=Get-TestMember -Index $oldIndex -Id "F:$plugin.$name"
    $now=Get-TestMember -Index $index -Id "F:$core.$name"
    if($old.Node.ToString() -cne $now.Node.ToString()){throw "Changed $name"}
}
$slices=foreach($j in 0,1){
    $path=$allowed[$j]
    $tree=$index.Compilation.SyntaxTrees|Where-Object FilePath -eq $path
    $oldTree=$oldIndex.Compilation.SyntaxTrees|Where-Object FilePath -eq $path
    $type=$tree.GetRoot().Members.Members|Where-Object {$_.Identifier.Text -ceq 'EtgMultiplayerPlugin'}
    $oldType=$oldTree.GetRoot().Members.Members|Where-Object {$_.Identifier.Text -ceq 'EtgMultiplayerPlugin'}
    $before=@(Fields $oldType)
    $after=@(Fields $type)
    $expected=foreach($name in $before){
        if($name -ceq 'bossMusicApplying'){'bossLocalPlayback'}elseif($name -cnotin $storage){$name}
    }
    if($before.Count -ne @(24,5)[$j] -or $after.Count -ne @(19,5)[$j] -or ($after -join ',') -cne ($expected -join ',')){throw "Field inventory $path"}
    # Inverse projection: retain every other member and branch byte-for-byte.
    $s=$tree.ToString().Replace([string][char]13,'').TrimEnd()
    $lf=[string][char]10
    $p=@('plugin.','')[$j]
    $pad=@('                ','                        ')[$j]
    $snap=@('hostLocalBossMusicActive = true;', "hostLocalBossMusicRoomX = $($p)bossMusicRoomX;", "hostLocalBossMusicRoomY = $($p)bossMusicRoomY;", "hostLocalBossMusicOwnerId = $($p)bossMusicOwnerId;", "hostLocalBossMusicTrack = $($p)bossMusicTrack;") -join ($lf+$pad+$p)
    $s=$s.Replace("bossLocalPlayback.Capture($($p)bossMusicRoomX, $($p)bossMusicRoomY, $($p)bossMusicOwnerId, $($p)bossMusicTrack);",$snap)
    $s=$s.Replace('bossLocalPlayback.Active','hostLocalBossMusicActive').Replace('bossLocalPlayback.Applying','bossMusicApplying').Replace('bossLocalPlayback.BeginApply();','bossMusicApplying = true;').Replace('bossLocalPlayback.EndApply();','bossMusicApplying = false;')
    if(!$j){
        $decl=@('        private bool hostLocalBossMusicActive;','        private int hostLocalBossMusicRoomX, hostLocalBossMusicRoomY;','        private int hostLocalBossMusicOwnerId;','        private string hostLocalBossMusicTrack = "";') -join $lf
        $s=$s.Replace($owner.Node.ToString(),'private bool bossMusicApplying;').Replace('private bool clientBossMusicHasApplied;','private bool clientBossMusicHasApplied;'+$lf+$decl)
        $s=$s.Replace('plugin.bossLocalPlayback.Stop();','plugin.hostLocalBossMusicActive = false;'+$lf+'            plugin.hostLocalBossMusicTrack = "";')
        $reset=@('hostLocalBossMusicActive = false;','hostLocalBossMusicRoomX = hostLocalBossMusicRoomY = 0;','hostLocalBossMusicOwnerId = 0;','hostLocalBossMusicTrack = "";') -join ($lf+'            ')
        $s=$s.Replace('bossLocalPlayback.ResetSnapshot();',$reset)
    }
    if($s -cne $oldTree.ToString().TrimEnd()){throw "Unexpected edits: $path"}
    foreach($n in $type.Members){
        if(($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $n.Modifiers.ToString() -notmatch '\b(static|const)\b') -or
           $n.Identifier.Text -cin 'BossMusicState','BossSilentIntroTailState','PublishHostBossMusic','BossMusicSwitchedPostfix','BossMusicEndedPostfix','ClearBossMusicState','AdoptSilentBossRoomOnHostJoin','ReleaseAdoptedSilentBossRoom','ParallelPunchoutMusicAction','EvaluateParallelPunchoutMusicControl'){
            $n.ToString()
        }
    }
}
$fixture=@'
using System;
using System.Collections.Generic;
using System.Reflection;
'@ + [char]10 + [IO.File]::ReadAllText($coreFile) + [char]10 + @'
namespace EtgMultiplayer {
class EtgMultiplayerPlugin {
    public class GameObject { public AIActor actor; public T GetComponent<T>() where T:class {return actor as T;} }
    public struct IntVector2 { public int x,y; }
    public class RoomHandler { public RoomHandler area; public IntVector2 basePosition; }
    public class HealthHaver { public bool IsDead,IsBoss,HasHealthBar; public enum BossBarType {SecondaryBar,SubbossBar} public BossBarType bossHealthBar; public string overrideBossName; }
    public class AIActor { public RoomHandler ParentRoom; public GameObject gameObject; public HealthHaver healthHaver=new HealthHaver(); public bool IsGone; }
    class EnemyState { public AIActor actor; }
    class GenericIntroDoer { public AIActor aiActor; }
    class tk2dSpriteAnimator {}
    class GameUIRoot { public static bool HasInstance; public static GameUIRoot Instance; public GameUIBossHealthController bossController,bossControllerSide,bossController2; }
    class GameUIBossHealthController { public void RegisterBossHealthHaver(HealthHaver h,string n){} }
    class GameManager { public static bool HasInstance=true; public static GameManager Instance=new GameManager(); public GameObject gameObject=new GameObject(); public DungeonFloorMusicController DungeonMusicController=new DungeonFloorMusicController(); }
    public class DungeonFloorMusicController {
        public bool fail,guard; public int calls,ends;
        public void SwitchToBossMusic(string t, GameObject g){
            calls++; guard=Instance.bossLocalPlayback.Applying && !Instance.bossLocalPlayback.Active;
            BossMusicSwitchedPostfix("reentry",null);
            if(fail)throw new Exception();
        }
        public void EndBossMusicNoVictory(){ends++; guard=Instance.bossLocalPlayback.Applying; throw new Exception();}
    }
    static FieldInfo BossMusicVictoryStateField;
    static EtgMultiplayerPlugin Instance;
    bool hosting=true,sessionStarted=true,IsClient,punch;
    bool IsParallelPunchoutActive(){return punch;}
    void StopBossMusicEmitter(GameObject g){}
    void LogBoth(string s){}
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
'@ + [char]10 + ($slices -join [char]10) + [char]10 + @'
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    public static int Run(){
        var a=Instance=new EtgMultiplayerPlugin();
        var b=new EtgMultiplayerPlugin();
        var x=a.bossLocalPlayback; var y=b.bossLocalPlayback;
        Check(x!=y && x.Track=="" && !x.Active && !x.Applying,"defaults");
        x.BeginApply();x.BeginApply();x.EndApply();Check(!x.Applying,"boolean");
        var r=new RoomHandler {basePosition=new IntVector2{x=5,y=-7}}; r.area=r;
        var g=new GameObject(); g.actor=new AIActor{ParentRoom=r,gameObject=g};
        a.enemyStates[13]=b.enemyStates[13]=new EnemyState{actor=g.actor};
        a.punch=true;BossMusicSwitchedPostfix("skip",g);
        Check(!x.Active && !a.bossMusicPlaying,"Punchout");
        a.punch=false;BossMusicSwitchedPostfix("boss",g);
        Check(x.Active && x.Track=="boss" && x.RoomX==5 && x.RoomY==-7 && x.OwnerId==13 && !y.Active,"normal");
        Instance=b; b.PublishHostBossMusic("boss",g);
        b.bossSilentIntroTailState.silentBossRooms[r]=new List<GenericIntroDoer>{new GenericIntroDoer{aiActor=g.actor}};
        var d=GameManager.Instance.DungeonMusicController;
        r.basePosition.x++; b.AdoptSilentBossRoomOnHostJoin(r);
        Check(d.calls==0 && !y.Active,"wrong room");
        r.basePosition.x--; d.fail=true;b.AdoptSilentBossRoomOnHostJoin(r);
        Check(d.calls==1 && d.guard && !y.Active && !y.Applying && b.bossMusicStarts==1,"throw");
        d.fail=false;b.AdoptSilentBossRoomOnHostJoin(r);b.AdoptSilentBossRoomOnHostJoin(r);
        Check(d.calls==2 && d.guard && y.Active && !y.Applying && y.Track==x.Track && y.OwnerId==x.OwnerId && y.RoomX==x.RoomX && y.RoomY==x.RoomY,"adoption");
        BossMusicEndedPostfix(null);
        Check(!y.Active && y.Track=="" && y.OwnerId==13 && y.RoomX==5 && y.RoomY==-7 && x.Active,"stop");
        b.ClearBossMusicState();b.ClearBossMusicState();
        Check(y.RoomX==0 && y.RoomY==0 && y.OwnerId==0 && !y.Active && y.Track=="","reset");
        Instance=a;d.guard=false;a.ClearBossMusicState();
        Check(d.guard && d.ends==1 && !x.Applying && !x.Active,"finally");
        Check(EvaluateParallelPunchoutMusicControl(true,false,true)==ParallelPunchoutMusicAction.YieldControl &&
            EvaluateParallelPunchoutMusicControl(false,true,false)==ParallelPunchoutMusicAction.AbsorbStoppedAfterYield &&
            EvaluateParallelPunchoutMusicControl(false,true,true)==ParallelPunchoutMusicAction.ResumeActiveTrack,"yield");
        return checks;
    }
}
}
'@
$types=Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/warn:0' -PassThru
$checks=($types|Where-Object Name -eq EtgMultiplayerPlugin).GetMethod('Run').Invoke($null,$null)
"PASS M4: BossMusic 24->19 SilentIntro 5->5 (-5); external writes=0 src=$($index.Sources.Count) negatives=$($negatives.Count) C#5 checks=$checks"
