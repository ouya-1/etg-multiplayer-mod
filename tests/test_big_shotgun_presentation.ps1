param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Source = '',
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$BaselineRevision = 'c5f615e4'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ne $tempRoot) { throw 'Output must be a direct TEMP child.' }
$ancestor = Get-Item -LiteralPath $tempRoot
while ($ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'TEMP has a reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).Owner
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;nativeUnityExecution=$false;window='NOT_USED'
    control=$Control;baseline=$BaselineRevision;cleanup='NOT_STARTED'
    boundary='Actual HandleBigShotgunVisual/relay/tick/End, wire/envelope codec, owner lease, CapturePlayerShotTarget/PlayerShotTargetIdentityCurrent and identity admission predicates. Separate transport/remote identity objects; pre-admitted roster, leave dispatch, Unity objects/resources, unrelated mesh retirement and SDK send are fixture boundaries. No full dispatcher, game, Harmony install, pixel, Steam or network execution.'
}
function Read-Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $Source $Name)) }
    $text = @(& git -C $project show "$($BaselineRevision):src/$Name")
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $Name" }
    return $text -join "`n"
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Select-ProductMembers([string]$FileName, [string[]]$Members) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $FileName))
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    })
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Members) {
        $matches = @($nodes | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -eq 0) { throw "Missing product member: $FileName $name" }
        foreach ($node in $matches) {
            if (-not $seen.Add($node.Span.Start)) { continue }
            $spans.Add(@{ file=$FileName; member=$name; line=$tree.GetLineSpan($node.Span).StartLinePosition.Line + 1 })
            $node.ToFullString()
        }
    }
}
$expectedCases = @('host-shooter','forwarded-shooter','wrong-shooter-binding','missing-transport',
    'unadmitted-host','departed-shooter','wrong-floor','local-slot','end-lifecycle','end-first',
    'stale-frame','leave-retires-copy','slot-rebind','old-end-after-rebind','session-clear',
    'resource-retry','transport-identity-current','host-relay-to-client','wrong-relay-slot')
$baselineFailures = @('host-shooter','forwarded-shooter','end-lifecycle','stale-frame','leave-retires-copy',
    'slot-rebind','old-end-after-rebind','session-clear','resource-retry','host-relay-to-client') |
    ForEach-Object { "FAIL $_ :: valid client frame was rejected" }
$baselineFailures += 'FAIL end-first :: valid client end was rejected'
try {
    foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME "$name.dll")
    }
    $protocolTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerProtocol.cs'))
    $protocol = @($protocolTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
        $_.Identifier.ValueText -in @('WireProtocol', 'WireEnvelope', 'EnvelopeCodec')
    })
    if ($protocol.Count -ne 3) { throw 'Protocol declaration set changed.' }
    $members = @{
        'EtgMultiplayerPlayerShotLease.cs' = @('PlayerShotOwnerLease','playerShotOwners','playerShotLifetime',
            'localPlayerShotOwner','PlayerShotPeer','PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent',
            'TryPlayerShotOwner','RetirePlayerShotOwner','RetirePlayerShotPeer','PrepareLocalPlayerShotOwner','DestroyPlayerShotVisual')
        'EtgMultiplayerPlayerShotProduction.cs' = @('PlayerShotProductionTarget','CapturePlayerShotTarget','PlayerShotTargetIdentityCurrent')
        'EtgMultiplayerIdentityAnnouncements.cs' = @('IdentityAnnouncementCursor','identityAnnouncements',
            'retiredIdentityBindings','identityRosterMask','IdentityAnnouncementContextCurrent','IdentityAnnouncementCurrent','RemoteIdentityAdmitted')
        'EtgMultiplayerBlanks.cs' = @('FindPeerBySlot')
        'EtgMultiplayerPlayerShots.cs' = @('PlayerShotKey')
    }
    $declarations = foreach ($file in ($members.Keys | Sort-Object)) { Select-ProductMembers $file $members[$file] }
    $sources = @(
        Write-Generated 'Protocol.cs' ("using System; using System.Collections.Generic; using System.Text; namespace EtgMultiplayer {`n" +
            (($protocol | ForEach-Object ToFullString) -join "`n") + "`n}")
        Write-Generated 'Wire.cs' (Read-Product 'EtgMultiplayerBigShotgunWire.cs')
        Write-Generated 'Presentation.cs' (Read-Product 'EtgMultiplayerBigShotgunPresentation.cs')
        Write-Generated 'Identity.cs' ("using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($declarations -join "`n") + "`n} }")
        Join-Path $PSScriptRoot 'BigShotgunPresentationFixture.cs'
    )
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'source-spans.json') -Encoding utf8NoBOM
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'BigShotgunPresentationFixture.exe'
    $generated.Add($exe)
    $arguments = @('/nologo', '/utf8output', '/langversion:5', '/define:PRESENTATION_FIXTURE', "/out:$exe") + $sources
    $result.compiler = $csc
    $result.compileCommand = @($csc) + $arguments
    $compile = @(& $csc @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'Compilation failed; not a behavioral result.' }
    $output = @(& $exe 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $summary = @($output | Where-Object { $_ -match '^BIG_SHOTGUN_PRESENTATION checks=(\d+) failures=(\d+) errors=(\d+)$' })
    if ($summary.Count -ne 1) { throw 'Missing complete presentation summary.' }
    $null = $summary[0] -match '^BIG_SHOTGUN_PRESENTATION checks=(\d+) failures=(\d+) errors=(\d+)$'
    $result.checks = [int]$Matches[1]
    $result.failures = [int]$Matches[2]
    $result.errors = [int]$Matches[3]
    $result.outcomes = @($output | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $names = @($result.outcomes | ForEach-Object { ($_ -split ' ')[1] })
    if ($result.checks -ne $expectedCases.Count -or $names.Count -ne $expectedCases.Count -or
        @($names | Sort-Object -Unique).Count -ne $expectedCases.Count -or
        @(Compare-Object $expectedCases $names).Count -ne 0) { throw 'Presentation case set/count mismatch.' }
    if ($result.errors -ne 0) { throw 'Unexpected exception; not behavioral negative evidence.' }
    $actualFailures = @($result.outcomes | Where-Object { $_ -match '^FAIL ' })
    $expectedFailures = @(if ($Control -eq 'Baseline') { $baselineFailures })
    if ($result.failures -ne $expectedFailures.Count -or $actualFailures.Count -ne $expectedFailures.Count -or
        ($expectedFailures.Count -gt 0 -and @(Compare-Object $actualFailures $expectedFailures).Count -ne 0) -or
        $result.testExit -ne $(if ($Control -eq 'Baseline') { 1 } else { 0 })) { throw 'Presentation behavior differs from expected control.' }
    $result.status = if ($Control -eq 'Baseline') { 'EXPECTED_BASELINE_FAILURES' } else { 'PASS_OFFLINE_PRESENTATION_NOT_NATIVE' }
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.failure = $_.Exception.ToString()
    throw
} finally {
    try {
        $directory = Get-Item -LiteralPath $Out
        if ($directory.FullName.TrimEnd('\') -ne $Out -or (Get-Acl -LiteralPath $Out).Owner -ne $owner) {
            throw 'Output ownership changed.'
        }
        $ancestor = $directory
        while ($ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output has a reparse ancestor.' }
            $ancestor = $ancestor.Parent
        }
        $active = @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($active.Count -ne 0) { throw 'Generated executable still active.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $Out) { throw 'Generated path escaped output.' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Generated file is a reparse point.' }
                Remove-Item -LiteralPath $path
            }
        }
        $result.cleanup = 'Generated sources/executable removed; logs, source spans and result retained.'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    Write-Output ("BIG_SHOTGUN_PRESENTATION status={0} checks={1} failures={2} out={3}" -f
        $result.status, $result.checks, $result.failures, $Out)
}
