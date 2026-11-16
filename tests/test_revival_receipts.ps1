param([switch]$Mutations, [string]$CapturePath = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root ('build/revival-receipts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw 'Preserving existing evidence' }
$null = New-Item -ItemType Directory -Path $out
$manifest = foreach ($relative in @('src/EtgMultiplayerLifecycle.cs', 'src/EtgMultiplayerHeroSacrifice.cs',
    'tests/RevivalReceiptTests.cs', 'tests/test_revival_receipts.ps1')) {
    $path = Join-Path $root $relative
    $hash = (Get-FileHash -LiteralPath $path).Hash
    $snapshot = Join-Path $out ([IO.Path]::GetFileName($path))
    Copy-Item -LiteralPath $path -Destination $snapshot
    if ((Get-FileHash -LiteralPath $snapshot).Hash -ne $hash) { throw "Freeze drift: $relative" }
    [ordered]@{ path = $relative; sha256 = $hash }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerLifecycle.cs'))
function Extract-Region([string]$Start, [string]$End) {
    $first = $source.IndexOf($Start, [StringComparison]::Ordinal)
    $last = $source.IndexOf($End, [Math]::Max(0, $first + $Start.Length), [StringComparison]::Ordinal)
    if ($first -lt 0 -or $last -le $first) { throw "Missing source boundary $Start" }
    return $source.Substring($first, $last - $first)
}
$declarations = Extract-Region '        private const byte MsgCoopLife' '        private sealed class RescueChannel'
$methods = Extract-Region '        private void ApplyLocalCoopRevival()' '        // R10.1: (visualEnd'
$methods += Extract-Region '        private void HandleCoopLife(byte[] packet)' '        // R14 finding C'
$methods += Extract-Region '        private static bool LifeIsDown(byte phase)' '        private '
$template = [IO.File]::ReadAllText((Join-Path $out 'RevivalReceiptTests.cs'))
$kindSource = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerHeroSacrifice.cs'))
$kind = [regex]::Match($kindSource, '(?s)internal enum CoopRevivalKind : byte\s*\{.*?\}').Value
$harness = $template.Replace('// SOURCE_DECLARATIONS', $declarations).Replace('// SOURCE_METHODS', $methods).Replace('// SOURCE_REVIVAL_KIND', $kind)
$captureHash = if ($CapturePath) { (Get-FileHash -LiteralPath $CapturePath).Hash } else { $null }
$results = [Collections.Generic.List[object]]::new()
function Invoke-Case([string]$Name, [string]$Code, [string]$ExpectedFailure = '') {
    $cs = Join-Path $out ($Name + '.cs')
    $exe = Join-Path $out ($Name + '.exe')
    [IO.File]::WriteAllText($cs, $Code)
    $compiler = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" $cs)
    $compiler | Set-Content -LiteralPath (Join-Path $out ($Name + '-compile.txt')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name" }
    $arguments = @()
    if ($CapturePath -and !$ExpectedFailure) { $arguments += $CapturePath }
    $lines = @(& $exe @arguments)
    $exitCode = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $out ($Name + '-result.txt')) -Encoding utf8
    $passed = if ($ExpectedFailure) { $exitCode -eq 1 -and $lines -contains "FAIL: $ExpectedFailure" } else { $exitCode -eq 0 }
    $results.Add([ordered]@{ name = $Name; exitCode = $exitCode; passed = $passed; output = $lines })
    if (!$passed) { throw "Regression failed: $Name ($($lines -join '; '))" }
}
try {
    Invoke-Case 'baseline' $harness
    if ($Mutations) {
        $cases = @(
            @('alive-receipt', 'life.phase != LifePhaseAlive)', 'true)', 'phase 0 restores once'),
            @('identity', 'life.identity != participantId', 'false', 'participant identity'),
            @('local-down', '!localDowned || settlementFinalized', 'false || settlementFinalized', 'idempotence 0'),
            @('settlement', '|| settlementFinalized ||', '|| false ||', 'finalized settlement'),
            @('ready', '|| !LocalVitalsReady()', '|| false', 'loading defers receipt'),
            @('positive-death', 'localVitals.deaths <= 0', 'false', 'positive death required'),
            @('death-episode', 'life.deaths != localVitals.deaths', 'false', 'death episode must match'),
            @('commit-episode', 'life.revivedDeaths != localVitals.deaths', 'false', 'uncommitted episode'),
            @('floor', 'life.reviveFloor != (IsClient ? myFloor : hostFloorCounter)', 'false', 'old floor receipt'),
            @('authority-down', '|| life.downed', '|| false', 'downed authority cannot restore'),
            @('native-success', "if (localDowned)`n", "if (false)`n", 'blocked native restore does not consume receipt'),
            @('local-recovery', 'localLifePhase = life.reason == LifeReasonFloorLoad ? LifePhaseAlive : LifePhaseRecovering;',
                'localLifePhase = LifePhaseAlive;', 'local recovery starts on native success 0')
        )
        foreach ($case in $cases) {
            $normalized = $harness.Replace("`r`n", "`n")
            if (!$normalized.Contains($case[1])) { throw "Missing mutation target: $($case[0])" }
            Invoke-Case $case[0] $normalized.Replace($case[1], $case[2]) $case[3]
        }
    }
} finally {
    [ordered]@{ nativeUnityExecution = $false; capturePath = $CapturePath; captureHash = $captureHash
        results = @($results.ToArray()) } | ConvertTo-Json -Depth 6 |
        Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    foreach ($entry in $manifest) {
        if ((Get-FileHash -LiteralPath (Join-Path $root $entry.path)).Hash -ne $entry.sha256) {
            throw "Input changed during regression: $($entry.path)"
        }
    }
    if ($CapturePath -and (Get-FileHash -LiteralPath $CapturePath).Hash -ne $captureHash) {
        throw 'Capture changed during regression'
    }
    Write-Output "Evidence: $out"
}
$results | ConvertTo-Json -Depth 5
