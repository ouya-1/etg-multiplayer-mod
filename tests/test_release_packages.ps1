#requires -Version 7.0
<#
.SYNOPSIS
Exercise release Build/Verify with synthetic managed metadata and PE export tables.
.DESCRIPTION
Requires Mono.Cecil and a fresh OutputDirectory. No native bridge is built or run.
Fixtures are not installable products. Outputs remain for inspection and cleanup.
#>
param(
    [Parameter(Mandatory)][string]$CecilAssembly,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Path $outputRoot
$CecilAssembly = (Resolve-Path -LiteralPath $CecilAssembly).Path
Add-Type -Path $CecilAssembly
$releaseScript = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/release_packages.ps1'
$utf8 = [Text.UTF8Encoding]::new($false)
$bridgePath = 'BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll'
$pluginBridgePath = 'etgm_native/etgm_steamnet_bridge.dll'
$bridgeExports = @('EgmNet_GetAbiLayout', 'EgmNet_ProbeCapabilities', 'EgmNet_GetDtoLayout',
    'EgmNet_OpenContext', 'EgmNet_CloseContext', 'EgmNet_DrainEvents', 'EgmNet_GetContextStatus',
    'EgmNet_InitRelay', 'EgmNet_CreateSocketPair', 'EgmNet_GetConnectionState', 'EgmNet_CloseConnection',
    'EgmNet_SendMessages', 'EgmNet_ReceiveMessages', 'EgmNet_CreatePollGroup', 'EgmNet_DestroyPollGroup',
    'EgmNet_SetConnectionPollGroup', 'EgmNet_GetConnectionStats', 'EgmNet_GetMessageCounters',
    'EgmNet_CreateListenSocketP2P', 'EgmNet_CloseListenSocket', 'EgmNet_ConnectP2P',
    'EgmNet_AcceptConnection', 'EgmNet_GetConnectionInfo', 'EgmNet_AllocateConnectionToken',
    'EgmNet_ClaimIncomingConnection', 'EgmNet_CloseConnectionChecked', 'EgmNet_GetLocalTimestamp',
    'EgmNet_FlushMessagesOnConnection', 'EgmNet_WarmRelayAccess', 'EgmNet_GetLocalPingMarker', 'EgmNet_EstimateDirectoryPing')
$results = [Collections.Generic.List[object]]::new()

function Assert([bool]$Condition, [string]$Description) {
    if (-not $Condition) { throw $Description }
}

function New-PeFixture([string[]]$Exports) {
    $data = [byte[]]::new(0x1400)
    $memory = [IO.MemoryStream]::new($data, $true)
    $writer = [IO.BinaryWriter]::new($memory)
    try {
        $writer.Write([uint16]0x5a4d)
        $memory.Position = 0x3c; $writer.Write([uint32]0x80)
        $memory.Position = 0x80; $writer.Write([uint32]0x4550)
        $writer.Write([uint16]0x8664); $writer.Write([uint16]2)
        $memory.Position = 0x94; $writer.Write([uint16]0xf0)
        $memory.Position = 0x98; $writer.Write([uint16]0x20b)
        $memory.Position = 0x108; $writer.Write([uint32]0x1000); $writer.Write([uint32]0x1000)
        $memory.Position = 0x190
        foreach ($value in @(0x1000, 0x1000, 0x1000, 0x200)) { $writer.Write([uint32]$value) }
        $memory.Position = 0x1ac; $writer.Write([uint32]0x40000040)
        $memory.Position = 0x1b8
        foreach ($value in @(0x200, 0x3000, 0x200, 0x1200)) { $writer.Write([uint32]$value) }
        $memory.Position = 0x1d4; $writer.Write([uint32]0x60000020)
        $memory.Position = 0x214
        foreach ($value in @($Exports.Count, $Exports.Count, 0x1040, 0x1100, 0x1180)) { $writer.Write([uint32]$value) }
        $nameOffset = 0x400
        for ($exportIndex = 0; $exportIndex -lt $Exports.Count; $exportIndex++) {
            $memory.Position = 0x240 + $exportIndex * 4; $writer.Write([uint32]0x3000)
            $memory.Position = 0x300 + $exportIndex * 4; $writer.Write([uint32]($nameOffset + 0xe00))
            $memory.Position = 0x380 + $exportIndex * 2; $writer.Write([uint16]$exportIndex)
            $memory.Position = $nameOffset
            $writer.Write([Text.Encoding]::ASCII.GetBytes($Exports[$exportIndex] + [char]0))
            $nameOffset = [int]$memory.Position
        }
        return ,$data
    } finally { $writer.Dispose(); $memory.Dispose() }
}

function New-ManagedFixture([string]$Name, [switch]$Product) {
    $assembly = [Mono.Cecil.AssemblyDefinition]::CreateAssembly(
        [Mono.Cecil.AssemblyNameDefinition]::new($Name, [version]'1.0.0.0'), $Name, [Mono.Cecil.ModuleKind]::Dll)
    $memory = [IO.MemoryStream]::new()
    try {
        if ($Product) {
            $module = $assembly.MainModule
            $plugin = [Mono.Cecil.TypeDefinition]::new('EtgMultiplayer', 'EtgMultiplayerPlugin', [Mono.Cecil.TypeAttributes]::Public, $module.TypeSystem.Object)
            $module.Types.Add($plugin)
            $attributeType = [Mono.Cecil.TypeReference]::new('BepInEx', 'BepInPlugin', $module, $module.TypeSystem.CoreLibrary)
            $constructor = [Mono.Cecil.MethodReference]::new('.ctor', $module.TypeSystem.Void, $attributeType)
            $constructor.HasThis = $true
            $attribute = [Mono.Cecil.CustomAttribute]::new($constructor)
            foreach ($value in @('com.local.etg.multiplayer', '离线发行夹具', '0.325.0')) {
                $constructor.Parameters.Add([Mono.Cecil.ParameterDefinition]::new($module.TypeSystem.String))
                $attribute.ConstructorArguments.Add([Mono.Cecil.CustomAttributeArgument]::new($module.TypeSystem.String, $value))
            }
            $plugin.CustomAttributes.Add($attribute)
            $wire = [Mono.Cecil.TypeDefinition]::new('EtgMultiplayer', 'WireProtocol', [Mono.Cecil.TypeAttributes]::Public, $module.TypeSystem.Object)
            $module.Types.Add($wire)
            foreach ($fieldName in @('Revision', 'CompatibilityRevision')) {
                $field = [Mono.Cecil.FieldDefinition]::new($fieldName, [Mono.Cecil.FieldAttributes]'Public,Static,Literal,HasDefault', $module.TypeSystem.Int32)
                $field.Constant = if ($fieldName -eq 'Revision') { 255 } else { 325 }
                $wire.Fields.Add($field)
            }
            foreach ($sprite in 1..63) {
                $module.Resources.Add([Mono.Cecil.EmbeddedResource]::new("EtgmSprites.sprites.fixture$sprite.png", [Mono.Cecil.ManifestResourceAttributes]::Public, [byte[]]@(1)))
            }
        }
        $assembly.Write($memory)
        return ,$memory.ToArray()
    } finally { $memory.Dispose(); $assembly.Dispose() }
}

function Write-Zip([string]$Path, [System.Collections.IDictionary]$Entries) {
    $archive = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $Entries.Keys) {
            $stream = $archive.CreateEntry($name).Open()
            try { $stream.Write($Entries[$name]) } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
}

function Read-Zip([string]$Path) {
    $entries = @{}
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        foreach ($entry in $archive.Entries) {
            $stream = $entry.Open()
            $memory = [IO.MemoryStream]::new()
            try { $stream.CopyTo($memory); $entries[$entry.FullName] = $memory.ToArray() }
            finally { $stream.Dispose(); $memory.Dispose() }
        }
    } finally { $archive.Dispose() }
    return $entries
}

function Run-Case([string]$Name, [hashtable]$Arguments, [string]$Failure = '') {
    $caseOutput = Join-Path $outputRoot $Name
    $common = @('-NoProfile', '-File', $releaseScript, '-PreviousFullZip', $previousZip,
        '-Version', '0.325.0', '-Compat', '325', '-CecilAssembly', $CecilAssembly, '-OutputDirectory', $caseOutput)
    $specific = @()
    foreach ($key in $Arguments.Keys) { $specific += @("-$key", [string]$Arguments[$key]) }
    $console = & (Join-Path $PSHOME 'pwsh.exe') @common @specific 2>&1
    $exitCode = $LASTEXITCODE
    $report = Get-Content -LiteralPath (Join-Path $caseOutput 'result.json') -Raw | ConvertFrom-Json
    if ($Failure) {
        Assert ($exitCode -eq 1 -and -not $report.ok -and $report.failure -like $Failure) "$Name expected '$Failure', got: $console"
    } else {
        Assert ($exitCode -eq 0 -and $report.ok) "$Name failed: $console"
    }
    $results.Add([ordered]@{ name = $Name; passed = $true; expectedFailure = $Failure; observedFailure = $report.failure })
    Write-Host "PASS $Name"
    return $report
}

$oldStamp = $utf8.GetBytes("buildId=2026100101`nabiVersion=5`nsdkHeaderId=offline-fixture`nmoduleBytes=5120`nmoduleSha256=offline-fixture`n")
$newStamp = $utf8.GetBytes("buildId=2026112001`r`nabiVersion=5`r`nsdkHeaderId=offline-fixture`r`nmoduleBytes=5120`r`nmoduleSha256=offline-fixture`r`n")
$oldBridge = New-PeFixture ($bridgeExports + 'OldFixtureExport')
$newBridge = New-PeFixture ($bridgeExports + 'NewFixtureExport')
$priorEntries = @{
    'winhttp.dll' = (New-PeFixture @('WinHttpOpen', 'WinHttpOpenRequest', 'WinHttpConnect', 'WinHttpSendRequest', 'WinHttpReceiveResponse', 'WinHttpCloseHandle'))
    'doorstop_config.ini' = $utf8.GetBytes("enabled=true`ntargetAssembly=BepInEx/core/BepInEx.Preloader.dll`n")
    'THIRD-PARTY-LICENSES.txt' = $utf8.GetBytes('Bepis; Andreas Pardeike; Jb Evain; 0x0ade; CC0')
    'BepInEx/config/personal.cfg' = $utf8.GetBytes('personal fixture excluded')
    'README.txt' = $utf8.GetBytes('old notes excluded')
    $bridgePath = $oldBridge
    "$bridgePath.build.txt" = $oldStamp
    'BepInEx/plugins/etgm_native/other-runtime.dll' = $utf8.GetBytes('inherited fixture dependency')
}
foreach ($core in @('0Harmony', '0Harmony20', 'BepInEx', 'BepInEx.Harmony', 'BepInEx.Preloader',
    'HarmonyXInterop', 'Mono.Cecil', 'Mono.Cecil.Mdb', 'Mono.Cecil.Pdb', 'Mono.Cecil.Rocks', 'MonoMod.RuntimeDetour', 'MonoMod.Utils')) {
    $priorEntries["BepInEx/core/$core.dll"] = New-ManagedFixture $core
}
$previousZip = Join-Path $outputRoot 'previous-full-fixture.zip'
Write-Zip $previousZip $priorEntries
$productDll = Join-Path $outputRoot 'product-fixture.dll'
$nativeDll = Join-Path $outputRoot 'bridge-fixture.dll'
$nativeStamp = Join-Path $outputRoot 'bridge-fixture.dll.build.txt'
[IO.File]::WriteAllBytes($productDll, (New-ManagedFixture 'EtgMultiplayerMod' -Product))
[IO.File]::WriteAllBytes($nativeDll, $newBridge)
[IO.File]::WriteAllBytes($nativeStamp, $newStamp)
$notesRoot = Join-Path $outputRoot 'notes'
$null = New-Item -ItemType Directory -Path $notesRoot
foreach ($name in @('README.txt', 'KNOWN-ISSUES.txt', 'BUILD-INFO.txt', 'CHANGELOG.md')) {
    [IO.File]::WriteAllText((Join-Path $notesRoot $name), "离线夹具，不可安装。`n产品版本：0.325.0`n兼容代：325`n玩法内包wire byte：255`n", $utf8)
}
$build = @{ Mode = 'Build'; ProductDll = $productDll; NotesDirectory = $notesRoot; ReleaseDate = '20261120' }
$upgrade = $build.Clone()
$upgrade.NativeBridgeDll = $nativeDll
$upgrade.NativeBridgeStamp = $nativeStamp
$upgrade.RequireBridgeBuildId = '2026112001'
$built = Run-Case 'build-upgrade' $upgrade
Assert (@($built.packages | Where-Object bridgeBuildId -CEQ '2026112001').Count -eq 2) 'Both packages must report the required bridge ID'
$verify = @{ Mode = 'Verify'; PluginZip = $built.packages[0].path; FullZip = $built.packages[1].path; RequireBridgeBuildId = '2026112001' }
$null = Run-Case 'verify-upgrade' $verify
$fullEntries = Read-Zip $verify.FullZip
$pluginEntries = Read-Zip $verify.PluginZip
Assert ($pluginEntries.ContainsKey('EtgMultiplayerMod.dll') -and $pluginEntries.ContainsKey($pluginBridgePath)) 'Upgrade plugin layout'
Assert (-not $fullEntries.ContainsKey('BepInEx/config/personal.cfg')) 'Personal configuration must not be inherited'
Assert ($fullEntries.ContainsKey('BepInEx/plugins/etgm_native/other-runtime.dll')) 'Other native dependencies must be retained'
Assert ([Text.Encoding]::ASCII.GetString($fullEntries[$bridgePath]).Contains('NewFixtureExport') -and
    -not [Text.Encoding]::ASCII.GetString($fullEntries[$bridgePath]).Contains('OldFixtureExport')) 'Full package must replace the inherited bridge DLL'
Assert ([Text.Encoding]::ASCII.GetString($pluginEntries[$pluginBridgePath]).Contains('NewFixtureExport')) 'Plugin package must contain the new bridge DLL'
$legacy = Run-Case 'build-legacy' $build
$legacyVerify = @{ Mode = 'Verify'; PluginZip = $legacy.packages[0].path; FullZip = $legacy.packages[1].path }
$null = Run-Case 'verify-legacy' $legacyVerify
Assert ($null -eq $legacy.packages[0].bridgeBuildId -and $legacy.packages[1].bridgeBuildId -ceq '2026100101') 'Legacy bridge inheritance'
$legacyVerify.RequireBridgeBuildId = '2026112001'
$null = Run-Case 'require-legacy-upgrade' $legacyVerify '*plugin requires bridge DLL and build stamp together*'
$missing = $build.Clone(); $missing.RequireBridgeBuildId = '2026112001'
$null = Run-Case 'require-build-inputs' $missing '*Build with RequireBridgeBuildId requires*'
foreach ($inputName in @('NativeBridgeDll', 'NativeBridgeStamp')) {
    $half = $upgrade.Clone(); $half.Remove($inputName)
    $null = Run-Case "missing-$inputName" $half '*must be supplied together*'
}
$wrongBuild = $upgrade.Clone(); $wrongBuild.RequireBridgeBuildId = '2026112002'
$null = Run-Case 'build-id-mismatch' $wrongBuild '*bridge build ID mismatch*'
$verifyInputs = $verify.Clone(); $verifyInputs.NativeBridgeDll = $nativeDll; $verifyInputs.NativeBridgeStamp = $nativeStamp
$null = Run-Case 'verify-inputs-rejected' $verifyInputs '*are Build inputs*'
$runtimeStampCases = @(
    @{ name = 'no-module-bytes'; text = "buildId=2026112001`nabiVersion=5`nsdkHeaderId=fixture`nmoduleSha256=offline-fixture`n"; failure = '*requires one moduleBytes field*' },
    @{ name = 'no-module-sha'; text = "buildId=2026112001`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=5120`n"; failure = '*requires one moduleSha256 field*' }
)
foreach ($invalid in @('0', '-1', 'bytes', '9223372036854775808')) {
    $runtimeStampCases += @{ name = "invalid-bytes-$invalid"; text = "buildId=2026112001`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=$invalid`nmoduleSha256=offline-fixture`n"; failure = '*runtime metadata is invalid*' }
}
foreach ($invalid in @('0', '4294967296')) {
    $runtimeStampCases += @{ name = "invalid-build-$invalid"; text = "buildId=$invalid`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=5120`nmoduleSha256=offline-fixture`n"; failure = '*runtime metadata is invalid*' }
}
$runtimeStampCases += @{ name = 'empty-module-sha'; text = "buildId=2026112001`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=5120`nmoduleSha256=   `n"; failure = '*runtime metadata is invalid*' }
foreach ($case in $runtimeStampCases) {
    $invalidStamp = Join-Path $outputRoot ($case.name + '.build.txt')
    [IO.File]::WriteAllText($invalidStamp, $case.text, $utf8)
    $invalidBuild = $upgrade.Clone(); $invalidBuild.NativeBridgeStamp = $invalidStamp
    $null = Run-Case ('build-' + $case.name) $invalidBuild $case.failure
}
foreach ($kind in @('plugin', 'full')) {
    $entries = if ($kind -eq 'plugin') { $pluginEntries } else { $fullEntries }
    $target = if ($kind -eq 'plugin') { $pluginBridgePath } else { $bridgePath }
    $cases = @(
        @{ name = 'missing-dll'; remove = $target; failure = $(if ($kind -eq 'plugin') { '*requires bridge DLL and build stamp together*' } else { '*Missing inherited dependency/license*' }) },
        @{ name = 'missing-stamp'; remove = "$target.build.txt"; failure = $(if ($kind -eq 'plugin') { '*requires bridge DLL and build stamp together*' } else { '*Missing inherited dependency/license*' }) },
        @{ name = 'old-id'; stamp = $oldStamp; failure = '*bridge build ID mismatch*' },
        @{ name = 'abi4'; stamp = $utf8.GetBytes("buildId=2026112001`nabiVersion=4`nsdkHeaderId=fixture`n"); failure = '*wrong ABI*' },
        @{ name = 'no-sdk'; stamp = $utf8.GetBytes("buildId=2026112001`nabiVersion=5`n"); failure = '*requires one sdkHeaderId field*' },
        @{ name = 'duplicate-id'; stamp = $utf8.GetBytes("buildId=2026112001`nbuildId=2026100101`nabiVersion=5`nsdkHeaderId=fixture`n"); failure = '*requires one buildId field*' },
        @{ name = 'missing-local-marker'; dll = (New-PeFixture @($bridgeExports | Where-Object { $_ -cne 'EgmNet_GetLocalPingMarker' })); failure = '*missing callable bridge export: EgmNet_GetLocalPingMarker*' },
        @{ name = 'missing-directory-estimate'; dll = (New-PeFixture @($bridgeExports | Where-Object { $_ -cne 'EgmNet_EstimateDirectoryPing' })); failure = '*missing callable bridge export: EgmNet_EstimateDirectoryPing*' },
        @{ name = 'missing-relay-warmup'; dll = (New-PeFixture @($bridgeExports | Where-Object { $_ -cne 'EgmNet_WarmRelayAccess' })); failure = '*missing callable bridge export: EgmNet_WarmRelayAccess*' },
        @{ name = 'missing-export'; dll = (New-PeFixture @($bridgeExports | Where-Object { $_ -cne 'EgmNet_FlushMessagesOnConnection' })); failure = '*missing callable bridge export: EgmNet_FlushMessagesOnConnection*' }
    )
    foreach ($case in $runtimeStampCases) {
        $cases += @{ name = $case.name; stamp = $utf8.GetBytes($case.text); failure = $case.failure }
    }
    foreach ($case in $cases) {
        $changed = $entries.Clone()
        if ($case.remove) { $changed.Remove($case.remove) }
        if ($case.stamp) { $changed["$target.build.txt"] = $case.stamp }
        if ($case.dll) { $changed[$target] = $case.dll }
        $caseName = "$kind-$($case.name)"
        $zipPath = Join-Path $outputRoot "$caseName.zip"
        Write-Zip $zipPath $changed
        $arguments = $verify.Clone()
        $arguments[$kind + 'Zip'] = $zipPath
        $null = Run-Case $caseName $arguments $case.failure
    }
}
$unexpected = $pluginEntries.Clone()
$unexpected['etgm_native/unexpected.dll'] = $newBridge
$unexpectedZip = Join-Path $outputRoot 'unexpected-plugin.zip'
Write-Zip $unexpectedZip $unexpected
$unexpectedVerify = $verify.Clone(); $unexpectedVerify.PluginZip = $unexpectedZip
$null = Run-Case 'unexpected-plugin-entry' $unexpectedVerify '*plugin unexpected installation entry*'
$optionalVerify = $verify.Clone(); $optionalVerify.Remove('RequireBridgeBuildId')
$optionalVerify.PluginZip = Join-Path $outputRoot 'plugin-abi4.zip'
$null = Run-Case 'optional-bridge-still-checked' $optionalVerify '*wrong ABI*'
[IO.File]::WriteAllText((Join-Path $outputRoot 'summary.json'), (@{
    passed = $true; cases = $results; nativeExecution = $false
    boundary = 'Synthetic metadata/export fixtures only; actual release DLL, ABI execution, installation and Steam unverified; WINDOW not used'
} | ConvertTo-Json -Depth 5), $utf8)
Write-Host "RELEASE_PACKAGE_TESTS PASS cases=$($results.Count) output=$outputRoot"
