#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$stem = [IO.Path]::GetFullPath((Join-Path $src 'Gameplay/Combat/EtgMultiplayerDeathSummary'))
$registry = $stem + 'Registry.cs'
$coreName = 'DeathSummaryHookAvailabilityCore'
$target = 'deathSummaryLifecycleHooked'
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$ledger = @{ fields = 0; properties = 0; internalWrites = 0 }

function Audit([string]$source, [string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($source, $parse)
    # Parse every source; walk tokens only where a literal or escaped identifier could occur.
    if (!$source.Contains($target) -and $source -cnotmatch '\\[uU]') { return }
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.RawKind -ne [int][SyntaxKind]::IdentifierToken -or $token.ValueText -cne $target) { continue }
        $node = $token.Parent
        $owner = $node.Ancestors() | Where-Object { $_ -is [BaseTypeDeclarationSyntax] } | Select-Object -First 1
        $inside = $path -eq $registry -and $owner.Identifier.ValueText -ceq $coreName
        if ($node -is [VariableDeclaratorSyntax] -and $node.Parent.Parent -is [FieldDeclarationSyntax]) {
            if (!$inside -or $node.Parent.Parent.Modifiers.ToString() -cne 'private' -or $node.Parent.Type.ToString() -cne 'bool') { throw "Storage outside private core: $path" }
            $ledger.fields++; continue
        }
        if ($node -is [PropertyDeclarationSyntax]) {
            if ($path -ne $registry -or $owner.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $node.AccessorList.Accessors.ToString() -cnotmatch '^\s*get\s*\{' -or $node.AccessorList.Accessors.Count -ne 1) { throw "Not a read-only compatibility getter: $path" }
            $ledger.properties++; continue
        }
        foreach ($p in $node.Ancestors()) {
            if (($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -cin 'ref','out') -or $p -is [RefExpressionSyntax] -or ($p -is [PrefixUnaryExpressionSyntax] -and $p.OperatorToken.Text -ceq '&')) { throw "Escape: $path $p" }
            if (($p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Contains($token.Span)) -or (($p -is [PrefixUnaryExpressionSyntax] -or $p -is [PostfixUnaryExpressionSyntax]) -and $p.OperatorToken.Text -cin '++','--')) {
                if (!$inside) { throw "External write: $path $p" }
                $ledger.internalWrites++; break
            }
        }
    }
}

$files = @(Get-ChildItem -LiteralPath $src -File -Filter '*.cs' -Recurse)
foreach ($f in $files) { Audit ([IO.File]::ReadAllText($f.FullName)) $f.FullName }
if ($ledger.fields -ne 1 -or $ledger.properties -ne 1 -or $ledger.internalWrites -ne 3) { throw "Storage/compatibility/write ledger: $($ledger | Out-String)" }
$negatives = 0
foreach ($case in @('this.deathSummaryLifecycleHooked = true;', 'F(ref @deathSummaryLifecycleHooked);', 'F(out this.deathSummaryLifecycle\u0048ooked);')) {
    $expected = if ($case.Contains(' = ')) { 'External write:' } else { 'Escape:' }
    try { Audit ("partial class EtgMultiplayerPlugin { void Bad() { " + $case + " } }") 'negative.cs' }
    catch { if (!$_.Exception.Message.StartsWith($expected)) { throw }; $negatives++; continue }
    throw "Missed negative: $case"
}

function Class([string]$path, [string]$name) {
    $n = @([CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parse).GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($n.Count -ne 1) { throw "Missing/ambiguous class $name in $path" }
    $n[0]
}
$members = @((Class $registry 'EtgMultiplayerPlugin').Members) + @((Class ($stem+'.cs') 'EtgMultiplayerPlugin').Members)
$parts = foreach ($name in 'deathSummaryPages','deathSummaryHooks',$target,'InstallDeathSummaryHooks','RegisterDeathSummaryPage','RememberDeathSummaryPage','DiscoverDeathSummaryPages') {
    $m = @($members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($m.Count -ne 1) { throw "Missing/ambiguous $name" }
    if ($name -ceq 'InstallDeathSummaryHooks' -and $m[0].Body.Statements[0].ToString() -cne 'deathSummaryHooks.BeginInstallation();') { throw 'Installation must revoke availability before lookup or patching' }
    $m[0].ToString()
}

# Real core, registration/discovery, scan policy and installation. Only game and Harmony edges are fakes.
$source = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace UnityEngine {
    public class Transform {
        public bool fail;
        public Transform root { get { if (fail) throw new Exception("discovery"); return this; } }
        public T[] GetComponentsInChildren<T>(bool inactive) { return new T[0]; }
    }
    public class Object {
        public static int scans;
        public static T[] FindObjectsOfType<T>() { scans++; return new T[0]; }
    }
}
namespace EtgMultiplayer {
    public class AmmonomiconDeathPageController {
        public Transform transform = new Transform(); public bool isRightPage;
        public class GameObject { public bool activeInHierarchy; }
        public GameObject gameObject = new GameObject(); public void DoInitialize() {}
    }
    public class AmmonomiconPageRenderer { public void InitializeDeathPageRight() {} public void InitializeDeathPageLeft() {} }
    class HarmonyMethod { public HarmonyMethod(MethodInfo m) { if(m == null) throw new Exception("missing callback"); } }
    class Harmony {
        public Action<MethodInfo> observe;
        public void Patch(MethodInfo original, HarmonyMethod prefix=null, HarmonyMethod postfix=null, HarmonyMethod finalizer=null) { observe(original); }
    }
    static class AccessTools { public static MethodInfo Method(Type t, string n) { return t.GetMethod(n); } }
'@
$source += (Class $registry $coreName).ToString() + (Class ($stem+'PagesCore.cs') 'EtgMultiplayerDeathSummaryPagesCore').ToString()
$source += 'public partial class EtgMultiplayerPlugin {' + ($parts -join [Environment]::NewLine) + @'
    public static void DeathSummaryPagePostfix() {} public static void DeathSummaryLeftPagePostfix() {}
    public static void DeathSummaryInitPrefix() {} public static void DeathSummaryInitPostfix() {}
    public static void DeathSummaryInitFinalizer() {}
    string log; bool availableAtLog;
    void LogBoth(string text) { log=text; availableAtLog=deathSummaryLifecycleHooked; }
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    public static int Run() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var right=typeof(AmmonomiconPageRenderer).GetMethod("InitializeDeathPageRight");
        var left=typeof(AmmonomiconPageRenderer).GetMethod("InitializeDeathPageLeft");
        var init=typeof(AmmonomiconDeathPageController).GetMethod("DoInitialize");
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var get=typeof(EtgMultiplayerPlugin).GetProperty("deathSummaryLifecycleHooked",flags);
        Check(get!=null && !get.CanWrite && !(bool)get.GetValue(a,null) && !b.deathSummaryLifecycleHooked,"default / reflection getter");
        for (int mask=0; mask<8; mask++) {
            a.deathSummaryHooks.FinishInstallation(right,left,init);
            a.deathSummaryHooks.BeginInstallation();
            Check(!a.deathSummaryLifecycleHooked,"reset before evaluating mask "+mask);
            a.deathSummaryHooks.FinishInstallation((mask&1)!=0?right:null,(mask&2)!=0?left:null,(mask&4)!=0?init:null);
            Check(a.deathSummaryLifecycleHooked==(mask==7) && !b.deathSummaryLifecycleHooked,"three-entry conjunction/isolation "+mask);
        }
        string[] order={"InitializeDeathPageRight","InitializeDeathPageLeft","DoInitialize"};
        for(int fail=1; fail<=4; fail++) {
            a.deathSummaryHooks.FinishInstallation(right,left,init);
            var calls=new List<string>(); bool premature=false;
            var h=new Harmony();
            h.observe=delegate(MethodInfo m) {
                premature |= a.deathSummaryLifecycleHooked; calls.Add(m.Name);
                if (calls.Count==fail) throw new Exception("patch");
            };
            a.InstallDeathSummaryHooks(h);
            bool complete=fail==4;
            Check(!premature && a.deathSummaryLifecycleHooked==complete && a.availableAtLog==complete,"patch completion/reset "+fail);
            Check(calls.Count==Math.Min(fail,3),"patch count "+fail);
            for(int i=0;i<calls.Count;i++) Check(calls[i]==order[i],"patch order");
            Check(complete?a.log.Contains("[registered discovery]"):a.log.Contains("hooks failed"),"diagnostic "+fail);
        }
        b.deathSummaryHooks.FinishInstallation(right,left,init);
        a.RegisterDeathSummaryPage(null); var page=new AmmonomiconDeathPageController();
        a.RegisterDeathSummaryPage(page); a.DiscoverDeathSummaryPages(); a.DiscoverDeathSummaryPages();
        Check(a.deathSummaryLifecycleHooked && a.deathSummaryPages.Count==1 && UnityEngine.Object.scans==1,"healthy registration, one seed");
        page.transform.fail=true; a.RegisterDeathSummaryPage(page);
        Check(!a.deathSummaryLifecycleHooked && !a.availableAtLog && a.log.Contains("discovery fallback") && b.deathSummaryLifecycleHooked,"registration exception before log / isolation");
        page.transform.fail=false; a.RegisterDeathSummaryPage(page); a.DiscoverDeathSummaryPages(); a.DiscoverDeathSummaryPages();
        Check(!a.deathSummaryLifecycleHooked && UnityEngine.Object.scans==3,"registration does not re-enable; repeated fallback scans");
        a.InstallDeathSummaryHooks(new Harmony { observe=delegate(MethodInfo m) {} });
        a.DiscoverDeathSummaryPages();
        Check(a.deathSummaryLifecycleHooked && UnityEngine.Object.scans==3,"reinstallation stops repeated scans");
        return checks;
    }
}}
'@
$tree = [CSharpSyntaxTree]::ParseText($source,$parse)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) |
        ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
$opt = [CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [CSharpCompilation]::Create('W8DeathSummaryHooks',[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$opt)
$mem = [IO.MemoryStream]::new()
$emit = $comp.Emit($mem)
if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
$assembly = [Reflection.Assembly]::Load($mem.ToArray())
$checks = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
"PASS T3-P2-W8-10 src=$($files.Count) privateFields=1 externalWrites=0 refOut=0 negatives=$negatives runtime=$checks C#5 in-memory"
