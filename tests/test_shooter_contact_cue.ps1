#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [ValidateSet('Current','NoContact','SuppressFlash','ReplayAck')][string]$Control = 'Current'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$cecil = Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll'
$harmony = Join-Path $GameDirectory 'BepInEx/core/0Harmony.dll'
Add-Type -Path $cecil
Add-Type -Path $harmony

function Get-Members($file, $class, [string[]]$names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file))
    $owner = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class })
    if ($owner.Count -ne 1) { throw "Expected one $class in $file" }
    foreach ($name in $names) {
        $m = @($owner.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($m.Count -ne 1) { throw "Missing/ambiguous member: $class.$name in $file" }
        $m[0]
    }
}
function Product($file, [string[]]$names) {
    Get-Members (Join-Path $SourceDirectory "$file.cs") EtgMultiplayerPlugin $names
}
$methods = @(
    Product EtgMultiplayerCombat @('MsgEnemyHitAck','HandleEnemyHitAck','PendingEnemyHit','pendingEnemyHits','ConfigureEnemyHitCollider')
    Product EtgMultiplayerHud 'WorldToHud'
    Product EtgMultiplayerEnemyStatus @('HandleEnemyStatus','ReceiveEnemyFlashSequence','TriggerLocalPredictedEnemyFlash','EnemyFlashState','enemyFlashByEntity','enemyFlashSeqSeen',
        'localPredictedFlashAt','LocalPredictedFlashSkipSeconds','enemyStatusSequenceSeen','enemyStatusPending','PendingEnemyStatus','MsgEnemyStatus','EnemyStatusRecordSize')
    Product EtgMultiplayerPlayerShotProduction 'PlayerShotTrackedByWorld'
)
$onGui, $dispatch, $clearEnemies, $awake = Product EtgMultiplayerMod @('OnGUI','HandleWorldPacket','ClearEnemies','Awake')
$install = @($awake.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.Expression.Expression.Identifier.ValueText -ceq 'InstallShooterContactHook' })
if ($install.Count -ne 1) { throw 'Expected one contact hook registration in Awake' }
$clear = $clearEnemies.Body.Statements | Where-Object { $_.Expression.Expression.Expression.Identifier.ValueText -ceq 'shooterContactCue' }
$wireId = Get-Members (Join-Path $SourceDirectory 'EtgMultiplayerEnemyReplicaLifecycle.cs') NetworkEnemyReplica 'wireId'
$theme = Get-Members (Join-Path $SourceDirectory 'EtgMultiplayerUiTheme.cs') UiTheme @('BrassBright','Fill','Frame')
$ifSyntax = [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]
$hud = @($onGui.Body.Statements | Where-Object { $_ -is $ifSyntax -and $_.Condition.ToString() -ceq '!IsBlockingOverlayUiOpen()' })
if ($hud.Count -ne 1) { throw 'Missing/ambiguous HUD overlay branch' }
$routes = foreach ($msg in 'MsgEnemyStatus','MsgEnemyHitAck') {
    $branch = @($dispatch.DescendantNodes() | Where-Object { $_ -is $ifSyntax -and $_.Condition.ToString() -ceq "type == $msg" })
    if ($branch.Count -ne 1) { throw "Missing/ambiguous dispatch for $msg" }
    'if (' + $branch[0].Condition + ') ' + $branch[0].Statement
}
$routes = $routes -join "`n"
$product = "using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($methods -join "`n") + "`nprivate void DrawHudBranch() { $hud }`nprivate void Dispatch(byte[] data) { byte type=data[4]; $routes } private void InstallContactFromAwake(Harmony h) { $install } private void ClearContactForFloor() { $clear } } internal static class UiTheme { $($theme -join [Environment]::NewLine) } }"

# Reuse the existing GUI.DrawTexture recorder and basic Unity value doubles. Supply a camera
# whose projection depends on its input; a constant screen point would hide stale contacts.
$stubs = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RescueHudTests.cs'))).GetRoot()
$unity = ($stubs.Members | Where-Object { [string]$_.Name -ceq 'UnityEngine' }).Members | Where-Object { $_.Identifier.ValueText -cin 'Vector2','Vector3','Rect','Color','Screen','Time','Texture2D','Draw','GUI' }
$cue = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerShooterContactCue.cs'))
# Faults are applied only to the in-memory candidate, never to a production or game file.
if ($Control -eq 'NoContact') {
    $cue = $cue.Replace('plugin.shooterContactCue.Show(collision.Contact, Time.unscaledTime);','{ }')
    $expected = 'missing/misplaced hollow HUD frame at 1'
} elseif ($Control -eq 'SuppressFlash') {
    $product = $product.Replace('ReceiveEnemyFlashSequence(id, flashSeq, flashCollider);','if (!enemyFlashSeqSeen.ContainsKey(id)) ReceiveEnemyFlashSequence(id, flashSeq, flashCollider);')
    $expected = 'lost real authority flash after contact'
} elseif ($Control -eq 'ReplayAck') {
    $product = $product.Replace('pendingEnemyHits.Remove(BitConverter.ToUInt32(data, 8));','if (shooterContactCue.TryGetPoint(Time.unscaledTime, out var point)) shooterContactCue.Show(point, Time.unscaledTime); pendingEnemyHits.Remove(BitConverter.ToUInt32(data, 8));')
    $expected = 'unexpected contact draw at 1.121'
}
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($text in @($product, ('using System; using System.Collections.Generic; namespace UnityEngine {' + ($unity -join "`n") + '}'),
    $cue,
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ShooterContactNativeSlice.cs')),
    ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ShooterContactCueTests.cs')).Replace('/* REPLICA_WIRE_ID */', $wireId.ToString())))) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text))
}
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in @([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator) + @($cecil,$harmony)) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ShooterContactFixture', $trees.ToArray(), $references.ToArray(), $options)
$stream = [IO.MemoryStream]::new()
try {
    $result = $compilation.Emit($stream)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
    $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    try {
        $summary = $type::Run((Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll'))
        if ($Control -ne 'Current') { throw "Undetected mutation: $Control" }
        $summary
    } catch {
        if ($Control -eq 'Current' -or $_.Exception.GetBaseException().Message -cne $expected) { throw }
        "EXPECTED REGRESSION $Control : $expected"
    }
} finally { $stream.Dispose() }
'LIMITS: Installed collision IL through the original virtual damage call; managed engine/damage/projection/GUI sinks, selected real packet-dispatch and HUD branches. No Unity pixels, transport latency, damage pipeline or WINDOW.'
