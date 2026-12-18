#requires -Version 7.0
# Production route members and Harmony enable hook; instrument endpoints, not Unity.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$routes=Join-Path $root 'src/Runtime/EtgDomainRoutes.cs'
$src=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'))
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Owner([string]$source) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt)
    if (@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count) { throw 'C# 5 parse failed' }
    $p=@($tree.GetRoot().DescendantNodes()|Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($p.Count -ne 1 -or $p[0].BaseList.Types[0].Type.ToString() -cne 'IEtgEnemyLifecycleRoute') { throw 'Not implemented by owner' }
    $f=@($p[0].DescendantNodes()|Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and ($_.Declaration.Type.ToString() -replace '\s') -ceq 'Dictionary<int,EnemyState>' })
    if ($f.Count -ne 1 -or $f[0].Declaration.Variables.Count -ne 1 -or $f[0].Declaration.Variables[0].Identifier.ValueText -cne 'enemyStates' -or $f[0].Modifiers.ToString() -cne 'private readonly') { throw 'Duplicate or changed enemyStates owner' }
    $f[0].ToString()
    foreach ($n in 'EnableEnemy','SpawnEnemy','TickEnemy','RetireEnemy','EnemyEnableHook') {
        $m=@($p[0].Members|Where-Object { $_.Identifier.ValueText -ceq $n })
        if ($m.Count -ne 1) { throw "Missing $n" }
        $m[0].ToString()
    }
}
$parts=(Owner $src) -join [Environment]::NewLine
$bad=$src.Replace('private const float EnemySnapInterval','private readonly Dictionary<int, EnemyState> shadow = new Dictionary<int, EnemyState>(); private const float EnemySnapInterval')
try { $null=Owner $bad; throw 'Second registry escaped' } catch { if ($_.Exception.Message -cne 'Duplicate or changed enemyStates owner') { throw } }
Write-Output 'NEGATIVE rejected: second registry'
$fixture=@'
using System;
using System.Collections.Generic;
public class AIActor { public int Id; }
namespace EtgMultiplayer {
internal struct PeerHandle {}
public partial class EtgMultiplayerPlugin : IEtgEnemyLifecycleRoute {
    OWNER_MEMBERS
    private sealed class EnemyState { public AIActor Actor; public byte[] Packet; }
    static EtgMultiplayerPlugin Instance;
    readonly EnemyState slot=new EnemyState();
    int enables,spawns,ticks,retires,obs; float delta; byte[] retired;
    void ObserveOldKingActor(AIActor a) { obs=obs*10+1; }
    void RenewAuthoredAudioEnemyLease(AIActor a) { obs=obs*10+2; }
    void OnEnemyEnabled(AIActor a) { enables++; slot.Actor=a; enemyStates[a.Id]=slot; }
    void HandleEnemySpawn(byte[] p) { spawns++; enemyStates[p[0]].Packet=p; }
    void TickEnemySync(float dt) { ticks++; delta=dt; }
    void HandleEnemyRemove(byte[] p) { retires++; retired=p; enemyStates.Remove(p[0]); }
    static int checks;
    static void Check(bool ok,string label) { checks++; if(!ok) throw new Exception(label); }
    static void Cycle(IEtgEnemyLifecycleRoute r,AIActor a,byte[] s,byte[] t) {
        r.EnableEnemy(a); r.SpawnEnemy(s); r.TickEnemy(0.125f); r.RetireEnemy(t);
    }
    static void Run() {
        var x=new EtgMultiplayerPlugin(); var y=new EtgMultiplayerPlugin();
        IEtgEnemyLifecycleRoute r=x;
        var a=new AIActor { Id=7 }; var b=new AIActor { Id=7 };
        byte[] s={7,3}, t={7,8};
        EnemyEnableHook(b); Instance=y; EnemyEnableHook(b);
        Check(y.obs==12 && y.enables==1 && y.enemyStates[7].Actor==b,"hook owner");
        r.EnableEnemy(a);
        Check(x.enables==1 && x.enemyStates.Count==1 && x.enemyStates[7].Actor==a && y.enemyStates[7].Actor==b,"enable owner");
        r.SpawnEnemy(s);
        Check(x.spawns==1 && x.enemyStates.ContainsKey(7) && x.enemyStates[7].Packet==s && y.slot.Packet==null,"spawn owner");
        r.TickEnemy(0.0625f); Check(x.ticks==1 && x.delta==0.0625f && y.ticks==0,"tick owner");
        r.RetireEnemy(t);
        Check(x.retires==1 && x.retired==t && x.enemyStates.Count==0 && y.enemyStates.Count==1 && y.retires==0,"retire owner");
        for(int i=0;i<8192;i++) Cycle(r,a,s,t);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;i++) Cycle(r,a,s,t);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(x.enables==108193 && x.spawns==108193 && x.ticks==108193 && x.retires==108193 && x.enemyStates.Count==0,"lost or doubled route");
        Check(bytes==0,"hot allocation");
        Console.WriteLine("Framework64 C#5: "+checks+" checks; 100000 cycles / 400000 dispatches; "+bytes+" B");
    }
    static int Main() { try { Run(); return 0; } catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; } }
}}
'@
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('etg-p3b05-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -Type Directory -Path $tmp
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
try {
    $env:TEMP=$tmp; $env:TMP=$tmp
    function Exercise([string]$label,[string]$body,[string]$reject) {
        $cs=Join-Path $tmp ($label+'.cs'); $exe=Join-Path $tmp ($label+'.exe')
        [IO.File]::WriteAllText($cs,$fixture.Replace('OWNER_MEMBERS',$body))
        & $csc /nologo /langversion:5 /platform:x64 /optimize+ /warnaserror+ "/out:$exe" $routes $cs
        if ($LASTEXITCODE -ne 0) { throw "$label compiler exit $LASTEXITCODE" }
        $out=(& $exe 2>&1|Out-String).Trim(); $ec=$LASTEXITCODE
        if ($reject) {
            if ($ec -ne 1 -or $out -cne $reject) { throw "$label wrong rejection ($ec): $out" }
            "NEGATIVE rejected: $label ($out)"
        } elseif ($ec -ne 0) { throw "$label exit ($ec): $out" } else { $out }
    }
    Exercise actual $parts ''
    foreach ($m in @(
        @('wrongEnable','OnEnemyEnabled(actor);','Instance.OnEnemyEnabled(actor);','enable owner'),
        @('swappedSpawn','HandleEnemySpawn(packet);','HandleEnemyRemove(packet);','spawn owner'),
        @('wrongDelta','TickEnemySync(dt);','TickEnemySync(0f);','tick owner'),
        @('doubleRetire','HandleEnemyRemove(packet);','HandleEnemyRemove(packet); HandleEnemyRemove(packet);','retire owner')
    )) {
        $bad=$parts.Replace($m[1],$m[2]); if ($bad -ceq $parts) { throw "Mutation not applied: $($m[0])" }
        Exercise $m[0] $bad $m[3]
    }
    'P3B05 PASS: 5/5 negative controls; offline only'
} finally {
    $env:TEMP=$oldTemp; $env:TMP=$oldTmp
    Remove-Item -LiteralPath $tmp -Recurse -Force
}
