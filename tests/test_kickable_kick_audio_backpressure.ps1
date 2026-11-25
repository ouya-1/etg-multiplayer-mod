#requires -Version 7.0
# #859 source-bound positive/negative controls. Run only after editor stops.
# Uses a fresh exclusive TEMP directory; no local/, hashes, manifests, product build or native execution.
param(
    [string]$CandidateRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$OriginalRef = '2c5e744a',
    [switch]$SyntaxOnly
)
$ErrorActionPreference = 'Stop'
$CandidateRoot = (Resolve-Path -LiteralPath $CandidateRoot).Path
$fixturePath = Join-Path $PSScriptRoot 'KickableKickAudioBackpressureTests.cs'
$originPath = Join-Path $PSScriptRoot 'KickableKickAudioOriginTests.cs'

function Get-Block([string]$text, [string]$anchor, [switch]$BodyOnly) {
    $index = $text.IndexOf($anchor, [StringComparison]::Ordinal)
    if ($index -lt 0) { throw "Missing source member: $anchor" }
    $line = $text.LastIndexOf("`n", $index) + 1
    $open = $text.IndexOf('{', $index)
    if ($open -lt 0) { throw "Missing source body: $anchor" }
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq '{') { $depth++ }
        elseif ($text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) {
                if ($BodyOnly) { return $text.Substring($open + 1, $i - $open - 1) }
                return $text.Substring($line, $i - $line + 1)
            }
        }
    }
    throw "Unbalanced source body: $anchor"
}
function Read-Product([string]$name, [string]$ref) {
    if (-not $ref) { return [IO.File]::ReadAllText((Join-Path $CandidateRoot "src/$name")) }
    $lines = @(& git -C $CandidateRoot show "${ref}:src/$name" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "git show failed for $ref / $name" }
    return $lines -join "`n"
}
function Inject([string]$fixture, [string]$name, [string]$source) {
    $token = '// @@' + $name + '@@'
    if (-not $fixture.Contains($token)) { throw "Missing fixture seam: $name" }
    return $fixture.Replace($token, $source)
}
function Generate([string]$ref) {
    $audio = Read-Product 'EtgMultiplayerKickableKickAudio.cs' $ref
    $world = Read-Product 'EtgMultiplayerWorld.cs' $ref
    $mod = Read-Product 'EtgMultiplayerMod.cs' $ref
    $protocol = Read-Product 'EtgMultiplayerProtocol.cs' $ref
    $transport = Read-Product 'EtgMultiplayerTransport.cs' $ref
    $fixture = [IO.File]::ReadAllText($fixturePath)
    $fixture = Inject $fixture 'AUDIO' (Get-Block $audio 'public partial class EtgMultiplayerPlugin' -BodyOnly)
    $members = @(
        (Get-Block $world 'private byte[] WrapWithScope('),
        (Get-Block $world 'private byte[] WrapWorldPacket('),
        (Get-Block $world 'private bool BroadcastWorldPacket('),
        (Get-Block $world 'private SendResult TrySendWorldPacketToPeer('),
        (Get-Block $mod 'private void BroadcastPacket(')
    ) -join "`n"
    $fixture = Inject $fixture 'WORLD' $members
    $fixture = Inject $fixture 'SENDRESULT' (Get-Block $transport 'public enum SendResult')
    $constantStart = $protocol.IndexOf('public const byte Revision =', [StringComparison]::Ordinal)
    $constantEnd = $protocol.IndexOf('// The host hands out a fresh OriginBindingId', $constantStart, [StringComparison]::Ordinal)
    if ($constantStart -lt 0 -or $constantEnd -lt 0) { throw 'Missing real protocol scope slice' }
    $protocolSlice = 'using System; namespace EtgMultiplayer { public static class WireProtocol {' +
        $protocol.Substring($constantStart, $constantEnd - $constantStart) + '}' +
        (Get-Block $protocol 'public struct WireEnvelope') + (Get-Block $protocol 'public static class EnvelopeCodec') + '}'
    $origin = [IO.File]::ReadAllText($originPath)
    $stubsEnd = $origin.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal)
    if ($stubsEnd -lt 0) { throw 'Missing explicit Unity/Wwise stub boundary' }
    return [pscustomobject]@{
        Fixture = $fixture
        Protocol = $protocolSlice
        Stubs = $origin.Substring(0, $stubsEnd)
        Wire = (Read-Product 'EtgMultiplayerKickableKickAudioWire.cs' $ref)
        Owner = (Read-Product 'EtgMultiplayerOwnedAudioEmitter.cs' '')
    }
}

if ($SyntaxOnly) {
    # Source extraction and brace matching only. Not a C# parser, compilation or behavior test.
    $null = Generate ''
    $null = Generate $OriginalRef
    Write-Output 'SYNTAX-ONLY: current/base source seams extracted; no C# compile or behavior executed'
    return
}

$tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$null = Get-Item -LiteralPath $tempParent
$run = Join-Path $tempParent ('etgm-kick859-' + [Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $run) { throw 'Exclusive output already exists' }
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$results = [Collections.Generic.List[object]]::new()
$failure = $null
Write-Output ("OUTPUT=$run")

function Run-Child([string]$file, [string[]]$arguments, [string]$label) {
    $stdoutPath = Join-Path $run ($label + '.stdout.log')
    $stderrPath = Join-Path $run ($label + '.stderr.log')
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $file
    $info.WorkingDirectory = $CandidateRoot
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $arguments) { $info.ArgumentList.Add($argument) }
    $child = [Diagnostics.Process]::new()
    $child.StartInfo = $info
    $null = $child.Start()
    $children.Add($child)
    $stdout = $child.StandardOutput.ReadToEndAsync()
    $stderr = $child.StandardError.ReadToEndAsync()
    $timedOut = -not $child.WaitForExit(30000)
    if ($timedOut) { $child.Kill($true); $child.WaitForExit() }
    $text = $stdout.GetAwaiter().GetResult()
    $errors = $stderr.GetAwaiter().GetResult()
    [IO.File]::WriteAllText($stdoutPath, $text)
    [IO.File]::WriteAllText($stderrPath, $errors)
    return [pscustomobject]@{
        Exit = $child.ExitCode; TimedOut = $timedOut; Stdout = $text; Stderr = $errors
        Command = @($file) + $arguments; StdoutPath = $stdoutPath; StderrPath = $stderrPath
    }
}
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $csc
    foreach ($label in @('current', 'original')) {
        $ref = if ($label -eq 'original') { $OriginalRef } else { '' }
        $sources = Generate $ref
        $inputPaths = @()
        foreach ($part in @('Fixture', 'Protocol', 'Stubs', 'Wire', 'Owner')) {
            $path = Join-Path $run ($label + '-' + $part + '.cs')
            [IO.File]::WriteAllText($path, $sources.$part)
            $generated.Add($path); $inputPaths += $path
        }
        $exe = Join-Path $run ($label + '.exe')
        $generated.Add($exe)
        $args = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', "/out:$exe",
            ('/reference:' + (Join-Path $framework 'System.dll')),
            ('/reference:' + (Join-Path $framework 'System.Core.dll'))) + $inputPaths
        $compile = Run-Child $csc $args ($label + '-compile')
        $execute = $null
        if ($compile.Exit -eq 0 -and -not $compile.TimedOut) { $execute = Run-Child $exe @() ($label + '-run') }
        $pass = $compile.Exit -eq 0 -and -not $compile.TimedOut -and $null -ne $execute -and -not $execute.TimedOut
        if ($label -eq 'current') { $pass = $pass -and $execute.Exit -eq 0 }
        else {
            $pass = $pass -and $execute.Exit -eq 1 -and
                $execute.Stdout.Contains('FAIL partial-order-metrics: WouldBlock event retained after partial SDK acceptance')
        }
        $results.Add([pscustomobject]@{ Source = $label; OriginalRef = $ref; Passed = $pass; Compile = $compile; Run = $execute })
        if ($null -ne $execute) { Write-Output $execute.Stdout }
    }
    if (@($results | Where-Object { -not $_.Passed }).Count -gt 0) { throw 'Kick859 source controls failed; see result and logs' }
}
catch { $failure = $_.Exception.Message }
finally {
    $cleanup = [Collections.Generic.List[string]]::new()
    $blocked = $null
    try {
        foreach ($child in $children) {
            if (-not $child.HasExited) { $child.Kill($true); $child.WaitForExit() }
            $child.Dispose()
        }
        $item = Get-Item -LiteralPath $run
        if ($item.FullName -ne [IO.Path]::GetFullPath($run) -or (Get-Acl -LiteralPath $run).Owner -ne $owner) {
            throw 'TEMP ownership/path changed'
        }
        $ancestor = $item
        while ($null -ne $ancestor) {
            if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'TEMP ancestor is a reparse point' }
            $ancestor = $ancestor.Parent
        }
        # Only files generated above are disposable. Current/base source stay in repository;
        # stdout/stderr/result are retained even on failure; no recursive delete or local/ use.
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ne $run -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file cleanup blocked: $path" }
            Remove-Item -LiteralPath $path -Force -Confirm:$false
            $cleanup.Add($file.Name)
        }
    }
    catch { $blocked = $_.Exception.Message }
    [ordered]@{
        CandidateRoot = $CandidateRoot; OriginalRef = $OriginalRef
        Passed = ($null -eq $failure -and $null -eq $blocked -and $results.Count -eq 2)
        Failure = $failure; Results = $results.ToArray()
        SDK = 'SendTo/TrySendTo acceptance stubs; NOT SteamSockets/native bridge'
        NativeAudio = 'Unity/Wwise stubs; NOT actual audible output or game execution'
        GunSoul = 'phase transition/ready coroutine stub; original BroadcastWorldPacket and flush call retained'
        Metrics = 'sent=events x accepted targets; attempts=events x attempted targets; buffered=GunSoul handoff events'
        Cleanup = $cleanup.ToArray(); CleanupBlocked = $blocked
        Retained = 'stdout/stderr/result only; generated test sources and exes removed unless cleanup blocked'
    } | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
}
if ($failure -or $blocked) { throw ("$failure $blocked OUTPUT=$run") }
Write-Output ("PASS kick859 current + original real negative control OUTPUT=$run")
