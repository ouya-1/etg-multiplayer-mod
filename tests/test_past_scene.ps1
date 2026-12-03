param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [ValidateSet('None', 'Flags', 'Discovery', 'LocalGuns', 'GhostGuns', 'GhostBodies', 'Warp', 'Cleanup', 'End',
        'SceneActivation', 'Followers', 'CompletePanel', 'WorldDestroy', 'Settlement', 'LateFrame', 'SettlementPause', 'PortalRestore')]
    [string]$NegativeControl = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse path: $ancestor" }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$parser = Join-Path $GameDirectory 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $parser $name) }
function Parse-Source([string]$name) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source $name))).GetRoot()
}
function Find-Method($tree, [string]$name) {
    $found = @($tree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($found.Count -ne 1) { throw "Method not unique: $name" }
    $found[0]
}
function Replace-Once([string]$text, [string]$before, [string]$after) {
    if ([regex]::Matches($text, [regex]::Escape($before)).Count -ne 1) { throw "Mutation target not unique: $before" }
    $text.Replace($before, $after)
}
$tree = Parse-Source 'EtgMultiplayerPastScene.cs'
$plugin = @($tree.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})[0]
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using UnityEngine; using Dungeonator; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($member in $plugin.Members) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
        $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { $pieces.Add($member.ToFullString()) }
}
$methods = @('BeginArkScene', 'RegisterPastSceneController', 'CollectPastSceneController', 'RegisterPastSceneValue',
    'PastSceneId', 'RegisterPastSceneObject', 'PublishPastScene', 'SendPastSceneStates', 'PublishPastSceneView',
    'PublishPastScenePlayer', 'ApplyPastScenePlayer', 'HandlePastScene', 'ApplyPastSceneView', 'ClearPastScene',
    'PastSceneClockStartPrefix', 'PastSceneCreditsPrefix', 'PastSceneNoLocalDirector', 'ApplyArkSceneFollowers',
    'ArkSceneNebulaInactivePostfix', 'PastSceneWorldPostfix', 'PastSceneCompletePanelPostfix', 'PublishPastSceneUi',
    'PublishPastSceneLabel', 'ApplyPastSceneLabel', 'ApplyPastSceneCredits', 'PublishPastSceneSample', 'ApplyPastSceneControl',
    'PastSceneField', 'RefreshPastSceneRoots', 'ReadPastSceneRenderer', 'PublishPastSceneRenderer')
foreach ($name in $methods) { $pieces.Add((Find-Method $tree $name).ToFullString()) }
$lifecycle = Parse-Source 'EtgMultiplayerLifecycle.cs'
$pieces.Add((Find-Method $lifecycle 'CoopVictoryPagePrefix').ToFullString())
$pieces.Add((Find-Method (Parse-Source 'EtgMultiplayerTerminalCoordination.cs') 'PublishHostVictoryOutcome').ToFullString())
$children = Parse-Source 'EtgMultiplayerBossChildren.cs'
$pieces.Add((Find-Method $children 'BossChildPath').ToFullString())
$tick = Find-Method $tree 'TickPastScene'
$tickPieces = [Collections.Generic.List[string]]::new()
$omitted = [Collections.Generic.List[string]]::new()
foreach ($statement in $tick.Body.Statements) {
    $text = $statement.ToString()
    $omit = $text.StartsWith('if (Time.unscaledTime >= pastSceneDiagAt)') -or
        $text.StartsWith('foreach (TitleDioramaController ') -or
        $text.StartsWith('foreach (TunnelThatCanKillThePast ') -or $text.StartsWith('foreach (tk2dSpriteFromTexture ') -or
        $text.StartsWith('foreach (BulletPastRoomController ') -or $text.StartsWith('foreach (Transform parent ') -or
        $text.StartsWith('foreach (int id ') -or $text.StartsWith('foreach (KeyValuePair<string, Component> target ')
    if ($omit) { $omitted.Add(($text -split "`n")[0]) } else { $tickPieces.Add($statement.ToFullString()) }
}
$pieces.Add('private void TickPastScene() {' + ($tickPieces -join "`n") + '}')
$consumer = Find-Method $tree 'ApplyPastSceneFrame'
$consumerPieces = [Collections.Generic.List[string]]::new()
foreach ($statement in $consumer.Body.Statements) {
    if ($statement.ToString().StartsWith('if (frame.Kind == PastSceneWire.PitTiles)')) { break }
    $consumerPieces.Add($statement.ToFullString())
}
$pieces.Add('private void ApplyPastSceneFrame(PastSceneWire.Frame frame) {' + ($consumerPieces -join "`n") + '}')
$presentation = Parse-Source 'EtgMultiplayerPlayerPresentation.cs'
$pieces.Add((Find-Method $presentation 'SetRemoteGunVisible').ToFullString())
$body = @((Find-Method $presentation 'TickPresentation').DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('PastSceneWire.ViewFlags.Ark')
})
if ($body.Count -ne 1) { throw 'Ghost Ark body decision not unique' }
$pieces.Add('private bool FixtureGhostBodyVisible(Peer peer, bool visible) {' + $body[0].ToFullString() + ' return visible; }')
$pieces.Add('} }')
$product = $pieces -join "`n"
$wire = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerPastSceneWire.cs'))
$failureCase = switch ($NegativeControl) {
    None { '' }
    Flags {
        $wire = Replace-Once $wire 'if (kind == View && (frame.Values[25] < 0f || frame.Values[25] > 63f' 'if (false && (frame.Values[25] < 0f || frame.Values[25] > 63f'
        'invalid View flags rejected'
    }
    Discovery {
        $product = Replace-Once $product 'foreach (ArkController controller in UnityEngine.Object.FindObjectsOfType<ArkController>()) RegisterPastSceneController(controller);' 'foreach (ArkController controller in UnityEngine.Object.FindObjectsOfType<ArkController>()) GC.KeepAlive(controller);'
        'client discovers Ark without Interact'
    }
    LocalGuns {
        $product = Replace-Once $product 'participant.ToggleGunRenderers((pastSceneViewFlags & PastSceneWire.ViewFlags.GunsHidden) == 0, PastSceneInput);' 'GC.KeepAlive(participant);'
        'Ark hides both local guns and hands'
    }
    GhostGuns {
        $product = Replace-Once $product '&& (pastSceneViewFlags & PastSceneWire.ViewFlags.GunsHidden) != 0) visible = false;' '&& false) visible = false;'
        'ghost host ordinary guns hidden'
    }
    GhostBodies {
        $product = Replace-Once $product '|| peer.assignedSlot == 0 && (pastSceneViewFlags & PastSceneWire.ViewFlags.HostBodyHidden) != 0))' '|| peer.assignedSlot == 0 && (pastSceneViewFlags & PastSceneWire.ViewFlags.HostBodyHidden) != 0) && false)'
        'credits hide all local and ghost bodies'
    }
    Warp {
        $product = Replace-Once $product 'if ((pastSceneViewFlags & PastSceneWire.ViewFlags.Ark) != 0) return;' 'if (false) return;'
        'Ark does not warp local player to host position'
    }
    Cleanup {
        $product = Replace-Once $product 'entry.Key.ToggleGunRenderers(true, PastSceneInput);' 'GC.KeepAlive(entry.Key);'
        'cleanup releases scene gun and hand overrides'
    }
    End {
        $product = Replace-Once $product 'visual.Dispose(); pastSceneViews.Remove(frame.Id);' 'GC.KeepAlive(visual);'
        'gun destruction End disposes remote views'
    }
    SceneActivation {
        $product = Replace-Once $product 'arkSceneDungeon.IsEndTimes = true;' 'GC.KeepAlive(arkSceneDungeon);'
        'host Ark activates Forge scene without progression'
    }
    Followers {
        $product = Replace-Once $product 'ApplyArkSceneFollowers((pastSceneViewFlags & PastSceneWire.ViewFlags.FollowersHidden) != 0);' 'ApplyArkSceneFollowers(false);'
        'credits hide companions orbitals and proxies'
    }
    CompletePanel {
        $product = Replace-Once $product 'completeTarget.Opacity = frame.Values[5];' 'GC.KeepAlive(completeTarget);'
        'completion panel actual fade received'
    }
    WorldDestroy {
        $product = Replace-Once $product 'nebula.BecomeInactive(frame.Values[1] != 0f);' 'nebula.BecomeInactive(false);'
        'Ark world destroy removes nebula'
    }
    Settlement {
        $product = Replace-Once $product 'if (pastSceneActive)
                {
                    ClearPastScene();' 'if (pastSceneActive)
                {
                    FreezeLocalRunControls();'
        'terminal clears scene and only the custom page freezes input FalseFalseFalse'
    }
    LateFrame {
        $product = Replace-Once $product '!IsClient || settlementPending || settlementFinalized || BitConverter.ToUInt16(packet, 16) != myFloor' '!IsClient || BitConverter.ToUInt16(packet, 16) != myFloor'
        'late frame cannot reactivate settled scene'
    }
    SettlementPause {
        $product = Replace-Once $product 'if (!nativeDeathPageOwnsSettlement)
                    {
                        FreezeLocalRunControls();
                        manager.PauseRaw(true);
                    }' 'if (!nativeDeathPageOwnsSettlement)
                    {
                        FreezeLocalRunControls();
                    }'
        'native result keeps its pause; custom page reasserts pause FalseFalseFalse'
    }
    PortalRestore {
        $product = Replace-Once $product 'arkSceneNebula.m_partiallyActiveRenderTarget = target;' 'GC.KeepAlive(target);'
        'portal restore registers live target with native owner'
    }
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = 1018; sourceDirectory = $source; negativeControl = $NegativeControl
    native = $false; realHarmony = $false; window = 'NOT_USED'; compileExit = $null; testExit = $null; checks = 0; failures = $null
    fullMethods = @($methods) + @('BossChildPath', 'SetRemoteGunVisible'); tickOmitted = @($omitted); consumerProjection = 'Complete leading View/Player/Mesh/Particles/End/Label/World branches; stops before PitTiles. Full consumer remains covered by test_past_scene_outcome.ps1.'
    boundaries = @('Unity registry/null/destruction and renderer storage are stand-ins; destruction is immediate, not end-of-frame',
        'Native Ark coroutine, Harmony dispatch, mesh/material pixels, Wwise and Steam are not executed',
        'Tick projection omits diagnostics and unrelated directors; uses source sampling gates and discovery statements',
        'Ghost gun sink records the existing shared dual-gun decision; no native weapon creation',
        '0.05s sampling is a configured gate, not measured latency, same-tick proof or pixel acceptance',
        'Camera/UI layout, prefab load, followers and pause are stateful stand-ins; no save or progression implementation',
        'Gun/hand sinks record scene override ownership; native END_TIMES and weapon-specific renderer restrictions are not executed',
        'Nebula partial texture lifecycle is a stand-in; repeated low-quality cloud access throws, no GPU or native Unity texture allocation')
    failure = $null; cleanup = 'NOT_RUN'
}
try {
    $files = @{'ArkSceneProduct.cs' = $product; 'EtgMultiplayerPastSceneWire.cs' = $wire}
    foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerSceneAssetCache.cs')) {
        $files[$name] = [IO.File]::ReadAllText((Join-Path $source $name))
    }
    foreach ($name in $files.Keys) {
        $path = Join-Path $output $name
        [IO.File]::WriteAllText($path, $files[$name], [Text.UTF8Encoding]::new($false)); $generated.Add($path)
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $output 'ArkSceneTests.exe'
    $compile = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -r:System.dll -r:System.Core.dll "-out:$executable" `
        @generated (Join-Path $PSScriptRoot 'PastSceneTests.cs') (Join-Path $PSScriptRoot 'ArkSceneTests.cs') 2>&1)
    $result.compileExit = $LASTEXITCODE; $generated.Add($executable)
    ($compile -join [Environment]::NewLine) | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Compilation failed; see compile.log' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $text = $testOutput -join [Environment]::NewLine
    $text | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $summary = [regex]::Match($text, 'ARK_SCENE checks=(\d+) failures=(\d+) native=false')
    if (-not $summary.Success) { throw 'Missing result' }
    $result.checks = [int]$summary.Groups[1].Value; $result.failures = [int]$summary.Groups[2].Value
    if ($NegativeControl -eq 'None') {
        if ($result.testExit -ne 0 -or $result.failures -ne 0) { throw 'Behavior failed' }
    } elseif ($result.testExit -ne 1 -or $result.failures -eq 0 -or
        @($testOutput | Where-Object { $_ -like ('FAIL ' + $failureCase + '*') }).Count -eq 0) {
        $matched = @($testOutput | Where-Object { $_ -like ('FAIL ' + $failureCase + '*') }).Count
        Write-Output ("NEG-DIAG exit={0} failures={1} expected={2} matched={3}" -f
            $result.testExit, $result.failures, $failureCase, $matched)
        throw 'Negative control did not produce its expected business failure'
    }
} catch { $result.failure = $_.Exception.Message; throw }
finally {
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed' }
    $ancestor = $output
    while ($ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output reparse ancestor' }
        $ancestor = [IO.Path]::GetDirectoryName($ancestor)
    }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ExecutablePath -and ($_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase) -or
            $_.Name -eq 'csc.exe' -and $_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0)
    })
    if ($consumers.Count) { throw 'Output has live consumer; generated files retained' }
    foreach ($path in $generated) {
        if (-not [IO.Path]::GetFullPath($path).StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes output' }
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    $result.cleanup = 'REMOVED_EXECUTABLE_AND_GENERATED_SOURCES'
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
# The child test executable exits 1 when it records an expected negative
# control.  The named business failure was checked above, so clear that
# inherited status instead of reporting a false launcher failure.
exit 0
