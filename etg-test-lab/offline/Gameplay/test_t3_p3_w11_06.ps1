#requires -Version 7
$ErrorActionPreference='Stop'
function W1106Tokens([string]$s) {
    $o=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$o)
    if ($t.GetRoot().ContainsDiagnostics) {throw "Invalid C#5 projection: $($t.GetDiagnostics() -join '; ')"}
    return $t.GetRoot().DescendantTokens().Text -join '|'
}
function W1106Type($s,$name) {
    $hits=@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s).GetRoot().Members.Members | Where-Object {$_.Identifier.ValueText -ceq $name})
    if($hits.Count -ne 1){throw "Type: $name"}; $hits[0]
}
function W1106Member($t,$name) {
    $hits=@($t.Members|Where-Object {$_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables[0].Identifier.ValueText -ceq $name)} -ErrorAction SilentlyContinue)
    if($hits.Count -ne 1){throw "Member: $name"}; $hits[0]
}
function W1106BridgeSource {
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDragunBridge.cs'))
}
# The N2 projector still supplies the capture and transport sources as two arguments.
function Get-W1106LegacyProjection($source,$transport,$bridge=(W1106BridgeSource)) {
    $r=W1106Type $source DragunIntroCapture
    $l=W1106Type $source DragunIntroCaptureLoop
    $p=W1106Type $bridge EtgMultiplayerPlugin
    if ((W1106Type $transport DragunIntroTransportController).Modifiers.ToString() -cne 'internal static') {throw 'Transport controller ownership'}
    if($r.Modifiers.ToString() -cne 'internal sealed' -or $l.Modifiers.ToString() -cne 'internal static' -or
        $source -match 'partial\s+class|EtgMultiplayerPlugin' -or $l.Members.Count -ne 6 -or
        $p.BaseList.ToString() -notmatch 'DragunIntroCaptureLoop\.IHost'){throw 'Capture loop ownership'}
    $bindings=@{
        Running='return !IsClient && hosting && sessionStarted;'
        HasLiveBosses='return HasLiveBosses;'
        Floor='return hostFloorCounter;'
        Generation='return dragunIntroCaptureState.dragunIntroCaptureGeneration;'
        CanCreateEnemyDummies='return CanCreateEnemyDummies();'
        IsEnemyTombstoned='return IsEnemyTombstoned(id);'
        Publish='PublishDragunIntroFrame(packets);'
        OwnerMatches='EnemyState state; return enemyStates.TryGetValue(capture.id, out state) && state.actor == capture.actor && state.floor == capture.floor && capture.actor != null && !IsEnemyTombstoned(capture.id);'
        ObserveCandidates='foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates) DragunIntroCaptureLoop.Observe(this, dragunIntroCaptureState.dragunIntroCaptures, pair.Key, pair.Value.actor, pair.Value.floor, now);'
        TickDragunIntroCaptures='DragunIntroCaptureLoop.Tick(this, dragunIntroCaptureState.dragunIntroCaptures);'
    }
    foreach($key in $bindings.Keys) {
        $m=W1106Member $p $key
        $body=if($m.AccessorList){$m.AccessorList.Accessors[0].Body}else{$m.Body}
        if(($body.Statements.ToString() -creplace '\s','') -cne ($bindings[$key] -creplace '\s','')){throw "Adapter binding: $key"}
    }
    $record=$r.ToString().Replace('internal sealed class','private sealed class')
    $state=(W1106Member $p DragunIntroCaptureState).ToString()
    $field=(W1106Member $p dragunIntroCaptureState).ToString()
    $current=(W1106Member $l Current).ToString().Replace('private static bool Current(IHost host,','private bool DragunCaptureCurrent(').Replace('host.Running','!IsClient && hosting && sessionStarted').Replace('host.Floor','hostFloorCounter').Replace('host.Generation','dragunIntroCaptureState.dragunIntroCaptureGeneration').Replace('host.CanCreateEnemyDummies()','CanCreateEnemyDummies()')
    $failed=(W1106Member $p Failed).ToString().Replace('void DragunIntroCaptureLoop.IHost.Failed','private void DragunCaptureFailed')
    $close=(W1106Member $l Close).Body.Statements.ToString().Replace('host.Publish','PublishDragunIntroFrame')
    $head=(W1106Member $l Tick).Body.Statements.ToString().Replace('!host.Running','IsClient || !hosting || !sessionStarted').Replace('!host.HasLiveBosses','!HasLiveBosses').Replace('captures.', 'dragunIntroCaptureState.dragunIntroCaptures.').Replace('if (old.closed)', 'EnemyState state; if (old.closed)').Replace('Current(host, old)','DragunCaptureCurrent(old)').Replace('!host.OwnerMatches(old)','!enemyStates.TryGetValue(old.id, out state) || state.actor != old.actor || state.floor != old.floor || old.actor == null || IsEnemyTombstoned(old.id)').Replace('Close(host, old);',$close.Replace('capture.', 'old.')).Replace('host.CanCreateEnemyDummies()','CanCreateEnemyDummies()')
    $obs=(W1106Member $l Observe).Body.Statements.ToString().Replace('Close(host, capture);',$close).Replace('host.Publish','PublishDragunIntroFrame').Replace('host.Failed','DragunCaptureFailed').Replace('Current(host, capture)','DragunCaptureCurrent(capture)').Replace('host.IsEnemyTombstoned','IsEnemyTombstoned').Replace('host.Floor','hostFloorCounter').Replace('host.Generation','dragunIntroCaptureState.dragunIntroCaptureGeneration').Replace('captures.', 'dragunIntroCaptureState.dragunIntroCaptures.').Replace('captures[', 'dragunIntroCaptureState.dragunIntroCaptures[').Replace('floor !=', 'pair.Value.floor !=').Replace('return;','continue;')
    $obs=($obs -creplace '(?<![\w.])id\b','pair.Key').Replace('pair.Key = pair.Key','id = pair.Key')
    $head=$head.Replace('host.ObserveCandidates(now);', "foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates) { AIActor actor = pair.Value.actor; $obs }")
    $sample=(W1106Member $l SampleDragunIntroCapture).ToString().Replace('private static byte[][]','private byte[][]')
    $clear=(W1106Member $p ClearDragunIntroCaptures).ToString()
    return "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $record $state $field $current $failed private void TickDragunIntroCaptures() { $head } $sample $clear } }"
}
if ($MyInvocation.InvocationName -eq '.') { return }
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$a=Get-Content "$root/src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDragunIntroCapture.cs" -Raw
$b=Get-Content "$root/src/Networking/EtgMultiplayerDragunIntroTransport.cs" -Raw
$bridge=W1106BridgeSource
$null=W1106Tokens $a; $null=W1106Tokens $b; $null=W1106Tokens $bridge
$base=@(git --no-optional-locks -C $root show '5b1805430:src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDragunIntroCapture.cs') -join [Environment]::NewLine
if($LASTEXITCODE){throw 'Missing W11 baseline'}
function Assert-W1106($capture,$hostSource) {
    $legacy=Get-W1106LegacyProjection $capture $b $hostSource
    if((W1106Tokens ($base.Substring($base.IndexOf('namespace EtgMultiplayer')))) -cne (W1106Tokens $legacy)){throw 'Historical capture method or state changed'}
}
Assert-W1106 $a $bridge
foreach($pair in @(@('>= 32','> 32'),@('+ 0.05f','+ 0.04f'),@('if (old.closed) continue;','if (!old.closed) continue;'),@('capture.closed = true;','capture.closed = false;'),@('<= 8','< 8'),@('ClearDragunIntroStreams();',''),@('!IsEnemyTombstoned(capture.id)','IsEnemyTombstoned(capture.id)'))) {
    if(!$a.Contains($pair[0]) -and !$bridge.Contains($pair[0])){throw "Missing negative anchor $($pair[0])"}
    $caught=$false; try {Assert-W1106 ($a.Replace($pair[0],$pair[1])) ($bridge.Replace($pair[0],$pair[1]))}catch{$caught=$true}
    if(!$caught){throw "Mutation survived: $($pair[0])"}
}
'PASS W11-06: C#5 source parity, all 7 mutations rejected'

# Compile the real loop and its host adapter, substituting only engine/IO boundaries.
$pt=W1106Type $bridge EtgMultiplayerPlugin
$adapter=@($pt.Members | Where-Object {
    ($_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'DragunIntroCaptureLoop.IHost') -or
    $_.Identifier.ValueText -cin 'DragunIntroCaptureState','TickDragunIntroCaptures','ClearDragunIntroCaptures' -or
    ($_.Declaration -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'dragunIntroCaptureState')
} | ForEach-Object {$_.ToString()}) -join [Environment]::NewLine
$fixture=@'
namespace UnityEngine { public static class Time {public static float unscaledTime;} }
namespace EtgMultiplayer {
    sealed class DraGunIntroDoer {}
    sealed class DraGunController {}
    sealed class AIActor {
        internal bool ResourceError, SampleError;
        internal T GetComponent<T>() where T:class,new() {return new T();}
    }
    static class DragunIntroWire {internal sealed class Part {} internal sealed class Frame {}}
    sealed class DragunIntroResources {
        readonly AIActor actor;
        internal object DeclaredParticles {get{return null;}}
        internal DragunIntroResources(AIActor actor) {if(actor.ResourceError)throw new InvalidOperationException(); this.actor=actor;}
        internal object LiveRoots() {if(actor.SampleError)throw new InvalidOperationException(); return this;}
    }
    sealed class DragunIntroSampler {
        internal DragunIntroSampler(object x){}
        internal DragunIntroWire.Part[] SampleScreen(AIActor actor){return null;}
        internal DragunIntroWire.Frame Sample(ushort id,object roots,bool ended,DragunIntroWire.Part[] screen,out byte[][] packets) {
            if(ended != (roots==null))throw new Exception("roots/terminal");
            packets=new byte[][]{new byte[]{(byte)id,(byte)(ended?1:0)}};return new DragunIntroWire.Frame();
        }
    }
    public partial class EtgMultiplayerPlugin : DragunIntroCaptureLoop.IHost {
        __ADAPTER__
        sealed class EnemyState {internal AIActor actor;internal int floor;}
        readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>(),hostBossCandidates=new Dictionary<int,EnemyState>();
        bool IsClient,hosting=true,sessionStarted=true,canCreate=true; int hostFloorCounter=4, tombstone=-1;
        bool HasLiveBosses {get{return hostBossCandidates.Count!=0;}}
        bool CanCreateEnemyDummies(){return canCreate;} bool IsEnemyTombstoned(int id){return id==tombstone;}
        int[] sent=new int[256],ends=new int[256]; int logs, clears; bool checkClear; object beforeClear;
        void PublishDragunIntroFrame(byte[][] data){int id=data[0][0]; if(data[0][1]==1)ends[id]++;else sent[id]++;}
        void LogBoth(string s){logs++;}
        void ClearDragunIntroStreams(){clears++; if(checkClear && (dragunIntroCaptureState.dragunIntroCaptureGeneration!=beforeClear || dragunIntroCaptureState.dragunIntroCaptures.Count!=32 || dragunIntroCaptureState.dragunIntroCaptureErrors!=11))throw new Exception("reset order");}
        AIActor Add(int i){var state=new EnemyState{actor=new AIActor(),floor=4};enemyStates[i]=state;hostBossCandidates[i]=state;return state.actor;}
        static void Check(bool ok,string id){if(!ok)throw new Exception(id);}
        public static void Verify(){
            var h=new EtgMultiplayerPlugin(); var box=h.dragunIntroCaptureState;
            for(int i=0;i<33;i++)h.Add(i);
            Time.unscaledTime=0;h.IsClient=true;h.TickDragunIntroCaptures();Check(box.dragunIntroCaptures.Count==0,"client gate");h.IsClient=false;
            h.TickDragunIntroCaptures();Check(box.dragunIntroCaptures.Count==32 && h.sent[0]==1 && h.sent[31]==1 && h.sent[32]==0,"cap/first");
            Time.unscaledTime=0.049f;h.TickDragunIntroCaptures();Check(h.sent[0]==1,"early");
            Time.unscaledTime=0.05f;h.TickDragunIntroCaptures();Check(h.sent[0]==2,"due");
            h.enemyStates.Remove(0);h.tombstone=1;h.enemyStates[2]=new EnemyState{floor=4,actor=new AIActor()};h.enemyStates[3].floor=8;
            Time.unscaledTime=0.051f;h.TickDragunIntroCaptures();h.TickDragunIntroCaptures();
            for(int i=0;i<4;i++)Check(h.ends[i]==1 && h.sent[i]==2 && box.dragunIntroCaptures[i].closed,"single terminal "+i);
            h.hostBossCandidates[4].actor.SampleError=true;Time.unscaledTime=0.11f;h.TickDragunIntroCaptures();h.TickDragunIntroCaptures();Check(h.ends[4]==1 && h.logs==1 && h.sent[4]==2,"sample failure");
            var sink=(DragunIntroCaptureLoop.IHost)h;for(int i=0;i<10;i++)sink.Failed(new InvalidOperationException());
            Check(h.logs==8 && box.dragunIntroCaptureErrors==11,"eight error limit");
            h.beforeClear=box.dragunIntroCaptureGeneration;h.checkClear=true;h.ClearDragunIntroCaptures();
            Check(h.clears==1 && box.dragunIntroCaptureGeneration!=h.beforeClear && box.dragunIntroCaptures.Count==0 && box.dragunIntroCaptureErrors==0,"clear/generation");
            var h2=new EtgMultiplayerPlugin();h2.Add(0).ResourceError=true;h2.TickDragunIntroCaptures();Check(h2.logs==1 && h2.ends[0]==0 && h2.dragunIntroCaptureState.dragunIntroCaptures.Count==0,"resource failure");
        }
    }
}
'@
Add-Type -TypeDefinition ($a + [Environment]::NewLine + $fixture.Replace('__ADAPTER__',$adapter)) -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
'PASS W11-06: real adapter + real loop, offline C#5; cap 32, 0.05 s, four invalidation paths close once, exception retirement, eight logs and reset ordering'
