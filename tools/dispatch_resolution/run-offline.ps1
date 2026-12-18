param(
    [Parameter(Mandatory)][string]$Inputs,
    [Parameter(Mandatory)][string]$Unresolved,
    [Parameter(Mandatory)][string]$ExpectedInputsSha256,
    [Parameter(Mandatory)][string]$ExpectedUnresolvedSha256,
    [string]$EvidenceRoot
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
Set-Location $project
if (-not $EvidenceRoot) {
    $EvidenceRoot = Join-Path $project ('local\sync-implementation-20261009-084000\dispatch-resolution-native-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$EvidenceRoot = [IO.Path]::GetFullPath($EvidenceRoot)
if (Test-Path -LiteralPath $EvidenceRoot) { throw "Evidence output already exists: $EvidenceRoot" }
$parent = [IO.Path]::GetDirectoryName($EvidenceRoot)
[void][IO.Directory]::CreateDirectory($parent)
$staging = Join-Path $parent ('.dispatch-resolution-receipt-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($staging)
[IO.Directory]::Move($staging, $EvidenceRoot)
function New-Text([string]$Path, [string]$Text) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.Write($Text) } finally { $writer.Dispose() }
}
function New-Json([string]$Path, $Value) { New-Text $Path ($Value | ConvertTo-Json -Depth 40) }
function Identity([string]$Path) {
    $file = Get-Item -LiteralPath $Path
    return [ordered]@{path=$file.FullName; bytes=$file.Length; sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash}
}
$exitCode = 1
$toolExit = $null
$started = [DateTime]::UtcNow
try {
    $inputIdentity = Identity $Inputs
    $unresolvedIdentity = Identity $Unresolved
    $tool = Join-Path $project 'tools\dispatch_resolution\bin\Debug\net8.0\DispatchResolution.dll'
    $cecil = Join-Path $project 'tools\dispatch_resolution\bin\Debug\net8.0\Mono.Cecil.dll'
    $out = Join-Path $EvidenceRoot 'resolution'
    $argv = @($tool,'--inputs',$inputIdentity.path,'--unresolved',$unresolvedIdentity.path,'--out',$out)
    New-Json (Join-Path $EvidenceRoot 'command-start.json') ([ordered]@{
        command=@('dotnet')+$argv; cwd=$project; startedUtc=$started.ToString('o');
        expectedInputsSha256=$ExpectedInputsSha256; expectedUnresolvedSha256=$ExpectedUnresolvedSha256;
        inputs=$inputIdentity; unresolved=$unresolvedIdentity; tool=(Identity $tool); cecil=(Identity $cecil);
        sourceHashes=@(Get-ChildItem tools\dispatch_resolution,etg-test-lab\support\dispatch_resolution -File | ForEach-Object { Identity $_.FullName });
        noGameLaunch=$true; noDeployment=$true; productVerification=$false
    })
    if ($inputIdentity.sha256 -cne $ExpectedInputsSha256.ToUpperInvariant() -or
        $unresolvedIdentity.sha256 -cne $ExpectedUnresolvedSha256.ToUpperInvariant()) {
        throw 'Base-ledger inputs/unresolved hash mismatch; resolver was not invoked.'
    }
    $info = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.UTF8Encoding]::new($false)
    $info.StandardErrorEncoding = [Text.UTF8Encoding]::new($false)
    foreach ($arg in $argv) { $info.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($info)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $toolExit = $process.ExitCode
    New-Text (Join-Path $EvidenceRoot 'stdout.txt') $stdout.GetAwaiter().GetResult()
    New-Text (Join-Path $EvidenceRoot 'stderr.txt') $stderr.GetAwaiter().GetResult()
    $process.Dispose()
    New-Json (Join-Path $EvidenceRoot 'command-result.json') ([ordered]@{
        command=@('dotnet')+$argv; exit=$toolExit; stdout=(Identity (Join-Path $EvidenceRoot 'stdout.txt'));
        stderr=(Identity (Join-Path $EvidenceRoot 'stderr.txt')); finishedUtc=[DateTime]::UtcNow.ToString('o')
    })
    $receiptPath = Join-Path $out 'result.json'
    $receipt = [IO.File]::ReadAllText($receiptPath, [Text.Encoding]::UTF8) | ConvertFrom-Json -AsHashtable
    if ($receipt.exit -ne $toolExit) { throw 'Resolver receipt/process exit mismatch.' }
    if ($receipt.identities.inputs.sha256 -cne $ExpectedInputsSha256.ToUpperInvariant() -or
        $receipt.identities.unresolved.sha256 -cne $ExpectedUnresolvedSha256.ToUpperInvariant() -or
        (Identity $Inputs).sha256 -cne $ExpectedInputsSha256.ToUpperInvariant() -or
        (Identity $Unresolved).sha256 -cne $ExpectedUnresolvedSha256.ToUpperInvariant()) {
        throw 'Base-ledger identities changed during the offline run.'
    }
    New-Json (Join-Path $EvidenceRoot 'summary.json') ([ordered]@{
        schema=1; exit=$toolExit; outcome=$receipt.outcome; counts=$receipt.counts;
        outputComplete=$receipt.outputComplete; rowConservation=$receipt.rowConservation; readComplete=$receipt.readComplete;
        unresolvedCategories=$receipt.unresolvedCategories; unresolvedReasons=$receipt.unresolvedReasons;
        problemCount=$receipt.problemCount; otherKinds=$receipt.otherKinds; nativeInputs=$receipt.nativeInputs;
        inputs=$receipt.identities.inputs; unresolved=$receipt.identities.unresolved; tool=$receipt.identities.tool;
        result=(Identity $receiptPath); resolutions=(Identity (Join-Path $out 'resolutions.jsonl'));
        gameLaunched=$false; deployed=$false; productVerification=$false
    })
    $exitCode = $toolExit
    [ordered]@{exit=$toolExit; outcome=$receipt.outcome; counts=$receipt.counts; outputComplete=$receipt.outputComplete;
        problemCount=$receipt.problemCount; evidenceRoot=$EvidenceRoot; productVerification=$false} | ConvertTo-Json -Depth 8
} catch {
    New-Json (Join-Path $EvidenceRoot 'driver-error.json') ([ordered]@{error=$_.ToString(); exit=1; toolExit=$toolExit})
    $exitCode = 1
} finally {
    New-Json (Join-Path $EvidenceRoot 'run-result.json') ([ordered]@{
        schema=1; command=[Environment]::GetCommandLineArgs(); exit=$exitCode; toolExit=$toolExit;
        elapsedSeconds=([DateTime]::UtcNow-$started).TotalSeconds; evidenceRoot=$EvidenceRoot;
        gameLaunched=$false; deployed=$false; productVerification=$false
    })
}
Write-Host "Evidence: $EvidenceRoot"
exit $exitCode
