param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$project = (Resolve-Path -LiteralPath (Join-Path $ledger '..\..')).Path
$proposal = Join-Path $ledger 'pi-shot-next-20261011-190935-083'
$out = Join-Path $ledger ('shot-owner-coordinator-review-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw 'Refusing to overwrite review evidence' }
$null = New-Item -ItemType Directory -Path $out
$checks = [Collections.Generic.List[object]]::new()
$consumed = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
$runs = [Collections.Generic.List[object]]::new()
$report = [ordered]@{
    status = 'RUNNING'
    started = (Get-Date -Format o)
    nativeUnityExecution = $false
    productEdited = $false
    itemsClosed = 0
    scope = 'Re-execute exact matched compiled owner-transfer paths and bind their inputs; not native or whole-goal acceptance.'
}
function Identity([string]$Path) {
    $file = Get-Item -LiteralPath $Path
    [ordered]@{path=$file.FullName;size=$file.Length;sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash}
}
function Check([string]$Name, [bool]$Passed) {
    $checks.Add([ordered]@{name=$Name;passed=$Passed})
    if (-not $Passed) { throw $Name }
}
function Verify($Record) {
    $actual = Identity $Record.path
    $size = if ($Record.Contains('size')) { $Record.size } else { $Record.bytes }
    Check ('identity ' + $actual.path) ($actual.sha256 -ceq $Record.sha256.ToUpperInvariant() -and $actual.size -eq $size)
    if ($consumed.ContainsKey($actual.path)) {
        Check ('consistent identity ' + $actual.path) ($consumed[$actual.path].sha256 -ceq $actual.sha256)
    } else {
        $consumed.Add($actual.path, $actual)
    }
}
function Load([string]$Path) {
    $id = Identity $Path
    Verify $id
    Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable
}
function WriteFresh([string]$Path, $Value) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine(($Value | ConvertTo-Json -Depth 18)) }
    finally { $writer.Dispose() }
}
try {
    $build = Load (Join-Path $ledger 'build-checkpoint-world-reload-20261011-1740\result.json')
    Check 'exact V47 candidate before any shared owner-transfer edit' (
        $build.compileExit -eq 0 -and $build.sources.Count -eq 287 -and $build.references.Count -eq 17 -and
        $build.artifact.sha256 -ceq 'E56190E175BC519061DBAAE92A676588A78CFA72910E562F26785E15AD42E457')
    Verify $build.artifact
    foreach ($record in @($build.sources) + @($build.references) + @($build.compiler)) { Verify $record }
    $different = [Collections.Generic.List[string]]::new()
    $sourceNames = @($build.sources | ForEach-Object { Split-Path -Leaf $_.path } | Sort-Object)
    foreach ($sourceDir in @('current-source', 'proposed-source')) {
        $actualNames = @(Get-ChildItem -LiteralPath (Join-Path $proposal $sourceDir) -File -Filter '*.cs' |
            Select-Object -ExpandProperty Name | Sort-Object)
        Check ('exact source discovery ' + $sourceDir) (@(Compare-Object $sourceNames $actualNames).Count -eq 0)
    }
    foreach ($record in $build.sources) {
        $name = Split-Path -Leaf $record.path
        $before = Identity (Join-Path $proposal ('current-source\' + $name))
        $after = Identity (Join-Path $proposal ('proposed-source\' + $name))
        Verify $before
        Verify $after
        Check ('current source freeze ' + $name) ($before.sha256 -ceq $record.sha256)
        if ($before.sha256 -cne $after.sha256) { $different.Add($name) }
    }
    Check 'one proposed product file only' ($different.Count -eq 1 -and
        $different[0] -ceq 'EtgMultiplayerPlayerShotProduction.cs')
    $compiled = @{}
    foreach ($name in @('before-02', 'after-02')) {
        $dir = Join-Path $proposal $name
        $receipt = Load (Join-Path $dir 'result.json')
        Check ('compiled fixture boundary ' + $name) ($receipt.compileExit -eq 0 -and
            $receipt.checks -eq 95 -and $receipt.nativeUnityExecution -eq $false -and
            $receipt.harmonyExecution -eq $false -and $receipt.gamesLaunched -eq 0)
        foreach ($record in @($receipt.compiledInputs) + @($receipt.compiler, $receipt.executable)) { Verify $record }
        $manifest = Load $receipt.inputs.path
        foreach ($row in $manifest) { Verify $row.source; Verify $row.snapshot }
        $native = Load $receipt.nativeSpan.path
        foreach ($record in @($native.parser) + @($native.source, $native.generated)) { Verify $record }
        $nativeText = [IO.File]::ReadAllText($native.source.path)
        $generated = [IO.File]::ReadAllText($native.generated.path)
        Check ('exact native catch source span ' + $name) (
            $native.member -ceq 'WizardSpinShootBehavior.OnTriggerCollision' -and $native.verbatim -eq $true -and
            $nativeText.Substring($native.start, $native.length) -ceq
            $generated.Substring($native.generatedStart, $native.length))
        $compiled[$name] = @{}
        foreach ($record in $receipt.compiledInputs) { $compiled[$name][(Split-Path -Leaf $record.path)] = $record.sha256 }
        $text = @(& $receipt.executable.path 2>&1)
        $exit = $LASTEXITCODE
        $log = Join-Path $out ($name + '.log')
        [IO.File]::WriteAllLines($log, [string[]]$text, [Text.UTF8Encoding]::new($false))
        $caseCount = @($text | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
        $failures = @($text | Where-Object { $_ -match '^FAIL ' })
        $expectedFailures = if ($name -ceq 'before-02') { 15 } else { 0 }
        $expectedExit = if ($name -ceq 'before-02') { 1 } else { 0 }
        Check ('actual matched execution ' + $name) ($exit -eq $expectedExit -and $caseCount -eq 95 -and
            $failures.Count -eq $expectedFailures -and
            @($text | Where-Object { $_ -match '^PLAYER-SHOT-PRODUCTION checks=74 failures=0 ' }).Count -eq 1 -and
            @($text | Where-Object { $_ -match "^PLAYER-SHOT-OWNER checks=95 failures=$expectedFailures productRevision=131 " }).Count -eq 1)
        $runs.Add([ordered]@{name=$name;exit=$exit;checks=$caseCount;failures=$failures;log=(Identity $log);
            executable=$receipt.executable;expectedFailure=($expectedExit -ne 0)})
    }
    Check 'matched compiled input names' (
        @(Compare-Object @($compiled['before-02'].Keys | Sort-Object) @($compiled['after-02'].Keys | Sort-Object)).Count -eq 0)
    $compiledDelta = @($compiled['before-02'].Keys | Where-Object {
        $compiled['before-02'][$_] -cne $compiled['after-02'][$_]
    })
    Check 'identical matched fixtures and native projection' ($compiledDelta.Count -eq 1 -and
        $compiledDelta[0] -ceq 'EtgMultiplayerPlayerShotProduction.cs')
    foreach ($record in @($consumed.Values)) {
        Check ('no input changed during coordinator replay ' + $record.path) (
            (Get-FileHash -LiteralPath $record.path -Algorithm SHA256).Hash -ceq $record.sha256)
    }
    $report.status = 'PASS_BOUNDED_COORDINATOR_REPLAY_CURRENT_PRODUCT_STILL_FAILS'
} catch {
    $report.status = 'FAIL'
    $report.error = $_.Exception.ToString()
} finally {
    $report.finished = Get-Date -Format o
    $report.checks = $checks.ToArray()
    $report.runs = $runs.ToArray()
    $report.consumed = @($consumed.Values)
    $report.script = Identity $PSCommandPath
    Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'verifier.ps1')
    WriteFresh (Join-Path $out 'result.json') $report
    [ordered]@{status=$report.status;out=$out;checks=$checks.Count;failures=@($checks | Where-Object {-not $_.passed}).Count} |
        ConvertTo-Json -Compress
}
if ($report.status -eq 'FAIL') { exit 1 }
exit 0
