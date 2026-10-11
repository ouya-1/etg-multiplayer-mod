param([switch]$NativeOnly, [switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/rescue-interaction-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$manifest = foreach ($name in @('src/EtgMultiplayerLifecycle.cs','src/EtgMultiplayerSharing.cs','tests/RealPlayProbe.cs','tests/RescueInteractionTests.cs',
    'tests/test_rescue_interaction.ps1','../EtG_Data/Managed/Assembly-CSharp.dll',
    '../BepInEx/core/0Harmony.dll','../BepInEx/core/Mono.Cecil.dll',
    '../BepInEx/core/MonoMod.Utils.dll','../BepInEx/core/MonoMod.RuntimeDetour.dll')) {
    $source = Join-Path $project $name
    $snapshot = Join-Path $inputs (Split-Path $name -Leaf)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [pscustomobject]@{source=$source; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$null = [Reflection.Assembly]::LoadFrom((Join-Path $inputs 'Mono.Cecil.dll'))
$module = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $inputs 'Assembly-CSharp.dll'))
try {
    $type = $module.Types | Where-Object FullName -CEQ 'PlayerController'
    $method = @($type.Methods | Where-Object Name -CEQ 'HandlePlayerInput')
    if ($method.Count -ne 1) { throw 'Native input method is not unique' }
    $sites = @($method[0].Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and
        $_.Operand.FullName -ceq 'System.Boolean InControl.OneAxisInputControl::get_WasPressed()' -and
        $_.Previous.Operand -is [Mono.Cecil.FieldReference] -and
        $_.Previous.Operand.FullName -ceq 'InControl.PlayerAction GungeonActions::InteractAction'
    } | ForEach-Object { [pscustomobject]@{offset=$_.Offset; getter=$_.Operand.FullName} })
    $sites | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'native-call-sites.json')
    if ($sites.Count -ne 2) { throw 'Native interaction call site count changed' }
} finally { $module.Dispose() }
$source = Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerLifecycle.cs') -Raw
if ($source -notmatch '(?s)harmony.Patch\(AccessTools.Method\(typeof\(PlayerController\), "HandlePlayerInput"\),.*?"CoopInteractionInputTranspiler"') {
    throw 'Native input hook not installed'
}
if ($source -notmatch '(?s)coopInteractionHookInstalled = false;\s+harmony.Patch\(.*?"CoopInteractionInputTranspiler"\)\);\s+coopInteractionHookInstalled = true;') {
    throw 'Rescue hook success must only be recorded after installation returns'
}
$probe = Get-Content -LiteralPath (Join-Path $inputs 'RealPlayProbe.cs') -Raw
if (-not $probe.Contains('rescueTranspiler && Field<bool>("coopInteractionHookInstalled")') -or
    -not $probe.Contains('Check(rescueInstalled, "native rescue input priority hook installed successfully");')) {
    throw 'Native probe must reject a failed rescue hook installation'
}
$parts = @('using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit;
    using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($name in @('FindLocalRescueTarget','RescueInRange','RescueActionHeld','CoopInteractionPressed',
    'CoopInteractionInputTranspiler','TickLocalRescueInput')) {
    $match = [regex]::Match($source,'(?ms)^        (?:public|private) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if (-not $match.Success) { throw "Missing actual method: $name" }
    $parts += $match.Value
}
$sharing = Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerSharing.cs') -Raw
$sharingMethod = [regex]::Match($sharing,'(?ms)^        private bool CanUsePickupSharing\(\).*?^        \}')
if (-not $sharingMethod.Success) { throw 'Missing sharing admission method' }
$parts += $sharingMethod.Value
$parts += '} }'
$original = $parts -join "`r`n"
if ($NativeOnly) {
    $original = $original.Replace('action.WasPressed && (Instance == null || Instance.FindLocalRescueTarget(player) < 0)','action.WasPressed')
}
function Test-Compiled([string]$Name,[string]$Source,[bool]$Mutated) {
    $file = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($file,$Source)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" `
        "-r:$(Join-Path $inputs '0Harmony.dll')" $file (Join-Path $inputs 'RescueInteractionTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$Name-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "Input regression compilation failed: $run" }
    foreach ($dll in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll')) {
        Copy-Item -LiteralPath (Join-Path $inputs $dll) -Destination $run -Force
    }
    $result = @(& $exe)
    $exit = $LASTEXITCODE
    $result | Set-Content -LiteralPath (Join-Path $run "$Name.log")
    if ($Mutated) {
        if ($exit -eq 0 -or -not ($result -match '^FAIL:')) { throw "Mutation survived: $Name" }
    } elseif ($exit -ne 0) { throw "Input regression failed: $run" }
    $result
}
$baseline = @(Test-Compiled baseline $original $false)
$baseline
$count = 0
if ($Mutations) {
    $mutationCases = @(
        @('Instance.FindLocalRescueTarget(player) < 0','Instance.FindLocalRescueTarget(player) >= 0'),
        @('action.WasPressed &&','true &&'),
        @('!LocalVitalsReady()','false'),
        @('player != GameManager.Instance.PrimaryPlayer','false'),
        @('|| localDowned','|| false'),
        @('|| settlementPending','|| false'),
        @('|| settlementFinalized','|| false'),
        @('|| GameManager.Instance.IsPaused','|| false'),
        @('|| panelOpen','|| false'),
        @('|| settlementVisible','|| false'),
        @('player.CurrentInputState != PlayerInputState.AllInput','false'),
        @('player.IsInputOverridden','false'),
        @('player.IsDodgeRolling','false'),
        @('!RescueActionHeld(player)','false'),
        @('pair.Key == mySlot','false'),
        @('!pair.Value.downed','false'),
        @('pair.Value.identity != ParticipantForSlot(pair.Key)','false'),
        @('there.GetAbsoluteRoom() != player.CurrentRoom','false'),
        @('distance <= best','true'),
        @('(rescuer - target).sqrMagnitude <= radius * radius','(rescuer - target).sqrMagnitude < radius * radius'),
        @('int target = FindLocalRescueTarget(player);','int target = -1;'),
        @('&& Equals(previous.operand, interact)',''),
        @('changed != 2','false'),
        @('load.labels.AddRange(copy.labels);',''),
        @('copy.opcode = OpCodes.Call;','copy.opcode = OpCodes.Callvirt;'),
        @('AccessTools.DeclaredPropertyGetter(typeof(InControl.OneAxisInputControl), "WasPressed")',
            'AccessTools.PropertyGetter(typeof(InControl.PlayerAction), "WasPressed")'),
        @('&& FindLocalRescueTarget(gm.PrimaryPlayer) < 0','')
    )
    foreach ($pair in $mutationCases) {
        if (-not $original.Contains($pair[0])) { throw "Missing mutation anchor: $($pair[0])" }
        $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($pair[0],$pair[1])) $true
    }
}
[pscustomobject]@{passed=$true; baseline=$baseline; mutations=$count; nativeUnityExecution=$false; sourceManifest=@($manifest)} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "EVIDENCE $run"
