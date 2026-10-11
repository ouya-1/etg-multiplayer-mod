param(
    [string]$EvidenceRoot,
    [switch]$BuildOnly
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
Set-Location $project
if (-not $EvidenceRoot) {
    $EvidenceRoot = Join-Path $project ('local\sync-implementation-20261009-084000\dispatch-resolution-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$EvidenceRoot = [IO.Path]::GetFullPath($EvidenceRoot)
if (Test-Path -LiteralPath $EvidenceRoot) { throw "Evidence output already exists: $EvidenceRoot" }
[void][IO.Directory]::CreateDirectory($EvidenceRoot)
$cecil = Join-Path $project 'tools\sync_audit\bin\Debug\net8.0\Mono.Cecil.dll'
$steps = [Collections.Generic.List[object]]::new()
function Write-NewJson([string]$Path, $Value) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.Write(($Value | ConvertTo-Json -Depth 30)) } finally { $writer.Dispose() }
}
function Invoke-Recorded([string]$Name, [string[]]$CommandArgs) {
    $log = Join-Path $EvidenceRoot ($Name + '.log')
    $sourceHashes = @(Get-ChildItem tools\dispatch_resolution,tests\dispatch_resolution -File | ForEach-Object {
        [ordered]@{path=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    Write-NewJson (Join-Path $EvidenceRoot ($Name + '-start.json')) ([ordered]@{
        command=@('dotnet') + $CommandArgs; cwd=$project; sourceHashes=$sourceHashes;
        cecil=@{path=$cecil; sha256=(Get-FileHash $cecil -Algorithm SHA256).Hash}; startedUtc=[DateTime]::UtcNow.ToString('o')
    })
    # This script is invoked by PowerShell 7 -NoProfile. No shell executes input DLLs.
    & dotnet @CommandArgs *> $log
    $code = $LASTEXITCODE
    $receipt = [ordered]@{command=@('dotnet')+$CommandArgs; exit=$code; log=$log;
        logSha256=(Get-FileHash -LiteralPath $log -Algorithm SHA256).Hash; finishedUtc=[DateTime]::UtcNow.ToString('o')}
    Write-NewJson (Join-Path $EvidenceRoot ($Name + '-result.json')) $receipt
    $steps.Add($receipt)
    Write-Host "$Name exit=$code log=$log"
    return $code
}
$exitCode = 1
try {
    $exitCode = Invoke-Recorded '01-build-tool' @('build','tools/dispatch_resolution/DispatchResolution.csproj',"-p:CecilPath=$cecil",'--nologo')
    if ($exitCode -eq 0 -and -not $BuildOnly) {
        $exitCode = Invoke-Recorded '02-build-tests' @('build','tests/dispatch_resolution/DispatchResolutionTests.csproj',"-p:CecilPath=$cecil",'--nologo')
        if ($exitCode -eq 0) {
            $tool = Join-Path $project 'tools\dispatch_resolution\bin\Debug\net8.0\DispatchResolution.dll'
            $testTool = Join-Path $project 'tests\dispatch_resolution\bin\Debug\net8.0\DispatchResolutionTests.dll'
            $scanner = Join-Path $project 'tools\sync_audit\AuditScan.cs'
            $exitCode = Invoke-Recorded '03-test-executable' @($testTool,'--resolver',$tool,'--out',(Join-Path $EvidenceRoot 'tests'),'--scanner-source',$scanner)
        }
    }
} catch {
    Write-NewJson (Join-Path $EvidenceRoot 'driver-error.json') ([ordered]@{error=$_.ToString(); exit=1})
    $exitCode = 1
} finally {
    Write-NewJson (Join-Path $EvidenceRoot 'run-result.json') ([ordered]@{
        schema=1; command=[Environment]::GetCommandLineArgs(); exit=$exitCode; buildOnly=[bool]$BuildOnly;
        steps=@($steps.ToArray()); evidenceRoot=$EvidenceRoot; gameLaunched=$false; deployed=$false; productVerification=$false
    })
}
Write-Host "Evidence: $EvidenceRoot"
exit $exitCode
