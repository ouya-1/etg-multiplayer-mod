#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$BaselineRevision = '03d04cbc'
)
$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
$ancestor = Get-Item -LiteralPath $tempRoot
while ($ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    status='INCOMPLETE'; control=$Control; baseline=$BaselineRevision; source=$sourceRoot
    compileExit=$null; testExit=$null; checks=0; failures=0; errors=0; cleanup='NOT_RUN'
    nativeUnityExecution=$false; pixelAcceptance=$false; window='NOT_USED'
    boundary='Actual GhostCorpses, HollowPresentation and PlayerShotAfterImage sources; actual presentation apply/release, packet builder and pose validation branch. Only death-presentation calls from weapon send/receive are sliced; full transport, prefab creation, native callbacks, Unity material allocation/rendering and clocks are fixture endpoints.'
}
function Read-Source([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $sourceRoot "src/$Name")) }
    $text = @(& git -C $sourceRoot show "$($BaselineRevision):src/$Name")
    if ($LASTEXITCODE -ne 0) { throw "Baseline source unavailable: $Name" }
    return $text -join "`n"
}
function Plugin-Members([string]$Name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source $Name)).GetRoot()
    return @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })[0].Members
}
function Select-Members([string]$Name, [string[]]$Names) {
    $members = Plugin-Members $Name
    foreach ($memberName in $Names) {
        $found = @($members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $memberName) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)
        })
        if ($found.Count -ne 1) { throw "Expected one member: $Name/$memberName" }
        $found[0].ToFullString()
    }
}
function Generate([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $declarations = @(
        Select-Members 'EtgMultiplayerMod.cs' @('Magic','MsgPlayerState','PacketSize','PlayerStatePacketSize',
            'BuildPlayerStatePacket','GhostCostume','RestoreRemoteGhostFormMaterial')
        Select-Members 'EtgMultiplayerWeapons.cs' @('WeaponSecondaryBlockSize','WeaponFooterSize','WeaponFooterOffset','WeaponFooterValid')
        Select-Members 'EtgMultiplayerPlayerPresentation.cs' @('RemotePresentation','PresentationFor','ApplyPresentation','ReleasePresentation')
    )
    $weapons = Plugin-Members 'EtgMultiplayerWeapons.cs'
    $write = @($weapons | Where-Object { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq 'WriteWeaponFooter' })[0]
    $read = @($weapons | Where-Object { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq 'IngestWeaponFooter' })[0]
    $writeCalls = @($write.Body.Statements | Where-Object { $_.ToString().StartsWith('WriteDeathPresentation(') })
    $readCalls = @($read.Body.Statements | Where-Object { $_.ToString().StartsWith('IngestDeathPresentation(') })
    $expectedCalls = if ($Control -eq 'Current') { 1 } else { 0 }
    if ($writeCalls.Count -ne $expectedCalls -or $readCalls.Count -ne $expectedCalls) { throw 'Presentation integration call count changed.' }
    $declarations += 'private void SendPresentationSlice(byte[] pkt) { ' + (($writeCalls | ForEach-Object ToFullString) -join "`n") + ' }'
    $declarations += 'private void ReceivePresentationSlice(Peer peer, byte[] data) { ' + (($readCalls | ForEach-Object ToFullString) -join "`n") + ' }'
    $mod = Plugin-Members 'EtgMultiplayerMod.cs'
    $declarations += $mod | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'RemoteSpecialFlagsId' } |
        ForEach-Object ToFullString
    $validator = @($mod | Where-Object { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq 'IsCompletePacket' })[0]
    $poseSection = @($validator.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
        @($_.Labels | Where-Object { $_.ToString() -match '^case MsgPlayerState:' }).Count -eq 1
    })
    if ($poseSection.Count -ne 1) { throw 'Pose validation branch missing.' }
    $declarations += 'private static bool ValidPoseSlice(byte[] data) { ' +
        (($poseSection[0].Statements | ForEach-Object ToFullString) -join "`n") + ' }'
    $protocolRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source 'EtgMultiplayerProtocol.cs')).GetRoot()
    $wireClass = @($protocolRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'WireProtocol'
    })[0]
    $revision = @($wireClass.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'Revision'
    })[0].ToFullString()
    $sources = @(
        Generate 'Members.cs' ('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { ' +
            ($declarations -join "`n") + ' } public static class WireProtocol { ' + $revision + ' } }')
        Generate 'Corpses.cs' (Read-Source 'EtgMultiplayerGhostCorpses.cs')
        Generate 'AfterImage.cs' (Read-Source 'EtgMultiplayerPlayerShotAfterImage.cs')
        Generate 'Footprint.cs' (Read-Source 'EtgMultiplayerRoomFootprintWire.cs')
        Generate 'ProjectileWire.cs' (Read-Source 'EtgMultiplayerProjectileWire.cs')
        Join-Path $PSScriptRoot 'DeathPresentationStubs.cs'
        Join-Path $PSScriptRoot 'DeathPresentationTests.cs'
    )
    if ($Control -eq 'Current') { $sources += Generate 'Hollow.cs' (Read-Source 'EtgMultiplayerHollowPresentation.cs') }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $output 'DeathPresentationTests.exe'
    $generated.Add($executable)
    $compile = @(& $compiler /nologo /noconfig /utf8output /langversion:5 "/out:$executable" @sources 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; no behavioral result.' }
    $lines = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $summary = @($lines | Where-Object { $_ -match '^DEATH_PRESENTATION checks=\d+ failures=\d+ errors=\d+$' })
    if ($summary.Count -ne 1) { throw 'No unique complete summary.' }
    $null = $summary[0] -match 'checks=(\d+) failures=(\d+) errors=(\d+)'
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]; $result.errors = [int]$Matches[3]
    $result.outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    if ($result.errors -ne 0) { throw 'Unexpected fixture exception.' }
    if ($Control -eq 'Current') {
        if ($result.testExit -ne 0 -or $result.failures -ne 0 -or $result.checks -ne 43) { throw 'Candidate behavior failed or checks missing.' }
        $result.status = 'PASS_OFFLINE_NOT_PIXELS'
    } else {
        $expectedFailures = @('wire-hollow-corpse-facts-same-sample','wire-retrieval-and-floor-update',
            'hollow-preserves-other-shader-flags','hollow-creates-shared-trail','hollow-body-replacement',
            'hollow-missing-shader-still-trails','corpse-life-before-pose-normal','corpse-matching-final-frame-normal',
            'corpse-life-before-pose-armorless','corpse-matching-final-frame-armorless',
            'corpse-life-before-pose-alternate','corpse-matching-final-frame-alternate',
            'corpse-life-before-pose-ship','corpse-matching-final-frame-ship',
            'corpse-missing-library-preserves-body-fallback','corpse-resource-retry','corpse-new-death-rejects-previous-pose') |
            ForEach-Object { "FAIL $_" }
        $actualFailures = @($result.outcomes | Where-Object { $_ -like 'FAIL *' })
        if ($result.testExit -ne 1 -or $result.checks -ne 33 -or $result.failures -ne 17 -or
            @(Compare-Object $actualFailures $expectedFailures).Count -ne 0) { throw 'Old behavior differs from observed failures.' }
        $result.status = 'BASELINE_FAILURES_OBSERVED'
    }
} catch {
    $result.status = 'FAILED'; $result.failure = $_.Exception.Message
    throw
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $output
        if ($ancestor.FullName -ine $output -or (Get-Acl -LiteralPath $output).Owner -cne $owner) { throw 'Output ownership changed.' }
        while ($ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup reparse ancestor.' }
            $ancestor = $ancestor.Parent
        }
        $active = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($active.Count) { throw 'Generated test process still active.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Cleanup path escaped output.' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Generated file is reparse point.' }
                Remove-Item -LiteralPath $path
            }
        }
        $result.cleanup = 'Generated sources/executable removed; logs and result retained.'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output ("DEATH_PRESENTATION status={0} checks={1} failures={2} errors={3} out={4}" -f
        $result.status, $result.checks, $result.failures, $result.errors, $output)
}
