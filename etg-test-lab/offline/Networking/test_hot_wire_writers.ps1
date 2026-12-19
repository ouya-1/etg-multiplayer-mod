#requires -Version 7.0
param([string]$OutputDirectory, [string]$SourceRevision, [switch]$ExpectLegacyAllocations)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $project 'etg-test-lab/support/steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-hot-wire-'
$result = [ordered]@{ status = 'incomplete'; sourceRevision = $SourceRevision; native = $false; runs = $run.Runs }

function Read-Product([string]$Name) {
    if (!$SourceRevision) {
        $domain = switch -CaseSensitive ($Name) {
            'EtgMultiplayerWeapons.cs' { 'Gameplay/ItemsAndOther/Weapons' }
            'EtgMultiplayerWeaponOperationReplayCore.cs' { 'Gameplay/ItemsAndOther/Weapons' }
            'EtgMultiplayerCompanions.cs' { 'Gameplay/Combat' }
            'EtgMultiplayerVitals.cs' { 'Gameplay/ItemsAndOther/Coop' }
            'EtgMultiplayerMod.cs' { 'Runtime' }
            'EtgMultiplayerPlayerMeshes.cs' { 'Presentation' }
            {$_ -cin 'EtgMultiplayerWeaponDescriptorWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerProjectileWire.cs',
                'EtgMultiplayerRoomFootprintWire.cs','EtgMultiplayerCompanionsWire.cs','EtgMultiplayerMeterWire.cs',
                'EtgMultiplayerPacketSlice.cs'} { 'Networking' }
            default { throw "Unexpected current product source: $Name" }
        }
        $file = Get-Item -LiteralPath (Join-Path $project "src/$domain/$Name") -Force
        if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Not an ordinary source: $Name" }
        return [IO.File]::ReadAllText($file.FullName)
    }
    if ($SourceRevision -cnotmatch '^[0-9a-fA-F]{7,40}$') { throw 'SourceRevision must be a local Git revision ID.' }
    $lines = @(git --no-optional-locks --no-lazy-fetch --no-replace-objects -c protocol.allow=never -C $project show --no-ext-diff --no-textconv "$($SourceRevision):src/$Name")
    if ($LASTEXITCODE) { throw "Cannot read product source: $Name" }
    return $lines -join "`n"
}

. (Join-Path $project 'tools/test_input_index.ps1')
function Product($kind, $name, $owner='EtgMultiplayerPlugin') {
    Get-TestMember -Index $index -TypeName "EtgMultiplayer.$owner" -Kind $kind -Name $name
}
function Invokes($node, $method) {
    foreach ($call in $node.DescendantNodes()) {
        if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
        $target = $call.Expression
        if ($target -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) { $target=$target.Name }
        if ($target.Identifier.ValueText -ceq $method) { return $true }
    }
    return $false
}

try {
    $units = @('Weapons','Companions','Vitals','Mod','Protocol')
    if (!$SourceRevision) { $units += 'WeaponDescriptorWire','PlayerMeshes','WeaponOperationReplayCore' }
    $inputs = @(foreach ($unit in $units) {
        $file = "EtgMultiplayer$unit.cs"
        @{Path=$file; Text=(Read-Product $file)}
    })
    $index = New-TestInputIndex -VirtualSource $inputs
    $send = Product Method SendCompanionState
    $fixture = [IO.File]::ReadAllText((Join-Path $project 'etg-test-lab/offline/Networking/restored/HotWireWriterTests.cs'))
    if (Invokes $send.Node RentStatePage) {
        # Select the existing measured call by its probe label, ignoring trivia.
        $masked = $fixture.Replace('__PRODUCT_MEMBERS__',' ' * '__PRODUCT_MEMBERS__'.Length).Replace('__WEAPON_FOOTER__',' ' * '__WEAPON_FOOTER__'.Length)
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($masked).GetRoot()
        $probe = @($tree.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'Allocation' -and
            $_.ArgumentList.Arguments[0].Expression.Token.ValueText -ceq 'companion-state-header'
        })
        if ($probe.Count -ne 1) { throw 'Expected one companion allocation probe' }
        $statement = $probe[0].Parent
        $old = $fixture.Substring($statement.Span.Start,$statement.Span.Length)
        $fixture = $fixture.Replace($old, @'
long sentBefore = fixture.companionStatesSent;
            Allocation("companion-state-header", () => {
                LocalCompanion.RentStatePage(CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize);
                fixture.SendCompanionState();
            }, packetOnly, legacy);
            Check(fixture.companionStatesSent - sentBefore == Iterations + 256, "every cold state sent");
            sentBefore = fixture.companionStatesSent;
            Allocation("companion-state-pooled", fixture.SendCompanionState, 0, legacy);
            Check(fixture.companionStatesSent - sentBefore == Iterations + 256, "every pooled state sent");
'@)
    }
    $members = @(
        foreach ($name in 'Magic','PacketSize','WeaponFooterOffset','WeaponPhaseOffset','WeaponSecondaryOffset',
            'WeaponSecondaryBlockSize','OverrideColorOffset','FlatColorOffset','HandOffsetScale','MsgCompanionState',
            'MsgCompanionEnds','CompanionKindHover','CompanionDefinitionResendSeconds') { (Product Field $name).Source }
        if (Invokes $send.Node CanSkipCompanionState) {
            foreach ($name in 'CompanionStationaryIntervalSeconds','companionLastSentAt','companionSnapshotCount',
                'companionSnapshotOwner','companionSnapshotFloor','companionSnapshotBinding','companionSnapshot') { (Product Field $name).Source }
            foreach ($name in 'CreateCompanionSnapshot','CanSkipCompanionState','RememberCompanionState') { (Product Method $name).Source }
        }
        if ($SourceRevision) { (Product Method WriteQuantised).Source } else {
            $binding = (Product Field HandOffsetScale 'EtgMultiplayerPlugin+WeaponDescriptorPort').Node.Declaration.Variables |
                Where-Object { $_.Identifier.ValueText -ceq 'HandOffsetScale' }
            $value = $binding.Initializer.Value.ToString() -creplace '\bEtgMultiplayerPlugin\b','HotWireWriterTests'
            "private static class Port { public const float HandOffsetScale = $value; }"
            (Product Method WriteQuantised WeaponDescriptorFlow).Source
            # Compile the two real read accessors against the IDs seeded by the fixture.
            'struct FixtureOps { public ushort localOperationId, localSecondaryOperationId;'
            (Product Property PrimaryId WeaponOperationReplayCore).Source
            (Product Property SecondaryId WeaponOperationReplayCore).Source
            '} struct FixtureWeaponState { public byte lifeOrbStateBits; public FixtureOps operationReplay; }'
        }
        (Product Method WriteVitalsCore).Source
        $send.Source
        (Product Method SendCompanionEnds).Source
        (Product NestedType PlayerVitals).Source
        (Product NestedType LocalCompanion).Source
        (Product Field Revision WireProtocol).Source
        if (!$SourceRevision) { "private static class WireProtocol { $((Product Field BasePacketSize WireProtocol).Source) }" }
    )
    # Isolate the wire-writing statements from Unity sampling by data operands,
    # not adjacent comments, layout, indentation or the writer implementation.
    $writer = (Product Method WriteWeaponFooter).Node
    $statements = $writer.Body.Statements
    $first = @($statements | Where-Object {
        $ids = @($_.DescendantTokens().ValueText)
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            $ids -ccontains 'WeaponFooterOffset' -and $ids -ccontains 'gunId'
    })
    if ($first.Count -ne 1) { throw 'Ambiguous footer write start' }
    $descriptor = @($statements | Where-Object {
        $_.Span.Start -gt $first[0].Span.Start -and (Invokes $_ SendWeaponDescriptor)
    })
    if ($descriptor.Count -ne 1) { throw 'Ambiguous footer write range' }
    $writeStatements = @($statements | Where-Object {
        $_.Span.Start -ge $first[0].Span.Start -and $_.Span.End -le $descriptor[0].Span.Start
    })
    # Keep the entire interval before the actual descriptor call's containing
    # statement, even if something writes the footer after the secondary block.
    $footer = ($writeStatements | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    $flagNames = @($writeStatements | ForEach-Object { $_.DescendantNodes() } | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
            $_.Expression.Identifier.ValueText -ceq 'RemoteSecondarySample'
    } | ForEach-Object { $_.Name.Identifier.ValueText } | Sort-Object -CaseSensitive -Unique)
    if ($flagNames.Count) {
        $flagOwner = 'EtgMultiplayer.EtgMultiplayerPlugin.RemoteSecondarySample'
        $flagIndex = $index
        if ($SourceRevision -and !$flagIndex.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin+RemoteSecondarySample')) {
            $flagIndex = New-TestInputIndex -VirtualSource ($inputs + @{
                Path='EtgMultiplayerPlayerMeshes.cs'; Text=(Read-Product 'EtgMultiplayerPlayerMeshes.cs')
            })
        }
        $flags = foreach ($name in $flagNames) {
            $symbols = [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId("F:$flagOwner.$name", $flagIndex.Compilation)
            if ($symbols.Length -ne 1 -or $symbols[0].ConstantValue -isnot [byte]) { throw "Unbound descriptor flag: $name" }
            "public const byte $name = $($symbols[0].ConstantValue);"
        }
        $members += "private static class RemoteSecondarySample { $($flags -join ' ') }"
    }
    if (!$SourceRevision) {
        $footer = 'var weaponsState = new FixtureWeaponState { lifeOrbStateBits = lifeOrbStateBits, operationReplay = new FixtureOps { localOperationId = localOperationId, localSecondaryOperationId = localSecondaryOperationId } };' +
            [Environment]::NewLine + $footer
    }
    $generated = Join-Path $run.Scratch 'ProductFixture.cs'
    [IO.File]::WriteAllText($generated, $fixture.Replace('__PRODUCT_MEMBERS__', ($members -join "`n")).Replace('__WEAPON_FOOTER__', $footer))
    $sources = @($generated)
    foreach ($name in 'EtgMultiplayerProjectileWire.cs','EtgMultiplayerRoomFootprintWire.cs',
        'EtgMultiplayerCompanionsWire.cs','EtgMultiplayerMeterWire.cs','EtgMultiplayerPacketSlice.cs') {
        $path = Join-Path $run.Scratch $name
        [IO.File]::WriteAllText($path, (Read-Product $name))
        $sources += $path
    }
    $exe = Join-Path $run.Scratch 'HotWireWriterTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/langversion:5','/codepage:65001','/utf8output',
        '/optimize+','/nowarn:0649,0414,0169',"/out:$exe") + $sources) 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $arguments = if ($ExpectLegacyAllocations) { @('legacy') } else { @() }
    $test = Invoke-OfflineFixtureProcess $run $exe $arguments 'test'
    Write-Output $test.Text
    if ($test.ExitCode -or $test.Text -notmatch 'HOT_WIRE_WRITERS checks=\d+ failures=0') { throw 'Hot wire writers regression.' }
    $result.status = 'passed-offline'
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'removed-scratch' }
    catch { $result.cleanup = "retained: $($_.Exception.Message)" }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
