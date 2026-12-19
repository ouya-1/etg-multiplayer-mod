#requires -Version 7.0
# The pacer is retired. Inspect all candidate sources; never run the experiment.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src'))

# Any use of the type (including an alias, method group or literal reflection name)
# outside its own declaration can reconnect it. Comments and filename mentions are not uses.
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$names = [regex]'\b(?:EtgMultiplayerGcPace|TickGcPace|ResetGcPace)\b'
function Find-PacerReference([string]$source) {
    if (!$names.IsMatch($source)) { return }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    foreach ($token in $root.DescendantTokens()) {
        if (!$names.IsMatch($token.ValueText)) { continue }
        if ($token.ValueText -ceq 'EtgMultiplayerGcPace' -and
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
    $hit = Find-PacerReference $source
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
    "#if INACTIVE_EXPERIMENT`nclass Plugin { void Update() { EtgMultiplayerGcPace.Tick(null); } }`n#endif"
)
foreach ($probe in $regressions) {
    if (!(Find-PacerReference $probe)) { throw "Guard missed: $probe" }
}
"#2847: failed run record retained; no archive path, layout or callable API required."
"PASS #2847: $($files.Count) production C# files, 0 pacer references outside the declaration; $($regressions.Count)/$($regressions.Count) negative controls rejected. Pacer not run."
