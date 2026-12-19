#requires -Version 7.0
[CmdletBinding()]
param([string]$SourceRevision)
$ErrorActionPreference = 'Stop'
$project = (Join-Path $PSScriptRoot '../../..')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Source([string]$File) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $project "src/$File")) }
    $lines = & git -C $project show "${SourceRevision}:src/$File"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read revision source: $File" }
    return $lines -join "`n"
}
$source = Source 'EtgMultiplayerSession.cs'
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$pieces = [Collections.Generic.List[string]]::new()
foreach ($name in @('TickPeerMaintenance', 'PeerTimeout', 'peerAnnounceTimer', 'rosterRevision')) {
    $nodes = @($root.DescendantNodes() | Where-Object {
        if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        }
        return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($nodes.Count -ne 1) { throw "Expected one product member: $name" }
    $pieces.Add($nodes[0].ToFullString())
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'r9-session-maintenance.cs'))
$definition = $fixture.Replace('__PRODUCT_MEMBERS__', $pieces -join "`n")
Add-Type -TypeDefinition ((Source 'EtgMultiplayerTransport.cs') + "`n" + $definition) -Language CSharp -CompilerOptions @('/nowarn:0649,0414')
Write-Host 'Boundary: actual TickPeerMaintenance and transport value types; held-seat/drop, packet sending and roster endpoints are stubs. Managed allocation only, no Unity or network execution; no disk output.'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunMaintenance()
