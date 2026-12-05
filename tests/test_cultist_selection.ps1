#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerCultistSelectionRules.cs'
$selPath = Join-Path $srcDir 'EtgMultiplayerCultistSelection.cs'
$modPath = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$foyerLobbyPath = Join-Path $srcDir 'EtgMultiplayerFoyerLobby.cs'
$reconnectPath = Join-Path $srcDir 'EtgMultiplayerReconnect.cs'
$hostContPath = Join-Path $srcDir 'EtgMultiplayerHostContinuation.cs'
$fixturePath = Join-Path $PSScriptRoot 'CultistSelectionTests.cs'

# 1. Source wiring contracts
$modText = [IO.File]::ReadAllText($modPath)
if ($modText.IndexOf('InstallCultistSelectionHooks(', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_INSTALL_CULTIST_SELECTION_HOOKS'
}
if ($modText.IndexOf('OnCultistSessionLeftInFoyer()', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_ON_CULTIST_SESSION_LEFT_IN_FOYER'
}

$foyerLobbyText = [IO.File]::ReadAllText($foyerLobbyPath)
if ($foyerLobbyText.IndexOf('TickCultistFoyerOnlineState()', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_TICK_CULTIST_FOYER_ONLINE_STATE'
}

$reconnectText = [IO.File]::ReadAllText($reconnectPath)
if ($reconnectText.IndexOf('PrepareCultistFoyerFlagForRecovery(', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_RECONNECT_CULTIST_PREPARE'
}

$hostContText = [IO.File]::ReadAllText($hostContPath)
if ($hostContText.IndexOf('PrepareCultistFoyerFlagForRecovery(', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_HOST_CONTINUATION_CULTIST_PREPARE'
}

$selText = [IO.File]::ReadAllText($selPath) + "`n" + [IO.File]::ReadAllText($rulesPath)
foreach ($needle in @(
    'SetUpCharacterCallbacks',
    'HandleCharacterSelect',
    'DisableActiveCharacterSelectCharacter',
    'CreateOverheadElement',
    'ChangeToAlternateCostume',
    'CultistPlayerAwakeTranspiler',
    'SuppressStandaloneCultistRandomEquipment',
    'PlayerPrefabForNewGame',
    'CultistCostumeSwapperUpdatePostfix',
    'CultistArkHandleClockhairTranspiler',
    'ArkShouldTreatAsCoopPastForTunnel',
    'ArkShouldEnterCoopPastBranch',
    'idle_twohands',
    'ChangeToNewCharacter',
    'Mode Switchboard',
    '#CHARACTER_SELECT_CHANGE_QUESTION',
    'Brave/LitTk2dCustomFalloffTiltedCutout',
    'm_usesRandomStartingEquipment',
    'sortedByXAxis',
    'currentSelected'
)) {
    if ($selText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_CULTIST_SELECTION_WIRING_$needle"
    }
}
Write-Output 'PASS phase-a-source-wiring-contracts'

# 2. Native IL target contract check against real Assembly-CSharp.dll
$cecilPath = (Get-ChildItem 'C:\workbase\挺进地牢mod开发社区推荐工具' -Recurse -Filter 'Mono.Cecil.dll' | Select-Object -First 1).FullName
if ($cecilPath -and (Test-Path $cecilPath)) {
    Add-Type -Path $cecilPath
    $gameAsmPath = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed\Assembly-CSharp.dll'
    if (Test-Path $gameAsmPath) {
        $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($gameAsmPath)
        $mod = $asm.MainModule

        $pc = $mod.GetType('PlayerController')
        $awake = $pc.Methods | Where-Object { $_.Name -eq 'Awake' }
        $hasUsesRandomRead = $false
        foreach ($ins in $awake.Body.Instructions) {
            if ($ins.OpCode.Name -eq 'ldfld' -and $ins.Operand.ToString() -match 'm_usesRandomStartingEquipment') {
                $hasUsesRandomRead = $true; break
            }
        }
        if (-not $hasUsesRandomRead) { throw 'NATIVE_IL_CONTRACT_FAILED_PLAYER_AWAKE' }

        $ark = $mod.GetType('ArkController')
        $it = $ark.NestedTypes | Where-Object { $_.Name -like '*HandleClockhair*' } | Select-Object -First 1
        $mn = $it.Methods | Where-Object { $_.Name -eq 'MoveNext' }
        $cultistChecks = 0
        $insList = $mn.Body.Instructions
        for ($i = 0; $i + 2 -lt $insList.Count; $i++) {
            if ($insList[$i].OpCode.Name -eq 'ldfld' -and $insList[$i].Operand.ToString() -match 'PlayerController::characterIdentity' -and $insList[$i + 1].OpCode.Name -eq 'ldc.i4.7') {
                $cultistChecks++
            }
        }
        if ($cultistChecks -lt 2) { throw "NATIVE_IL_CONTRACT_FAILED_ARK_CLOCKHAIR ($cultistChecks)" }
        Write-Output "PASS phase-a-native-il-contracts (arkCultistChecks=$cultistChecks)"
    }
}

# 3. Compile and run offline behavioral rules tests
$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-cultist-a-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'CultistSelectionTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'CULTIST_SELECTION_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'CULTIST_SELECTION_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
