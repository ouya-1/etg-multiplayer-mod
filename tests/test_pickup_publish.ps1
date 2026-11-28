param(
    [string]$SourceDirectory = '',
    [string]$SourceRevision = '',
    [string]$ParserDirectory = '',
    [string]$OutputDirectory = '',
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' }
$sourceProject = Split-Path -Parent $source
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { $PSHOME }
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $parser $assembly)
}
if ($SourceRevision) {
    $revision = @(& git -C $sourceProject rev-parse --verify --end-of-options ($SourceRevision + '^{commit}'))
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $SourceRevision" }
    $SourceRevision = $revision -join ''
}
$members = [ordered]@{
    'EtgMultiplayerSharing.cs' = @('PublishPickupDefinition')
    'EtgMultiplayerPickups.cs' = @('MsgPickupSpawn', 'PickupHeaderSize', 'NetPickup', 'BuildPickupMessage')
    'EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes', 'PickupState')
    'EtgMultiplayerMod.cs' = @('Magic')
    'EtgMultiplayerSession.cs' = @('PeerTimeout')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    'EtgMultiplayerCombat.cs' = @('IsFinite')
    'EtgMultiplayerProtocol.cs' = @('Revision')
    'EtgMultiplayerCompatWireMap.cs' = @('FirstExternal', 'GroundExternalIdFlag')
}
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('etgm1192-publish-' + [guid]::NewGuid().ToString('N'))
}
$root = $root.TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($root) -ne $tempRoot -or
    [IO.Path]::GetFileName($root) -notlike 'etgm1192-publish-*') { throw 'OUTPUT_NOT_EXCLUSIVE_TEMP' }
if (Test-Path -LiteralPath $root) { throw 'OUTPUT_EXISTS' }
$cursor = $tempRoot
while ($cursor) {
    if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
$null = New-Item -ItemType Directory -Path $root
$owner = (Get-Acl -LiteralPath $root).Owner
$generated = @((Join-Path $root 'Projection.cs'), (Join-Path $root 'PickupPublishTests.exe'))
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1192; source = $source; sourceRevision = $SourceRevision;
    compileOnly = $CompileOnly.IsPresent; members = @(); compileExit = $null; testExit = $null;
    checks = $null; failures = $null; summary = $null; failedChecks = @(); error = $null;
    instrumentation = @('BuildPickupMessage entry: publishBuildCalls++');
    boundaries = @('PublishPickupDefinition, BuildPickupMessage and the selected product state encoder execute.',
        'Three known stock gun IDs use identity wire IDs in the fixture; external catalogs are not tested.',
        'Peer table, handles and Unity Vector2 are fixture data; SendWorldPacket is a reference-preserving sink.',
        'Repeat calls model periodic invocations; TickSharedPickups scheduling is not executed.',
        'SourceRevision selects all product members; current fixture and expectations stay identical.',
        'Baseline behavior failures remain FAILED with exit 1; setup, compilation and unexpected exceptions are ERROR.',
        'No Unity, Steam, actual delivery, allocation timing or four-player performance measurement.');
    nativeExecution = $false; windowUsed = $false; cleanup = 'NOT_ATTEMPTED'
}
Write-Output "OUTPUT=$root"
try {
    $projection = [Text.StringBuilder]::new('using System; using System.Collections.Generic; using System.IO; using System.Text; using UnityEngine; using PeerHandle = System.Int32; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $wireRevision = ''
    $encoder = ''
    $mapFields = @()
    foreach ($file in $members.Keys) {
        if ($file -eq 'EtgMultiplayerCompatWireMap.cs' -and $encoder -ne 'EncodePickupStateCore') { continue }
        if ($SourceRevision) {
            $text = @(& git -C $sourceProject show "${SourceRevision}:src/$file")
            if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $file" }
            $text = $text -join "`n"
        } else { $text = [IO.File]::ReadAllText((Join-Path $source $file)) }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        $names = $members[$file]
        if ($file -eq 'EtgMultiplayerCompatWireMap.cs' -and $text.Contains('GroundExternalGunLinkFlag')) { $names += 'GroundExternalGunLinkFlag' }
        if ($file -eq 'EtgMultiplayerPickupState.cs') {
            $encoder = if ($text.Contains('EncodePickupStateCore(')) { 'EncodePickupStateCore' } else { 'EncodePickupState' }
            if ($encoder -eq 'EncodePickupStateCore') { $names += @('PickupStateMinimum', 'PickupStateEncodedSize') }
            if ($text.Contains('TryMetronomeGun(')) { $names += @('TryMetronomeGun','TryMetronomeLayout') }
            $names += $encoder
            $result.instrumentation += "${encoder} entry: publishEncodeCalls++"
        }
        foreach ($name in $names) {
            $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
                (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1)
            })
            if ($nodes.Count -ne 1) { throw "SOURCE_MEMBER_NOT_UNIQUE ${file}:$name" }
            $node = $nodes[0]
            if ($name -eq 'BuildPickupMessage' -or $name -ceq $encoder) {
                $counter = if ($name -eq 'BuildPickupMessage') { 'publishBuildCalls++;' } else { 'publishEncodeCalls++;' }
                $statement = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement($counter)
                $node = $node.WithBody($node.Body.WithStatements($node.Body.Statements.Insert(0, $statement)))
            }
            if ($file -eq 'EtgMultiplayerProtocol.cs') { $wireRevision = $node.ToFullString() }
            elseif ($file -eq 'EtgMultiplayerCompatWireMap.cs') { $mapFields += $node.ToFullString() }
            else { $null = $projection.AppendLine($node.ToFullString()) }
            $result.members += $file + ':' + $name
        }
    }
    $null = $projection.AppendLine('} public static class WireProtocol { ' + $wireRevision + ' }')
    if ($mapFields.Count) { $null = $projection.AppendLine('internal sealed partial class CompatPickupWireMap { ' + ($mapFields -join "`n") + ' }') }
    $null = $projection.AppendLine('}')
    [IO.File]::WriteAllText($generated[0], $projection.ToString(), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/target:exe', "/out:$($generated[1])",
        '/reference:System.dll', '/reference:System.Core.dll', $generated[0], (Join-Path $PSScriptRoot 'PickupPublishTests.cs'))
    $compile = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $root 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { $compile; throw 'FIXTURE_COMPILE_FAILED' }
    if ($CompileOnly) { $result.status = 'COMPILED_NOT_RUN' }
    else {
        $output = @(& $generated[1] 2>&1 | ForEach-Object { "$_" })
        $result.testExit = $LASTEXITCODE
        $output | Set-Content -LiteralPath (Join-Path $root 'test.log') -Encoding utf8NoBOM
        $output
        $result.failedChecks = @($output | Where-Object { $_ -match '^FAIL ' })
        if (@($output | Where-Object { $_ -match '^ERROR ' }).Count) { throw 'FIXTURE_UNEXPECTED_EXCEPTION' }
        $result.summary = $output | Where-Object { $_ -match '^PICKUP_PUBLISH checks=\d+ failures=\d+$' } | Select-Object -Last 1
        if (-not $result.summary) { throw 'PUBLISH_SUMMARY_MISSING' }
        $summary = [regex]::Match($result.summary, 'checks=(\d+) failures=(\d+)')
        $result.checks = [int]$summary.Groups[1].Value
        $result.failures = [int]$summary.Groups[2].Value
        if ($result.failures -ne $result.failedChecks.Count -or
            ($result.testExit -eq 0) -ne ($result.failures -eq 0) -or $result.testExit -notin @(0, 1)) { throw 'PUBLISH_RESULT_INCONSISTENT' }
        $result.status = if ($result.failures -eq 0) { 'PASS' } else { 'FAILED' }
    }
} catch { $result.status = 'ERROR'; $result.error = $_.Exception.Message; Write-Output "ERROR=$($result.error)" }
finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($root)) -ne $tempRoot) { throw 'OUTPUT_ESCAPES_TEMP' }
        $cursor = $root
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        if ((Get-Acl -LiteralPath $root).Owner -cne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $root) { throw 'GENERATED_PATH_ESCAPES' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'GENERATED_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'GENERATED_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    [IO.File]::WriteAllText((Join-Path $root 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    Write-Output "RESULT=$root\result.json cleanup=$($result.cleanup)"
}
if ($result.status -notin @('PASS', 'COMPILED_NOT_RUN') -or $result.cleanup -ne 'GENERATED_REMOVED_LOGS_RETAINED') { exit 1 }
