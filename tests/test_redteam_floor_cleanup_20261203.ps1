#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('Current','WithoutFloorCleanup','WithoutSessionEdge')][string]$Control = 'Current'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$source = Join-Path $project 'src'
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ine [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') -or (Test-Path -LiteralPath $out)) {
    throw 'Use a fresh direct TEMP child.'
}
$null = New-Item -ItemType Directory -Path $out
$projection = Join-Path $out 'Product.cs'
$scratch = @('playerProjectileTargets','playerMeleeTargets','companionTargets','clientItemReplicaTargets')
$diagnostics = @('occDiagRoomBlack','occDiagRoomMapped','occDiagRooms','roomEventsLogged','enemyBodyDiagReported',
    'viewportRejectLogAt','viewportGateLogAt','environmentLogLast','chestCarryLogLast')
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $projection -Usings @('Dungeonator') -Members @{
    'EtgMultiplayerMod.cs' = @('enemyBodyDiagReported','Magic','MsgEnemySnap','enemySnapBatchSeq','snapChunksSent',
        'NextEnemySnapSeq','BroadcastEnemySnapshotChunk','?enemySnapshotBuffers')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    'EtgMultiplayerPlayerProjectileTargets.cs' = @('playerProjectileTargets','playerMeleeTargets')
    'EtgMultiplayerCompanionTargets.cs' = @('companionTargets')
    'EtgMultiplayerMasteryHiddenFloor.cs' = @('clientItemReplicaTargets')
    'EtgMultiplayerRoomPresentation.cs' = @('occDiagRoomBlack','occDiagRoomMapped','occDiagRooms','roomEventsLogged','OccDiagRoomStat')
    'EtgMultiplayerEnemyViews.cs' = @('viewportRejectLogAt','viewportGateLogAt')
    'EtgMultiplayerEnvironment.cs' = @('environmentLogLast','environmentLogSuppressed')
    'EtgMultiplayerChestCarry.cs' = @('chestCarryLogLast','chestCarryLogSuppressed')
    'EtgMultiplayerWorld.cs' = @('WrapWithScope','WrapWorldPacket','BroadcastWorldPacket','worldPacketsDroppedNoSession')
}
$mod = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerMod.cs'))).GetRoot()
function Project-Statements([string]$Name, [string[]]$Expressions, [bool]$Erase) {
    $methods = @($mod.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($methods.Count -ne 1) { throw "Expected one $Name" }
    $present = @($methods[0].Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.Expression.ToString() -cin $Expressions
    })
    if ($present.Count -ne $Expressions.Count) { throw "Missing or duplicated cleanup statements in $Name" }
    $body = if ($Erase) { '' } else { ($present | ForEach-Object ToString) -join "`n" }
    "private void $Name() {`n$body`n}"
}
$statements = @($scratch + $diagnostics | ForEach-Object { "$_.Clear()" })
$statements += 'environmentLogSuppressed = chestCarryLogSuppressed = 0'
$floor = Project-Statements 'ClearEnemies' $statements ($Control -eq 'WithoutFloorCleanup')
$session = Project-Statements 'ResetLocalSessionState' @('ClearEnemies()') ($Control -eq 'WithoutSessionEdge')
[IO.File]::AppendAllText($projection, "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$floor`n$session`n} }")
$files = 'EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerEnemySnapWire.cs',
    'EtgMultiplayerEnemyGunPoseWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerGunSoulResetWire.cs',
    'EtgMultiplayerPacketSlice.cs' | ForEach-Object { Join-Path $source $_ }
$exe = Join-Path $out 'RedteamFloorCleanup.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler -nologo -noconfig -codepage:65001 -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" `
    $projection (Join-Path $PSScriptRoot 'RedteamFloorCleanup20261203Tests.cs') @files 2>&1 | Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Floor cleanup fixture compile failed: $out" }
$log = @(& $exe | Tee-Object -FilePath (Join-Path $out 'run.log'))
$exit = $LASTEXITCODE
$log
if ($Control -eq 'Current') {
    if ($exit -ne 0) { throw "Floor cleanup fixture failed: $out" }
} else {
    $expected = if ($Control -eq 'WithoutFloorCleanup') { @('floor','session') } else { @('session') }
    if ($exit -ne 1 -or @($log -match '^FAIL ').Count -ne 15 * $expected.Count) { throw "Negative control did not fail as expected: $out" }
    foreach ($stage in $expected) {
        if (@($log -match "^FAIL $stage ").Count -ne 15) { throw "Negative control missed $stage cleanup: $out" }
    }
}
