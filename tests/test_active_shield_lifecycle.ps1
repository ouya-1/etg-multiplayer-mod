#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [ValidateSet('None', 'IgnoreEnd', 'IgnoreOrdinal', 'UnscaledClock')][string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw 'Use a fresh output directory.' }
$null = New-Item -ItemType Directory -Path $Out
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$utf8 = [Text.UTF8Encoding]::new($false)
$spans = [Collections.Generic.List[object]]::new()
function Tree([string]$path) {
    return [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
}
function Member($root, [string]$class, [string]$name) {
    $owners = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class
    })
    $nodes = @($owners.Members | Where-Object {
        ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($nodes.Count -eq 0) { throw "Missing source member: $class.$name" }
    return $nodes
}
function Record($node, [string]$path, [string]$name) {
    $spans.Add([ordered]@{ path = $path; member = $name; start = $node.SpanStart; length = $node.Span.Length })
    return $node.ToString()
}
function Generated([string]$name, [string]$text) {
    $path = Join-Path $Out $name
    [IO.File]::WriteAllText($path, $text, $utf8)
    return $path
}
$productPath = Join-Path $SourceRoot 'src/EtgMultiplayerActiveEffects.cs'
$root = Tree $productPath
$names = @(
    'MsgActiveItemUse', 'MsgActiveItemUsed', 'ActiveItemUseDatagramSize', 'ActiveItemProfileOffset',
    'ActiveItemRequestFlagsOffset', 'ActiveProfileShield', 'ActiveProfileEscape', 'ActiveItemResultExecuted',
    'ActiveItemResultRejected', 'ActiveItemReasonNone', 'ActiveItemReasonUnknownItem', 'ActiveItemReasonProfile',
    'ActiveItemReasonDeferred', 'ActiveItemReasonIndeterminate', 'ActiveItemRequestFlagsReceipt',
    'ActiveItemMaxAttempts', 'ActiveItemRetryInterval', 'ActiveItemGiveUpSeconds', 'ActiveItemAnswerResendInterval',
    'ActiveItemShieldBlockRadius', 'ActiveItemReceiptRejected',
    'activeItemUseSent', 'activeItemUseInvalid', 'activeItemStrikeSuppressed', 'activeItemUseDeferredAnswers',
    'activeItemUseIndeterminateAnswers', 'activeItemUseUnresolved', 'activeItemUseOrdinal', 'activeItemUseLast',
    'activeItemShieldAccepted', 'activeItemShieldRemainingForTest', 'activeItemShieldUntil', 'activeItemShieldRemovals',
    'activeItemPending', 'PendingActiveItemRequest', 'lastActiveItemRequestPacket', 'lastActiveItemRequestByProfile',
    'activeItemAnswers', 'activeItemAnswerOrder', 'activeItemAnswerIncarnation', 'activeItemWatermarks',
    'activeItemRetiredBits', 'activeItemAnswerConfirmed', 'activeItemAnswerSlotRebinds',
    'ActiveItemAnswerTable', 'SubmitActiveProfile', 'LocalOwnerForActiveItem', 'ActiveItemShieldPostfix',
    'SendActiveItemRequest', 'BuildActiveItemRequest', 'BuildActiveItemUsedPacket','ActiveItemWireId','ReadActiveItem',
    'TickActiveItemRequests', 'TickActiveItemShieldBlock'
)
$pieces = [Collections.Generic.List[string]]::new()
$seen = [Collections.Generic.HashSet[int]]::new()
foreach ($name in $names) {
    foreach ($node in @(Member $root 'EtgMultiplayerPlugin' $name)) {
        if ($seen.Add($node.SpanStart)) { $pieces.Add((Record $node $productPath $name)) }
    }
}
foreach ($methodName in @('IsManagedActiveProfile', 'ExecuteAuthoritativeActiveProfile')) {
    $method = @(Member $root 'EtgMultiplayerPlugin' $methodName)[0]
    $branch = @($method.Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq 'profile == ActiveProfileShield'
    })
    if ($branch.Count -ne 1) { throw "Expected the shield branch in $methodName" }
    $signature = if ($methodName -eq 'IsManagedActiveProfile') {
        'private bool IsManagedActiveProfile(PlayerItem item, byte profile)'
    } else {
        'private Vector2 ExecuteShieldForTest(int slot, int itemId, PlayerItem item, byte profile, Vector2 point, Vector2 origin, uint ordinal)'
    }
    $pieces.Add($signature + '{' + (Record $branch[0] $productPath $methodName) + 'throw new NotSupportedException();}')
}
$installer = @(Member $root 'EtgMultiplayerPlugin' 'InstallActiveItemHooks')[0]
$hookNodes = @($installer.Body.Statements | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'shield') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'shield != null')
})
if ($hookNodes.Count -ne 2) { throw 'Expected the two shield installation statements.' }
$hookText = ($hookNodes | ForEach-Object { Record $_ $productPath 'InstallActiveItemHooks/shield' }) -join "`n"
$pieces.Add('public int InstallShieldForTest(Harmony harmony) { int installed = 0;' + $hookText + 'return installed;}')
$requestHandler = @(Member $root 'EtgMultiplayerPlugin' 'HandleActiveItemUse')[0]
$prelude = [Collections.Generic.List[string]]::new()
foreach ($statement in $requestHandler.Body.Statements) {
    if ($statement.ToString().StartsWith('ActiveItemAnswer recorded;')) { break }
    $prelude.Add((Record $statement $productPath 'HandleActiveItemUse/prelude'))
}
if (-not (($prelude -join "`n").Contains('HandleActiveItemShieldEndRequest'))) { throw 'Shield end request is not dispatched.' }
$pieces.Add('public void ReceiveEndForTest(byte[] packet, PeerHandle source) {' + ($prelude -join "`n") + '}')
$resultHandler = @(Member $root 'EtgMultiplayerPlugin' 'HandleActiveItemUsed')[0]
$resultPrelude = [Collections.Generic.List[string]]::new()
foreach ($statement in $resultHandler.Body.Statements) {
    $resultPrelude.Add((Record $statement $productPath 'HandleActiveItemUsed/prelude'))
    if ($statement.ToString().Contains('HandleActiveItemShieldEndResult')) { break }
}
$pendingLoop = @($resultHandler.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
    $_.ToString().Contains('PendingActiveItemRequest pending = activeItemPending[i];')
})
if ($pendingLoop.Count -ne 1) { throw 'Expected one result-to-pending loop.' }
$pieces.Add('public void ReceiveResultForTest(byte[] packet) {' + ($resultPrelude -join "`n") +
    'bool ordinaryRejection = false; bool ackPending = false; PendingActiveItemRequest ackFrom = null; int ackOwnerSlot = 0;' +
    (Record $pendingLoop[0] $productPath 'HandleActiveItemUsed/pending-loop') + '}')
$reset = @(Member $root 'EtgMultiplayerPlugin' 'ClearActiveItemState')[0]
$resetNames = @('activeItemPending.Clear();', 'activeItemShieldUntil.Clear();', 'activeItemLocalShields.Clear();', 'activeItemUseOrdinal = 0;')
$resetNodes = @($reset.Body.Statements | Where-Object { $_.ToString() -cin $resetNames })
if ($resetNodes.Count -ne $resetNames.Count) { throw 'Shield reset is incomplete.' }
$pieces.Add('public void ResetShieldForTest() {' + (($resetNodes | ForEach-Object {
    Record $_ $productPath 'ClearActiveItemState/shield'
}) -join "`n") + '}')
$shieldPath = Join-Path $SourceRoot 'src/EtgMultiplayerActiveShield.cs'
$shield = [IO.File]::ReadAllText($shieldPath)
if ($Mutation -eq 'IgnoreEnd') { $shield = $shield.Replace('ApplyActiveItemShieldWindow(slot, ordinal, 0f);', '') }
if ($Mutation -eq 'IgnoreOrdinal') { $shield = $shield.Replace('ordinal > window.ordinal', 'ordinal != window.ordinal') }
$sources = @(Generated 'Shield.cs' $shield)
$product = 'using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}'
if ($Mutation -eq 'UnscaledClock') { $product = $product.Replace('BraveTime.ScaledTimeSinceStartup', 'Time.unscaledTime') }
$sources += Generated 'Product.cs' $product
$nativePath = Join-Path $NativeRoot 'ActiveShieldItem.cs'
$native = [IO.File]::ReadAllText($nativePath)
$sources += Generated 'NativeShield.cs' $native
foreach ($entry in @(@('EtgMultiplayerMod.cs', 'Magic'), @('EtgMultiplayerIdentity.cs', 'ProtocolRevision'), @('EtgMultiplayerCombat.cs', 'IsFinite'))) {
    $path = Join-Path $SourceRoot ('src/' + $entry[0])
    $node = @(Member (Tree $path) 'EtgMultiplayerPlugin' $entry[1])[0]
    $sources += Generated ($entry[1] + '.cs') ('using System;namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {' + (Record $node $path $entry[1]) + '}}')
}
$wirePath = Join-Path $SourceRoot 'src/EtgMultiplayerProtocol.cs'
$wireRevision = @(Member (Tree $wirePath) 'WireProtocol' 'Revision')[0]
$sources += Generated 'WireProtocol.cs' ('namespace EtgMultiplayer {public static class WireProtocol {' +
    (Record $wireRevision $wirePath 'WireProtocol.Revision') + '}}')
$sources += Join-Path $PSScriptRoot 'ActiveItemShieldLifecycleTests.cs'
foreach ($name in 'CompatWireMap','CompatCatalogHello','CompatPickups') { $sources += Join-Path $SourceRoot "src/EtgMultiplayer$name.cs" }
$sources += Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($file in @('mscorlib.dll', 'System.dll', 'System.Core.dll')) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $file)))
}
foreach ($file in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
    $target = Join-Path $Out $file
    Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $target
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($target))
}
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($path in $sources) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithPreprocessorSymbols('INSTALLED_PICKUP_FIXTURE'), $path))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ActiveItemShieldLifecycleTests', $trees.ToArray(), $refs.ToArray(), $options)
$exe = Join-Path $Out 'ActiveItemShieldLifecycleTests.exe'
$stream = [IO.File]::Create($exe)
try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
$emitted.Diagnostics | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $Out 'compile.log')
$spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json')
if (-not $emitted.Success) { $emitted.Diagnostics | ForEach-Object ToString; throw 'Shield fixture compilation failed.' }
$process = Start-Process -FilePath $exe -WorkingDirectory $Out -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $Out 'stdout.log') -RedirectStandardError (Join-Path $Out 'stderr.log')
if (-not $process.WaitForExit(30000)) { $process.Kill(); $process.WaitForExit(); throw 'Shield fixture timed out.' }
$process.WaitForExit()
Get-Content -LiteralPath (Join-Path $Out 'stdout.log')
Get-Content -LiteralPath (Join-Path $Out 'stderr.log')
[ordered]@{
    exit = $process.ExitCode; mutation = $Mutation; nativeUnity = $false; window = 'NOT_USED'
    sourceRoot = $SourceRoot; nativeSource = $nativePath
    boundary = 'Full decompiled ActiveShieldItem and real Harmony start/end registration execute against CLR engine endpoints. Product shield protocol handlers, submit/encode/retry and projectile-window tick execute. Shared authenticated request prelude, result pending loop, shield execution branch and reset statements are unmodified Roslyn projections; other profiles, the full generic answer cache, Unity frame scheduling, collisions, Steam and deployment are outside this fixture.'
    cleanup = 'Output retained for independent executor review; generated native source and dependency copies are not repository inputs.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'result.json')
exit $process.ExitCode
