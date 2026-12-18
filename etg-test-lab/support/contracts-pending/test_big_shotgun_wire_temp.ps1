#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$SourceRoot = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))),
    [string]$ParserDirectory = $PSHOME
)
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath($SourceRoot).TrimEnd('\')
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $temp -or (Test-Path -LiteralPath $Out)) {
    throw 'Fresh direct TEMP child required.'
}
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[object]]::new()
function Register-Generated([string]$Path) {
    $generated.Add([ordered]@{path=$Path;ownerAtCreation=(Get-Acl -LiteralPath $Path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    Register-Generated $path
    return $path
}
$result = [ordered]@{status='INCOMPLETE';outputDirectory=$Out;compileSuccess=$false;testExit=$null;window='NOT_USED';
    nativeUnity=$false;cleanup='NOT_ATTEMPTED'}
$failed = $false
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $wire = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerBigShotgunWire.cs'))
    $protocol = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'))
    $revision = [regex]::Match($protocol, '(?m)^\s*public const byte Revision = (\d+);')
    if (-not $revision.Success) { throw 'Actual protocol revision missing.' }
    $magic = [regex]::Match($protocol, '(?m)^\s*public const uint Magic = ([^;]+);')
    if (-not $magic.Success) { throw 'Actual protocol magic missing.' }
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../BigShotgunWireTests.cs'))
    $fixture = $fixture.Replace('255', $revision.Groups[1].Value)
    $sources = @()
    $sources += Write-Generated 'ProtocolStub.cs' ('namespace EtgMultiplayer { internal static class WireProtocol { public const uint Magic = ' + $magic.Groups[1].Value + '; } }')
    $sources += Write-Generated 'Wire.cs' $wire
    $sources += Write-Generated 'Fixture.cs' $fixture
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    foreach ($path in $sources) {
        $null = $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $name)))
    }
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('BigShotgunWireFixture',
        $trees.ToArray(), $references.ToArray(), [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication))
    $exe = Join-Path $Out 'BigShotgunWireFixture.exe'
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose(); Register-Generated $exe }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object ToString))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral result.' }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8; $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $stdout = $stderr = $null
    try {
        if (-not $process.Start()) { throw 'Fixture process did not start.' }
        $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
        $result.testExit = $process.ExitCode
    } finally {
        if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
        $process.Dispose()
    }
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    $summary = @($lines | Where-Object { $_ -match '^BIG_SHOTGUN_WIRE cases=(\d+) failures=(\d+)$' })
    if ($summary.Count -ne 1) { throw 'Missing complete summary.' }
    $null = $summary[0] -match '^BIG_SHOTGUN_WIRE cases=(\d+) failures=(\d+)$'
    $counts = @([int]$Matches[1],[int]$Matches[2])
    $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    if ($counts[0] -ne 6 -or $outcomes.Count -ne 6 -or $counts[1] -ne $result.failures.Count -or $result.errors.Count -ne 0) {
        throw 'Incomplete case inventory or runtime error.'
    }
    if ($result.testExit -ne 0 -or $counts[1] -ne 0) { throw 'Fixture failed.' }
    $result.status = 'PASS_OFFLINE_SELF_CHECK_NOT_ACCEPTANCE'
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    $canWrite = $false
    try {
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Output owner changed.' }
        $canWrite = $true
        foreach ($entry in $generated) { if (Test-Path -LiteralPath $entry.path) { Remove-Item -LiteralPath $entry.path -Force } }
        $result.cleanup = 'REMOVED_OWNED_GENERATED_EXE; RETAINED_LOGS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) { $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM }
    $result | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Big Shotgun wire fixture failed; inspect retained logs.' }
