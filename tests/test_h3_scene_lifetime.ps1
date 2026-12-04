param(
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','vitals-index','disconnected-revival','view-state','destroyed-player')][string]$NegativeControl = 'none',
    [string]$ParserDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') -or (Test-Path -LiteralPath $output)) { throw 'Fresh TEMP child required' }
foreach ($name in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') { Add-Type -Path (Join-Path $ParserDirectory $name) }
function Read-Class([string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path)).GetRoot()
    @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' })[0]
}
function Method($class, [string]$name) {
    $matches = @($class.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name })
    if ($matches.Count -ne 1) { throw "Expected method: $name" }; $matches[0]
}
$past = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerPastScene.cs')
$gun = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerGunSoulReset.cs')
$apply = (Method $past 'ApplyPastSceneView').ToFullString()
$clear = Method $past 'ClearPastScene'
$release = @($clear.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('pastSceneViewAcquired') })
if ($release.Count -ne 1) { throw 'View release branch missing' }
$resets = @($clear.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $_.Left.ToString() -in @('pastSceneViewAcquired','pastSceneBloom') } | ForEach-Object { $_.ToString() + ';' })
$view = $apply + "`nprivate void ClearPastSceneViewProjection() {" + $release[0].ToFullString() + ($resets -join "`n") + '}'
$tick = (Method $gun 'TickGunSoulReset').ToFullString()
$members = [Collections.Generic.List[string]]::new()
foreach ($pair in @(@($past, $view), @($gun, $tick))) {
    foreach ($field in $pair[0].Members) {
        if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $wanted = @($field.Declaration.Variables | Where-Object { $pair[1] -match ('\b' + $_.Identifier.ValueText + '\b') })
            if ($wanted.Count) { $members.Add($field.ToFullString()) }
        }
    }
}
$members.Add(@($gun.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'GunSoulResetPlan' })[0].ToFullString())
$product = 'using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + $view + $tick + '} }'
$expected = ''
if ($NegativeControl -ne 'none') {
    $mutation = switch ($NegativeControl) {
        'vitals-index' { @('playerVitals.TryGetValue(plan.frame.selected, out selectedVitals)', '(selectedVitals = playerVitals[plan.frame.selected]) != null', 'GunSoul phase2 completes without selected vitals') }
        'disconnected-revival' { @('if (CoopSlotConnected(plan.frame.selected))', 'if (true)', 'GunSoul revival only for connected holder') }
        'view-state' { @('Pixelator.Instance.DoRenderGBuffer = pastSceneSavedGBuffer;', ';', 'all eleven view states restored') }
        'destroyed-player' { @('if (pastSceneViewAcquired)', 'if (pastSceneViewAcquired && pastScenePlayer != null)', 'global view cleanup survives destroyed player') }
    }
    if ([regex]::Matches($product, [regex]::Escape($mutation[0])).Count -ne 1) { throw 'Mutation target not unique' }
    $product = $product.Replace($mutation[0], $mutation[1]); $expected = 'FAIL ' + $mutation[2]
}
$stubs = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ArkSceneTests.cs'))
$stubs = $stubs.Substring(0, $stubs.IndexOf('    public partial class EtgMultiplayerPlugin')) + '}'
$cursor = $output
while ($cursor) {
    if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse ancestor' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = @((Join-Path $output 'Product.cs'), (Join-Path $output 'Stubs.cs'), (Join-Path $output 'H3Scenes.exe'))
$result = [ordered]@{ negativeControl=$NegativeControl; compileExit=$null; testExit=$null; summary=$null; nativeExecution=$false; window='NOT_USED';
    extraction='Full ApplyPastSceneView and TickGunSoulReset; exact acquired-view release branch and ownership resets from ClearPastScene. Other cleanup, transport, revival commit, history and phase3 release are observable endpoints.'; cleanup='NOT_RUN' }
try {
    [IO.File]::WriteAllText($generated[0], $product)
    [IO.File]::WriteAllText($generated[1], $stubs)
    $inputs = @('EtgMultiplayerPastSceneWire.cs','EtgMultiplayerGunSoulResetWire.cs','EtgMultiplayerPacketSlice.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs') | ForEach-Object { Join-Path $SourceDirectory $_ }
    $compile = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -r:System.dll -r:System.Core.dll "-out:$($generated[2])" $generated[0] $generated[1] @inputs (Join-Path $PSScriptRoot 'PastSceneTests.cs') (Join-Path $PSScriptRoot 'H3SceneLifetimeTests.cs') 2>&1)
    $result.compileExit = $LASTEXITCODE; $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log')
    if ($LASTEXITCODE -ne 0) { $compile | Write-Output; throw 'Compile failed' }
    $text = @(& $generated[2] 2>&1)
    $result.testExit = $LASTEXITCODE; $text | Set-Content -LiteralPath (Join-Path $output 'test.log'); $text | Write-Output
    $result.summary = @($text | Where-Object { $_ -match '^H3_SCENES ' })
    if ($NegativeControl -eq 'none') { if ($result.testExit -ne 0) { throw 'Behavior failed' } }
    elseif ($result.testExit -ne 1 -or -not (($text -join "`n").Contains($expected))) { throw 'Mutation not detected' }
} finally {
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Owner changed' }
    $cursor = $output
    while ($cursor) {
        if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor' }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
    $live = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.Contains($output) })
    if ($live.Count) { throw 'Output has live consumer' }
    foreach ($path in $generated) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Cleanup escaped output' }
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    $result.cleanup = 'GENERATED_SCRATCH_REMOVED'
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json')
    Write-Output "RESULT=$output/result.json"
}
exit 0
