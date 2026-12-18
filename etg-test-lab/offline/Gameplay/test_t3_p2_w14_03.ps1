# Offline only: Roslyn scans src; only the real clock and language hook are compiled, in memory.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$target = 'keyConflictScanAt'
$coreName = 'KeyConflictRescanClockCore'
$idKind = [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken
$typeNode = [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]
$varNode = [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]
$methodNode = [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]

function Require($ok, [string]$message) { if (!$ok) { throw $message } }
function Node($root, [type]$type, [string]$name) {
    $found = @($root.DescendantNodes() | Where-Object { $_ -is $type -and $_.Identifier.ValueText -ceq $name })
    Require ($found.Count -eq 1) "Expected one $name; got $($found.Count)"
    return $found[0]
}
function Tokens($node) { return (($node.DescendantTokens() | ForEach-Object Text) -join '') }

# No legacy getters are necessary on this ticket. Reject *any* external identifier use,
# which also catches ++, compound assignments, qualified writes and ref/out arguments.
function ExternalNames($root, [bool]$ownerFile) {
    $count = 0
    foreach ($t in $root.DescendantTokens()) {
        if ($t.RawKind -ne $idKind -or $t.ValueText -cne $target) { continue }
        $owner = $t.Parent
        while ($null -ne $owner -and $owner -isnot $typeNode) { $owner = $owner.Parent }
        if (!$ownerFile -or $null -eq $owner -or $owner.Identifier.ValueText -cne $coreName -or
            $owner.Parent -isnot $typeNode -or $owner.Parent.Identifier.ValueText -cne 'KeyConflictDisplayState') { $count++ }
    }
    # Fail closed for matching identifiers in inactive conditional branches as well.
    foreach ($trivia in $root.DescendantTrivia()) {
        if ($trivia.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) { continue }
        foreach ($t in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($trivia.ToString())) {
            if ($t.RawKind -eq $idKind -and $t.ValueText -ceq $target) { $count++ }
        }
    }
    return $count
}

$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$notice = Join-Path $src 'Gameplay/ItemsAndOther/UI/EtgMultiplayerKeyConflictNotice.cs'
$menu = Join-Path $src 'Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs'
$notice = [IO.Path]::GetFullPath($notice); $menu = [IO.Path]::GetFullPath($menu)
$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Force -Filter '*.cs')
$noticeRoot = $menuRoot = $null
foreach ($file in $files) {
    $code = [IO.File]::ReadAllText($file.FullName)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $options)
    $root = $tree.GetRoot()
    if ($file.FullName -eq $notice) { $noticeRoot = $root }
    if ($file.FullName -eq $menu) { $menuRoot = $root }
    # All files are parsed. Only these files can spell the identifier, including Unicode escapes.
    if (!$code.Contains($target) -and !$code.Contains('\u') -and !$code.Contains('\U')) { continue }
    $bad = ExternalNames $root ($file.FullName -eq $notice)
    Require ($bad -eq 0) "$($file.FullName): $bad external or conditionally hidden $target use(s)"
}

$negatives = @('p.keyConflictScanAt=1f;', 'p.keyConflictScanAt++;', 'F(ref p.keyConflictScanAt);', 'F(out p.keyConflictScanAt);')
foreach ($mutation in $negatives) {
    $badTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Other { void Bad() { $mutation } }", $options)
    Require ((ExternalNames $badTree.GetRoot() $false) -eq 1) "Negative escaped: $mutation"
}

$core = Node $noticeRoot $typeNode $coreName
$clockField = (Node $noticeRoot $varNode 'keyConflictRescanClock').Parent.Parent
Require ((Tokens $clockField) -ceq 'privatereadonlyKeyConflictRescanClockCorekeyConflictRescanClock=newKeyConflictRescanClockCore();') 'Expected one readonly clock per plugin'
$optionsFile = Join-Path $src 'Gameplay/ItemsAndOther/UI/EtgMultiplayerKeyOptions.cs'
$optionsRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($optionsFile), $options).GetRoot()
$serviceField = (Node $optionsRoot $varNode 'keyConflictDisplay').Parent.Parent
Require ((Tokens $serviceField) -ceq 'privatereadonlyKeyConflictDisplayStatekeyConflictDisplay=newKeyConflictDisplayState();') 'One display and clock per plugin'
$clockView = Node $optionsRoot ([Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) 'keyConflictRescanClock'
Require ((Tokens $clockView) -ceq 'privateKeyConflictDisplayStatekeyConflictRescanClock{get{returnkeyConflictDisplay;}}') 'Language and frame must share the same service'
$display = Node $noticeRoot $typeNode 'KeyConflictDisplayState'
$dueForward = $display.Members | Where-Object { $_ -is $methodNode -and $_.Identifier.ValueText -ceq 'IsDue' }
$resetForward = $display.Members | Where-Object { $_ -is $methodNode -and $_.Identifier.ValueText -ceq 'ResetForLanguageChange' }
Require ((Tokens $dueForward.Body) -ceq '{returnkeyConflictRescanClock.IsDue(now);}' -and (Tokens $resetForward.Body) -ceq '{keyConflictRescanClock.ResetForLanguageChange();}') 'Clock forwarding'
$tick = Node $optionsRoot $methodNode 'TickKeyConflictNotice'
$refresh = Node $noticeRoot $methodNode 'RefreshKeyConflicts'
$show = Node $noticeRoot $methodNode 'ShowKeyConflict'
$draw = Node $noticeRoot $methodNode 'DrawKeyConflictNotice'
$noticeUntil = (Node $noticeRoot $varNode 'keyConflictNoticeUntil').Parent.Parent
Require ((Tokens $tick.Body.Statements[0]) -ceq 'if(keyConflictRescanClock.IsDue(Time.unscaledTime))RefreshKeyConflicts();') 'Tick must check the unscaled deadline before UI gating'
Require ((Tokens $refresh.Body.Statements[1]) -ceq 'if(gm!=null&&gm.IsLoadingLevel){keyConflictRescanClock.DeferWhileLoading(Time.unscaledTime);return;}') 'Loading must defer and return without scanning'
Require ((Tokens $refresh.Body.Statements[$refresh.Body.Statements.Count-1]) -ceq 'keyConflictRescanClock.ScanCompleted(Time.unscaledTime);') 'Reschedule only after normal scan'
Require ((Tokens $noticeUntil) -ceq 'privatefloatkeyConflictNoticeUntil;' -and (Tokens $show).Contains('keyConflictNoticeUntil=Time.unscaledTime+2f;')) 'Independent two-second notice deadline'
Require ((Tokens $draw.Body.Statements[0]).Contains('Time.unscaledTime>=keyConflictNoticeUntil')) 'Independent notice expiry'
$sync = Node $menuRoot $methodNode 'SyncUiLanguageState'
$initialized = (Node $menuRoot $varNode 'uiLanguageInitialized').Parent.Parent
$lastEn = (Node $menuRoot $varNode 'lastUiLanguageEn').Parent.Parent

$projection = @"
using System;
using System.Reflection;
public class W1403Probe
{
    $($core.ToString())
    $($clockField.ToString())
    $($initialized.ToString())
    $($lastEn.ToString())
    private static W1403Probe Instance;
    private static bool chinese;
    private static bool UiLanguageIsChinese() { return chinese; }
    private class Cache { public Action Invalidate; }
    private readonly Cache settlementViewCache = new Cache();
    $($sync.ToString())

    private static int checks;
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); ++checks; }
    private static float Before(float x) {
        int bits = BitConverter.ToInt32(BitConverter.GetBytes(x), 0);
        return BitConverter.ToSingle(BitConverter.GetBytes(bits - 1), 0);
    }
    public static int Run() {
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var fields = typeof(KeyConflictRescanClockCore).GetFields(declared);
        Check(fields.Length == 1 && fields[0].IsPrivate && !fields[0].IsStatic &&
            fields[0].Name == "keyConflictScanAt" && fields[0].FieldType == typeof(float), "private instance float");
        foreach (var m in typeof(KeyConflictRescanClockCore).GetMethods(declared)) {
            Check(m.ReturnType == typeof(void) || m.ReturnType == typeof(bool), "collection / reference escape");
            foreach (var p in m.GetParameters()) Check(!p.ParameterType.IsByRef, "ref/out parameter");
        }
        var a = new W1403Probe(); var b = new W1403Probe();
        var ca = a.keyConflictRescanClock; var cb = b.keyConflictRescanClock;
        Check(!Object.ReferenceEquals(ca, cb), "two owners");
        Check(!ca.IsDue(-float.Epsilon) && ca.IsDue(0f) && cb.IsDue(0f), "default zero, inclusive");
        Check(!ca.IsDue(float.NaN), "unordered comparison must not scan");
        ca.DeferWhileLoading(4f);
        Check(!ca.IsDue(Before(4.5f)) && ca.IsDue(4.5f), "loading boundary");
        ca.DeferWhileLoading(4.5f);
        Check(!ca.IsDue(Before(5f)) && ca.IsDue(5f), "loading retry boundary");
        Check(cb.IsDue(0f), "loading isolated");
        ca.ScanCompleted(7f);
        Check(!ca.IsDue(Before(8f)) && ca.IsDue(8f) && ca.IsDue(9f), "normal boundary");
        cb.ScanCompleted(12f);
        int invalidations = 0;
        a.settlementViewCache.Invalidate = delegate {
            Check(!ca.IsDue(-float.Epsilon) && ca.IsDue(0f), "must reset before invalidation");
            invalidations++;
        };
        object prior = AppDomain.CurrentDomain.GetData("ETGM_UI_EN");
        try {
            Instance = a; chinese = false; SyncUiLanguageState();
            Check(invalidations == 0 && !ca.IsDue(0f), "initialization is not a change");
            SyncUiLanguageState();
            Check(invalidations == 0 && !ca.IsDue(0f), "unchanged language is not a change");
            chinese = true; SyncUiLanguageState();
            Check(invalidations == 1 && ca.IsDue(0f), "first language change");
            ca.DeferWhileLoading(20f); chinese = false; SyncUiLanguageState();
            Check(invalidations == 2 && ca.IsDue(0f), "reverse language change");
            Check(!cb.IsDue(Before(13f)) && cb.IsDue(13f), "reset isolated");
            Instance = null; chinese = true; SyncUiLanguageState();
            Check(invalidations == 2, "absent plugin");
        } finally { AppDomain.CurrentDomain.SetData("ETGM_UI_EN", prior); }
        return checks;
    }
}
"@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5'
$n = [W1403Probe]::Run()
"PASS T3-P2-W14-03 src=$($files.Count) field=1 externalWrites=0 ref/out=0 mutableEscapes=0 negatives=$($negatives.Count) wiring=5 behavior=$n C#5/in-memory"
