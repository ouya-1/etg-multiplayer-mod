#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SourceRevision,
    [string]$NativeSource = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/LifeOrbGunModifier.cs'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Source([string]$Name) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $lines = & git -C $project show "${SourceRevision}:src/$Name"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read revision source: $Name" }
    return $lines -join "`n"
}
function Root([string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw 'C# source syntax error.' }
    return $tree.GetRoot()
}
function Members($Root, [string]$Class, [string[]]$Names) {
    $selected = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $matches = @($Root.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -cne $Class) { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq $name
        })
        if ($matches.Count -ne 1) { throw "Expected one member: $Class.$name" }
        if ($selected.Add($matches[0].Span.Start)) { $matches[0].ToFullString() }
    }
}
$activeRoot = Root (Source 'EtgMultiplayerActiveEffects.cs')
$product = @(Members $activeRoot 'EtgMultiplayerPlugin' @(
    'ClearActiveItemState', 'LifeOrbHitAckPrefix', 'ConfirmLifeOrbHit', 'LifeOrbAckSeen',
    'LifeOrbDealtHandler', 'lifeOrbAckRing', 'lifeOrbAckCursor', 'lifeOrbDealtHandler',
    'lifeOrbDealtHandlerResolved', 'lifeOrbConfirmDelivered', 'lifeOrbA2aUnavailable', 'lifeOrbHookLogs'
))
$product += Members (Root (Source 'EtgMultiplayerWeapons.cs')) 'EtgMultiplayerPlugin' @('LifeOrbGunId')
$product += Members (Root (Source 'EtgMultiplayerCombat.cs')) 'EtgMultiplayerPlugin' @('MsgEnemyHitAck', 'IsFinite', 'HandleEnemyHitAck')
$product += Members (Root (Source 'EtgMultiplayerWorld.cs')) 'EtgMultiplayerPlugin' @('WorldEnvelopeSize')
$wire = Members (Root (Source 'EtgMultiplayerProtocol.cs')) 'WireProtocol' @('EnvelopeSize')
$product += Members (Root (Source 'EtgMultiplayerPlayerLifeOrbBurst.cs')) 'EtgMultiplayerPlugin' @('EnemyHitNativePlayerLifeOrbBurst')
$nativeRoot = Root ([IO.File]::ReadAllText($NativeSource))
$nativeClass = @($nativeRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'LifeOrbGunModifier'
})
if ($nativeClass.Count -ne 1) { throw 'Expected native LifeOrbGunModifier class.' }
$native = @($nativeClass[0].Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
} | ForEach-Object ToFullString)
$native += Members $nativeRoot 'LifeOrbGunModifier' @('HandlePlayerDealtDamage')
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'r8_lifeorb_ack_reset.cs'))
$definition = $fixture.Replace('__PRODUCT_MEMBERS__', $product -join "`n").Replace('__NATIVE_MEMBERS__', $native -join "`n").Replace('__WIRE_MEMBERS__', $wire)
Write-Host 'Boundary: actual ClearActiveItemState/ACK members/dispatcher removal and native damage handler; unrelated reset fields, Unity/VFX, request and ACK inputs are stubs. No game or disk output.'
Add-Type -TypeDefinition $definition -Language CSharp -CompilerOptions @('/nowarn:0649,0414,0169')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
