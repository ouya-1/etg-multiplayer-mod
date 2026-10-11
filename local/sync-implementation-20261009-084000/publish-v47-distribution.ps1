[CmdletBinding()]
param(
    [string]$BuildDirectory = "distribution-build-v47-20261011-205650-961"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 is required." }
$ledger = $PSScriptRoot
$project = Split-Path -Parent (Split-Path -Parent $ledger)
$game = Split-Path -Parent $project
$dist = Join-Path $project "dist"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$run = Join-Path $ledger "distribution-v47-$stamp"
$stage = Join-Path $run "stage"
$name = "EtG-Multiplayer-v0.9.6-p131-V47-$stamp"
$zip = Join-Path $dist "$name.zip"
$pending = "$zip.partial"
$buildRoot = Join-Path $ledger $BuildDirectory
$expectedDll = "28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4"
$expectedInstalled = "81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5"
$expectedBridge = "948E0D454FF1F2518322492AC722D332904ED18AE92332402208FD19AC81C956"
$target = Join-Path $game "BepInEx/plugins/EtgMultiplayerMod.dll"
$backup = Join-Path $run "previous-EtgMultiplayerMod.dll"
$deploymentCandidate = Join-Path $run "deployment-candidate.dll"
$checks = [Collections.Generic.List[object]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)
$deployed = $false

function Require([bool]$Condition, [string]$Name) {
    $checks.Add([ordered]@{name=$Name; passed=$Condition})
    if (-not $Condition) { throw $Name }
}
function File-Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Descriptor([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    [ordered]@{path=$item.FullName; size=$item.Length; sha256=(File-Hash $item.FullName)}
}
function Write-NewText([string]$Path, [string]$Text) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $bytes = $utf8.GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}
function Write-NewJson([string]$Path, $Value) {
    Write-NewText $Path (($Value | ConvertTo-Json -Depth 25) + "`n")
}
function Verify-Descriptor($Row) {
    Require (Test-Path -LiteralPath $Row.path -PathType Leaf) ("File exists: " + $Row.path)
    Require ((Get-Item -LiteralPath $Row.path).Length -eq $Row.size -and
        (File-Hash $Row.path) -eq $Row.sha256) ("File identity: " + $Row.path)
}
function Same-Set([object[]]$Expected, [object[]]$Actual, [string]$Name) {
    Require ($Expected.Count -eq $Actual.Count) ($Name + " count")
    Require (@($Actual | Sort-Object -Unique).Count -eq $Actual.Count) ($Name + " unique")
    Require (@(Compare-Object @($Expected | Sort-Object) @($Actual | Sort-Object)).Count -eq 0) $Name
}
function Stream-Hash([IO.Stream]$Stream) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    try { [Convert]::ToHexString($algorithm.ComputeHash($Stream)) }
    finally { $algorithm.Dispose() }
}
function Assert-NoGame {
    $processes = @(Get-CimInstance Win32_Process |
        Where-Object { $_.Name -in @("EtG.exe", "EnterTheGungeon.exe") })
    Require ($processes.Count -eq 0) "No running game during deployment transaction"
}
function Formal-Files {
    $queue = [Collections.Generic.Queue[string]]::new()
    $queue.Enqueue($game)
    while ($queue.Count -gt 0) {
        foreach ($item in Get-ChildItem -LiteralPath $queue.Dequeue() -Force) {
            if ($item.FullName -eq $project) { continue }
            Require (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) ("No traversed reparse point: " + $item.FullName)
            if ($item.PSIsContainer) { $queue.Enqueue($item.FullName) }
            else { $item }
        }
    }
}
function Formal-Snapshot {
    @(Formal-Files | Sort-Object FullName | ForEach-Object { Descriptor $_.FullName })
}
function Verify-FrozenFailures {
    foreach ($failure in $frozenFailures) {
        foreach ($row in $failure.files) { Verify-Descriptor $row }
        Same-Set @($failure.files.path) @(Get-ChildItem -LiteralPath $failure.path -Recurse -File -Force | ForEach-Object FullName) ("Frozen failure file set: " + $failure.path)
    }
}
function Public-Path([string]$Path) {
    if ($Path.StartsWith($project + "\", [StringComparison]::OrdinalIgnoreCase)) {
        return [IO.Path]::GetRelativePath($project, $Path).Replace("\", "/")
    }
    Require ($Path.StartsWith($game + "\", [StringComparison]::OrdinalIgnoreCase)) "Public input path is game-relative"
    "game/" + [IO.Path]::GetRelativePath($game, $Path).Replace("\", "/")
}

foreach ($path in @($run, $zip, $pending, "$zip.sha256")) {
    Require (-not (Test-Path -LiteralPath $path)) ("New transaction output: " + $path)
}
Require ([IO.Path]::GetFullPath($buildRoot).StartsWith($ledger + "\", [StringComparison]::OrdinalIgnoreCase)) "Build stays inside sole ledger"
$null = New-Item -ItemType Directory -Path $run
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $run "runner.ps1")
Write-NewJson (Join-Path $run "authorization.json") ([ordered]@{
    time=(Get-Date).ToString("o"); userMessage="m00006"; checkpoint="V47"
    changesAllowed=@($target); packageAllowed=$zip; replacementSha256=$expectedDll
    formalDeploymentAuthorized=$true; existingSaveAndConfigChangesAllowed=$false
    gameLaunchAllowed=$false; futureOrUnrelatedExemption=$false
    oldFailedAuditsAndAcceptedCheckpointImmutable=$true
    distributionDerivative="Same V47 non-resource code; 63 unchanged historical UI resources added."
})
try {
    $apiSource = Join-Path $run "replacement-control-source.txt"
    $apiTarget = Join-Path $run "replacement-control-target.txt"
    foreach ($path in @($apiSource, $apiTarget)) {
        Require ([IO.Path]::GetFullPath($path).StartsWith($run + "\", [StringComparison]::OrdinalIgnoreCase)) "Atomic API control stays inside transaction"
    }
    Write-NewText $apiSource "replacement"
    Write-NewText $apiTarget "original"
    [IO.File]::Replace($apiSource, $apiTarget, [NullString]::Value)
    Require (-not (Test-Path -LiteralPath $apiSource) -and
        [IO.File]::ReadAllText($apiTarget) -ceq "replacement") "Atomic replacement API isolated control"
    Write-NewJson (Join-Path $run "atomic-replacement-control.json") ([ordered]@{
        status="PASS"; method="System.IO.File.Replace"; nullArgument="NullString.Value"
        originalText="original"; replacementText="replacement"; after=(Descriptor $apiTarget)
        sourceConsumed=$true; formalFilesUsed=$false
    })
    Assert-NoGame
    $buildPath = Join-Path $buildRoot "result.json"
    $build = Get-Content -LiteralPath $buildPath -Raw | ConvertFrom-Json
    Require ($build.status -eq "PASS" -and $build.checkpoint -eq "V47" -and
        $build.protocol -eq 131 -and $build.sourceCount -eq 287 -and
        $build.referenceCount -eq 17 -and $build.embeddedResources -eq 63) "Accepted V47 distribution preparation"
    foreach ($row in @($build.artifact, $build.auditArtifact, $build.matrix, $build.checkpointValidation,
        $build.inputManifest, $build.equivalence, $build.resourceCompletion, $build.script)) {
        Verify-Descriptor $row
    }
    Require ($build.artifact.sha256 -eq $expectedDll) "Pinned completed V47 artifact"
    $inputs = Get-Content -LiteralPath $build.inputManifest.path -Raw | ConvertFrom-Json
    foreach ($row in $inputs) { Verify-Descriptor $row }
    $resources = Get-Content -LiteralPath (Join-Path $buildRoot "resource-inputs.json") -Raw | ConvertFrom-Json
    $originalBuild = Get-Content -LiteralPath (Join-Path $ledger "build-checkpoint-world-reload-20261011-1740/result.json") -Raw | ConvertFrom-Json
    $checkpoint = Get-Content -LiteralPath $build.checkpointValidation.path -Raw | ConvertFrom-Json
    Verify-Descriptor $checkpoint.progress
    $evidenceInputs = @(
        Descriptor $buildPath
        Descriptor (Join-Path $buildRoot "resource-inputs.json")
        Descriptor (Join-Path $run "runner.ps1")
    ) + @($build.matrix, $build.auditArtifact, $build.equivalence, $build.checkpointValidation, $checkpoint.progress)
    $auditInputsPath = Join-Path $checkpoint.audit "inputs.json"
    $auditInputs = Get-Content -LiteralPath $auditInputsPath -Raw | ConvertFrom-Json
    $frozenPath = Join-Path $checkpoint.audit "frozen-failures-before.json"
    $frozenFailures = Get-Content -LiteralPath $frozenPath -Raw | ConvertFrom-Json
    $evidenceInputs += @(Descriptor $auditInputsPath; Descriptor $frozenPath)
    Verify-FrozenFailures
    Write-Output "FROZEN_FAILURES_VERIFIED"
    $formalBefore = Formal-Snapshot
    Write-NewJson (Join-Path $run "formal-before.json") $formalBefore
    $formalMap = @{}
    foreach ($row in $formalBefore) { $formalMap[$row.path] = $row }
    foreach ($row in $auditInputs.files | Where-Object {
        $_.path.StartsWith($game + "\", [StringComparison]::OrdinalIgnoreCase) -and
        -not $_.path.StartsWith($project + "\", [StringComparison]::OrdinalIgnoreCase)
    }) {
        Require ($formalMap.ContainsKey($row.path)) ("Accepted formal file exists: " + $row.path)
        Require ($formalMap[$row.path].sha256 -eq $row.sha256 -and $formalMap[$row.path].size -eq $row.size) ("Accepted formal identity: " + $row.path)
    }
    Require ($formalMap[$target].sha256 -eq $expectedInstalled) "Expected predeployment plugin hash"
    $priorDist = @(Get-ChildItem -LiteralPath $dist -Recurse -File -Force | ForEach-Object { Descriptor $_.FullName })
    Write-NewJson (Join-Path $run "prior-dist.json") $priorDist
    Write-Output ("FORMAL_BASELINE_VERIFIED files=" + $formalBefore.Count)

    $coreNames = @("0Harmony.dll", "0Harmony20.dll", "BepInEx.dll", "BepInEx.Harmony.dll",
        "BepInEx.Preloader.dll", "HarmonyXInterop.dll", "Mono.Cecil.dll", "Mono.Cecil.Mdb.dll",
        "Mono.Cecil.Pdb.dll", "Mono.Cecil.Rocks.dll", "MonoMod.RuntimeDetour.dll", "MonoMod.Utils.dll")
    $payload = [ordered]@{}
    foreach ($relative in @("winhttp.dll", "doorstop_config.ini") + @($coreNames | ForEach-Object { "BepInEx/core/$_" })) {
        $payload[$relative] = Join-Path $game $relative
    }
    $payload["BepInEx/plugins/EtgMultiplayerMod.dll"] = $build.artifact.path
    foreach ($relative in @("BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll",
        "BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll.build.txt")) {
        $payload[$relative] = Join-Path $game $relative
    }
    Add-Type -Path (Join-Path $game "BepInEx/core/Mono.Cecil.dll")
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($build.artifact.path)
    try {
        $plugin = $module.GetType("EtgMultiplayer.EtgMultiplayerPlugin")
        Require (($plugin.Fields | Where-Object Name -eq "PluginVersion").Constant -eq "0.9.6") "Packaged plugin version"
        Require (($plugin.Fields | Where-Object Name -eq "ProtocolRevision").Constant -eq 131) "Packaged handshake protocol"
        Require (($module.GetType("EtgMultiplayer.WireProtocol").Fields | Where-Object Name -eq "Revision").Constant -eq 131) "Packaged wire protocol"
        $abi = ($module.GetType("EtgMultiplayer.EgmtConstants").Fields | Where-Object Name -eq "EGMT_ABI_VERSION").Constant
        Require ($abi -eq 4) "Packaged native ABI4"
        $registration = @($plugin.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq "BepInEx.BepInPlugin" })
        Require ($registration.Count -eq 1 -and $registration[0].ConstructorArguments[0].Value -eq "com.local.etg.multiplayer" -and
            $registration[0].ConstructorArguments[2].Value -eq "0.9.6") "Plugin registration identity"
        $exports = @($module.GetType("EtgMultiplayer.EgmNetExports").Fields | Where-Object Name -cmatch "^EgmNet_" | ForEach-Object Name)
        Require ($exports.Count -eq 27) "27 managed bridge exports"
        Same-Set @($resources.name) @($module.Resources.Name) "Complete embedded UI names"
        foreach ($resource in $module.Resources) {
            Require ($resource -is [Mono.Cecil.EmbeddedResource]) "Embedded resource type"
            $row = @($resources | Where-Object name -ceq $resource.Name)
            Require ($row.Count -eq 1) "Unique embedded resource identity"
            $stream = $resource.GetResourceStream()
            try { Require ((Stream-Hash $stream) -eq $row[0].sha256) ("Packaged embedded bytes: " + $resource.Name) }
            finally { $stream.Dispose() }
        }
        $references = @($module.AssemblyReferences | ForEach-Object { [ordered]@{name=$_.Name; identity=$_.FullName} })
        $assemblyIdentity = $module.Assembly.Name.FullName
        $mvid = $module.Mvid.ToString()
    } finally { $module.Dispose() }
    $referenceMap = @{}
    foreach ($row in $originalBuild.references) {
        $module = [Mono.Cecil.ModuleDefinition]::ReadModule($row.path)
        try { $referenceMap[$module.Assembly.Name.Name] = $module.Assembly.Name.FullName }
        finally { $module.Dispose() }
    }
    Require ($references.Count -eq 16) "Product assembly dependency count"
    foreach ($reference in $references) {
        Require ($referenceMap.ContainsKey($reference.name) -and $referenceMap[$reference.name] -ceq $reference.identity) ("Product dependency: " + $reference.name)
    }
    Require ($referenceMap["BepInEx"] -match "Version=5.4.22.0" -and $referenceMap["0Harmony"] -match "Version=2.9.0.0") "Existing runtime versions"
    $runtimeEdges = @(foreach ($file in $coreNames) {
        $module = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $game "BepInEx/core/$file"))
        try {
            foreach ($reference in $module.AssemblyReferences) {
                $dependency = Join-Path $game ("BepInEx/core/" + $reference.Name + ".dll")
                $scope = "packaged-runtime"
                if (-not (Test-Path -LiteralPath $dependency)) {
                    $dependency = Join-Path $game ("EtG_Data/Managed/" + $reference.Name + ".dll")
                    $scope = "game-prerequisite-not-bundled"
                }
                Require (Test-Path -LiteralPath $dependency -PathType Leaf) ("Runtime dependency exists: " + $reference.Name)
                if ($scope -eq "packaged-runtime") { Require (($reference.Name + ".dll") -in $coreNames) "Runtime dependency whitelisted" }
                $resolved = [Mono.Cecil.ModuleDefinition]::ReadModule($dependency)
                try {
                    [ordered]@{from=$file; requested=$reference.FullName; actual=$resolved.Assembly.Name.FullName
                        exact=($reference.FullName -ceq $resolved.Assembly.Name.FullName); scope=$scope}
                } finally { $resolved.Dispose() }
            }
        } finally { $module.Dispose() }
    })
    $bridge = $payload["BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll"]
    Require ((File-Hash $bridge) -eq $expectedBridge) "Pinned existing native bridge"
    $bridgeStamp = @{}
    foreach ($line in [IO.File]::ReadAllLines("$bridge.build.txt")) {
        if ($line -match "^([^#=]+)=(.+)$") {
            Require (-not $bridgeStamp.ContainsKey($Matches[1])) "No duplicate bridge stamp key"
            $bridgeStamp[$Matches[1]] = $Matches[2].Trim()
        }
    }
    Same-Set @("buildId", "abiVersion", "moduleBytes", "moduleSha256", "sdkHeaderId") @($bridgeStamp.Keys) "Native stamp keys"
    Require ($bridgeStamp.moduleSha256 -eq $expectedBridge -and [long]$bridgeStamp.moduleBytes -eq (Get-Item -LiteralPath $bridge).Length) "Native stamp hash and size"
    Require ($bridgeStamp.abiVersion -eq "4" -and $bridgeStamp.buildId -eq "2026092801" -and
        $bridgeStamp.sdkHeaderId -eq "SteamworksSDK165:013/004") "Native stamp ABI/build/SDK"
    $nativeBuilder = Join-Path $project "native/steamnet_bridge/build_bridge.ps1"
    $nativeCpp = Join-Path $project "native/steamnet_bridge/src/etgm_steamnet_bridge.cpp"
    $nativeHeader = Join-Path $project "native/steamnet_bridge/include/etgm_steamnet_bridge.h"
    Require ([IO.File]::ReadAllText($nativeCpp) -match "EGMT_BUILD_ID\s+2026092801u" -and
        [IO.File]::ReadAllText($nativeCpp).Contains($bridgeStamp.sdkHeaderId)) "Native source build/SDK contract"
    Require ([IO.File]::ReadAllText($nativeHeader) -match "#define\s+EGMT_ABI_VERSION\s+4u") "Native header ABI"
    $exportBlock = [Regex]::Match([IO.File]::ReadAllText($nativeBuilder), "(?s)\`$requiredExports\s*=\s*@\((.*?)\)")
    Require ($exportBlock.Success) "Native builder export whitelist exists"
    $builderExports = @([Regex]::Matches($exportBlock.Groups[1].Value, "EgmNet_[A-Za-z0-9_]+") | ForEach-Object Value)
    Same-Set $builderExports $exports "Managed and native export contract"
    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio/Installer/vswhere.exe"
    $vs = @(& $vswhere -latest -products "*" -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)[0]
    Require ([bool]$vs) "Native PE inspector installation"
    $toolset = Get-ChildItem -LiteralPath (Join-Path $vs "VC/Tools/MSVC") -Directory | Sort-Object Name -Descending | Select-Object -First 1
    $dumpbin = Join-Path $toolset.FullName "bin/Hostx64/x64/dumpbin.exe"
    $exportText = (& $dumpbin /nologo /exports $bridge) -join "`n"
    Require ($LASTEXITCODE -eq 0) "Read native PE exports"
    $actualExports = @([Regex]::Matches($exportText, "(?m)^\s+\d+\s+[0-9A-F]+\s+[0-9A-F]{8}\s+(EgmNet_[A-Za-z0-9_]+)\s*$") | ForEach-Object { $_.Groups[1].Value })
    Same-Set $exports $actualExports "Exact native PE exports"
    $bridgeHeaders = (& $dumpbin /nologo /headers $bridge) -join "`n"
    Require ($LASTEXITCODE -eq 0 -and $bridgeHeaders -match "8664 machine \(x64\)") "Native bridge x64"
    $bridgeImports = (& $dumpbin /nologo /dependents $bridge) -join "`n"
    Require ($LASTEXITCODE -eq 0) "Read native dependencies"
    $nativeDependencies = @([Regex]::Matches($bridgeImports, "(?m)^\s+([A-Za-z0-9._-]+\.dll)\s*$") | ForEach-Object { $_.Groups[1].Value })
    Same-Set @("KERNEL32.dll", "VERSION.dll") $nativeDependencies "Native dependencies without external VC runtime"
    $doorstopHeaders = (& $dumpbin /nologo /headers $payload["winhttp.dll"]) -join "`n"
    Require ($LASTEXITCODE -eq 0 -and $doorstopHeaders -match "8664 machine \(x64\)") "Doorstop x64"
    $doorstop = [IO.File]::ReadAllText($payload["doorstop_config.ini"])
    Require ($doorstop -match "(?m)^enabled=true\r?$" -and
        $doorstop -match ("(?m)^" + [Regex]::Escape('targetAssembly=BepInEx\core\BepInEx.Preloader.dll') + "\r?$")) "Doorstop loader target"
    Write-NewJson (Join-Path $run "runtime-dependencies.json") $runtimeEdges
    Write-NewText (Join-Path $run "native-exports.txt") $exportText
    Write-NewText (Join-Path $run "native-headers.txt") $bridgeHeaders
    Write-NewText (Join-Path $run "native-dependencies.txt") $bridgeImports
    Write-NewText (Join-Path $run "doorstop-headers.txt") $doorstopHeaders
    Write-Output "BINARY_RESOURCE_AND_NATIVE_CONTRACTS_VERIFIED"

    $null = New-Item -ItemType Directory -Path $stage
    foreach ($relative in $payload.Keys) {
        $destination = Join-Path $stage $relative
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force
        Copy-Item -LiteralPath $payload[$relative] -Destination $destination
        Require ((File-Hash $destination) -eq (File-Hash $payload[$relative])) ("Staged payload bytes: " + $relative)
    }
    Write-NewText (Join-Path $stage "README.txt") @"
EtG Multiplayer v0.9.6 / protocol 131 / accepted checkpoint V47
Windows x64 Steam Enter the Gungeon. Your own game installation is required.

All players must use this exact package. Older protocol packages are incompatible.
This is a development checkpoint, not full synchronization or gameplay acceptance.
Read KNOWN-ISSUES.txt before playing.

Close the game. Back up the existing plugin, native bridge, BepInEx runtime and
Doorstop outside the plugins folder. Renamed DLL backups inside plugins may load
twice. Back up your own saves separately and consider Steam Cloud behavior.

Extract the BepInEx folder, winhttp.dll and doorstop_config.ini beside EtG.exe.
Merge folders; do not remove the entire BepInEx folder or unrelated mods.
Existing compatible installations normally only need the new multiplayer DLL.
The native bridge and its build stamp are an unchanged verified pair.
Personal BepInEx/config files and saves are not included and must not be replaced.

Start the game manually through Steam. Check protocol 131 on every participant.
If the plugin fails to load, close the game and inspect local BepInEx/LogOutput.log.
Do not publish private logs or saves. Restore your backed-up plugin to roll back.

SHA256SUMS.txt covers every package file except itself. The separate ZIP checksum
covers the complete archive. Source/resource manifests contain only relative
paths and hashes, not source code or game assets.
No installer, game launcher, test bot, personal configuration or save is bundled.
"@
    Write-NewText (Join-Path $stage "KNOWN-ISSUES.txt") @"
V47 is an accepted bounded synchronization checkpoint, not completion of the goal.
All eight synchronization groups remain open; semantic denominator is unknown
and terminal item count remains zero. Client smoothness, complete boss visuals,
transactions, owned presentation and complete audio semantics remain open.

The accepted audit DLL passed the recorded host-world restart across three floors.
The earlier client restart used a different DLL and is not current-DLL proof.
Those native tests used an explicit save waiver; save isolation was not verified.
Packaging/resource completion did not launch the game or add native acceptance.

The distribution adds 63 unchanged historical UI PNG resources to the V47 audit
DLL. Its non-resource code and metadata passed strict canonical binary equality,
including negative controls. Its raw hash differs from the resource-less audit DLL.
Formal deployment and this ZIP use the same resource-complete distribution DLL.

Native projectile owner-transfer presentation retirement has a confirmed open
counterexample in V47. A later proposed fix is deliberately not included here.
Companion, orbital, hover-gun and Phantom Agunim presentation work remains open.
Offline contracts do not establish real remote Steam performance or a full run.

Existing BepInEx weak-name compatibility reference version mismatches are retained
and recorded. Compatibility with other third-party mods has not been accepted.
"@
    $info = @(
        "package=$name", "checkpoint=V47", "version=0.9.6", "protocol=131",
        "classification=ACCEPTED_DEVELOPMENT_CHECKPOINT; fullGoalAcceptance=false",
        "dllSha256=$expectedDll", "auditDllSha256=$($build.auditArtifact.sha256)",
        "assembly=$assemblyIdentity", "moduleVersionId=$mvid",
        "sources=287; originalCompileReferences=17; embeddedResources=63",
        "resourceCompletion=Mono.Cecil; productRecompiled=false; nonResourceEquality=PASS",
        "nativeBridgeSha256=$expectedBridge", "nativeAbi=4; nativeBuildId=2026092801; nativeExports=27",
        "nativeSdk=SteamworksSDK165:013/004; nativeDependencies=KERNEL32.dll,VERSION.dll",
        "runtime=BepInEx 5.4.22.0; existing 12-DLL runtime whitelist",
        "runtimeReferenceVersionMismatches=$(@($runtimeEdges | Where-Object { -not $_.exact }).Count)",
        "thisPackagingRun=offline; gameLaunched=false; savesModified=false; configsModified=false",
        "formalDeployment=separate backed-up single-plugin transaction using this exact DLL",
        "scope=all synchronization work remains ongoing; itemsClosed=0"
    )
    Write-NewText (Join-Path $stage "BUILD-INFO.txt") (($info -join "`n") + "`n")
    Write-NewText (Join-Path $stage "SOURCE-SHA256SUMS.txt") ((@($originalBuild.sources | Sort-Object path |
        ForEach-Object { $_.sha256 + "  " + (Public-Path $_.path) }) -join "`n") + "`n")
    Write-NewText (Join-Path $stage "RESOURCE-SHA256SUMS.txt") ((@($resources | Sort-Object path |
        ForEach-Object { $_.sha256 + "  " + (Public-Path $_.path) }) -join "`n") + "`n")
    $documents = @("README.txt", "KNOWN-ISSUES.txt", "BUILD-INFO.txt",
        "SOURCE-SHA256SUMS.txt", "RESOURCE-SHA256SUMS.txt", "SHA256SUMS.txt")
    $expectedFiles = @($payload.Keys) + $documents
    $stageRows = @(Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName | ForEach-Object {
        [ordered]@{path=[IO.Path]::GetRelativePath($stage, $_.FullName).Replace("\", "/");
            size=$_.Length; sha256=(File-Hash $_.FullName)}
    })
    Same-Set @($expectedFiles | Where-Object { $_ -ne "SHA256SUMS.txt" }) @($stageRows.path) "Package payload whitelist"
    Write-NewText (Join-Path $stage "SHA256SUMS.txt") ((@($stageRows | ForEach-Object { $_.sha256 + "  " + $_.path }) -join "`n") + "`n")
    $manifest = Descriptor (Join-Path $stage "SHA256SUMS.txt")
    $stageRows += [ordered]@{path="SHA256SUMS.txt"; size=$manifest.size; sha256=$manifest.sha256}
    $stageMap = @{}
    foreach ($row in $stageRows) { $stageMap[$row.path] = $row }
    foreach ($document in $documents) {
        $text = [IO.File]::ReadAllText((Join-Path $stage $document))
        Require ($text -notmatch "(?i)[A-Z]:[\\/]|/Users/|/home/|(?:api[_-]?key|access[_-]?token|password)\s*[:=]") ("Public document privacy: " + $document)
    }
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $pending, [IO.Compression.CompressionLevel]::Optimal, $false)
    $archive = [IO.Compression.ZipFile]::OpenRead($pending)
    try {
        $entries = @($archive.Entries)
        Same-Set $expectedFiles @($entries.FullName) "ZIP exact whitelist"
        foreach ($entry in $entries) {
            Require ($entry.FullName -notmatch "(^/|\\|:|(^|/)\.\.?(/|$))") "Safe ZIP entry path"
            $row = $stageMap[$entry.FullName]
            Require ($entry.Length -eq $row.size) ("ZIP length: " + $entry.FullName)
            $stream = $entry.Open()
            try { Require ((Stream-Hash $stream) -eq $row.sha256) ("ZIP readback hash: " + $entry.FullName) }
            finally { $stream.Dispose() }
        }
        $reader = [IO.StreamReader]::new($archive.GetEntry("SHA256SUMS.txt").Open(), $utf8)
        try { $lines = @($reader.ReadToEnd() -split "\r?\n" | Where-Object Length -gt 0) }
        finally { $reader.Dispose() }
        $manifestNames = @(foreach ($line in $lines) {
            Require ($line -cmatch "^([A-F0-9]{64})  (.+)$") "Valid archive manifest entry"
            $digest = $Matches[1]; $relative = $Matches[2]
            Require ($stageMap.ContainsKey($relative) -and $relative -ne "SHA256SUMS.txt" -and
                $digest -eq $stageMap[$relative].sha256) "Archive manifest binds exact bytes"
            $relative
        })
        Same-Set @($expectedFiles | Where-Object { $_ -ne "SHA256SUMS.txt" }) $manifestNames "ZIP manifest exact coverage"
    } finally { $archive.Dispose() }
    Write-NewJson (Join-Path $run "zip-entries.json") $stageRows
    Write-NewJson (Join-Path $run "evidence-inputs.json") $evidenceInputs
    foreach ($row in $inputs) { Verify-Descriptor $row }
    foreach ($row in $evidenceInputs) { Verify-Descriptor $row }
    foreach ($row in $priorDist) { Verify-Descriptor $row }
    $formalPreDeploy = Formal-Snapshot
    Same-Set @($formalBefore | ForEach-Object { $_.path + "|" + $_.sha256 + "|" + $_.size }) `
        @($formalPreDeploy | ForEach-Object { $_.path + "|" + $_.sha256 + "|" + $_.size }) "No formal change during packaging"
    Write-Output "ZIP_WHITELIST_AND_READBACK_VERIFIED"

    Assert-NoGame
    Require ([IO.Path]::GetFullPath($target) -eq (Join-Path $game "BepInEx\plugins\EtgMultiplayerMod.dll")) "Exact authorized deployment target"
    foreach ($path in @($backup, $deploymentCandidate)) {
        Require (-not (Test-Path -LiteralPath $path)) "Unused transaction backup/staging path"
        Require ([IO.Path]::GetFullPath($path).StartsWith($run + "\", [StringComparison]::OrdinalIgnoreCase)) "Deployment scratch stays inside transaction"
    }
    Copy-Item -LiteralPath $target -Destination $backup
    Copy-Item -LiteralPath $build.artifact.path -Destination $deploymentCandidate
    Require ((File-Hash $backup) -eq $expectedInstalled) "Verified rollback backup outside plugins"
    Require ((File-Hash $deploymentCandidate) -eq $expectedDll) "Verified deployment staging copy"
    Write-NewJson (Join-Path $run "deployment-intent.json") ([ordered]@{
        time=(Get-Date).ToString("o"); userMessage="m00006"; checkpoint="V47"
        before=$formalMap[$target]; after=$build.artifact; backup=(Descriptor $backup)
        packagePending=(Descriptor $pending); changesAllowed=@($target)
        atomicMethod="System.IO.File.Replace"; gameLaunched=$false
    })
    Assert-NoGame
    Require ((File-Hash $target) -eq $expectedInstalled) "Target unchanged immediately before replacement"
    [IO.File]::Replace($deploymentCandidate, $target, [NullString]::Value)
    $deployed = $true
    Require ((File-Hash $target) -eq $expectedDll) "Installed V47 matches distribution artifact"
    Require ((File-Hash $backup) -eq $expectedInstalled) "Rollback backup preserved after replacement"
    $formalAfter = Formal-Snapshot
    Same-Set @($formalBefore.path) @($formalAfter.path) "No formal files added or removed"
    $changed = @(foreach ($row in $formalAfter) {
        $before = $formalMap[$row.path]
        if ($row.sha256 -ne $before.sha256 -or $row.size -ne $before.size) {
            [ordered]@{path=$row.path; before=$before; after=$row}
        }
    })
    Require ($changed.Count -eq 1 -and $changed[0].path -eq $target -and
        $changed[0].after.sha256 -eq $expectedDll) "Only the authorized formal plugin changed"
    foreach ($row in $inputs | Where-Object { $_.path -ne $target }) { Verify-Descriptor $row }
    foreach ($row in $evidenceInputs) { Verify-Descriptor $row }
    foreach ($row in $priorDist) { Verify-Descriptor $row }
    Verify-FrozenFailures
    Write-NewJson (Join-Path $run "formal-after.json") $formalAfter
    Write-NewJson (Join-Path $run "authorized-formal-change.json") $changed
    $zipHash = File-Hash $pending
    foreach ($path in @($pending, $zip)) {
        Require ([IO.Path]::GetFullPath($path).StartsWith($dist + "\", [StringComparison]::OrdinalIgnoreCase)) "Archive publication stays inside dist"
    }
    [IO.File]::Move($pending, $zip, $false)
    Write-NewText "$zip.sha256" "$zipHash  $([IO.Path]::GetFileName($zip))`r`n"
    $receipt = [ordered]@{
        status="PASS_DEPLOYED_AND_PACKAGED"; time=(Get-Date).ToString("o")
        checkpoint="V47"; version="0.9.6"; protocol=131; matrix=$build.matrix
        package=(Descriptor $zip); checksum=(Descriptor "$zip.sha256"); packageEntries=$stageRows.Count
        installed=(Descriptor $target); distributionArtifact=$build.artifact; auditArtifact=$build.auditArtifact
        backup=(Descriptor $backup); distributionBuild=(Descriptor $buildPath)
        equivalence=$build.equivalence; resources=63; nativeBridgeSha256=$expectedBridge
        formalFiles=$formalAfter.Count; formalChanges=$changed; otherFormalFilesUnchanged=$true
        oldFailedAuditsUnchanged=$true; acceptedCheckpointUnchanged=$true; priorDistUnchanged=$true
        sourceChanges=0; deployed=$deployed; nativeExecuted=$false; gameLaunched=$false
        userConfigurationsModified=$false; saveWrites=0; logsDeleted=0; nativeBridgeChanged=$false
        fullGoalAcceptance=$false; itemsClosed=0; semanticDenominator=$null
        script=(Descriptor (Join-Path $run "runner.ps1")); checks=$checks
    }
    Write-NewJson (Join-Path $run "result.json") $receipt
    Write-Output ("V47_DEPLOYED_AND_PACKAGED " + $run)
    Write-Output ("DIST " + $zip)
    Write-Output ("DLL_SHA256 " + $expectedDll)
    Write-Output ("ZIP_SHA256 " + $zipHash)
} catch {
    Write-NewJson (Join-Path $run "failure.json") ([ordered]@{
        status="FAIL"; time=(Get-Date).ToString("o"); error=$_.ToString(); deployed=$deployed
        installed=(Descriptor $target); backupPath=$backup; checks=$checks
        gameLaunched=$false; failuresAndPartialOutputsRetained=$true
    })
    throw
}
