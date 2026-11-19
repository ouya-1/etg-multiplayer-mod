param(
    [string]$SourceRoot = '',
    [string]$Out = '',
    [int]$CompileTimeoutMs = 120000,
    [int]$TestTimeoutMs = 120000
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if (-not $SourceRoot) { $SourceRoot = Split-Path -Parent $PSScriptRoot }
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$fixture = Join-Path $PSScriptRoot 'FloorSlotAssignmentTests.cs'
$sessionPath = Join-Path $SourceRoot 'src/EtgMultiplayerSession.cs'
$floorPath = Join-Path $SourceRoot 'src/EtgMultiplayerFloors.cs'
$identityPath = Join-Path $SourceRoot 'src/EtgMultiplayerIdentity.cs'

# All generated C#/exe and raw logs live in one newly created TEMP directory.
# Source inputs are read in place; there are no snapshots, hashes or manifests.
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
if (-not $Out) { $Out = Join-Path $tempRoot ('etgm-floor-slot-840-' + [Guid]::NewGuid().ToString('N')) }
$Out = [IO.Path]::GetFullPath($Out)
$prefix = $tempRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $Out.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be below TEMP, never local/.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing existing output: $Out" }
$parent = Get-Item -LiteralPath (Split-Path -Parent $Out)
$cursor = $parent
while ($null -ne $cursor) {
    if (($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Reparse ancestor: $($cursor.FullName)" }
    $cursor = $cursor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).Owner
Write-Output "FLOOR-SLOT output=$Out source=$SourceRoot compileTimeoutMs=$CompileTimeoutMs testTimeoutMs=$TestTimeoutMs"

function Get-CSharpBlock([string]$Text, [string]$Anchor) {
    $start = $Text.IndexOf($Anchor, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing actual source anchor: $Anchor" }
    $open = $Text.IndexOf('{', $start)
    if ($open -lt 0) { throw "Missing source body: $Anchor" }
    # Ignore C# comments and quoted literals when balancing the actual method/class.
    $tokens = [regex]::Matches($Text.Substring($open), '//[^\r\n]*|/\*[\s\S]*?\*/|@"(?:[^"]|"")*"|"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*''|[{}]')
    $depth = 0
    foreach ($token in $tokens) {
        if ($token.Value -eq '{') { $depth++ }
        elseif ($token.Value -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $open + $token.Index + 1 - $start) }
        }
    }
    throw "Unclosed source body: $Anchor"
}

function Invoke-Bounded([string]$Program, [string[]]$Arguments, [string]$Log, [int]$TimeoutMs) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Program
    $info.WorkingDirectory = $SourceRoot
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    $null = $process.Start()
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit($TimeoutMs)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    $exitCode = if ($timedOut) { 124 } else { $process.ExitCode }
    $output = $stdout.GetAwaiter().GetResult()
    $errors = $stderr.GetAwaiter().GetResult()
    [IO.File]::WriteAllText($Log, $output + $errors, [Text.UTF8Encoding]::new($false))
    Write-Output ([pscustomobject]@{ program=$Program; arguments=$Arguments; exitCode=$exitCode; timedOut=$timedOut; log=$Log })
    $process.Dispose()
}

$result = [ordered]@{
    sourceRoot=$SourceRoot; fixture=$fixture; sessionSource=$sessionPath; floorSource=$floorPath; identitySource=$identityPath
    sourceMode='verbatim SlotAssign branch; actual AcceptWireSession, descriptor/wait/ready/Tick/reset methods'
    boundaries='complete packet shape/configured-host dispatcher; native load/input/destination; host snapshot; recovery; layout; transport; trace'
    nativeUnityExecution=$false; compileTimeoutMs=$CompileTimeoutMs; testTimeoutMs=$TestTimeoutMs
    compile=$null; test=$null; status='blocked'; error=$null; output=$Out
    cleanup=[ordered]@{removed=@(); retained=@(); blocked=$null}
}
$exitCode = 1
$generatedPath = Join-Path $Out 'FloorSlotProductPaths.cs'
$exe = Join-Path $Out 'FloorSlotAssignmentTests.exe'
try {
    $floors = [IO.File]::ReadAllText($floorPath)
    $session = [IO.File]::ReadAllText($sessionPath)
    $identity = [IO.File]::ReadAllText($identityPath)
    $start = $floors.IndexOf('private const byte MsgFloorDescriptor', [StringComparison]::Ordinal)
    $end = $floors.IndexOf('// P5-18：六个角色 Past', $start, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -lt 0) { throw 'Missing actual floor declarations.' }
    $parts = @($floors.Substring($start, $end - $start))
    foreach ($anchor in @(
        'internal static class FloorWindowState', 'private sealed class FloorDescriptor',
        'private static bool ValidRatSolution(', 'private static void RequireRatSolution(',
        'private static bool ValidPastRoute(', 'private static bool ValidShortcutRoute(',
        'internal static bool IsPastScene(',
        'private static byte[] BuildFloorDescriptor(', 'private static bool IsFloorDescriptorPacket(',
        'private void AcceptFloorDescriptor(',
        'private static byte[] CaptureRatSolution(', 'public static bool ResourcefulRatSolutionPrefix(',
        'private static bool RatSolutionMatches(',
        'private void BeginClientFloorWait(', 'private bool ClientFloorWaitMatches(',
        'private bool ClientFloorWaitExpired(', 'private bool ClientFloorWaitAllowsReady(',
        'private void FailClientFloorWait(', 'private bool ExplicitFloorRecoveryReady(',
        'private void ReleaseNetworkRestartInput(', 'private void HoldLobbyLoadInput(',
        'private void ReleaseLobbyLoadInput(', 'private void TickExplicitFloor(', 'private void ResetFloorDescriptors('
    )) { $parts += Get-CSharpBlock $floors $anchor }
    $parts += Get-CSharpBlock $identity 'private bool AcceptWireSession('
    $slot = Get-CSharpBlock $session 'if (type == MsgSlotAssign)'
    $parts += "private void AcceptSlotAssignment(byte[] data) { byte type = data[4];`n$slot`n}"
    $generated = "using System; using System.Reflection; using System.Text; using Dungeonator; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($parts -join "`n") + "`n} }"
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $csc = Join-Path $framework 'csc.exe'
    $compileArgs = @('/nologo', '/noconfig', '/utf8output', '/langversion:5',
        ('/reference:' + (Join-Path $framework 'System.dll')),
        ('/reference:' + (Join-Path $framework 'System.Core.dll')), "/out:$exe", $generatedPath, $fixture)
    $result.compile = Invoke-Bounded $csc $compileArgs (Join-Path $Out 'compile.log') $CompileTimeoutMs
    if ($result.compile.exitCode -eq 0) {
        $result.test = Invoke-Bounded $exe @() (Join-Path $Out 'test.log') $TestTimeoutMs
        $exitCode = $result.test.exitCode
        $result.status = if ($exitCode -eq 0) { 'passed' } else { 'failed' }
    } else {
        $exitCode = $result.compile.exitCode
        $result.status = 'failed'
    }
} catch {
    $result.error = $_.ToString()
    [IO.File]::WriteAllText((Join-Path $Out 'runner-error.log'), ($_ | Out-String), [Text.UTF8Encoding]::new($false))
} finally {
    # Retain raw stdout/stderr and exit results even on failure. Retire only the
    # generated C#/exe we own after checking ACL, ancestors and live consumers.
    try {
        $directory = Get-Item -LiteralPath $Out
        if ((Get-Acl -LiteralPath $Out).Owner -ne $owner) { throw 'Output ACL owner changed.' }
        $cursor = $directory
        while ($null -ne $cursor) {
            if (($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Reparse cleanup ancestor: $($cursor.FullName)" }
            $cursor = $cursor.Parent
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and ($_.CommandLine.Contains($generatedPath, [StringComparison]::OrdinalIgnoreCase) -or
                $_.CommandLine.Contains($exe, [StringComparison]::OrdinalIgnoreCase)))
        })
        if ($consumers.Count) { throw 'Generated files still have live process consumers.' }
        foreach ($path in @($generatedPath, $exe)) {
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path
                if ($item.DirectoryName -ne $directory.FullName -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Unowned or redirected generated file: $path" }
                Remove-Item -LiteralPath $path -Force -Confirm:$false
                $result.cleanup.removed += $path
            }
        }
    } catch { $result.cleanup.blocked = $_.ToString() }
    $result.cleanup.retained = @(Get-ChildItem -LiteralPath $Out -File | ForEach-Object { $_.FullName }) + (Join-Path $Out 'result.json')
    [IO.File]::WriteAllText((Join-Path $Out 'result.json'), ($result | ConvertTo-Json -Depth 7), [Text.UTF8Encoding]::new($false))
    Write-Output ($result | ConvertTo-Json -Depth 7)
}
exit $exitCode
