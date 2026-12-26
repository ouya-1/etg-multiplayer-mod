#requires -Version 7.0
param([string]$NativeRoot = (Join-Path $PSScriptRoot '../../../../../decompiled'),
      [Parameter(Mandatory)][string]$GameRoot)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../t3/Session/HighLockSources.ps1') (Join-Path $PSScriptRoot '../../../../src')
$core = Join-Path $GameRoot 'BepInEx/core'
$native = @{}
foreach ($unit in 'Chest','PlayerController') {
    $text = [IO.File]::ReadAllText((Join-Path $NativeRoot "$unit.cs"))
    $native[$unit] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot().Members |
        Where-Object { $_.Identifier.ValueText -ceq $unit }
}
$apply = Get-T3Member EnvironmentRequests ApplyEnvironmentRequest
$source = @(
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChestAcquisitionTests.cs'))
    'public partial class Chest {'
    (Get-T3Node $native.Chest Open Chest).ToString().Replace('protected void Open(', 'public void Open(')
    (Get-T3Node $native.Chest HandleSynergyGambleChest Chest).ToString()
    '} public partial class PlayerController {'
    (Get-T3Node $native.PlayerController TriggerItemAcquisition PlayerController).ToString()
    (Get-T3Node $native.PlayerController AnimationCompleteDelegate PlayerController).ToString()
    '} static class ProjectileWire {'
    Get-T3Members ProjectileWire 'FloatBits WriteUInt32 WriteSingle' ProjectileWire
    '} public partial class EtgMultiplayerPlugin {'
    Get-T3Members Environment 'ChestRejectReason ClientEnvironmentRequest EnvironmentPacketSize EnvironmentChest
        EnvironmentAckApplied EnvironmentAckBusy EnvironmentAckTerminal EnvironmentAckUnknown EnvironmentOpened
        MsgEnvironmentAck MsgEnvironmentState EnvironmentMajor EnvironmentDamaged EnvironmentRequestRetryInterval'
    Get-T3Members EnvironmentSceneObjects 'OpenChestForClient ChestBecameMimic RemoteChestAcquisition
        remoteChestAcquisitions appliedChestAcquisitions ChestItemAcquisition ChestSynergyStarted'
    Get-T3Members ChestCarrySource EnvironmentChestCarried
    Get-T3Members ChestPreview EnvironmentChestPreview
    'void HandleChestPreviewAck(byte[] packet, uint txn) { throw new InvalidOperationException("unexpected chest preview"); }'
    Get-T3Members EnvironmentRequests 'RegisterEnvironmentRequest BuildEnvironmentRequestPacket SendEnvironmentAck HandleEnvironmentAck
        SendChestAcquisition ApplyChestAcquisition'
    Get-T3Members ChestRevival 'NativeCoopChestMode CoopChestTranspiler CoopChestModeTranspiler CoopChestModeForChest
        CoopChestGameType CoopChestLivingPlayers CoopChestGlitchPartner CoopChestGlitchGhost'
    $apply.ToString().Split('{')[0] + '{'
    Get-T3Statements $apply 'var:id' 'var:position'
    Get-T3Statements $apply 'if:kind == EnvironmentChest'
    'throw new Exception("not a chest"); }'
    'static void Install(Harmony harmony) { Type hooks = typeof(EtgMultiplayerPlugin);'
    $installer = (Get-T3Owner Environment EtgMultiplayerPlugin).Members | Where-Object { $_.Body -and $_.Body.ToString().Contains('MethodInfo chestOpen =') }
    Get-T3Statements $installer 'var:chestOpen' 'harmony.Patch(AccessTools.EnumeratorMoveNext(synergyChest), transpiler: new HarmonyMethod(hooks, "CoopChestModeTranspiler"));'
    '} }'
) -join "`n"
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($file in 'mscorlib','System','System.Core') { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework "$file.dll")) }
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core '0Harmony.dll'))
)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('ConsoleApplication').WithOptimizationLevel('Release')
$program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ChestAcquisition', [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $references, $options)
$image = [IO.MemoryStream]::new()
$result = $program.Emit($image)
if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join "`n") }
$exe = Join-Path ([IO.Path]::GetTempPath()) ('ChestAcquisition-' + [Guid]::NewGuid().ToString('N') + '.exe')
$stream = [IO.File]::Open($exe, 'CreateNew', 'Write')
try {
    try { $image.WriteTo($stream) } finally { $stream.Dispose(); $image.Dispose() }
    & $exe $core
    if ($LASTEXITCODE) { throw "chest acquisition exit $LASTEXITCODE" }
} finally {
    [IO.File]::Delete($exe)
}
