#requires -Version 7.0
param([switch]$ProjectionOnly)

# Reconstruct N4's one historical partial from the two live compilation units.
# Every translated member must match the pinned pre-W9 source; the runtime fixture
# below always compiles the unmodified live state, not this comparison view.
function Get-W908Projection([string]$Root, [string]$StateText, [string]$LifeText) {
    $ErrorActionPreference='Stop'
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $file='src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerRevivalTraversal.cs'
    $life='src/Session/EtgMultiplayerLifecycle.cs'
    $pin='5c02e2b08e7f29fbbbda50194be48195c865d0d7'
    $lf=[string][char]10
    if (!$PSBoundParameters.ContainsKey('StateText')) {$StateText=[IO.File]::ReadAllText((Join-Path $Root $file))}
    if (!$PSBoundParameters.ContainsKey('LifeText')) {$LifeText=[IO.File]::ReadAllText((Join-Path $Root $life))}
    function Parse908($text) {
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text.Replace([string][char]13,''),$parse)
        if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {throw 'W908 C#5 syntax'}
        $tree.GetRoot()
    }
    function Member908($type,[string]$name) {
        $members=@($type.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {$_.Declaration.Variables.Identifier.ValueText -ccontains $name}
            else {$_.Identifier.ValueText -ceq $name}
        })
        if ($members.Count -ne 1) {throw "W908 expected one $name"}
        $members[0]
    }
    function Token908($node) { ($node.DescendantTokens() | ForEach-Object Text) -join '' }
    $n=(Parse908 $StateText).Members[0]
    $p=(Parse908 $LifeText).Members[0].Members[0]
    if ($n.Name.ToString() -cne 'EtgMultiplayer' -or $n.Members.Count -ne 2 -or
        $p.Identifier.Text -cne 'EtgMultiplayerPlugin' -or $p.BaseList.Types.Type.ToString() -cne 'IRevivalTraversalHost') {throw 'W908 owner/port'}
    $s=Member908 $n 'RevivalTraversalState'
    $h=Member908 $n 'IRevivalTraversalHost'
    if ($s.Modifiers.ToString() -cne 'internal sealed' -or $s.Members.Count -ne 6 -or
        (Token908 $h) -cne 'internalinterfaceIRevivalTraversalHost{boolRevivalTraversalActive{get;}voidCaptureRevivalTraversal(GameManagergm);}') {throw 'W908 state/port shape'}
    $wiring=@{
        BeginRevivalTraversalTrace='privatevoidBeginRevivalTraversalTrace(){revivalTraversal.Begin();}'
        ClearRevivalTraversalTrace='privatevoidClearRevivalTraversalTrace(){revivalTraversal.Clear();}'
        TickRevivalTraversalTrace='privatevoidTickRevivalTraversalTrace(){revivalTraversal.Tick(this);}'
        RevivalTraversalActive='boolIRevivalTraversalHost.RevivalTraversalActive{get{returnsessionStarted&&!localDowned;}}'
    }
    foreach($key in $wiring.Keys) { if((Token908 (Member908 $p $key)) -cne $wiring[$key]) {throw "W908 wiring $key"} }
    $sample=Member908 $p 'CaptureRevivalTraversal'
    if($sample.ExplicitInterfaceSpecifier.Name.ToString() -cne 'IRevivalTraversalHost' -or $sample.ReturnType.ToString() -cne 'void' -or $sample.ParameterList.ToString() -cne '(GameManager gm)'){throw 'W908 sample port'}
    $rows=git --no-optional-locks -C $Root show ($pin+':'+$file)
    if($LASTEXITCODE -ne 0){throw 'Missing pinned W9 traversal'}
    $source=$rows -join $lf
    $prior=(Parse908 $source).Members[0].Members[0]
    $fields=@($s.Members | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]})
    if($fields.Count -ne 3 -or @($fields | Where-Object {$_.Modifiers.ToString() -cne 'private'}).Count){throw 'W908 instance storage'}
    $members=@{}
    $members.RevivalTraversalState='private sealed class RevivalTraversalState'+$lf+'        {'+$lf+(@($fields | ForEach-Object {'            '+($_.ToString() -creplace '^private ','public ')}) -join $lf)+$lf+'        }'
    $members.revivalTraversal=(Member908 $p 'revivalTraversal').ToString()
    $sampleBody=$sample.Body.ToString()
    $end=$sampleBody.LastIndexOf($lf+'        }',[StringComparison]::Ordinal)
    if(!$sampleBody.StartsWith('{'+$lf) -or $end -lt 2){throw 'W908 native sample body'}
    $native=$sampleBody.Substring(2,$end-2)
    foreach($name in 'Begin','Clear','Tick'){
        $method=Member908 $s $name
        $oldName=$name+'RevivalTraversalTrace'
        $sig=if($name -ceq 'Tick'){'internal void Tick(IRevivalTraversalHost host)'}else{"internal void $name()"}
        $v=$method.ToString()
        if(!$v.StartsWith($sig,[StringComparison]::Ordinal)){throw "W908 entry $name"}
        $v=$v.Replace($sig,'private void '+$oldName+'()')
        $v=[regex]::Replace($v,'\b(revivalTraversalSamples|revivalTraversalNextAt|revivalTraversalUntil)\b','revivalTraversal.$1')
        $v=$v.Replace('!host.RevivalTraversalActive','!sessionStarted || localDowned').Replace('Clear();','ClearRevivalTraversalTrace();')
        $members[$oldName]=$v.Replace('            host.CaptureRevivalTraversal(gm);',$native.Replace('System.Text.StringBuilder', 'StringBuilder'))
    }
    if($prior.Members.Count -ne $members.Count){throw 'W908 projection surface'}
    foreach($m in @($prior.Members) | Sort-Object {$_.Span.Start} -Descending){
        $name=if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){$m.Declaration.Variables[0].Identifier.Text}else{$m.Identifier.Text}
        $actual=$members[$name]
        if($actual -cne $m.ToString()){throw "W908 pinned member $name"}
        $source=$source.Remove($m.Span.Start,$m.Span.Length).Insert($m.Span.Start,$actual)
    }
    $source
}
if($ProjectionOnly){return}
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$target='src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerRevivalTraversal.cs'
$life='src/Session/EtgMultiplayerLifecycle.cs'
$source=[IO.File]::ReadAllText((Join-Path $root $target))
$boundary=[IO.File]::ReadAllText((Join-Path $root $life))
$null=Get-W908Projection $root $source $boundary
# Fixed historical calls must stay on their original paths, including isolated cleanup.
$pin='5c02e2b08e7f29fbbbda50194be48195c865d0d7'
$old=git --no-optional-locks -C $root show ($pin+':'+$life)
if($LASTEXITCODE -ne 0){throw 'Missing pinned lifecycle'}
$removeFrom=$boundary.IndexOf('        private readonly RevivalTraversalState revivalTraversal',[StringComparison]::Ordinal)
$resume=$boundary.IndexOf('        private void RestoreCoopPlayer(bool heal, bool fieldRescue = false)',[StringComparison]::Ordinal)
if($removeFrom -lt 0 -or $resume -le $removeFrom){throw 'W908 owner range'}
$kept=$boundary.Remove($removeFrom,$resume-$removeFrom).Replace(' : IRevivalTraversalHost','').Replace('using System.Text;'+[char]10,'')
# Unrelated lifecycle implementations may evolve; retain the exact ordering of the three traversal integration points.
$oldLife=$old -join [char]10
$liveLife=$kept.Replace([string][char]13,'')
foreach($call in 'BeginRevivalTraversalTrace();','TickRevivalTraversalTrace();','RunCleanupStepIsolated(phase, "ClearRevivalTraversalTrace", ClearRevivalTraversalTrace);'){
    $pattern='(?m)^[^\n]*\n[ \t]*'+[regex]::Escape($call)+'[ \t]*\n[^\n]*$'
    $priorSites=[regex]::Matches($oldLife,$pattern); $sites=[regex]::Matches($liveLife,$pattern)
    if($priorSites.Count -ne 1 -or $sites.Count -ne 1 -or $sites[0].Value -cne $priorSites[0].Value){throw "Traversal lifecycle integration changed: $call"}
}
foreach($file in 'src/Gameplay/Combat/EtgMultiplayerBossRevival.cs','src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerFriendshipCookie.cs','src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerHeroSacrifice.cs','src/World/EtgMultiplayerChestRevival.cs'){
    $old=git --no-optional-locks -C $root show ($pin+':'+$file)
    if($LASTEXITCODE -ne 0){throw "Missing $file"}
    $live=[IO.File]::ReadAllText((Join-Path $root $file)).Replace([string][char]13,'')
    # Other waves may refactor unrelated parts. The revival trigger remains in the same method and position.
    $pattern='(?m)^.*\n.*\n[^\n]*BeginRevivalTraversalTrace\(\);[^\n]*\n.*\n.*$'
    $origMatches=[regex]::Matches(($old -join [char]10),$pattern)
    $liveMatches=[regex]::Matches($live,$pattern)
    if($origMatches.Count -ne 1 -or $liveMatches.Count -ne 1 -or $liveMatches[0].Value -cne $origMatches[0].Value){throw "W908 caller changed $file"}
}
$bad=@(
    @('state','private int revivalTraversalSamples','private static int revivalTraversalSamples','instance storage'),
    @('state','revivalTraversalSamples = 20','revivalTraversalSamples = 19','pinned member Begin'),
    @('state','now >= revivalTraversalUntil','now > revivalTraversalUntil','pinned member Tick'),
    @('state','revivalTraversalNextAt = now + 2f','revivalTraversalNextAt += 2f','pinned member Tick'),
    @('life','revivalTraversal.Clear();','revivalTraversal.Begin();','wiring Clear'),
    @('life','sessionStarted && !localDowned','sessionStarted || !localDowned','wiring RevivalTraversalActive'),
    @('life','i < 16; i++','i < 15; i++','pinned member Tick')
)
foreach($b in $bad){
    $text=if($b[0] -ceq 'life'){$boundary}else{$source}
    if(!$text.Contains($b[1])){throw "Missing negative $($b[1])"}
    $mutated=$text.Replace($b[1],$b[2])
    $caught=$false
    try{
        if($b[0] -ceq 'life'){$null=Get-W908Projection $root $source $mutated}
        else{$null=Get-W908Projection $root $mutated $boundary}
    }catch{if(!$_.Exception.Message.Contains($b[3])){throw};$caught=$true}
    if(!$caught){throw "Accepted mutation $($b[1])"}
}
$code=$source+@'
namespace UnityEngine {
    public static class Time {
        public static float Now;
        public static int Reads;
        public static float unscaledTime { get { Reads++; return Now; } }
    }
}
public class GameManager {
    public static GameManager Current;
    public static int Reads;
    public static GameManager Instance { get { Reads++; return Current; } }
    public bool IsLoadingLevel, IsFoyer;
}
namespace EtgMultiplayer {
    public static class W908Probe {
        sealed class Host : IRevivalTraversalHost {
            public bool Active = true;
            public int Samples, Reads;
            public float Last;
            public bool RevivalTraversalActive { get { Reads++; return Active; } }
            public void CaptureRevivalTraversal(GameManager gm) {
                Check(object.ReferenceEquals(gm,GameManager.Current),"manager passed by identity");
                Samples++; Last=Time.Now;
            }
        }
        static int checks;
        static void Check(bool ok,string msg) {checks++; if(!ok) throw new System.Exception(msg);}
        static bool Empty(RevivalTraversalState state) {
            foreach (var f in typeof(RevivalTraversalState).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic))
                if (System.Convert.ToSingle(f.GetValue(state)) != 0f) return false;
            return true;
        }
        public static void Run() {
            var a=new RevivalTraversalState(); var b=new RevivalTraversalState();
            var x=new Host(); var y=new Host();
            var gm=new GameManager(); GameManager.Current=gm;
            a.Tick(x); Check(Time.Reads==0 && x.Reads==0 && GameManager.Reads==0,"idle reads");
            Time.Now=100f; a.Begin(); Check(Time.Reads==2,"original begin clock reads"); a.Tick(x);
            Check(x.Samples==1 && x.Last==100f,"first immediate");
            b.Tick(y); Check(y.Samples==0 && y.Reads==0,"other instance idle");
            for (int n=1;n<20;n++) {
                Time.Now=100+2*n-.01f; a.Tick(x); Check(x.Samples==n,"before 2s");
                Time.Now=100+2*n; a.Tick(x); a.Tick(x); Check(x.Samples==n+1 && x.Last==Time.Now,"once per interval");
            }
            int reads=Time.Reads; Time.Now=139f; a.Tick(x);
            Check(x.Samples==20 && Time.Reads==reads,"budget consumed");
            Time.Now=200f; a.Begin(); b.Begin(); a.Tick(x);
            Time.Now=239.99f; a.Tick(x); Check(x.Samples==22,"no catch-up on hitch");
            Time.Now=240f; a.Tick(x); Check(x.Samples==22 && Empty(a),"exact 40s cleanup");
            Time.Now=201f; b.Tick(y); Check(y.Samples==1 && y.Last==201f,"separate deadline");
            for(int i=0;i<4;i++){
                Time.Now=250f+i; a.Begin(); x.Active=i!=0;
                GameManager.Current=i==1?null:gm; gm.IsLoadingLevel=i==2; gm.IsFoyer=i==3;
                a.Tick(x); Check(x.Samples==22 && Empty(a),"session, missing manager, loading, foyer");
                GameManager.Current=gm; gm.IsLoadingLevel=gm.IsFoyer=false; x.Active=true;
                a.Tick(x); Check(x.Samples==22,"cancelled stays idle");
            }
            Time.Now=300f; a.Begin(); a.Tick(x); b.Begin(); b.Tick(y);
            a.Clear(); Time.Now=302f; a.Tick(x); b.Tick(y);
            Check(Empty(a) && x.Samples==23 && y.Samples==3,"clear one instance only");
            a.Begin(); a.Tick(x); Time.Now=303f; a.Begin(); a.Tick(x);
            Check(x.Samples==25 && x.Last==303f,"restart immediate at new clock");
            System.Console.WriteLine("W9-08 fake-clock checks="+checks+" samples=20 interval=2s deadline=40s instances=2");
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[EtgMultiplayer.W908Probe]::Run()
"W9-08 PASS: pinned lifecycle, 4 external callers, 7 rejected mutations; namespace service compiled C#5."
