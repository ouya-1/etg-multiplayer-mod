#requires -Version 7.0
<#
.SYNOPSIS
Exercise release Build/Verify and install layout in private fixture directories.
.DESCRIPTION
With no bridge inputs, both PE/stamp pairs are synthetic. Optionally supply a
CurrentBridgeDll and PreviousBridgeDll with their adjacent .build.txt files to
exercise the same cases with real build outputs. No DLL from a ZIP is executed.
Managed/core fixtures are not installable products. Use a fresh OutputDirectory.
#>
param(
    [Parameter(Mandatory)][string]$CecilAssembly,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$CurrentBridgeDll,
    [string]$PreviousBridgeDll
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Path $outputRoot
$CecilAssembly = (Resolve-Path -LiteralPath $CecilAssembly).Path
Add-Type -Path $CecilAssembly
$releaseScript = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'tools/release_packages.ps1'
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

function New-PeFixture([string[]]$Exports, [uint32]$BuildId = 0) {
    $data = [byte[]]::new(0x1400)
    $memory = [IO.MemoryStream]::new($data, $true)
    $writer = [IO.BinaryWriter]::new($memory)
    try {
        $writer.Write([uint16]0x5a4d)
        $memory.Position = 0x3c; $writer.Write([uint32]0x80)
        $memory.Position = 0x80; $writer.Write([uint32]0x4550)
        $writer.Write([uint16]0x8664); $writer.Write([uint16]2)
        $memory.Position = 0x94; $writer.Write([uint16]0xf0); $writer.Write([uint16]0x2022)
        $memory.Position = 0x98; $writer.Write([uint16]0x20b)
        $memory.Position = 0xc4; $writer.Write([uint16]($BuildId -shr 16)); $writer.Write([uint16]($BuildId -band 65535))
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

function New-ManagedFixture([string]$Name, [switch]$Product, [Nullable[uint32]]$RequiredBuild) {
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
            $bridge = [Mono.Cecil.TypeDefinition]::new('EtgMultiplayer', 'SteamGameBridge', [Mono.Cecil.TypeAttributes]::NotPublic, $module.TypeSystem.Object)
            $module.Types.Add($bridge)
            if ($null -ne $RequiredBuild) {
                $field = [Mono.Cecil.FieldDefinition]::new('RequiredBuild', [Mono.Cecil.FieldAttributes]'Assembly,Static,Literal,HasDefault', $module.TypeSystem.UInt32)
                $field.Constant = $RequiredBuild
                $bridge.Fields.Add($field)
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

# Name the expected candidate independently of the packager's source lookup.
$currentId = '2026120301'
$oldId = '2026112704'
$oldStamp = $utf8.GetBytes("buildId=$oldId`nabiVersion=5`nsdkHeaderId=offline-fixture`nmoduleBytes=5120`nmoduleSha256=offline-fixture`n")
$fixtureStamp = $utf8.GetBytes("buildId=$currentId`r`nabiVersion=5`r`nsdkHeaderId=offline-fixture`r`nmoduleBytes=5120`r`nmoduleSha256=offline-fixture`r`n")
$newStamp = $fixtureStamp
$oldBridge = New-PeFixture $bridgeExports ([uint32]$oldId)
$newBridge = New-PeFixture $bridgeExports ([uint32]$currentId)
Assert ([bool]$CurrentBridgeDll -eq [bool]$PreviousBridgeDll) 'Supply both real bridge DLLs or neither'
if ($CurrentBridgeDll) {
    $newBridge = [IO.File]::ReadAllBytes($CurrentBridgeDll)
    $newStamp = [IO.File]::ReadAllBytes("$CurrentBridgeDll.build.txt")
    $oldBridge = [IO.File]::ReadAllBytes($PreviousBridgeDll)
    $oldStamp = [IO.File]::ReadAllBytes("$PreviousBridgeDll.build.txt")
    $oldId = [regex]::Match($utf8.GetString($oldStamp), '(?m)^buildId=(\d+)\r?$').Groups[1].Value
    Assert ($oldId -and $oldId -ne $currentId) 'Negative control must name an older bridge'
}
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
[IO.File]::WriteAllBytes($productDll, (New-ManagedFixture 'EtgMultiplayerMod' -Product -RequiredBuild $currentId))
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
$built = Run-Case 'build-upgrade' $upgrade
Assert (@($built.packages | Where-Object bridgeBuildId -CEQ $currentId).Count -eq 2) 'Both packages must report the current bridge ID'
$verify = @{ Mode = 'Verify'; PluginZip = $built.packages[0].path; FullZip = $built.packages[1].path }
$null = Run-Case 'verify-upgrade' $verify
$fullEntries = Read-Zip $verify.FullZip
$pluginEntries = Read-Zip $verify.PluginZip
Assert (-not $fullEntries.ContainsKey('BepInEx/config/personal.cfg')) 'Personal configuration must not be inherited'
Assert ($fullEntries.ContainsKey('BepInEx/plugins/etgm_native/other-runtime.dll')) 'Other native dependencies must be retained'
# Actual extraction, but only of fixture packages into private empty directories.
foreach ($install in @('fresh', 'overlay')) {
    $root = Join-Path $outputRoot $install
    if ($install -eq 'fresh') {
        [IO.Compression.ZipFile]::ExtractToDirectory($verify.FullZip, $root)
    } else {
        [IO.Compression.ZipFile]::ExtractToDirectory($previousZip, $root)
        [IO.Compression.ZipFile]::ExtractToDirectory($verify.PluginZip, (Join-Path $root 'BepInEx/plugins'), $true)
    }
    $installed = Join-Path $root $bridgePath
    $file = [IO.File]::OpenRead($installed)
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($file)
    try {
        $header = $pe.PEHeaders.PEHeader
        Assert (([uint32]$header.MajorImageVersion -shl 16 -bor $header.MinorImageVersion) -eq [uint32]$currentId) "$install must contain the current bridge DLL"
    } finally { $pe.Dispose(); $file.Dispose() }
    Assert ("buildId=$currentId" -cin [IO.File]::ReadAllLines("$installed.build.txt")) "$install must contain the current stamp"
    Assert ([IO.File]::Exists((Join-Path $root 'BepInEx/plugins/EtgMultiplayerMod.dll'))) "$install plugin DLL missing"
    Write-Host "PASS $install layout"
}
# Same plugin version, wire, compat and complete current bridge in all six cases.
foreach ($candidate in @('missing-required-build', 'stale-required-build')) {
    $id = if ($candidate -eq 'stale-required-build') { [uint32]$oldId }
    $dll = New-ManagedFixture 'EtgMultiplayerMod' -Product -RequiredBuild $id
    $badProduct = Join-Path $outputRoot "$candidate.dll"
    [IO.File]::WriteAllBytes($badProduct, $dll)
    $badBuild = $upgrade.Clone(); $badBuild.ProductDll = $badProduct
    $null = Run-Case "build-$candidate" $badBuild '*plugin SteamGameBridge.RequiredBuild*'
    foreach ($kind in @('plugin', 'full')) {
        $entries = if ($kind -eq 'plugin') { $pluginEntries.Clone() } else { $fullEntries.Clone() }
        $target = if ($kind -eq 'plugin') { 'EtgMultiplayerMod.dll' } else { 'BepInEx/plugins/EtgMultiplayerMod.dll' }
        $entries[$target] = $dll
        $zip = Join-Path $outputRoot "$kind-$candidate.zip"
        Write-Zip $zip $entries
        $badVerify = $verify.Clone(); $badVerify[$kind + 'Zip'] = $zip
        $null = Run-Case "$kind-$candidate" $badVerify "$kind plugin SteamGameBridge.RequiredBuild*"
    }
}
$null = Run-Case 'require-build-inputs' $build '*Build requires NativeBridgeDll and NativeBridgeStamp*'
foreach ($inputName in @('NativeBridgeDll', 'NativeBridgeStamp')) {
    $half = $upgrade.Clone(); $half.Remove($inputName)
    $null = Run-Case "missing-$inputName" $half '*Build requires NativeBridgeDll and NativeBridgeStamp*'
}
$oldDllPath = Join-Path $outputRoot 'old-bridge.dll'
[IO.File]::WriteAllBytes($oldDllPath, $oldBridge)
[IO.File]::WriteAllBytes("$oldDllPath.build.txt", $oldStamp)
$oldBuild = $upgrade.Clone(); $oldBuild.NativeBridgeDll = $oldDllPath; $oldBuild.NativeBridgeStamp = "$oldDllPath.build.txt"
$null = Run-Case 'build-old-pair' $oldBuild '*bridge build ID mismatch*'
$mixed = $upgrade.Clone(); $mixed.NativeBridgeDll = $oldDllPath
$mixedFailure = if ($newBridge.Length -eq $oldBridge.Length) { '*PE ImageVersion*differs from stamp*' } else { '*DLL size differs*' }
$null = Run-Case 'build-old-dll-current-stamp' $mixed $mixedFailure
foreach ($argsForMode in @($oldBuild, $verify)) {
    $override = $argsForMode.Clone(); $override.RequireBridgeBuildId = $oldId
    $null = Run-Case ("override-" + $override.Mode) $override '*cannot override the native source build ID*'
}
$matching = $verify.Clone(); $matching.RequireBridgeBuildId = $currentId
$null = Run-Case 'matching-id-option' $matching
$verifyInputs = $verify.Clone(); $verifyInputs.NativeBridgeDll = $nativeDll; $verifyInputs.NativeBridgeStamp = $nativeStamp
$null = Run-Case 'verify-inputs-rejected' $verifyInputs '*are Build inputs*'
$runtimeStampCases = @(
    @{ name = 'no-module-bytes'; text = "buildId=$currentId`nabiVersion=5`nsdkHeaderId=fixture`nmoduleSha256=offline-fixture`n"; failure = '*requires one moduleBytes field*' },
    @{ name = 'no-module-sha'; text = "buildId=$currentId`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=5120`n"; failure = '*requires one moduleSha256 field*' }
)
foreach ($invalid in @('0', '-1', 'bytes', '9223372036854775808')) {
    $runtimeStampCases += @{ name = "invalid-bytes-$invalid"; text = "buildId=$currentId`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=$invalid`nmoduleSha256=offline-fixture`n"; failure = '*runtime metadata is invalid*' }
}
foreach ($invalid in @('0', '4294967296')) {
    $runtimeStampCases += @{ name = "invalid-build-$invalid"; text = "buildId=$invalid`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=5120`nmoduleSha256=offline-fixture`n"; failure = '*runtime metadata is invalid*' }
}
$runtimeStampCases += @{ name = 'empty-module-sha'; text = "buildId=$currentId`nabiVersion=5`nsdkHeaderId=fixture`nmoduleBytes=5120`nmoduleSha256=   `n"; failure = '*runtime metadata is invalid*' }
foreach ($case in $runtimeStampCases) {
    $invalidStamp = Join-Path $outputRoot ($case.name + '.build.txt')
    [IO.File]::WriteAllText($invalidStamp, $case.text, $utf8)
    $invalidBuild = $upgrade.Clone(); $invalidBuild.NativeBridgeStamp = $invalidStamp
    $null = Run-Case ('build-' + $case.name) $invalidBuild $case.failure
}
foreach ($kind in @('plugin', 'full')) {
    $entries = if ($kind -eq 'plugin') { $pluginEntries } else { $fullEntries }
    $target = if ($kind -eq 'plugin') { $pluginBridgePath } else { $bridgePath }
    $x86 = $newBridge.Clone()
    [BitConverter]::GetBytes([uint16]0x14c).CopyTo($x86, [BitConverter]::ToInt32($x86, 60) + 4)
    $cases = @(
        @{ name = 'missing-dll'; remove = @($target); failure = '*requires bridge DLL and build stamp together*' },
        @{ name = 'missing-stamp'; remove = @("$target.build.txt"); failure = '*requires bridge DLL and build stamp together*' },
        @{ name = 'missing-pair'; remove = @($target, "$target.build.txt"); failure = '*requires bridge DLL and build stamp together*' },
        @{ name = 'old-pair'; stamp = $oldStamp; dll = $oldBridge; failure = '*bridge build ID mismatch*' },
        @{ name = 'old-dll-current-stamp'; dll = $oldBridge; failure = $mixedFailure },
        @{ name = 'x86'; dll = $x86; failure = '*Expected Windows x64 PE*' },
        @{ name = 'abi4'; stamp = $utf8.GetBytes($utf8.GetString($newStamp).Replace('abiVersion=5', 'abiVersion=4')); failure = '*wrong ABI*' },
        @{ name = 'no-sdk'; stamp = $utf8.GetBytes("buildId=$currentId`nabiVersion=5`n"); failure = '*requires one sdkHeaderId field*' },
        @{ name = 'duplicate-id'; stamp = $utf8.GetBytes("buildId=$currentId`nbuildId=$oldId`nabiVersion=5`nsdkHeaderId=fixture`n"); failure = '*requires one buildId field*' }
    )
    foreach ($export in @('EgmNet_GetLocalPingMarker', 'EgmNet_EstimateDirectoryPing', 'EgmNet_WarmRelayAccess', 'EgmNet_FlushMessagesOnConnection')) {
        $cases += @{ name = "missing-$export"; dll = (New-PeFixture @($bridgeExports | Where-Object { $_ -cne $export }) ([uint32]$currentId));
            stamp = $fixtureStamp; failure = "*missing callable bridge export: $export*" }
    }
    foreach ($case in $runtimeStampCases) {
        $cases += @{ name = $case.name; stamp = $utf8.GetBytes($case.text); failure = $case.failure }
    }
    foreach ($case in $cases) {
        $changed = $entries.Clone()
        foreach ($key in $case['remove']) { $changed.Remove($key) }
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
[IO.File]::WriteAllText((Join-Path $outputRoot 'summary.json'), (@{
    passed = $true; cases = $results; nativeExecution = $false; realBridgeInputs = [bool]$CurrentBridgeDll
    currentId = $currentId; previousId = $oldId; layouts = @('fresh', 'overlay')
    boundary = 'Private fixture extraction and static package inspection only; no product deployment, native execution or Steam; WINDOW not used'
} | ConvertTo-Json -Depth 5), $utf8)
Write-Host "RELEASE_PACKAGE_TESTS PASS cases=$($results.Count) output=$outputRoot"
