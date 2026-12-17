#requires -Version 7
param([switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
function New-DrillAssembly([string[]]$Sources, [string[]]$Defines = @()) {
    foreach ($d in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path (Join-Path $PSHOME "$d.dll") }
    $opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols($Defines)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $Sources) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $opt)
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
    })
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Drill'+[guid]::NewGuid().ToString('N'), $trees, $refs, $options)
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 35) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}
if ($ProjectionOnly) { return }
$root = Split-Path -Parent $PSScriptRoot
$dir = 'src/Gameplay/ItemsAndOther'
$names = 'DrillParticipants','DrillRooms','ActiveEffectAuthority','ActiveEffectWorld'
$all = @(Get-EtgmSourceFile (Join-Path $root 'src'))
$paths = @($names + 'DrillRequestCore' | ForEach-Object { Join-Path $root "$dir/EtgMultiplayer$_.cs" })
$index = New-TestInputIndex -SourceFiles $paths
$type = 'EtgMultiplayer.EtgMultiplayerPlugin'
$core = Get-TestMember -Index $index -Id "T:$type.DrillRequestCore"
$owner = Get-TestMember -Index $index -Id "F:$type.drillRequest"
if ($owner.Source -cne 'private readonly DrillRequestCore drillRequest = new DrillRequestCore();' -or
    ($core.Node.Modifiers.Text -join ' ') -cne 'private sealed') { throw 'owner' }
foreach ($n in 'pendingRemoteDrillItem','pendingDrillRequestChest') {
    $field = Get-TestMember -Index $index -Id "F:$type.DrillRequestCore.$n"
    if (($field.Node.Modifiers.Text -join ' ') -cne 'private') { throw "storage: $n" }
}
function Fields($text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $count = 0
    foreach ($node in $tree.GetRoot().Members.Members.Members) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            'static' -notin $node.Modifiers.Text -and 'const' -notin $node.Modifiers.Text) { $count += $node.Declaration.Variables.Count }
    }
    $count
}
function Check-External($text) {
    if ($text -cnotmatch 'pendingRemoteDrillItem|pendingDrillRequestChest|drillRequest|DrillRequestCore|\\[uU]') { return }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.ValueText -cin 'pendingRemoteDrillItem','pendingDrillRequestChest','DrillRequestCore') { throw "external: $token" }
        if ($token.ValueText -cne 'drillRequest') { continue }
        $expr = $token.Parent
        if ($expr.Parent.Name -eq $expr) { $expr = $expr.Parent }
        $call = $expr.Parent
        if ($call.Name.Identifier.ValueText -cin 'ClearRequestChest','SelectChest','BeginRemoteInvoke','EndRemoteInvoke','MatchesRemote','Clear' -and $call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
        if ($call.Name.Identifier.ValueText -ceq 'RequestChest' -and ($call.Parent.Kind().ToString() -eq 'EqualsExpression' -or ($call.Parent.Kind().ToString() -eq 'Argument' -and !$call.Parent.RefKindKeyword.Text))) { continue }
        throw "alias or write: $call"
    }
}
foreach ($f in $all) {
    $text = [IO.File]::ReadAllText($f.FullName)
    if ($f.FullName -eq $owner.Path) { $text = $text.Replace($owner.Source,'') }
    if ($f.FullName -eq $core.Path) { $text = $text.Replace($core.Source,'') }
    Check-External $text
}
foreach ($bad in 'pendingRemoteDrillItem = null;', 'Chest pendingDrillRequestChest;', 'var alias = drillRequest;', 'F(ref drillRequest.RequestChest);','F(out drillRequest);','drillRequest.RequestChest = null;') {
    $caught = $false
    try { Check-External "class C { void M() { $bad } }" } catch { $caught = $true }
    if (!$caught) { throw "escaped: $bad" }
}
# Inverse only the allowed substitutions. This pins all rejection predicates, both
# ownership reads, the early disconnect return and disposal ordering to Wave 1.
for ($i=0;$i -lt 4;$i++) {
    $old = (git --no-optional-locks --no-lazy-fetch show "e1154440:$dir/EtgMultiplayer$($names[$i]).cs") -join [char]10
    if ($LASTEXITCODE) { throw 'baseline' }
    $now = [IO.File]::ReadAllText($paths[$i]).Replace([string][char]13,'')
    $before = Fields $old
    $after = Fields $now
    if ($before -ne @(2,14,0,0)[$i] -or $after -ne @(1,14,0,0)[$i]) { throw "counts $before $after" }
    "$($names[$i]) $before -> $after"
    $back = $now.Replace($owner.Source, "private PaydayDrillItem pendingRemoteDrillItem;" + [char]10 + "        private Chest pendingDrillRequestChest;").
        Replace('drillRequest.BeginRemoteInvoke(item);','pendingRemoteDrillItem = item;').
        Replace('drillRequest.EndRemoteInvoke();','pendingRemoteDrillItem = null;').
        Replace('drillRequest.ClearRequestChest();','pendingDrillRequestChest = null;').
        Replace('drillRequest.SelectChest(chest);','pendingDrillRequestChest = chest;').
        Replace('drillRequest.RequestChest','pendingDrillRequestChest').
        Replace('plugin.drillRequest.MatchesRemote(__instance)','__instance == plugin.pendingRemoteDrillItem').
        Replace('drillRequest.Clear();','pendingRemoteDrillItem = null;' + [char]10 + '            pendingDrillRequestChest = null;')
    if ($back.Trim() -cne $old.Trim()) { throw "unexpected drift $($names[$i])" }
}
$part = [IO.File]::ReadAllText($paths[0])
$start = $part.IndexOf('drillRequest.BeginRemoteInvoke(item);')
$body = $part.Substring($start,$part.IndexOf('drillRequest.ClearRequestChest();',$start)-$start+'drillRequest.ClearRequestChest();'.Length)
$test = @'
using System;
using System.Collections;
using System.Reflection;
public class Probe {
    class Chest {}
    class PaydayDrillItem {
        public int id;
        public static bool operator ==(PaydayDrillItem a,PaydayDrillItem b) { return (object)a==null ? (object)b==null : (object)b!=null && a.id==b.id; }
        public static bool operator !=(PaydayDrillItem a,PaydayDrillItem b) { return !(a==b); }
    }
    static class GameManager { public static Probe Instance; }
    Probe Dungeon { get { return this; } }
    int fault, calls;
    IEnumerator Factory(object room,Chest chest) {
        if(!drillRequest.MatchesRemote(new PaydayDrillItem{id=7}) || chest!=drillRequest.RequestChest) throw new Exception("ownership");
        calls++;
        if(fault==1) throw new InvalidOperationException();
        return null;
    }
    void StartCoroutine(IEnumerator r) {
        if(drillRequest.MatchesRemote(new PaydayDrillItem{id=7}) || drillRequest.RequestChest==null) throw new Exception("early release");
        calls++;
        if(fault==2) throw new InvalidOperationException();
    }
    void Run(int f) {
        fault=f;
        var chest=new Chest();
        var item=new PaydayDrillItem{id=7};
        object room=null;
        var transition=typeof(Probe).GetMethod("Factory",BindingFlags.Instance|BindingFlags.NonPublic);
        drillRequest.SelectChest(chest);
        try {
            __BODY__
            if (f!=0) throw new Exception("exception lost");
        } catch(TargetInvocationException ex) { if(f!=1 || !(ex.InnerException is InvalidOperationException)) throw; }
          catch(InvalidOperationException) { if(f!=2) throw; }
        if(calls!=(f==1?1:2) || drillRequest.MatchesRemote(item) || drillRequest.RequestChest!=(f==0?null:chest)) throw new Exception("cleanup");
        drillRequest.BeginRemoteInvoke(item); drillRequest.Clear(); drillRequest.Clear();
        if(drillRequest.MatchesRemote(item) || drillRequest.RequestChest!=null) throw new Exception("repeat");
    }
    public static void Test() { for(int i=0;i<3;i++) { GameManager.Instance=new Probe(); GameManager.Instance.Run(i); } }
    __CORE__
}
'@
$test = $test.Replace('__CORE__', $core.Source + $owner.Source).Replace('__BODY__', $body.Replace('transition.Invoke(item,','transition.Invoke(this,'))
$assembly = New-DrillAssembly @($test)
$probe = $assembly.GetType('Probe',$true)
$probe::Test()
"Q3 PASS files=$($all.Count) externalWrites=0 negatives=6 invoke=3 delta=-1"
