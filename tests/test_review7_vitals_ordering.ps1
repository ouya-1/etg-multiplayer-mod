#requires -Version 7.0
[CmdletBinding()]
param([string]$SourceRevision, [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$project = $SourceRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$members = [Collections.Generic.List[string]]::new()
$selections = [ordered]@{
    'EtgMultiplayerVitals.cs' = @('PlayerVitals', 'VitalsEquipBytes', 'VitalsCoreSize',
        'VitalsRecordSize', 'MsgVitalsReport', 'AcceptVitalsReport', 'AssembleVitalsEquipment',
        'ReadVitalsNetworkRecord', 'ReadVitalsCore', 'WriteVitalsNetworkRecord', 'WriteVitalsCore',
        'BuildVitalsReportPacket', 'AcceptPlayerVitals', 'NotePlayerCurse', 'AverageCurse')
    'EtgMultiplayerMeters.cs' = @('NotePlayerMeters')
    'EtgMultiplayerScoreboard.cs' = @('ApplyCardItemsText')
}
$sources = [Collections.Generic.List[string]]::new()
$whole = @('EtgMultiplayerMeterWire.cs', 'EtgMultiplayerVitalsEquipmentWire.cs', 'EtgMultiplayerProjectileWire.cs')
$mapped = if ($SourceRevision) { (git -C $project ls-tree --name-only $SourceRevision -- src/EtgMultiplayerCompatEquipmentRefs.cs) } else { Test-Path (Join-Path $project 'src/EtgMultiplayerCompatEquipmentRefs.cs') }
$combatSource = if ($SourceRevision) { (git -C $project show "${SourceRevision}:src/EtgMultiplayerCombat.cs") -join "`n" } else {
    [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerCombat.cs'))
}
if ($combatSource.Contains('void MarkStatsBroadcastDirty(')) {
    $selections['EtgMultiplayerCombat.cs'] = @('MarkStatsBroadcastDirty')
}
if ($mapped) {
    $whole += @('EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerCompatEquipmentRefs.cs')
    $sources.Add([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CompatConsumableTypes.cs')))
}
foreach ($sourceName in @($selections.Keys) + $whole) {
    if ($SourceRevision) {
        $sourceLines = & git -C $project show "${SourceRevision}:src/$sourceName"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read revision source: $sourceName" }
        $source = $sourceLines -join "`n"
    }
    else { $source = [IO.File]::ReadAllText((Join-Path $project "src/$sourceName")) }
    if (-not $selections.Contains($sourceName)) {
        $sources.Add([regex]::Replace($source, '(?m)^using [^;]+;\r?\n', ''))
        continue
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {
        throw "Source syntax errors: $sourceName"
    }
    $root = $tree.GetRoot()
    if ($sourceName -eq 'EtgMultiplayerVitals.cs' -and $source.Contains('vitalsSendEquipment')) {
        $selections[$sourceName] += 'vitalsSendEquipment'
    }
    foreach ($memberName in $selections[$sourceName]) {
        $matches = @($root.DescendantNodes() | Where-Object {
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $memberName) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $memberName) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $memberName }).Count -eq 1))
        })
        if ($matches.Count -ne 1) { throw "Expected one product member: $memberName" }
        $members.Add($matches[0].ToFullString())
    }
    if ($sourceName -eq 'EtgMultiplayerVitals.cs') {
        $declarations = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            $_.Identifier.ValueText -ceq 'ObserveBossFlawlessVitals' -and
            $_.Modifiers.ValueText -ccontains 'partial' -and
            $null -eq $_.Body -and $null -eq $_.ExpressionBody
        })
        if ($declarations.Count -gt 1) { throw 'Expected at most one ObserveBossFlawlessVitals declaration' }
        if ($declarations.Count -eq 1) {
            $members.Add($declarations[0].ToFullString())
            Write-Host 'Boundary: ObserveBossFlawlessVitals declaration only; Master Round callback is not executed.'
        }
    }
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Review7VitalsOrderingTests.cs'))
$sources.Insert(0, "using System.Runtime.InteropServices;`n" + $fixture.Replace('__PRODUCT_MEMBERS__', $members -join "`n"))
$options = @('/nowarn:0649,0414,0169')
if ($mapped) { $options += '/define:INSTALLED_PICKUP_FIXTURE;VITALS_STOCK' }
Add-Type -TypeDefinition ($sources -join "`n") -Language CSharp -CompilerOptions $options
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
