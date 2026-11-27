#requires -Version 7
# Run in a fresh pwsh -NoProfile. Pass -SourceRevision 5a9346ae to reproduce the old failure.
param([string]$SourceRevision)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$members = [ordered]@{
    'EtgMultiplayerNames.cs' = @('DrawNotices', 'CoopSlotLastSeen', 'DisconnectBannerGrace', 'SessionOverlayAllowed', 'BuildDisconnectBanner', 'DisplayName', 'playerNames', 'noticeClickBlockUntil')
    'EtgMultiplayerIdentity.cs' = @('ParticipantSlotReserved')
    'EtgMultiplayerMod.cs' = @('MaxPeers')
}
$pieces = foreach ($file in $members.Keys) {
    if ($SourceRevision) {
        $text = (& git -C $project show "${SourceRevision}:src/$file") -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read ${SourceRevision}:src/$file" }
    } else { $text = [IO.File]::ReadAllText((Join-Path $project "src/$file")) }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $plugin = $root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    # The baseline projected an absolute last-seen time; the candidate asks the same helper directly for the decision.
    $names = $members[$file]
    if ($file -eq 'EtgMultiplayerNames.cs' -and $plugin.Members.Identifier.ValueText -ccontains 'WaitingForReconnect') {
        $names = $names -replace '^CoopSlotLastSeen$', 'WaitingForReconnect'
    }
    if ($file -eq 'EtgMultiplayerNames.cs' -and $plugin.Members.Declaration.Variables.Identifier.ValueText -ccontains 'slotLabels') { $names += 'slotLabels' }
    foreach ($name in $names) {
        $nodes = @($plugin.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one ${file}::$name" }
        $nodes[0].ToString()
    }
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DisconnectBannerTests.cs'))
Add-Type -TypeDefinition $fixture.Replace('/* PRODUCT MEMBERS */', ($pieces -join "`n")) -CompilerOptions @('/optimize+', '/nowarn:0414') # old DrawNotices does not read hosting
Write-Output 'Boundary: actual notice drawing, slot wait decision, reservation, name and banner formatting. Peer tables at timeout, reattach, explicit release and roster delivery are inputs; no handshake, network, Unity rendering or disk output.'
if ([DisconnectBannerTests.Probe]::Run() -ne 0) { exit 1 }
