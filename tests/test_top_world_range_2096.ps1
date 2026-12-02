#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$CandidateSource = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$BaselineSource
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
$gameAssembly = Join-Path $managed 'Assembly-CSharp.dll'
foreach ($assembly in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$assembly.dll")
}

function Read-Source($root, $name) { [IO.File]::ReadAllText((Join-Path $root "EtgMultiplayer$name.cs")) }
function Read-Type($root, $file, $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source $root $file))
    $tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    }
}
function Member($type, $name, [int]$parameters = -1) {
    $matches = @($type.Members | Where-Object {
        ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name -and
            ($parameters -lt 0 -or $_.ParameterList.Parameters.Count -eq $parameters)) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($matches.Count -ne 1) { throw "Missing or ambiguous projected member: $name ($($matches.Count))" }
    return $matches[0]
}

$rangeType = Read-Type $CandidateSource 'TopWorldRange' 'EtgMultiplayerPlugin'
$rangeMethod = Member $rangeType 'TryValidateTopWorldRange'
$selectors = @($rangeMethod.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] } |
    ForEach-Object Sections | ForEach-Object Labels | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] } |
    ForEach-Object { $_.Value.ToString() }) + @('MsgMinigameAuthority')
$wireFiles = 'Protocol','ReliableStream','ProjectileWire','GripMasterBanishWire','PlayerArmorDropWire','ChallengeRoomWire',
    'ChallengePlaceableWire','AdrenalineWire','ChallengeCircleWire','GunSoulResetWire','FuselierTrapsWire','BabyDragunWire',
    'PastSceneWire','DoorLordSceneWire','HelicopterDeathWire','MinigameAuthorityWire','CoopPastDuelWire','LichCosmicWire','ReinforcementVfxWire'

function Projection($root, $space, [bool]$candidate) {
    foreach ($name in $wireFiles) { "namespace $space {`n$(Read-Source $root $name)`n}" }
    "namespace $space { using System; using System.Text; namespace EtgMultiplayer { $(Read-Type $root 'ChallengeFriendlyFire' 'ChallengeFriendlyFireWire') } }"
    if ($candidate) { "namespace $space { $(Read-Source $root 'PacketSlice') }" }
    "namespace $space.EtgMultiplayer { using System; using System.Collections.Generic; public partial class EtgMultiplayerPlugin {"
    $mod = Read-Type $root 'Mod' 'EtgMultiplayerPlugin'
    foreach ($name in 'Magic','MsgMinigameAuthority') { (Member $mod $name).ToFullString() }
    (Member (Read-Type $root 'Identity' 'EtgMultiplayerPlugin') 'ProtocolRevision').ToFullString()
    (Member (Read-Type $root 'PlayerArmorDrop' 'EtgMultiplayerPlugin') 'MsgPlayerArmorDrop').ToFullString()
    foreach ($spec in @(
        @('HuntProgress','MsgHuntProgress','MsgHuntProgressAck','HuntProgressPacketValid'),
        @('EnemyKillProgress','MsgEnemyKillProgress','MsgEnemyKillProgressAck','sharedKillProgressStats','EnemyKillProgressPacketValid'),
        @('BossFlagProgress','MsgBossFlagProgress','MsgBossFlagProgressAck','NormalLichParadoxProgress','sharedBossFlags','BossFlagProgressPacketValid')
    )) {
        $type = Read-Type $root $spec[0] 'EtgMultiplayerPlugin'
        foreach ($name in $spec[1..($spec.Count - 1)]) { (Member $type $name).ToFullString() }
        if ($candidate) { (Member $type ($spec[-1] + 'Slice')).ToFullString() }
    }
    if ($candidate) {
        $rangeMethod.ToFullString()
    } else {
        $old = Member $mod 'IsCompletePacket' 1
        $switch = $old.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] }
        'private static bool IsCompletePacket(byte[] data) {'
        $old.Body.Statements[0].ToFullString()
        'switch (data[4]) {'
        foreach ($section in $switch.Sections) {
            if (@($section.Labels | Where-Object { $_.Value -and $_.Value.ToString() -cin $selectors }).Count) {
                $section.ToFullString()
            }
        }
        'default: return false; } }'
        $range = Read-Type $root 'PacketValidation' 'EtgMultiplayerPlugin'
        (Member $range 'CompletePacketScratch').ToFullString()
        'private static bool IsCompletePacket(byte[] data, int offset, int length) {
            return IsCompletePacket(CompletePacketScratch.Copy(data, offset, length)); }'
    }
    '} }'
}

[void][Reflection.Assembly]::LoadFrom($gameAssembly)
$references = @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName) + @($gameAssembly)
$sources = @([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'TopWorldRange2096Tests.cs')))
$sources += @(Projection $CandidateSource 'TopRangeCandidate' $true)
$sources += @(Projection $BaselineSource 'TopRangeBaseline' $false)
Add-Type -TypeDefinition ($sources -join "`n") -ReferencedAssemblies $references -CompilerOptions @('/optimize+','/nowarn:0649')
$assembly = [TopWorldRange2096Tests].Assembly
[TopWorldRange2096Tests]::Run($assembly, $assembly)
