param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [switch]$ExpectAllocationFailure,
    [switch]$SupplementOnly
)
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = $root
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (Test-Path -LiteralPath (Join-Path $source 'src') -PathType Container) { $source = Join-Path $source 'src' }
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$output = Join-Path $tempRoot ('etgm-packet-allocation-' + [Guid]::NewGuid().ToString('N'))
function Assert-NoReparse([string]$Path) {
    for ($ancestor = $Path; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output path: $ancestor"
        }
    }
}
Assert-NoReparse $output
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "PACKET_ALLOCATION_OUTPUT $output"
$generated = Join-Path $output 'ProductMembers.cs'
$executable = Join-Path $output 'PacketAllocationTests.exe'
$result = [ordered]@{
    status = 'blocked'; source = $source; expectedAllocationFailure = [bool]$ExpectAllocationFailure
    supplementOnly = [bool]$SupplementOnly
    compileExit = $null; testExit = $null; checks = 0; semanticFailures = $null; allocationFailures = $null
    allocation = @(); cleanup = 'pending'; error = $null; nativeExecution = $false; window = 'NOT_USED'
    boundary = 'Unmodified product method/class slices and complete ProjectileWire; fixture Vector3 and clock. TickSend pose branch prefix through BuildPlayerStatePacket executes, compared with the same builder to isolate the unused send hash. Footer, envelope, dispatch and receive consumers are outside this prefix. Framework CLR allocation counter; no Unity, Steam, network timing or full plugin execution.'
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    function Read-Members([string]$File, [string]$Class, [string[]]$Names) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-EtgmSrc $source $File)))
        $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
        })
        if ($classes.Count -ne 1) { throw "Expected one type: $File/$Class" }
        if (-not $Names) { return $classes[0].ToFullString() }
        foreach ($name in $Names) {
            $members = @($classes[0].Members | Where-Object {
                ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
            })
            if ($members.Count -ne 1) { throw "Expected one member: $File/$Class/$name" }
            $members[0].ToFullString()
        }
    }
    $plugin = @(
        Read-Members 'EtgMultiplayerMod.cs' 'EtgMultiplayerPlugin' @('Magic', 'MsgPlayerState', 'PacketSize',
            'PlayerStatePacketSize', 'WritePacketHeader', 'BuildPlayerStatePacket', 'BuildPacket',
            'playerStateSendSeq', 'playerStateSourceTick', 'poseTx')
        Read-Members 'EtgMultiplayerWeapons.cs' 'EtgMultiplayerPlugin' @('WeaponSecondaryBlockSize', 'WeaponFooterSize')
        Read-Members 'EtgMultiplayerHollowPresentation.cs' 'EtgMultiplayerPlugin' @('DeathPresentationSize')
        Read-Members 'EtgMultiplayerSession.cs' 'EtgMultiplayerPlugin' @('SessionWireBits', 'PayloadHash')
    )
    $modRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((Resolve-EtgmSrc $source 'EtgMultiplayerMod.cs'))).GetRoot()
    $send = @($modRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickSend'
    })
    if ($send.Count -ne 1) { throw 'Expected one TickSend method.' }
    $poseBranch = @($send[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgPlayerState'
    })
    if ($poseBranch.Count -ne 1) { throw 'Expected one pose construction branch.' }
    $statements = @($poseBranch[0].Statement.Statements)
    $innerDeclaration = @(0..($statements.Count - 1) | Where-Object {
        $statements[$_].ToString().StartsWith('byte[] inner = BuildPlayerStatePacket(')
    })
    if ($innerDeclaration.Count -ne 1) { throw 'Expected one pose builder declaration.' }
    $plugin += 'private byte[] SamplePoseSendPrefix(Vector3 pos, byte flags, byte clipIdx, byte frameIdx, byte sprX) {' +
        (($statements[0..$innerDeclaration[0]] | ForEach-Object ToFullString) -join "`n") + 'return inner; }'
    $optionalFields = @($modRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            ($_.Declaration.Variables.Identifier.ValueText -ccontains 'lastPosePayloadHash' -or
                $_.Declaration.Variables.Identifier.ValueText -ccontains 'localPoseScratch')
    })
    $plugin += $optionalFields | ForEach-Object ToFullString
    $reusesPose = $optionalFields.Declaration.Variables.Identifier.ValueText -ccontains 'localPoseScratch'
    $protocol = @(
        Read-Members 'EtgMultiplayerProtocol.cs' 'WireProtocol' @()
        Read-Members 'EtgMultiplayerProtocol.cs' 'WireEnvelope' @()
        Read-Members 'EtgMultiplayerProtocol.cs' 'EnvelopeCodec' @()
    )
    $footprintSize = Read-Members 'EtgMultiplayerRoomFootprintWire.cs' 'RoomFootprintWire' @('Size')
    $text = "using System; using System.Text; using UnityEngine; namespace EtgMultiplayer {`n" +
        ($protocol -join "`n") + "`npublic static class RoomFootprintWire { $footprintSize }`n" +
        "public partial class EtgMultiplayerPlugin {`n" + ($plugin -join "`n") + "`n} }"
    [IO.File]::WriteAllText($generated, $text, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('-nologo', '-noconfig', '-langversion:5', '-optimize+', '-codepage:65001', "-out:$executable",
        $generated, (Resolve-EtgmSrc $source 'EtgMultiplayerProjectileWire.cs'), (Join-Path $PSScriptRoot 'PacketAllocationTests.cs'))
    if ($reusesPose) { $arguments = @('-define:REUSED_POSE') + $arguments }
    $compile = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { $compile | Write-Output; throw 'Compilation failed.' }
    $testArguments = @()
    if ($SupplementOnly) { $testArguments += 'supplement' }
    $lines = @(& $executable @testArguments 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $lines | Tee-Object -FilePath (Join-Path $output 'test.log') | Write-Output
    $summary = [regex]::Match(($lines -join "`n"), '(?m)^PACKET_ALLOCATION checks=(\d+) semanticFailures=(\d+) allocationFailures=(\d+) native=false$')
    if (-not $summary.Success) { throw 'Test summary missing.' }
    $result.checks = [int]$summary.Groups[1].Value
    $result.semanticFailures = [int]$summary.Groups[2].Value
    $result.allocationFailures = [int]$summary.Groups[3].Value
    $result.allocation = @($lines | Where-Object { $_ -like 'ALLOC *' })
    $allocationCases = if ($SupplementOnly) { 2 } else { 5 }
    $expectedFailures = if ($ExpectAllocationFailure) { $allocationCases } else { 0 }
    $expectedExit = if ($ExpectAllocationFailure) { 1 } else { 0 }
    $matched = $result.testExit -eq $expectedExit -and $result.semanticFailures -eq 0 -and
        $result.allocationFailures -eq $expectedFailures -and $result.allocation.Count -eq $allocationCases
    foreach ($line in $result.allocation) {
        if ($line -notmatch '^ALLOC (envelope|header|pose|origin-key|pose-send-prefix) iterations=\d+ actual=\d+ required=\d+ excess=(\d+) legacyTemporaryBytes=(\d+)$') {
            $matched = $false
        } elseif ($ExpectAllocationFailure -and [long]$Matches[2] -ne [long]$Matches[3]) {
            $matched = $false
        }
    }
    $result.status = if ($matched) { 'passed' } else { 'failed' }
} catch {
    $result.error = $_.Exception.Message
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'Output escaped TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in @($generated, $executable)) {
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner changed: $path" }
                Remove-Item -LiteralPath $path -Force -Confirm:$false
            }
        }
        $result.cleanup = 'removed owned generated source/executable; retained compile.log, test.log, result.json'
    } catch {
        $result.cleanup = 'blocked: ' + $_.Exception.Message
        $result.status = 'blocked'
    }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
Write-Output "PACKET_ALLOCATION_RESULT $($result.status) $output"
if ($result.error) { Write-Output $result.error }
if ($result.status -ne 'passed') { exit 1 }
exit 0
