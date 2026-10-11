[CmdletBinding()]
param(
    [switch]$CleanPackageStage,
    [string]$PriorStageRestoreMap = ""
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 is required." }
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$project = Split-Path -Parent (Split-Path -Parent $ledger)
$game = Split-Path -Parent $project
$transaction = Join-Path $ledger "distribution-v47-20261011-210731-268"
$buildDirectory = Join-Path $ledger "distribution-build-v47-20261011-205650-961"
$run = Join-Path $ledger ("v47-closeout-" + (Get-Date -Format "yyyyMMdd-HHmmss-fff"))
$target = Join-Path $game "BepInEx\plugins\EtgMultiplayerMod.dll"
$expectedDll = "28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4"
$expectedAudit = "E56190E175BC519061DBAAE92A676588A78CFA72910E562F26785E15AD42E457"
$expectedZip = "81D7F345754C1ADC5265B95E2FDFB4F950578641B1FA9926EEAA0E9D0FA5D683"
$expectedCode = "383552B10139BAD7C328C1DD9E8298EB4224C3E8393852F13B5D788657A13ADC"
$utf8 = [Text.UTF8Encoding]::new($false)
$script:assertions = 0
$phase = "initialization"
$inputs = [Collections.Generic.List[object]]::new()

function Require([bool]$Condition, [string]$Name) {
    $script:assertions++
    if (-not $Condition) { throw $Name }
}
function File-Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Descriptor([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    [ordered]@{path=$item.FullName; size=$item.Length; sha256=(File-Hash $item.FullName)}
}
function Read-Json([string]$Path) {
    $inputs.Add((Descriptor $Path))
    Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}
function Write-NewJson([string]$Path, $Value) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $bytes = $utf8.GetBytes(($Value | ConvertTo-Json -Depth 25) + "`n")
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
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
function Read-Module([string]$Path) {
    $parameters = [Mono.Cecil.ReaderParameters]::new()
    $parameters.AssemblyResolver = $resolver
    [Mono.Cecil.ModuleDefinition]::ReadModule($Path, $parameters)
}
function Code-Identity($Module) {
    $Module.Resources.Clear()
    $Module.Mvid = [guid]::Empty
    $writer = [Mono.Cecil.WriterParameters]::new()
    $writer.Timestamp = [uint32]0
    $stream = [IO.MemoryStream]::new()
    try {
        $Module.Write($stream, $writer)
        $stream.Position = 0
        [ordered]@{sha256=(Stream-Hash $stream); size=$stream.Length}
    } finally { $stream.Dispose() }
}
function Formal-Files {
    $queue = [Collections.Generic.Queue[string]]::new()
    $queue.Enqueue($game)
    while ($queue.Count -gt 0) {
        foreach ($item in Get-ChildItem -LiteralPath $queue.Dequeue() -Force) {
            if ($item.FullName -eq $project) { continue }
            Require (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) ("No formal reparse point: " + $item.FullName)
            if ($item.PSIsContainer) { $queue.Enqueue($item.FullName) }
            else { $item }
        }
    }
}
function Assert-NoGame {
    $games = @(Get-CimInstance Win32_Process |
        Where-Object { $_.Name -in @("EtG.exe", "EnterTheGungeon.exe") })
    Require ($games.Count -eq 0) "No game process during offline V47 closeout"
}

Require (-not (Test-Path -LiteralPath $run)) "Fresh closeout directory"
$null = New-Item -ItemType Directory -Path $run
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $run "runner.ps1")
try {
    Assert-NoGame
    $phase = "accepted checkpoint and deployment"
    $receipt = Read-Json (Join-Path $transaction "result.json")
    Require ($receipt.status -eq "PASS_DEPLOYED_AND_PACKAGED" -and
        $receipt.checkpoint -eq "V47" -and $receipt.protocol -eq 131 -and
        $receipt.deployed -and $receipt.sourceChanges -eq 0) "Completed V47 deployment receipt"
    Require ($receipt.checks.Count -eq 90850 -and
        @($receipt.checks | Where-Object { -not $_.passed }).Count -eq 0) "All deployment checks passed"
    Require ($receipt.installed.path -eq $target -and $receipt.installed.sha256 -eq $expectedDll -and
        $receipt.distributionArtifact.sha256 -eq $expectedDll -and
        $receipt.auditArtifact.sha256 -eq $expectedAudit -and $receipt.package.sha256 -eq $expectedZip) "Pinned V47 identities"
    Require (-not $receipt.gameLaunched -and -not $receipt.nativeExecuted -and
        -not $receipt.userConfigurationsModified -and $receipt.saveWrites -eq 0 -and
        $receipt.logsDeleted -eq 0 -and -not $receipt.nativeBridgeChanged -and
        -not $receipt.fullGoalAcceptance -and $receipt.itemsClosed -eq 0 -and
        $null -eq $receipt.semanticDenominator) "No extra authority or whole-goal acceptance"
    foreach ($row in @($receipt.matrix, $receipt.package, $receipt.checksum, $receipt.installed,
        $receipt.distributionArtifact, $receipt.auditArtifact, $receipt.backup,
        $receipt.distributionBuild, $receipt.equivalence, $receipt.script)) {
        Verify-Descriptor $row
    }
    $build = Read-Json $receipt.distributionBuild.path
    Require ($build.status -eq "PASS" -and $build.sourceCount -eq 287 -and
        $build.referenceCount -eq 17 -and $build.embeddedResources -eq 63 -and
        -not $build.productRecompiled) "Resource-only preparation"
    foreach ($row in @($build.inputManifest, $build.checkpointValidation, $build.historicalResourceManifest,
        $build.resourceCompletion, $build.script)) { Verify-Descriptor $row }
    $checkpoint = Read-Json $build.checkpointValidation.path
    Require ($checkpoint.status -eq "PASS" -and $checkpoint.checks.Count -eq 89717 -and
        @($checkpoint.checks | Where-Object { -not $_.passed }).Count -eq 0) "Accepted checkpoint postvalidation"
    foreach ($row in @($checkpoint.matrix, $checkpoint.progress, $checkpoint.integration)) { Verify-Descriptor $row }
    $matrix = Read-Json $checkpoint.matrix.path
    Require ($matrix.checkpoint.protocol -eq 131 -and $matrix.checkpoint.status -eq "in-progress" -and
        $matrix.checkpoint.currentSources.Count -eq 287 -and $matrix.groups.Count -eq 8 -and
        $matrix.completion.terminal -eq 0 -and -not $matrix.completion.denominatorFinal) "V47 is a bounded checkpoint"
    Require (-not (Test-Path -LiteralPath (Join-Path $ledger "matrix-v46.json"))) "No invented accepted V46"
    Same-Set @($matrix.checkpoint.currentSources.path) @(Get-ChildItem -LiteralPath (Join-Path $project "src") -Recurse -File -Filter "*.cs" |
        ForEach-Object FullName) "Exact unchanged V47 source set"
    foreach ($row in $matrix.checkpoint.currentSources) { Verify-Descriptor $row }
    foreach ($row in (Read-Json (Join-Path $transaction "evidence-inputs.json"))) { Verify-Descriptor $row }
    foreach ($row in (Read-Json $build.inputManifest.path)) {
        if ($row.path -eq $target) {
            Require ($row.sha256 -eq $receipt.backup.sha256 -and $row.size -eq $receipt.backup.size) "Only historical plugin input maps to verified rollback bytes"
        } else { Verify-Descriptor $row }
    }
    Write-Output "CHECKPOINT_AND_DEPLOYMENT_IDENTITIES_VERIFIED"

    $phase = "formal files and frozen failure evidence"
    $before = @(Read-Json (Join-Path $transaction "formal-before.json"))
    $after = @(Read-Json (Join-Path $transaction "formal-after.json"))
    Same-Set @($before.path) @($after.path) "No formal additions or removals during deployment"
    $beforeMap = @{}
    foreach ($row in $before) { $beforeMap[$row.path] = $row }
    $changed = @($after | Where-Object {
        $_.sha256 -ne $beforeMap[$_.path].sha256 -or $_.size -ne $beforeMap[$_.path].size
    })
    Require ($before.Count -eq 16412 -and $changed.Count -eq 1 -and
        $changed[0].path -eq $target -and $changed[0].sha256 -eq $expectedDll -and
        $beforeMap[$target].sha256 -eq $receipt.backup.sha256) "Exactly the authorized plugin changed"
    Same-Set @($after.path) @(Formal-Files | ForEach-Object FullName) "Current full formal file set"
    foreach ($row in $after) { Verify-Descriptor $row }
    $frozen = @(Read-Json (Join-Path $checkpoint.audit "frozen-failures-before.json"))
    Require ($frozen.Count -eq 2 -and @($frozen | ForEach-Object files).Count -eq 151) "Both frozen failed audits retained"
    foreach ($failure in $frozen) {
        Same-Set @($failure.files.path) @(Get-ChildItem -LiteralPath $failure.path -Recurse -File -Force |
            ForEach-Object FullName) ("Frozen failed audit set: " + $failure.path)
        foreach ($row in $failure.files) { Verify-Descriptor $row }
    }
    $priorDist = @(Read-Json (Join-Path $transaction "prior-dist.json"))
    foreach ($row in $priorDist) { Verify-Descriptor $row }
    Write-Output "FORMAL_16412_AND_FROZEN_FAILURE_151_FILES_VERIFIED"

    $phase = "archive and resource equivalence readback"
    $core = @("0Harmony.dll", "0Harmony20.dll", "BepInEx.dll", "BepInEx.Harmony.dll",
        "BepInEx.Preloader.dll", "HarmonyXInterop.dll", "Mono.Cecil.dll", "Mono.Cecil.Mdb.dll",
        "Mono.Cecil.Pdb.dll", "Mono.Cecil.Rocks.dll", "MonoMod.RuntimeDetour.dll", "MonoMod.Utils.dll")
    $expectedEntries = @("winhttp.dll", "doorstop_config.ini",
        "BepInEx/plugins/EtgMultiplayerMod.dll",
        "BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll",
        "BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll.build.txt",
        "README.txt", "KNOWN-ISSUES.txt", "BUILD-INFO.txt", "SOURCE-SHA256SUMS.txt",
        "RESOURCE-SHA256SUMS.txt", "SHA256SUMS.txt") + @($core | ForEach-Object { "BepInEx/core/" + $_ })
    $entryRows = @(Read-Json (Join-Path $transaction "zip-entries.json"))
    Same-Set $expectedEntries @($entryRows.path) "Independent archive whitelist"
    $entryMap = @{}
    foreach ($row in $entryRows) { $entryMap[$row.path] = $row }
    $archive = [IO.Compression.ZipFile]::OpenRead($receipt.package.path)
    try {
        Same-Set $expectedEntries @($archive.Entries.FullName) "Actual archive whitelist"
        foreach ($entry in $archive.Entries) {
            Require ($entry.FullName -notmatch "(^/|\\|:|(^|/)\.\.?(/|$))") "Safe archive entry"
            $stream = $entry.Open()
            try {
                Require ($entry.Length -eq $entryMap[$entry.FullName].size -and
                    (Stream-Hash $stream) -eq $entryMap[$entry.FullName].sha256) ("Actual archive bytes: " + $entry.FullName)
            } finally { $stream.Dispose() }
        }
        Require ($entryMap["BepInEx/plugins/EtgMultiplayerMod.dll"].sha256 -eq $expectedDll) "Archive plugin equals installed plugin"
        $reader = [IO.StreamReader]::new($archive.GetEntry("SHA256SUMS.txt").Open(), $utf8)
        try { $manifestLines = @($reader.ReadToEnd() -split "\r?\n" | Where-Object Length -gt 0) }
        finally { $reader.Dispose() }
        $manifestNames = @(foreach ($line in $manifestLines) {
            Require ($line -cmatch "^([A-F0-9]{64})  (.+)$") "Valid decoded archive manifest"
            $digest = $Matches[1]; $name = $Matches[2]
            Require ($entryMap.ContainsKey($name) -and $entryMap[$name].sha256 -eq $digest) "Manifest digest matches actual entry"
            $name
        })
        Same-Set @($expectedEntries | Where-Object { $_ -ne "SHA256SUMS.txt" }) $manifestNames "Manifest exact coverage"
    } finally { $archive.Dispose() }
    Require ([IO.File]::ReadAllText($receipt.checksum.path).TrimEnd() -ceq
        ($expectedZip + "  " + [IO.Path]::GetFileName($receipt.package.path))) "External ZIP checksum content"

    Add-Type -Path (Join-Path $game "BepInEx\core\Mono.Cecil.dll")
    $resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $originalBuild = Read-Json (Join-Path $ledger "build-checkpoint-world-reload-20261011-1740\result.json")
    foreach ($directory in @($originalBuild.references | ForEach-Object { Split-Path -Parent $_.path } | Sort-Object -Unique)) {
        $resolver.AddSearchDirectory($directory)
    }
    $resources = @(Read-Json (Join-Path $buildDirectory "resource-inputs.json"))
    $auditModule = Read-Module $receipt.auditArtifact.path
    $installedModule = Read-Module $target
    try {
        Require ($auditModule.Resources.Count -eq 0 -and $installedModule.Resources.Count -eq 63) "Honest resource completion delta"
        Same-Set @($resources.name) @($installedModule.Resources.Name) "Exact embedded resource identities"
        $resourceMap = @{}
        foreach ($row in $resources) { Verify-Descriptor $row; $resourceMap[$row.name] = $row }
        foreach ($resource in $installedModule.Resources) {
            $stream = $resource.GetResourceStream()
            try {
                Require ($stream.Length -eq $resourceMap[$resource.Name].size -and
                    (Stream-Hash $stream) -eq $resourceMap[$resource.Name].sha256) ("Installed resource bytes: " + $resource.Name)
            } finally { $stream.Dispose() }
        }
        $auditCode = Code-Identity $auditModule
        $installedCode = Code-Identity $installedModule
        Require ($auditCode.sha256 -eq $expectedCode -and $installedCode.sha256 -eq $expectedCode -and
            $auditCode.size -eq 3717632 -and $installedCode.size -eq 3717632) "Complete installed non-resource code equality"
    } finally {
        $auditModule.Dispose()
        $installedModule.Dispose()
        $resolver.Dispose()
    }
    $equivalence = Read-Json $receipt.equivalence.path
    Require ($equivalence.negativeControls.Count -eq 3 -and
        @($equivalence.negativeControls | Where-Object { -not $_.rejected }).Count -eq 0) "Retained protocol, IL and dependency negative controls"
    Write-Output "ZIP_AND_INSTALLED_RESOURCE_CODE_EQUIVALENCE_VERIFIED"

    $phase = "worker lifecycle"
    $rawFleet = & orca orchestration worker-list --run run_b65f0cca9a6b --include-remote --json
    Require ($LASTEXITCODE -eq 0) "Read scoped worker fleet"
    $fleet = $rawFleet | ConvertFrom-Json
    Require ($fleet.ok -and -not $fleet.result.page.hasMore) "Complete scoped worker inventory"
    Write-NewJson (Join-Path $run "worker-fleet.json") $fleet
    $workers = @($fleet.result.workers)
    Require ($workers.Count -eq 10 -and
        @($workers | Where-Object { $_.resource.releaseState -eq "released" }).Count -eq 9) "All nine owned workers released"
    $retained = @($workers | Where-Object { $_.dispatchId -eq "ctx_19f8e9303c4f" })
    Require ($retained.Count -eq 1 -and $retained[0].resource.ownershipState -eq "user_owned" -and
        $retained[0].resource.releaseState -eq "retained") "Unrelated user-owned terminal untouched"
    Require (@($workers | Where-Object { $_.projection.nextAction.kind -eq "release" }).Count -eq 0) "No owed worker releases"

    $phase = "successful package staging cleanup"
    $stage = Join-Path $transaction "stage"
    $cleanup = [ordered]@{
        requested=[bool]$CleanPackageStage; removedFiles=0; removedBytes=0
        verifiedPriorRemovedFiles=0; verifiedPriorRemovedBytes=0
    }
    Require ([string]::IsNullOrWhiteSpace($PriorStageRestoreMap) -or
        ($CleanPackageStage -and -not (Test-Path -LiteralPath $stage))) "Prior cleanup recovery requires an absent stage"
    if ($CleanPackageStage -and (Test-Path -LiteralPath $stage)) {
        $absoluteStage = (Resolve-Path -LiteralPath $stage).Path
        Require ($absoluteStage -ceq (Join-Path $ledger "distribution-v47-20261011-210731-268\stage") -and
            $absoluteStage.StartsWith($ledger + "\", [StringComparison]::OrdinalIgnoreCase)) "Exact owned successful stage cleanup path"
        Require (-not (Test-Path -LiteralPath (Join-Path $transaction "failure.json"))) "Failed or incomplete stages are never cleaned"
        $stageItems = @(Get-Item -LiteralPath $absoluteStage) + @(Get-ChildItem -LiteralPath $absoluteStage -Recurse -Force)
        Require (@($stageItems | Where-Object {
            ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0
        }).Count -eq 0) "No cleanup reparse points"
        $usingStage = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            ($_.CommandLine.IndexOf($absoluteStage, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
             $_.CommandLine.IndexOf("publish-v47-distribution.ps1", [StringComparison]::OrdinalIgnoreCase) -ge 0)
        })
        Require ($usingStage.Count -eq 0) "No live stage writer or stage consumer"
        $stageFiles = @($stageItems | Where-Object { -not $_.PSIsContainer })
        Same-Set $expectedEntries @($stageFiles | ForEach-Object {
            [IO.Path]::GetRelativePath($absoluteStage, $_.FullName).Replace("\", "/")
        }) "Only verified packaged files are disposable"
        $restore = @(foreach ($file in $stageFiles) {
            $name = [IO.Path]::GetRelativePath($absoluteStage, $file.FullName).Replace("\", "/")
            Require ($file.Length -eq $entryMap[$name].size -and
                (File-Hash $file.FullName) -eq $entryMap[$name].sha256) ("Stage equals retained ZIP: " + $name)
            [ordered]@{removedPath=$file.FullName; retainedArchive=$receipt.package.path;
                archiveSha256=$expectedZip; entry=$name; sha256=$entryMap[$name].sha256; bytes=$file.Length}
        })
        Write-NewJson (Join-Path $run "stage-restore-map.json") ([ordered]@{
            time=(Get-Date).ToString("o"); reason="Verified disposable successful package stage; exact bytes remain in published ZIP."
            historicalReplay="Extract named entries into a fresh scratch directory; do not rewrite frozen transactions."
            entries=$restore; formalFilesTouched=$false; failedAttemptsTouched=$false
        })
        [long]$removedBytes = 0
        foreach ($row in $restore) { $removedBytes += [long]$row.bytes }
        Require ($restore.Count -eq 23 -and $removedBytes -eq 5374923) "Exact successful package stage totals"
        Remove-Item -LiteralPath $absoluteStage -Recurse -Force
        Require (-not (Test-Path -LiteralPath $absoluteStage)) "Successful disposable stage removed"
        $cleanup.removedFiles = $restore.Count
        $cleanup.removedBytes = $removedBytes
    } elseif ($CleanPackageStage) {
        Require (-not [string]::IsNullOrWhiteSpace($PriorStageRestoreMap)) "Absent stage requires its retained cleanup evidence"
        $mapPath = (Resolve-Path -LiteralPath $PriorStageRestoreMap).Path
        Require ($mapPath -ceq (Join-Path $ledger "v47-closeout-20261011-211736-732\stage-restore-map.json") -and
            (File-Hash $mapPath) -eq "23E838393A7CDBB144ABF2541AF5983BF0EB411A69BC40B48180C6AF9E42ED1C") "Exact retained prior cleanup map"
        $failurePath = Join-Path (Split-Path -Parent $mapPath) "failure.json"
        Require ((File-Hash $failurePath) -eq "635B8E917B1B507CA1839235EA57EC3F81BB05A8ACEEB3AAD64F2660E455BD7E") "Prior closeout failure remains unchanged"
        $priorFailure = Read-Json $failurePath
        Require ($priorFailure.status -eq "FAIL" -and $priorFailure.phase -eq "successful package staging cleanup" -and
            $priorFailure.checks -eq 54335 -and -not $priorFailure.formalFilesWritten) "Prior failure is not relabeled"
        Verify-Descriptor $priorFailure.script
        $map = Read-Json $mapPath
        Require (-not $map.formalFilesTouched -and -not $map.failedAttemptsTouched) "Prior cleanup scope"
        Same-Set $expectedEntries @($map.entries.entry) "Retained cleanup map exactly covers the verified archive"
        [long]$priorBytes = 0
        foreach ($row in $map.entries) {
            $expectedPath = [IO.Path]::GetFullPath((Join-Path $stage $row.entry.Replace("/", "\")))
            Require ($row.removedPath -ceq $expectedPath -and
                $expectedPath.StartsWith($stage + "\", [StringComparison]::OrdinalIgnoreCase)) "Exact prior removed path"
            Require ($row.retainedArchive -ceq $receipt.package.path -and $row.archiveSha256 -eq $expectedZip -and
                $row.sha256 -eq $entryMap[$row.entry].sha256 -and
                $row.bytes -eq $entryMap[$row.entry].size) "Prior removed bytes remain in the verified archive"
            Require (-not (Test-Path -LiteralPath $row.removedPath)) "Prior removed stage file is absent"
            $priorBytes += [long]$row.bytes
        }
        Require ($map.entries.Count -eq 23 -and $priorBytes -eq 5374923) "Exact prior cleanup totals"
        $cleanup.verifiedPriorRemovedFiles = $map.entries.Count
        $cleanup.verifiedPriorRemovedBytes = $priorBytes
        Write-NewJson (Join-Path $run "prior-stage-cleanup-verification.json") ([ordered]@{
            status="PASS"; time=(Get-Date).ToString("o"); priorFailure=(Descriptor $failurePath)
            restoreMap=(Descriptor $mapPath); retainedArchive=$receipt.package
            verifiedRemovedFiles=$map.entries.Count; verifiedRemovedBytes=$priorBytes
            archiveEntriesIndependentlyReadBack=$true; filesRemovedInThisRun=0
            previousFailureRewritten=$false; formalFilesTouched=$false
        })
        $cleanup.priorVerification = Descriptor (Join-Path $run "prior-stage-cleanup-verification.json")
    }
    Assert-NoGame
    foreach ($row in @($receipt.package, $receipt.checksum, $receipt.installed, $receipt.backup,
        $receipt.matrix, $checkpoint.progress)) { Verify-Descriptor $row }
    foreach ($row in $inputs) { Verify-Descriptor $row }
    Write-NewJson (Join-Path $run "inputs.json") $inputs
    Write-NewJson (Join-Path $run "result.json") ([ordered]@{
        status="PASS_V47_CLOSEOUT"; time=(Get-Date).ToString("o"); checks=$script:assertions
        checkpoint="V47"; protocol=131; deployment=(Descriptor (Join-Path $transaction "result.json"))
        matrix=$receipt.matrix; progress=$checkpoint.progress; checkpointValidation=$build.checkpointValidation
        installed=$receipt.installed; package=$receipt.package; checksum=$receipt.checksum; backup=$receipt.backup
        auditArtifact=$receipt.auditArtifact; installedCanonical=$installedCode; auditCanonical=$auditCode
        formalFiles=16412; formalChangedPaths=@($target); formalAdded=0; formalRemoved=0
        frozenFailedAudits=2; frozenFailureFiles=151; sourceFiles=287; sourceChanges=0
        embeddedResources=63; packageEntries=23; releasedOwnedWorkers=9; userOwnedRetainedWorkers=1
        stageCleanup=$cleanup; inputManifest=(Descriptor (Join-Path $run "inputs.json"))
        script=(Descriptor (Join-Path $run "runner.ps1")); workerFleet=(Descriptor (Join-Path $run "worker-fleet.json"))
        nativeExecuted=$false; gameLaunched=$false; saveWrites=0; configWrites=0
        v47PublicationDeploymentPackagingComplete=$true; fullGoalAcceptance=$false
        nextProductIncrement="V48 candidate; proposed shot owner-transfer fix remains unapplied."
        eightGroupsOpen=$true; semanticDenominator=$null; terminalItems=0
        oldFailedAuditsRewritten=$false; acceptedCheckpointRewritten=$false
    })
    Write-Output ("PASS_V47_CLOSEOUT checks=" + $script:assertions + " path=" + $run)
} catch {
    Write-NewJson (Join-Path $run "failure.json") ([ordered]@{
        status="FAIL"; time=(Get-Date).ToString("o"); phase=$phase
        error=$_.ToString(); checks=$script:assertions; formalFilesWritten=$false
        failedEvidenceRetained=$true; script=(Descriptor (Join-Path $run "runner.ps1"))
    })
    throw
}
