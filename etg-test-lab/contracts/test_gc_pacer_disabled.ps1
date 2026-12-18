#requires -Version 7.0
# #2847: compile the retained experiment, but never execute Tick, Reset or SafeWindow.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src'))
$archive = (Get-Item -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerGcPacer.cs')).FullName
$code = [IO.File]::ReadAllText($archive)
$stubs = @'
namespace Dungeonator { }
namespace UnityEngine {
    public static class Time {
        public static float timeScale { get; set; }
        public static float realtimeSinceStartup { get; set; }
    }
}
public class GameManager {
    public static bool IsBossIntro { get; set; }
    public static GameManager Instance { get; set; }
    public bool IsLoadingLevel { get; set; }
}
'@
$types = @(Add-Type -TypeDefinition ($code + [Environment]::NewLine + $stubs) -CompilerOptions '/langversion:5' -PassThru)
$asm = $types[0].Assembly
$core = $asm.GetType('EtgMultiplayer.EtgMultiplayerGcPace', $true)
if (!$core.IsNotPublic -or !$core.IsAbstract -or !$core.IsSealed -or $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin')) {
    throw 'Expected the namespace-level internal static experiment without a plugin partial.'
}
$flags = [Reflection.BindingFlags]'DeclaredOnly,Static,NonPublic'
$tick = $core.GetMethod('Tick', $flags)
if ($tick.ReturnType -ne [bool] -or $tick.GetParameters().Count -ne 1 -or
    $tick.GetParameters()[0].ParameterType -ne [Action[string]] -or
    $core.GetMethod('Reset', $flags).ReturnType -ne [void] -or
    $core.GetMethod('SafeWindow', $flags).ReturnType -ne [string]) {
    throw 'The archived pacer entry points are missing or changed.'
}

# Any use of the type (including an alias, method group or literal reflection name)
# outside its own declaration can reconnect it. Comments and filename mentions are not uses.
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$names = [regex]'\b(?:EtgMultiplayerGcPace|TickGcPace|ResetGcPace)\b'
function Find-PacerReference([string]$source, [bool]$inArchive) {
    if (!$names.IsMatch($source)) { return }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    foreach ($token in $root.DescendantTokens()) {
        if (!$names.IsMatch($token.ValueText)) { continue }
        if ($inArchive -and $token.ValueText -ceq 'EtgMultiplayerGcPace' -and
            $token.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $token.Equals($token.Parent.Identifier)) { continue }
        return $token.ValueText
    }
    foreach ($trivia in $root.DescendantTrivia()) {
        if ($trivia.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia -and
            $names.IsMatch($trivia.ToString())) { return 'conditional pacer reference' }
    }
}

$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter '*.cs')
$failureRecord = $false
foreach ($f in $files) {
    $source = [IO.File]::ReadAllText($f.FullName)
    if ($source.Contains('gcpace-run2-20261019-0128') -and $source.Contains('不再接入 Update')) { $failureRecord = $true }
    $hit = Find-PacerReference $source ($f.FullName -eq $archive)
    if ($hit) { throw "Pacer is no longer isolated: $($f.FullName): $hit" }
}
if (!$failureRecord) { throw 'Missing the failed live run record and decision not to reconnect Update.' }

# Parse these regressions as data only; none of the snippets is executed.
$regressions = @(
    'class Plugin { void TickGcPace() {} }'
    'class Plugin { void Update() { ResetGcPace(); } }'
    'class Plugin { void Update() { EtgMultiplayerGcPace.Tick(null); } }'
    'using P = EtgMultiplayer.EtgMultiplayerGcPace; class Plugin { System.Action onStart = P.Reset; }'
    'class Plugin { System.Type t = System.Type.GetType("EtgMultiplayer.EtgMultiplayerGcPace"); }'
)
foreach ($probe in $regressions) {
    if (!(Find-PacerReference $probe $false)) { throw "Guard missed: $probe" }
}
"PASS #2847: archived helper compiled in memory (C# 5); plugin partial absent; failure record retained."
"PASS #2847: $($files.Count) production C# files, 0 pacer references outside the declaration; $($regressions.Count)/$($regressions.Count) negative controls rejected. Pacer not run."
