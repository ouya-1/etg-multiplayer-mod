param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$ParserDirectory = '',
    [ValidateSet('none','abort-guard','abort-cleanup','retry-floor','normal-ui','cancel-stop')][string]$NegativeControl = 'none')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = $project }
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$shared = Join-Path (Split-Path -Parent $project) 'multiplayer_mod'
$roslyn = if ($ParserDirectory) { $ParserDirectory }
    elseif (Test-Path -LiteralPath (Join-Path $shared 'tools\sync_audit\bin\Debug\net8.0\Microsoft.CodeAnalysis.dll')) {
        Join-Path $shared 'tools\sync_audit\bin\Debug\net8.0'
    } else {
        'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'
    }
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $roslyn $name) }
$methods = @(
    @('EtgMultiplayerLifecycle.cs', 'CoopSlotConnected'),
    @('EtgMultiplayerLifecycle.cs', 'IsCoopDown'),
    @('EtgMultiplayerLifecycle.cs', 'CoopTeamWiped'),
    @('EtgMultiplayerLifecycle.cs', 'RestoreCoopPlayer'),
    @('EtgMultiplayerLifecycle.cs', 'RequestCoopGameOver'),
    @('EtgMultiplayerVitals.cs', 'ReadVitalsCore'),
    @('EtgMultiplayerFloors.cs', 'DescribeNativeDestination'),
    @('EtgMultiplayerFloors.cs', 'BuildFloorDescriptor'),
    @('EtgMultiplayerCheckpointTransfer.cs', 'BuildCheckpointPacket'),
    @('EtgMultiplayerCheckpointTransfer.cs', 'IsCompleteCheckpointPacket'),
    @('EtgMultiplayerSession.cs', 'DropConnection'),
    @('EtgMultiplayerReconnect.cs', 'ResetCurrentClientForReconnect'),
    @('EtgMultiplayerReconnect.cs', 'RebindSteamClientForReconnect')
)
$projection = [Text.StringBuilder]::new("using System; using System.Collections.Generic; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
foreach ($entry in $methods) {
    $text = [IO.File]::ReadAllText((Join-Path $sourceRoot ('src\' + $entry[0])))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $entry[1]
    })
    if ($nodes.Count -ne 1) { throw "Expected one method $($entry[0])/$($entry[1]), got $($nodes.Count)" }
    $null = $projection.Append($nodes[0].ToFullString()).AppendLine()
}
$lifeText = [IO.File]::ReadAllText((Join-Path $sourceRoot 'src/EtgMultiplayerLifecycle.cs'))
$waitReason = [regex]::Match($lifeText, '(?m)^        private const byte LifeReasonMidRunWait = [^;]+;')
if (-not $waitReason.Success) { throw 'MIDRUN_WAIT_REASON_MISSING' }
$null = $projection.AppendLine($waitReason.Value)
$revisionText = [IO.File]::ReadAllText((Join-Path $sourceRoot 'src\EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($revisionText, 'public const byte Revision = (\d+);').Groups[1].Value
if (-not $revision) { throw 'REVISION_MISSING' }
$kindText = [IO.File]::ReadAllText((Join-Path $sourceRoot 'src\EtgMultiplayerHeroSacrifice.cs'))
$kindTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($kindText)
$kind = @($kindTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CoopRevivalKind'
})
if ($kind.Count -ne 1) { throw 'REVIVAL_KIND_MISSING' }
$null = $projection.Append("private const byte ProtocolRevision = $revision; } ").Append($kind[0].ToFullString()).Append(' }')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ($OutputDirectory -and -not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_NOT_ABSOLUTE' }
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $tempRoot ('etgm521-clr-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($root).TrimEnd('\') -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Write-Output "OUTPUT=$root"
$generatedPaths = @()
$owned = $false
$result = [ordered]@{
    status = 'INCOMPLETE'; source = $sourceRoot; revision = [int]$revision; methods = $methods;
    compileExit = $null; testExit = $null; summary = $null; error = $null;
    nativeGameExecution = $false; harmonyExecution = $false;
    cleanup = [ordered]@{ state = 'NOT_ATTEMPTED'; removed = @(); error = $null }
}
try {
    if (Test-Path -LiteralPath $root) { throw 'OUTPUT_EXISTS' }
    $null = New-Item -ItemType Directory -Path $root
    $owned = $true
    $createdOwner = (Get-Acl -LiteralPath $root).Owner
    $clone = [IO.File]::ReadAllText((Join-Path $sourceRoot 'src\EtgMultiplayerClone.cs'))
    if ($NegativeControl -ne 'none') {
        $change = switch ($NegativeControl) {
            'abort-guard' { @('if (!sessionStarted || sessionEpoch != epoch || IsClient && link != LinkState.Connected) yield break;', 'if (false) yield break;', 'Clone abort does not consume or load') }
            'abort-cleanup' { @('clonePreparationPending = false;', ';', 'Clone abort releases ownership and retry floor') }
            'retry-floor' { @('preparedCloneFloor = -1;', ';', 'Clone same-floor retry after abort') }
            'normal-ui' { @('if (!completed || !disposed)', 'if (true)', 'normal Clone transition retains hidden UI and prepared floor') }
            'cancel-stop' { @('StopCoroutine(routine);', ';', 'Clone reset stops scheduled routine') }
        }
        $needle = $change[0]
        if ($NegativeControl -eq 'retry-floor') { $needle = '                        preparedCloneFloor = -1;' }
        if ([regex]::Matches($clone, [regex]::Escape($needle)).Count -ne 1) { throw 'MUTATION_TARGET_NOT_UNIQUE' }
        $clone = $clone.Replace($needle, $change[1])
    }
    foreach ($entry in @(
        @('projection.cs', $projection.ToString()),
        @('fixture.cs', [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CloneTests.cs'))),
        @('clone.cs', $clone),
        @('routes.cs', [IO.File]::ReadAllText((Join-Path $sourceRoot 'src\BossRushRoutes.cs')))
    )) {
        $path = Join-Path $root $entry[0]
        [IO.File]::WriteAllText($path, $entry[1], [Text.UTF8Encoding]::new($false))
        $generatedPaths += $path
    }
    $exe = Join-Path $root 'CloneTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/target:exe', "/out:$exe") + $generatedPaths
    $deflate = Join-Path $sourceRoot 'src\EtgMultiplayerCheckpointDeflate.cs'
    $arguments += @('/reference:System.dll', (Join-Path $sourceRoot 'src\EtgMultiplayerCompatCustomFloor.cs'))
    if (Test-Path -LiteralPath $deflate) { $arguments += @('/reference:System.dll', $deflate) } # DeflateStream with /noconfig
    $output = @(& $csc @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { $output; throw 'FIXTURE_COMPILE_FAILED' }
    $generatedPaths += $exe
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'test.log') -Encoding utf8NoBOM
    $output
    $result.summary = $output | Where-Object { $_ -match '^SUMMARY ' } | Select-Object -Last 1
    $result.status = if ($result.testExit -eq 0) { 'PASS' } else { 'FAILED' }
    if ($NegativeControl -ne 'none') {
        if ($result.testExit -ne 1 -or -not (($output -join "`n").Contains('FAIL ' + $change[2]))) { throw 'MUTATION_NOT_DETECTED' }
        $result.status = 'PASS'; $result.negativeControl = $NegativeControl
    }
} catch { $result.error = $_.Exception.Message; Write-Output "INCOMPLETE=$($result.error)" }
finally {
    if ($owned) {
        [IO.File]::WriteAllText((Join-Path $root 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
        try {
            $fullRoot = [IO.Path]::GetFullPath($root)
            if ([IO.Path]::GetDirectoryName($fullRoot).TrimEnd('\') -ne $tempRoot) { throw 'OUTSIDE_OWNED_OUTPUT' }
            $cursor = $fullRoot
            while ($cursor) {
                if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_ANCESTOR=$cursor" }
                $cursor = [IO.Path]::GetDirectoryName($cursor)
            }
            $owner = (Get-Acl -LiteralPath $fullRoot).Owner
            $ownerSid = [Security.Principal.NTAccount]::new($owner).Translate([Security.Principal.SecurityIdentifier]).Value
            if ($owner -ne $createdOwner -or -not [Security.Principal.WindowsIdentity]::GetCurrent().Groups.Contains(
                [Security.Principal.SecurityIdentifier]::new($ownerSid))) { throw 'OUTPUT_OWNER_CHANGED' }
            foreach ($child in Get-ChildItem -LiteralPath $fullRoot -Recurse -Force) {
                if ($child.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_CHILD=$($child.FullName)" }
            }
            $live = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
                $_.ProcessId -ne $PID -and
                (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($fullRoot + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                 ($_.CommandLine -and $_.CommandLine.IndexOf($fullRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0))
            })
            if ($live.Count -ne 0) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
            foreach ($path in $generatedPaths) {
                $full = [IO.Path]::GetFullPath($path)
                if (-not $full.StartsWith($fullRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'GENERATED_PATH_ESCAPES_OUTPUT' }
                if (Test-Path -LiteralPath $full) {
                    if ((Get-Acl -LiteralPath $full).Owner -ne $createdOwner) { throw 'GENERATED_OWNER_CHANGED' }
                }
            }
            foreach ($path in $generatedPaths) {
                if (Test-Path -LiteralPath $path) {
                    Remove-Item -LiteralPath $path -Force -Confirm:$false
                    $result.cleanup.removed += [IO.Path]::GetFileName($path)
                }
            }
            $result.cleanup.state = 'REMOVED_GENERATED_ONLY'
        } catch { $result.cleanup.state = 'BLOCKED'; $result.cleanup.error = $_.Exception.Message }
        [IO.File]::WriteAllText((Join-Path $root 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
        Write-Output "RESULT=$(Join-Path $root 'result.json') cleanup=$($result.cleanup.state)"
    }
}
if ($result.status -ne 'PASS' -or $result.cleanup.state -eq 'BLOCKED') { exit 1 }
exit 0
