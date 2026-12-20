#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Out = '',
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


function Assert-RunParent {
    if (-not [IO.Path]::IsPathFullyQualified($run) -or $run.StartsWith('\\') -or
        [IO.Path]::GetDirectoryName($run) -ine $temp) { throw 'Expected a direct local TEMP child.' }
    for ($a = Get-Item -LiteralPath $temp -Force; $null -ne $a; $a = $a.Parent) {
        if ($a.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked TEMP ancestry.' }
    }
}
function Get-RunSid([string]$path) {
    (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value
}
function Get-OwnedEntries([string[]]$allowedNames) {
    Assert-RunParent
    $root = Get-Item -LiteralPath $run -Force
    if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $root.FullName -ine $run -or $root.CreationTimeUtc -ne $created -or (Get-RunSid $run) -cne $owner) {
        throw 'Scratch root identity changed.'
    }
    $items = @(Get-ChildItem -LiteralPath $run -Force)
    foreach ($item in $items) {
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.Name -cnotin $allowedNames -or (Get-RunSid $item.FullName) -cne $owner) {
            throw "Unexpected scratch entry: $($item.Name)"
        }
    }
    $items
}
$project = [IO.Path]::GetFullPath($SourceRoot).TrimEnd('\')
$temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
$defaultOut = [string]::IsNullOrWhiteSpace($Out)
if ($defaultOut) { $Out = Join-Path $temp ('big-shotgun-wire-' + [guid]::NewGuid().ToString('N')) }
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Absolute output path required.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
$run = $Out
Assert-RunParent
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $run
$created = (Get-Item -LiteralPath $run -Force).CreationTimeUtc
$owner = Get-RunSid $run
$generated = [Collections.Generic.List[object]]::new()
function Register-Generated([string]$Path, [switch]$KeepForExplicitOut) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $item.DirectoryName -ine $run) { throw "Unexpected created file: $Path" }
    $generated.Add([ordered]@{path=$Path;name=$item.Name;created=$item.CreationTimeUtc;ownerAtCreation=(Get-RunSid $Path);
        keepForExplicitOut=[bool]$KeepForExplicitOut})
}
function Write-OwnedLog([string]$Name, [string]$Text) {
    $path = Join-Path $run $Name
    $log = [IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
    try {
        Register-Generated $path -KeepForExplicitOut
        $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
        $log.Write($bytes,0,$bytes.Length)
    } finally { $log.Dispose() }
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
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../support/BigShotgunWireTests.cs'))
    $fixture = $fixture.Replace('255', $revision.Groups[1].Value)
    $sources = @()
    $sources += Write-Generated 'ProtocolStub.cs' ('namespace EtgMultiplayer { internal static class WireProtocol { public const uint Magic = ' + $magic.Groups[1].Value + '; } }')
    $sources += (Resolve-EtgmSrc $project 'EtgMultiplayerPacketSlice.cs')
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
    $diagnostics = @($emitted.Diagnostics | ForEach-Object ToString)
    $compileText = if ($diagnostics.Count) { ($diagnostics -join [Environment]::NewLine) + [Environment]::NewLine } else { '' }
    Write-OwnedLog 'compile.log' $compileText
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
        if ($null -ne $stdout) { Write-OwnedLog 'test.log' ($stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { Write-OwnedLog 'test.stderr.log' ($stderr.GetAwaiter().GetResult()) }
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
    $result.cases = $counts[0]
    $result.status = 'PASS_OFFLINE_SELF_CHECK_NOT_ACCEPTANCE'
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {

    try {
        $allowed = @($generated | ForEach-Object { $_.name })
        $items = @(Get-OwnedEntries $allowed)
        foreach ($entry in $generated) {
            $item = $items | Where-Object FullName -CEQ $entry.path
            if ($null -eq $item -or $item.CreationTimeUtc -ne $entry.created -or (Get-RunSid $item.FullName) -cne $entry.ownerAtCreation) {
                throw "Generated file identity changed: $($entry.name)"
            }
        }
        if ($defaultOut) {
            foreach ($item in $items) { [IO.File]::Delete($item.FullName) }
            [IO.Directory]::Delete($run,$false)
            $result.cleanup = 'REMOVED_OWNED_TEMP'
        } else {
            foreach ($entry in $generated) {
                if (-not $entry.keepForExplicitOut) { [IO.File]::Delete($entry.path) }
            }
            $result.cleanup = 'REMOVED_OWNED_GENERATED_EXE; RETAINED_LOGS_RESULT'
            $stream = [IO.File]::Open((Join-Path $run 'result.json'),[IO.FileMode]::CreateNew)
            try {
                $bytes = [Text.Encoding]::UTF8.GetBytes(($result | ConvertTo-Json -Depth 6))
                $stream.Write($bytes,0,$bytes.Length)
            } finally { $stream.Dispose() }
        }
    } catch { $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Big Shotgun wire fixture failed; inspect retained logs.' }
