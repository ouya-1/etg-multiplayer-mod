$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\work-governor-clocks-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File |
    Where-Object { (Get-Content -LiteralPath $_.FullName -Raw).Contains('workGovernor.') } |
    ForEach-Object { $_.FullName })
$sources += Join-Path $project 'src\EtgMultiplayerWorkScheduler.cs'
$sources += Join-Path $PSScriptRoot 'WorkGovernorClockTests.cs'
$sources += $PSCommandPath
$inputs = @($sources | ForEach-Object {
    $copy = Join-Path $out (Split-Path -Leaf $_)
    Copy-Item -LiteralPath $_ -Destination $copy
    [pscustomobject]@{ source=$_; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
})
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8

# Restricted expression extraction, not a general C# parser. Unknown expressions fail closed.
# Alias assignments are taken from preceding source, never replaced with fixture clock constants.
$methods = 'BeginFrame|EndFrame|Enter|Exit|RemainingMsAt|TryReserveWorkFor|TryReserveWork|NoteStreamWaiting|NoteStreamDeferred|StreamWaitMs'
$calls = @()
foreach ($input in $inputs) {
    if ($input.source -notlike '*\src\*' -or $input.source -like '*WorkScheduler.cs') { continue }
    $text = Get-Content -LiteralPath $input.snapshot -Raw
    foreach ($call in [regex]::Matches($text, "workGovernor\.($methods)\(([^();]*)\)")) {
        $method = $call.Groups[1].Value
        $args = $call.Groups[2].Value.Split(',')
        $expr = if ($method -in @('BeginFrame','EndFrame')) { $args[0].Trim() } else { $args[-1].Trim() }
        $original = $expr
        $prefix = $text.Substring(0, $call.Index)
        for ($depth = 0; $depth -lt 4; $depth++) {
            $alias = [regex]::Match($expr, '^(?<id>[A-Za-z_]\w*)(?<tail>\s*\*\s*1000\.0)?$')
            if (-not $alias.Success) { break }
            $id = $alias.Groups['id'].Value
            $assignments = [regex]::Matches($prefix, "(?m)^\s*(?:(?:double|float)\s+)?$id\s*=\s*([^;]+);")
            if ($assignments.Count -eq 0) { throw "Unresolved clock alias $id in $($input.source)" }
            $assignment = $assignments[-1]
            $expr = $assignment.Groups[1].Value.Trim() + $alias.Groups['tail'].Value
            $prefix = $prefix.Substring(0, $assignment.Index)
        }
        if ($expr -notmatch '^Time\.realtimeSinceStartup(?:\s*\*\s*1000\.0)*$') {
            throw "Unsupported clock expression: $expr in $($input.source)"
        }
        $line = 1 + [regex]::Matches($text.Substring(0, $call.Index), "`n").Count
        $calls += [pscustomobject]@{
            file=(Split-Path -Leaf $input.source); line=$line; method=$method
            original=$original; expanded=$expr; index=$calls.Count
        }
    }
    $expected = [regex]::Matches($text, "workGovernor\.($methods)\(").Count
    $parsed = @($calls | Where-Object file -eq (Split-Path -Leaf $input.source)).Count
    if ($parsed -ne $expected) { throw "Unparsed clock callsite in $($input.source)" }
}
if ($calls.Count -lt 40) { throw 'Incomplete live clock coverage' }
$calls | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'callsites.json') -Encoding utf8
function Select-Clock([string]$File, [string]$Method, [string]$Original = '') {
    $matches = @($calls | Where-Object {
        $_.file -eq $File -and $_.method -eq $Method -and (-not $Original -or $_.original -eq $Original)
    })
    if ($matches.Count -eq 0) { throw "Missing selected clock $File $Method $Original" }
    return $matches[0].index
}
$aliases = [ordered]@{
    Begin = Select-Clock 'EtgMultiplayerMod.cs' 'BeginFrame'
    End = Select-Clock 'EtgMultiplayerMod.cs' 'EndFrame'
    Outer = Select-Clock 'EtgMultiplayerMod.cs' 'Enter'
    OuterExit = Select-Clock 'EtgMultiplayerMod.cs' 'Exit'
    Smoke = Select-Clock 'EtgMultiplayerCannonbalrogSmokeHost.cs' 'Enter'
    SmokeExit = Select-Clock 'EtgMultiplayerCannonbalrogSmokeHost.cs' 'Exit'
    SmokeReserve = Select-Clock 'EtgMultiplayerCannonbalrogSmokeHost.cs' 'TryReserveWork'
    MineReserve = Select-Clock 'EtgMultiplayerMineFlayerTrailHost.cs' 'TryReserveWork'
    GoopWait = Select-Clock 'EtgMultiplayerGoopBaseline.cs' 'NoteStreamWaiting'
    CatalogWait = Select-Clock 'EtgMultiplayerWorld.cs' 'NoteStreamWaiting'
}
$generated = [Collections.Generic.List[string]]::new()
$generated.Add('using System; public static partial class WorkGovernorClockTests {')
foreach ($array in @('Clocks','UnscaledMutants','DoubleScaledMutants')) {
    $generated.Add("private static readonly Func<float,double>[] $array = new Func<float,double>[] {")
    foreach ($call in $calls) {
        $expr = $call.expanded.Replace('Time.realtimeSinceStartup', 'seconds')
        if ($array -eq 'UnscaledMutants') { $expr = [regex]::Replace($expr, '\s*\*\s*1000\.0', '') }
        if ($array -eq 'DoubleScaledMutants') { $expr += ' * 1000.0' }
        $generated.Add("seconds => $expr,")
    }
    $generated.Add('};')
}
$generated.Add('private static readonly string[] Names = new string[] {')
foreach ($call in $calls) { $generated.Add('"' + $call.file + ':' + $call.line + ' ' + $call.method + '",') }
$generated.Add('};')
foreach ($alias in $aliases.GetEnumerator()) {
    $generated.Add("private static double $($alias.Key)(float seconds) { return Clocks[$($alias.Value)](seconds); }")
}
$generated.Add('}')
$generatedPath = Join-Path $out 'LiveClockExpressions.cs'
$generated | Set-Content -LiteralPath $generatedPath -Encoding utf8
$exe = Join-Path $out 'clocks.exe'
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler -nologo -langversion:5 "-out:$exe" (Join-Path $out 'EtgMultiplayerWorkScheduler.cs') `
    (Join-Path $out 'WorkGovernorClockTests.cs') $generatedPath 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log') | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Clock test compile failed' }
$text = (& $exe 2>&1 | Out-String)
$code = $LASTEXITCODE
$text | Set-Content -LiteralPath (Join-Path $out 'baseline.log') -Encoding utf8
$summary = [regex]::Match($text, 'Work governor clocks: (\d+) checks, (\d+) failures\.')
if ($code -ne 0 -or -not $summary.Success -or [int]$summary.Groups[2].Value -ne 0) {
    throw "Clock tests failed: $text"
}
foreach ($input in $inputs) {
    if ((Get-FileHash -LiteralPath $input.source).Hash -ne $input.sha256 -or
        (Get-FileHash -LiteralPath $input.snapshot).Hash -ne $input.sha256) { throw 'Clock test input drift' }
}
[pscustomobject]@{
    status='PASS'; checks=[int]$summary.Groups[1].Value; clockCallsites=$calls.Count
    expressionCounterexamples=2*$calls.Count; sourceDrift=0
    nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$text | Write-Host
Write-Host "WORK_GOVERNOR_CLOCKS_PASS $out"
