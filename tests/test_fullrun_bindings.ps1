$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\fullrun-bindings-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$files = @('RealPlayFullRun.cs', 'RealPlayCombat.cs', 'RealPlayCombatResponse.cs',
    'FullRunBindingTests.cs', 'test_fullrun_bindings.ps1')
$manifest = foreach ($file in $files) {
    $target = Join-Path $run $file
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $target
    [pscustomobject]@{path=$file; sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $run 'RealPlayFullRun.cs'))
$methods = [regex]::Matches($source, '(?ms)^    private (?:bool FullRunBindingsCurrent|void (?:EnsureFullRunBindings|AssertFullRunBindings|RestoreFullRunBindings))\([^)]*\).*?^    \}')
if ($methods.Count -ne 4) { throw 'Binding method extraction mismatch' }
$baseline = "using System; using System.Collections.Generic; public sealed partial class RealPlayProbe {`n" +
    (($methods | ForEach-Object Value) -join "`n") + "`n}"
function Compile-Run([string]$Name, [string]$Text) {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$exe" $cs (Join-Path $run 'FullRunBindingTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Binding compilation failed: $Name" }
    $lines = @(& $exe)
    $exit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($lines -match '^FULLRUN-BINDINGS checks=')) { throw "Binding test did not finish: $Name" }
    return [pscustomobject]@{exit=$exit; text=$lines -join "`n"}
}
$result = Compile-Run 'baseline' $baseline
if ($result.exit -ne 0) { throw $result.text }
Write-Host $result.text
$mutations = @(
    @('stale-identity', '!object.ReferenceEquals(input.ActiveActions, fullRunActions)', 'false', 'replaced action set rejected'),
    @('lost-registration', '!action.UnfilteredBindings.Contains(binding)', 'false', 'removed binding rejected'),
    @('mid-sample-rebind', 'Check(!combatResponseActive,', 'Check(true,', 'no mid-sample rebind'),
    @('skip-measurement-guard', 'if (!FullRunBindingsCurrent(player))', 'if (false)', 'stale measured input rejected'),
    @('leak-value', 'binding.value = 0f;', '', 'stale input released'),
    @('leak-callback', 'binding.sampled = null;', '', 'stale input released'),
    @('lose-originals', 'foreach (BindingSource binding in entry.Value) entry.Key.AddBinding(binding);', '', 'old originals restored')
)
foreach ($m in $mutations) {
    if (-not $baseline.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $r = Compile-Run $m[0] $baseline.Replace($m[1], $m[2])
    if ($r.exit -eq 0 -or -not $r.text.Contains("FAIL $($m[3])")) { throw "Mutation not caught: $($m[0])" }
    Write-Host "MUTATION REJECTED $($m[0])"
}
$combat = [IO.File]::ReadAllText((Join-Path $run 'RealPlayCombat.cs'))
$response = [IO.File]::ReadAllText((Join-Path $run 'RealPlayCombatResponse.cs'))
if (-not $source.Contains('EnsureFullRunBindings(player, "enhancement");') -or
    -not $combat.Contains('EnsureFullRunBindings(combatPlayer, "floor-" + floor);') -or
    -not $response.Contains('EnsureFullRunBindings(combatPlayer, "response-" + floor);') -or
    -not $response.Contains('AssertFullRunBindings(combatPlayer);')) { throw 'Binding lifecycle wiring missing' }
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=$mutations.Count; wiringChecks=4} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Host "FULLRUN-BINDINGS $run"
