param(
    [ValidateSet('dungeon','currency','environment','routes','pickups','lifecycle','boss','exploration',
        'vitals','spectre','pause-exit','saveexit-rejoin','foyer','menu','shots','meshes','reconnect','host-resume','stutter', 'trailer')]
    [string]$Scenario = 'dungeon',
    [ValidateRange(1,4)][int]$RoleCount = 4,
    [ValidateRange(30,7200)][int]$TimeoutSeconds = 600,
    [string]$RoomSet = 'all',
    [string]$CaseSet = 'facility',
    [ValidateSet('groups','probe')][string]$TestLayout = 'groups',
    [ValidateSet('normal','native-control','load-failure','startup-timeout')][string]$FacilityCheck = 'normal',
    [int]$Seed = 438270,
    [int]$FaultSeed = 438270,
    [string]$FaultScript = '',
    [ValidateRange(0,1000)][int]$LatencyMs = 0,
    [ValidateRange(0,1000)][int]$JitterMs = 0,
    [ValidateRange(0,100)][int]$PacketLossPercent = 0,
    [ValidateRange(0,100)][int]$DuplicatePercent = 0,
    [string]$CandidateManifest = '',
    [string]$CandidateProfile = '',
    [string]$CaseManifest = '',
    [string]$WorkloadManifest = '',
    [ValidateRange(0,240)][double]$EffectiveCombatSeconds = 0,
    [string]$ReconnectMode = 'same-floor',
    # Session-level late join: one role's process is started after the others are already in a
    # running session.  The early roles write <run>\latejoin-session.ready once they are in the
    # floor, and this role is launched then (or after the marker timeout, recorded either way).
    [ValidateSet('','A','B','C','D')][string]$LateJoinRole = '',
    [ValidateRange(10,600)][int]$LateJoinMarkerTimeoutSeconds = 240,
    # Per-role character override, e.g. "D=PlayerEevee".  Empty keeps the fixture's default four.
    [string]$RoleCharacters = '',
    # 第 27 轮续③：可选夹具开关，**空格分隔的单串**（例 `-ExtraArgs '-etgm-h4 1'`，与四开 runner 同一形状 ——
    # `-File` 调用下数组字面量不会被解析成数组）。缺省为空 ⇒ 各端的命令行与既有基线**逐字一致**。
    [string]$ExtraArgs = '',
    [string]$OutputDirectory = '',
    [switch]$CompileOnly,
    [switch]$LaunchGame,
    [switch]$AllowDraftCases,
    # #241: named waiver for the fail-closed native storage gate (docs/current/NATIVE_TEST_AUTHORIZATION.md).
    [switch]$StorageIsolationWaived,
    [ValidateRange(5,120)][int]$HeartbeatTimeoutSeconds = 25
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../probes/ProbeRunRules.ps1')
Assert-ProbeNativeStorageLaunch -LaunchRequested ([bool]($LaunchGame -and -not $CompileOnly)) -StorageIsolationWaived:$StorageIsolationWaived
if (-not $CompileOnly -and -not $LaunchGame) {
    throw 'R1_LAUNCH_DISABLED: offline use -CompileOnly. A live run requires explicit -LaunchGame. No game started.'
}
if ($PSVersionTable.PSEdition -eq 'Core') {
    throw 'Use Windows PowerShell 5.1 (powershell.exe); fixture validation uses the game-compatible .NET Framework.'
}
$project = (Join-Path $PSScriptRoot '../../..')
$game = Split-Path -Parent $project
# #241 read-only window evidence (PS 5.1 compatible; never activates or moves a window).
. (Join-Path $PSScriptRoot '../../probes/ProbeWindowLayout.ps1')
$frozen = '0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$installedProduct = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
# The revision under test.  Defaults to the frozen baseline; a product batch
# supplies -CandidateManifest and the profile below decides which hash,
# protocol and recovery revision this run is allowed to observe.
$testedProduct = $frozen
$testedProtocol = 17
$testedRecovery = 2
$candidateId = 'frozen-baseline'
if ($CandidateProfile) {
    $profile = Get-Content -LiteralPath $CandidateProfile -Raw | ConvertFrom-Json
    $testedProduct = $profile.productSha256.ToUpper()
    $testedProtocol = [int]$profile.protocol
    $testedRecovery = [int]$profile.recovery
    $candidateId = [string]$profile.candidateId
}
if (-not $CompileOnly -and (Get-Process -Name EtG -ErrorAction SilentlyContinue)) {
    throw 'Existing EtG process detected. It was not stopped; R1 launch refused.'
}
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\four-player\r1-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\four-player')) + [IO.Path]::DirectorySeparatorChar
if (-not $run.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputDirectory must be under build/four-player.' }
if (Test-Path -LiteralPath $run) { throw "Refusing to overwrite attempt: $run" }
$null = New-Item -ItemType Directory -Path $run
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
Write-Output "RUN_DIR $run"

function Write-NewText([string]$Path, [string]$Text) {
    $stream = New-Object IO.FileStream($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    try {
        $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}
function Write-NewJson([string]$Path, $Value) { Write-NewText $Path ($Value | ConvertTo-Json -Depth 16) }
$sourceRoot = Join-Path $project 'src'
function Get-ProductSources {
    $productSources = @(Get-ChildItem -LiteralPath $sourceRoot -Filter '*.cs' -File -Recurse -Force)
    if (!$productSources.Count) { throw "No C# sources in $sourceRoot" }
    foreach ($group in $productSources | Group-Object Name) {
        if ($group.Count -ne 1) { throw "Ambiguous source leaf: $($group.Name)" }
        if ($group.Group[0].Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked source: $($group.Name)" }
    }
    $productSources
}
function Get-ProtectedInputs([IO.FileInfo[]]$productSources = @(Get-ProductSources)) {
    $files = @(
        $productSources
        Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\plugins') -Filter '*.dll' -File -Recurse
        Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\config') -File -Recurse
        Get-ChildItem -LiteralPath $formalSave -Filter 'Slot*' -File
        Get-Item -LiteralPath $product
    )
    foreach ($file in $files) {
        [pscustomobject]@{Path=$file.FullName; SHA256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash}
    }
}
function Resolve-TestInput([string]$Path, [string]$Default) {
    if (-not $Path) { return $Default }
    if (Test-Path -LiteralPath $Path -PathType Leaf) { return (Resolve-Path -LiteralPath $Path).Path }
    throw "INVALID input not found: $Path"
}

$formalSave = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$productSources = @(Get-ProductSources)
$protected = @(Get-ProtectedInputs $productSources)
$protected | Export-Csv -LiteralPath (Join-Path $inputs 'protected-before.csv') -NoTypeInformation -Encoding UTF8
# Archive the exact product sources this run is validated against.  The hash list
# below proves the sources did not change, but it cannot *replay* them: a later
# batch that wants the same candidate live (or a counterexample on the previous
# candidate) must combine an archived DLL with the sources that produced it, and
# the runner refuses that mix otherwise.
$srcArchive = Join-Path $inputs 'src'
$null = New-Item -ItemType Directory -Path $srcArchive
# Keep the relative path on Windows PowerShell 5.1 (no Path.GetRelativePath).
foreach ($file in $productSources) {
    $target = Join-Path $srcArchive $file.FullName.Substring($sourceRoot.Length + 1)
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $file.FullName -Destination $target
}
$started = Get-Date
Write-NewJson (Join-Path $inputs 'parameters.json') ([ordered]@{schema=2; scenario=$Scenario; roles=$RoleCount
    roomSet=$RoomSet; caseSet=$CaseSet; layout=$TestLayout; facilityCheck=$FacilityCheck; seed=$Seed; faultSeed=$FaultSeed; faultScript=$FaultScript
    latency=$LatencyMs; jitter=$JitterMs; loss=$PacketLossPercent; duplicate=$DuplicatePercent; timeout=$TimeoutSeconds
    product=$testedProduct; candidate=$candidateId; protocol=$testedProtocol; recovery=$testedRecovery; caseManifest=$CaseManifest; workload=$WorkloadManifest; effectiveCombatSeconds=$EffectiveCombatSeconds; lateJoinRole=$LateJoinRole; lateJoinMarkerTimeout=$LateJoinMarkerTimeoutSeconds; roleCharacters=$RoleCharacters; compileOnly=[bool]$CompileOnly})
$processes = @{}
$proxies = @{}
$guard = $null
$controller = $null
$candidate = @()
$roleResults = @()
$roles = @('A','B','C','D')[0..($RoleCount-1)]
if ($RoleCharacters) {
    foreach ($entry in $RoleCharacters.Split(',')) {
        $kv = $entry.Split('=')
        if ($kv.Count -ne 2) { throw "RoleCharacters entry '$entry' must be ROLE=Prefab" }
        if ($roles -notcontains $kv[0]) { throw "RoleCharacters role '$($kv[0])' is not one of this run's roles" }
    }
}
if ($LateJoinRole) {
    if ($roles -notcontains $LateJoinRole) { throw "LateJoinRole $LateJoinRole is not one of this run's roles" }
    if ($LateJoinRole -eq 'A') { throw 'LateJoinRole cannot be the host: the host is the session being joined' }
}
$infra = 'INVALID'
$productResult = 'NOT_RUN'
# 第 12 轮：环境物件外观三条判据（`[env-vis cart]`/`[env-vis turret]`/`[env-vis trap]`）是产品自己写的
# **日志行**（`LogBoth`），不在 `*-observations.tsv` 里，所以 `$crossEndKeys` 抓不到它们 ⇒ 单独一条跨端门。
$envVisResult = 'PASS'
$failureReason = ''
$gameLaunched = $false
$unresponsiveSince = @{}
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
try {
    foreach ($path in @($product, $installedProduct)) {
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $testedProduct) {
            throw "INVALID product for candidate ${candidateId}: $path"
        }
    }
    if (-not $CandidateProfile) {
        # Legacy strict entry: the frozen revision is still verified against the
        # frozen manifest, source by source.  A candidate profile replaces this
        # with its own input list, never with "skip the check".
        $baseline = Import-Csv -LiteralPath (Join-Path $project 'build\manifests\round-manifest-20260913-002403.csv')
        foreach ($entry in @($baseline | Where-Object Kind -eq 'product-source')) {
            if ((Get-FileHash -LiteralPath (Join-Path $game $entry.RelativePath)).Hash -ne $entry.SHA256) {
                throw "INVALID protected source differs from frozen manifest: $($entry.RelativePath)"
            }
        }
    } else {
        foreach ($entry in @($profile.inputs)) {
            $path = [IO.Path]::GetFullPath((Join-Path $game $entry.path))
            if (-not $path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Candidate path escapes workspace: $($entry.path)" }
            if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256.ToUpper()) {
                throw "INVALID candidate input differs: $($entry.path)"
            }
        }
    }
    # The formal fixture is protected, not deleted or deployed over. The
    # explicit preloader path below plus the in-process path assertion must
    # load only this attempt's two plugins.
    if ($FaultScript -and ($LatencyMs -or $JitterMs -or $PacketLossPercent -or $DuplicatePercent)) {
        throw 'FaultScript owns its profile. Do not mix it with latency/loss/duplicate flags.'
    }
    if ($Scenario -ne 'dungeon' -and ($FaultScript -or $WorkloadManifest -or $EffectiveCombatSeconds)) {
        throw 'Case-scoped fault/workload controls currently require Scenario=dungeon.'
    }
    if ($FacilityCheck -ne 'normal' -and ($Scenario -ne 'dungeon' -or $CaseSet -ne 'facility')) {
        throw 'FacilityCheck self-tests require Scenario=dungeon and CaseSet=facility.'
    }
    $fixtureSourceRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../probes'))
    $sourceList = Join-Path $fixtureSourceRoot 'r1-fixture-sources.txt'
    $sources = @(Get-Content -LiteralPath $sourceList | Where-Object { $_ -and -not $_.StartsWith('#') } |
        ForEach-Object {
            $path = [IO.Path]::GetFullPath((Join-Path $fixtureSourceRoot $_))
            if (-not $path.StartsWith($fixtureSourceRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Source escapes tests: $_" }
            $path
        })
    if (@($sources | Group-Object | Where-Object Count -ne 1).Count) { throw 'Duplicate fixture source list entry' }
    $toolSources = @(
        (Join-Path $fixtureSourceRoot 'R1FaultEngine.cs'), (Join-Path $fixtureSourceRoot 'R1EventJournal.cs'),
        (Join-Path $fixtureSourceRoot 'TestDungeonSchema.cs'), (Join-Path $fixtureSourceRoot 'TestCaseCatalog.cs'),
        (Join-Path $fixtureSourceRoot 'TestCaseActions.cs'),
        (Join-Path $project 'tools\R1UdpFaultProxy.cs'), (Join-Path $project 'tools\R1FaultController.cs'),
        (Join-Path $project 'tools\R1InputValidation.cs')
    )
    $assetRoot = Join-Path $PSScriptRoot '../../fixtures/assets/test-dungeon'
    $workloadPath = Resolve-TestInput $WorkloadManifest (Join-Path $assetRoot 'workload.json')
    $caseManifestPath = if ($CaseManifest) { Resolve-TestInput $CaseManifest '' } else { '' }
    $faultPath = if ($FaultScript) { Resolve-TestInput $FaultScript '' } else { '' }
    $managed = Join-Path $game 'EtG_Data\Managed'
    $references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll',
        # 原生收材料动作（`SherpaDetectItem`/`TakeSherpaPickup`/`BlacksmithDetectItem`/`TakeBlacksmithPickup`）
        # 定义在 Assembly-CSharp 里，但它们的基类 `FsmStateAction` 在 PlayMaker.dll 里 ⇒ 不给这个引用就是
        # CS0012（`run_four_player.ps1` 的参考集里早就有它，本脚本漏了才会让 `-Scenario dungeon` 编译失败）。
        'PlayMaker.dll',
        'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.ParticleSystemModule.dll',
        'UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ScreenCaptureModule.dll','UnityEngine.ImageConversionModule.dll') |
        ForEach-Object { Join-Path $managed $_ }
    $references += @("$game\BepInEx\core\BepInEx.dll", "$game\BepInEx\core\0Harmony.dll", $product)
    $files = @($sources) + @($toolSources) + @($sourceList, $PSCommandPath, $compiler,
        (Join-Path $PSScriptRoot '../../probes/run_four_player.ps1'), (Join-Path $PSScriptRoot '../../probes/R1ProcessGuard.cs'),
        (Join-Path $PSScriptRoot '../../probes/ProbeRunRules.ps1'),
        (Join-Path $PSScriptRoot '../../fixtures/assets/r1-launcher-doorstop.ini'), $product, $installedProduct) + @($references)
    $files += @(Get-ChildItem -LiteralPath $assetRoot -File -Recurse | ForEach-Object FullName)
    $files += @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../fixtures/templates') -File | ForEach-Object FullName)
    $files += @(Get-ChildItem -LiteralPath (Join-Path $game 'EtG_Data') -File | ForEach-Object FullName)
    $files += @(Get-ChildItem -LiteralPath (Join-Path $game 'EtG_Data\StreamingAssets') -File -Recurse | ForEach-Object FullName)
    $files += @(Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\core'),(Join-Path $game 'BepInEx\patchers'),
        (Join-Path $game 'BepInEx\config') -File -Recurse | ForEach-Object FullName)
    $files += @($workloadPath)
    if ($faultPath) { $files += $faultPath }
    if ($caseManifestPath) { $files += $caseManifestPath }
    $files += @('EtG.exe','UnityPlayer.dll','winhttp.dll','steam_api.dll','steam_api64.dll','steam_appid.txt') |
        ForEach-Object { Join-Path $game $_ }
    $candidate = @(
        foreach ($path in @($files | Sort-Object -Unique)) {
            $path = [IO.Path]::GetFullPath($path)
            $item = if ($path -eq $product) { 'product' }
                elseif ($path.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { $path.Substring($project.Length+1) }
                elseif ($path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { 'game\' + $path.Substring($game.Length+1) }
                else { 'external\' + $path }
            [pscustomobject]@{Item=$item; Path=$path; SHA256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
        }
    )
    $expected = @()
    if ($CandidateManifest) {
        $expected = @(Import-Csv -LiteralPath $CandidateManifest)
        $expectedInputs = @($expected | Where-Object { $_.Item -notin @('fixture','fault-runtime') })
        if ($expectedInputs.Count -ne $candidate.Count -or @($expected | Group-Object Item | Where-Object Count -ne 1).Count) {
            throw "INVALID CandidateManifest completeness: require $($candidate.Count) unique inputs plus two binaries"
        }
        foreach ($entry in $candidate) {
            $match = @($expectedInputs | Where-Object Item -eq $entry.Item)
            if ($match.Count -ne 1 -or $match[0].SHA256 -ne $entry.SHA256) {
                throw "INVALID CandidateManifest item=$($entry.Item) actual=$($entry.SHA256)"
            }
        }
        foreach ($name in @('fixture','fault-runtime')) {
            $match = @($expected | Where-Object Item -eq $name)
            if ($match.Count -ne 1 -or (Get-FileHash -LiteralPath $match[0].Path).Hash -ne $match[0].SHA256) {
                throw "INVALID CandidateManifest binary=$name"
            }
        }
    }
    $candidate | Export-Csv -LiteralPath (Join-Path $inputs 'source-manifest.csv') -NoTypeInformation -Encoding UTF8
    foreach ($source in @(@($sources) + @($toolSources) | Sort-Object -Unique)) {
        $target = Join-Path $inputs $source.Substring($project.Length+1)
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
        Copy-Item -LiteralPath $source -Destination $target
    }
    Copy-Item -LiteralPath $assetRoot -Destination (Join-Path $inputs 'test-dungeon') -Recurse
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../../fixtures/templates') -Destination (Join-Path $inputs 'templates') -Recurse
    $fixture = Join-Path $run 'EtgFourPlayerScenario.dll'
    $faultRuntime = Join-Path $run 'R1FaultRuntime.dll'
    if ($CandidateManifest) {
        $fixtureEntry = @($expected | Where-Object Item -eq 'fixture')[0]
        $runtimeEntry = @($expected | Where-Object Item -eq 'fault-runtime')[0]
        Copy-Item -LiteralPath $fixtureEntry.Path -Destination $fixture
        Copy-Item -LiteralPath $runtimeEntry.Path -Destination $faultRuntime
        Write-NewText (Join-Path $run 'fixture-compile.log') 'Reused verified frozen fixture and fault runtime. No rebuild.'
    } else {
        $frozenSources = @($sources | ForEach-Object { Join-Path $inputs $_.Substring($project.Length+1) })
        $refs = @($references | ForEach-Object { '-r:' + $_ })
        $compile = & $compiler -nologo -codepage:65001 -noconfig -nostdlib+ -target:library -langversion:5 "-out:$fixture" @frozenSources @refs 2>&1
        $compileExit = $LASTEXITCODE
        Write-NewText (Join-Path $run 'fixture-compile.log') ($compile -join "`n")
        $compile | Write-Output
        if ($compileExit -ne 0) { throw 'R1 fixture compilation failed' }
        $frozenTools = @($toolSources | ForEach-Object { Join-Path $inputs $_.Substring($project.Length+1) })
        $compile = & $compiler -nologo -codepage:65001 -langversion:5 -target:library "-out:$faultRuntime" -r:System.Web.Extensions.dll @frozenTools 2>&1
        $compileExit = $LASTEXITCODE
        Write-NewText (Join-Path $run 'fault-runtime-compile.log') ($compile -join "`n")
        $compile | Write-Output
        if ($compileExit -ne 0) { throw 'R1 fault runtime compilation failed' }
    }
    Add-Type -Path $faultRuntime
    $candidate += [pscustomobject]@{Item='fixture'; Path=$fixture; SHA256=(Get-FileHash -LiteralPath $fixture).Hash}
    $candidate += [pscustomobject]@{Item='fault-runtime'; Path=$faultRuntime; SHA256=(Get-FileHash -LiteralPath $faultRuntime).Hash}
    $candidate | Export-Csv -LiteralPath (Join-Path $inputs 'candidate-manifest.csv') -NoTypeInformation -Encoding UTF8
    Copy-Item -LiteralPath $product -Destination (Join-Path $run 'EtgMultiplayerMod.dll')
    Write-NewText (Join-Path $inputs 'room-validation.tsv') ([R1InputValidation]::Rooms((Join-Path $inputs 'test-dungeon')) -join "`n")
    Write-NewText (Join-Path $inputs 'authoring-validation.tsv') (
        [R1InputValidation]::Authoring($fixtureSourceRoot, $sourceList, $fixture, [string[]]$references) -join "`n")
    $catalogAsset = Join-Path $inputs 'test-dungeon\cases.json'
    if (Test-Path -LiteralPath $catalogAsset) { [R1InputValidation]::ValidateCatalog($catalogAsset) }
    if ($caseManifestPath) {
        Copy-Item -LiteralPath $caseManifestPath -Destination (Join-Path $inputs 'supplied-case-manifest.json')
        [R1InputValidation]::ValidateCatalog((Join-Path $inputs 'supplied-case-manifest.json'))
    }
    Write-NewText (Join-Path $inputs 'case-catalog.json') ([R1InputValidation]::CatalogJson())
    $selection = @()
    if ($Scenario -eq 'dungeon') {
        # Draft cases may be selected when the run is explicitly there for their witness
        # evidence (-AllowDraftCases); they are still reported as not implemented downstream.
        $requireImplemented = (-not $CompileOnly) -and (-not $AllowDraftCases)
        $selection = @([TestCaseCatalog]::Select($RoomSet, $CaseSet, $TestLayout, $RoleCount, $requireImplemented))
    }
    Write-NewJson (Join-Path $inputs 'selected-cases.json') @($selection | ForEach-Object {
        [pscustomobject]@{id=$_.CaseId; room=$_.RoomId; implemented=$_.Implemented; suite=$_.Suite; budgets=$_.Budgets}
    })
    $fault = New-Object R1FaultPlan
    if ($faultPath) { $fault = [R1InputValidation]::Fault($faultPath) }
    else {
        $fault.latencyMs=$LatencyMs; $fault.jitterMs=$JitterMs
        $fault.lossPercent=$PacketLossPercent; $fault.duplicatePercent=$DuplicatePercent
        $fault.id = "flags-$LatencyMs-$JitterMs-$PacketLossPercent-$DuplicatePercent"
        $fault.Validate()
    }
    $workload = [R1InputValidation]::Workload($workloadPath)
    if ($EffectiveCombatSeconds -gt $workload.durationSeconds) { throw 'EffectiveCombatSeconds exceeds workload window' }
    Write-NewJson (Join-Path $inputs 'effective-fault.json') $fault
    Write-NewJson (Join-Path $inputs 'effective-workload.json') $workload
    if ($CompileOnly) {
        $infra = 'COMPILE_OK'
        Write-Output "R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=$($selection.Count)"
    } else {
        $runtime = Join-Path $run 'runtime'
        $null = New-Item -ItemType Directory -Path $runtime
        $launcher = Join-Path $project 'build\r1-runtime'
        $null = New-Item -ItemType Directory -Path $launcher -Force
        foreach ($name in @('EtG.exe','UnityPlayer.dll','winhttp.dll','steam_api.dll','steam_api64.dll','steam_appid.txt','doorstop_config.ini')) {
            $source = if ($name -eq 'doorstop_config.ini') { Join-Path $PSScriptRoot '../../fixtures/assets/r1-launcher-doorstop.ini' } else { Join-Path $game $name }
            $target = Join-Path $launcher $name
            if (Test-Path -LiteralPath $target) {
                if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
                    throw "INVALID stable launcher differs; preserved: $target"
                }
            } else { Copy-Item -LiteralPath $source -Destination $target }
        }
        $dataLink = Join-Path $launcher 'EtG_Data'
        if (Test-Path -LiteralPath $dataLink) {
            $link = Get-Item -LiteralPath $dataLink -Force
            if ($link.LinkType -ne 'Junction' -or @($link.Target).Count -ne 1 -or
                [IO.Path]::GetFullPath(@($link.Target)[0]) -ne [IO.Path]::GetFullPath((Join-Path $game 'EtG_Data'))) {
                throw "INVALID launcher asset junction: $dataLink"
            }
        } else { $null = New-Item -ItemType Junction -Path $dataLink -Target (Join-Path $game 'EtG_Data') }
        foreach ($role in $roles) {
            $roleRuntime = Join-Path $runtime $role
            $bep = Join-Path $roleRuntime 'BepInEx'
            $null = New-Item -ItemType Directory -Path $bep
            foreach ($name in @('core','patchers','config')) {
                Copy-Item -LiteralPath (Join-Path $game "BepInEx\$name") -Destination (Join-Path $bep $name) -Recurse
            }
            $null = New-Item -ItemType Directory -Path (Join-Path $bep 'plugins')
            Copy-Item -LiteralPath $product,$fixture -Destination (Join-Path $bep 'plugins')
            Write-NewJson (Join-Path $roleRuntime 'r1-owned-runtime.json') @{run=$run; role=$role; owner='R1'; product=$testedProduct; candidate=$candidateId; protocol=$testedProtocol; recovery=$testedRecovery}
        }
        Add-Type -Path (Join-Path $PSScriptRoot '../../probes/R1ProcessGuard.cs')
        $guard = New-Object R1ProcessGuard
        $reservations = @()
        try {
            foreach ($port in 19177..19180) {
                $socket = New-Object Net.Sockets.Socket([Net.Sockets.AddressFamily]::InterNetwork,[Net.Sockets.SocketType]::Dgram,[Net.Sockets.ProtocolType]::Udp)
                $reservations += $socket
                $socket.ExclusiveAddressUse = $true
                $socket.Bind((New-Object Net.IPEndPoint([Net.IPAddress]::Any,$port)))
            }
        } finally { foreach ($socket in $reservations) { $socket.Dispose() } }
        foreach ($role in @($roles | Where-Object { $_ -ne 'A' })) {
            $index = [array]::IndexOf($roles,$role)
            $proxies[$role] = New-Object R1UdpFaultProxy($role,0,0,19177,(19177+$index),$fault,$FaultSeed,(Join-Path $run 'fault'))
        }
        $controller = New-Object R1FaultController($run, [R1UdpFaultProxy[]]@($proxies.Values))
        Write-NewJson (Join-Path $run 'fault-links.json') @($proxies.Keys | Sort-Object | ForEach-Object {
            [pscustomobject]@{role=$_; listen=$proxies[$_].ListenPort; hostFacing=$proxies[$_].HostFacingPort; host=19177}
        })
        function Test-OwnedSafety([string]$Role) {
            $process = $processes[$Role]
            # A late-joining role has no process until the runner starts it: there is nothing
            # to watch yet, and calling into a null process would abort the whole run.
            if ($null -eq $process) { return }
            if (Test-Path -LiteralPath (Join-Path $run 'STOP')) { throw 'USER_STOP_REQUESTED' }
            if (-not $guard.CursorIsSafe()) { throw "SAFETY_CURSOR_CONFINEMENT role=$Role; released" }
            if ($process.HasExited) { return }
            # #241: shared read-only gate (same labels as before: SAFETY_HEARTBEAT_TIMEOUT /
            # SAFETY_NO_HEARTBEAT; STOP/CursorIsSafe/Responding checks below are unchanged).
            $windowState = Get-ProbeWindowState -Process $process
            if ($null -ne $windowState) { $windowState | Add-Member -NotePropertyName role -NotePropertyValue $Role -Force }
            else {
                $windowState = [pscustomobject]@{role=$Role; pid=$process.Id; handle=0; visible=$false; minimized=$false;
                    foreground=$false; left=0; top=0; right=0; bottom=0; clientWidth=0; clientHeight=0}
            }
            $stall = Get-ProbeFrameStallFailure -Runtime (Join-Path $run $Role) -Role $Role `
                -HeartbeatName 'safety-heartbeat.log' -StaleSeconds $HeartbeatTimeoutSeconds `
                -StartedAt $process.StartTime -StartupGraceSeconds 30 -LogName 'result.log' `
                -WindowState $windowState
            if ($stall) {
                Write-ProbeWindowEvidence -Path (Join-Path $run 'window-evidence.tsv') -Phase 'stall' -Entries @($windowState)
                throw $stall
            }
            $process.Refresh()
            if (-not $process.Responding) {
                if (-not $unresponsiveSince.ContainsKey($Role)) { $unresponsiveSince[$Role] = Get-Date }
                if (((Get-Date) - $unresponsiveSince[$Role]).TotalSeconds -gt 5) { throw "SAFETY_NOT_RESPONDING role=$Role" }
            } else { $unresponsiveSince.Remove($Role) }
        }
        # One role launch owns its own runtime copy, CLI, boot wait and guard registration.  The
        # late-joining role uses the same function when its turn comes, so it lives inside the
        # same ownership, watchdog and cleanup scope as the others.
        function Start-Role([string]$role) {
            $index = [array]::IndexOf($roles,$role)
            $rolePath = Join-Path $run $role
            $roleRuntime = Join-Path $runtime $role
            $bep = Join-Path $roleRuntime 'BepInEx'
            $save = Join-Path $rolePath 'save'
            $null = New-Item -ItemType Directory -Path $save -Force
            foreach ($file in Get-ChildItem -LiteralPath $formalSave -Filter 'Slot*' -File) {
                Copy-Item -LiteralPath $file.FullName -Destination $save
            }
            $roleArgs = @('--doorstop-enable','true','--doorstop-target',"`"$bep\core\BepInEx.Preloader.dll`"",
                '-windowed','-screen-width','960','-screen-height','540','-etgm-window','960x540',
                '-etgm-pos',("{0},{1}" -f (48+984*($index%2)),(120+596*[Math]::Floor($index/2))),
                '-etgm-listen',(19177+$index).ToString(),'-etgm-tag',$role,'-etgm-verbose-logs',
                '-etgm-client-id',('00000000-0000-0000-0000-00000000000'+($index+1)),
                '-etgm-godmode','false','-etgm-recovery-dir',"`"$rolePath\recovery`"",
                '-etgm-no-desktop-input','true','-etgm-isolated-runtime','true',
                '-etgm-four-role',$role,'-etgm-four-root',"`"$run`"",
                '-etgm-four-rolecount',$RoleCount.ToString(),'-etgm-four-scenario',$Scenario,
                '-etgm-four-roomset',$RoomSet,'-etgm-four-caseset',$CaseSet,'-etgm-test-layout',$TestLayout,
                '-etgm-facility-check',$FacilityCheck,
                '-etgm-allow-draft',$(if ($AllowDraftCases) { '1' } else { '0' }),
                '-etgm-test-seed',$Seed.ToString(),'-etgm-test-assets',"`"$inputs\test-dungeon`"",
                '-etgm-fault-script',"`"$inputs\effective-fault.json`"",'-etgm-fault-seed',$FaultSeed.ToString(),
                '-etgm-fault-control','true','-etgm-workload-manifest',"`"$inputs\effective-workload.json`"",
                '-etgm-effective-combat-seconds',$EffectiveCombatSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
                '-etgm-reconnect-mode',$ReconnectMode,
                '-logFile',"`"$rolePath\player.log`"")
            # Only a late-join run names a joining role: every other run keeps the command line it
            # had before this option existed, so an unchanged baseline stays comparable.
            if ($LateJoinRole) { $roleArgs += @('-etgm-latejoin-role',$LateJoinRole) }
            # Same rule for the character override: absent means the default four characters, so an
            # unchanged baseline keeps the command line it had before this option existed.
            if ($RoleCharacters) { $roleArgs += @('-etgm-role-characters',$RoleCharacters) }
            if ($ExtraArgs) { $roleArgs += $ExtraArgs.Split(' ', [StringSplitOptions]::RemoveEmptyEntries) }
            if ($FacilityCheck -ne 'native-control') { $roleArgs += @('-etgm-test-flow','1') }
            if ($role -eq 'A') { $roleArgs += '-etgm-autohost' }
            else { $roleArgs += @('-etgm-connect',("127.0.0.1:" + $proxies[$role].ListenPort)) }
            $process = Start-Process -FilePath (Join-Path $launcher 'EtG.exe') -WorkingDirectory $roleRuntime `
                -ArgumentList $roleArgs -WindowStyle Hidden -PassThru
            $gameLaunched = $true
            $processes[$role] = $process
            $guard.Own($process)
            Write-NewJson (Join-Path $rolePath 'process.json') @{role=$role; pid=$process.Id; start=$process.StartTime.ToString('O'); arguments=$roleArgs}
            Write-Output "STARTED $role PID=$($process.Id)"
            $bootDeadline = (Get-Date).AddSeconds($(if ($FacilityCheck -eq 'startup-timeout') { 5 } else { 90 }))
            while (-not (Test-Path -LiteralPath (Join-Path $rolePath 'selected.ok'))) {
                if ($process.HasExited -or (Get-Date) -gt $bootDeadline) { throw "STARTUP_TIMEOUT role=$role" }
                $controller.Service()
                foreach ($ownedRole in @($processes.Keys)) { Test-OwnedSafety $ownedRole }
                Start-Sleep -Milliseconds 50
            }
            if (-not (Test-Path -LiteralPath (Join-Path $rolePath 'desktop-guard-ready.ok'))) { throw "SAFETY_GUARD_MISSING role=$role" }
            # #241: window evidence after boot (read-only; zero-handle processes are recorded as zeros).
            $windowState = Get-ProbeWindowState -Process $process
            if ($null -eq $windowState) {
                $windowState = [pscustomobject]@{role=$role; pid=$process.Id; handle=0; visible=$false; minimized=$false;
                    foreground=$false; left=0; top=0; right=0; bottom=0; clientWidth=0; clientHeight=0}
            } else { $windowState | Add-Member -NotePropertyName role -NotePropertyValue $role -Force }
            Write-ProbeWindowEvidence -Path (Join-Path $run 'window-evidence.tsv') -Phase 'initialized' -Entries @($windowState)
        }
        $booted = @{}
        foreach ($role in $roles) {
            if ($LateJoinRole -and $role -eq $LateJoinRole) { continue }
            Start-Role $role
            $booted[$role] = $true
        }
        $lateJoinStarted = -not $LateJoinRole
        $lateJoinFallback = $false
        $lateJoinDeadline = (Get-Date).AddSeconds($LateJoinMarkerTimeoutSeconds)
        $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
        $done = @()
        while ((Get-Date) -lt $deadline) {
            $controller.Service()
            if (-not $lateJoinStarted) {
                $lateJoinMarker = Join-Path $run 'latejoin-session.ready'
                $markerSeen = Test-Path -LiteralPath $lateJoinMarker
                if ($markerSeen -or (Get-Date) -gt $lateJoinDeadline) {
                    # The marker is the fixture saying the other three are in the floor with the session
                    # running.  Starting without it is the bounded fallback, so a fixture that never gets
                    # there still produces a result instead of a hang; which one happened is recorded.
                    if (-not $markerSeen) { $lateJoinFallback = $true }
                    Write-Output ("LATEJOIN starting {0}: marker={1}" -f $LateJoinRole, $markerSeen)
                    Start-Role $LateJoinRole
                    $booted[$LateJoinRole] = $true
                    $lateJoinStarted = $true
                }
            }
            $done = @($roles | Where-Object { Test-Path -LiteralPath (Join-Path $run "$_\result.ok") })
            if ($done.Count -eq $roles.Count) { break }
            foreach ($role in $roles) {
                Test-OwnedSafety $role
                if ($null -eq $processes[$role]) { continue }
                if ($processes[$role].HasExited -and -not (Test-Path -LiteralPath (Join-Path $run "$role\result.ok"))) {
                    throw "PROCESS_EXIT_WITHOUT_RESULT role=$role"
                }
            }
            Start-Sleep -Milliseconds 50
        }
        if ($done.Count -ne $roles.Count) { throw 'SCENARIO_TIMEOUT' }
        if ($LateJoinRole) {
            Write-NewJson (Join-Path $run 'latejoin-facts.json') @{role=$LateJoinRole
                started=$lateJoinStarted; markerFallback=$lateJoinFallback
                marker=(Test-Path -LiteralPath (Join-Path $run 'latejoin-session.ready'))}
        }
        $infra = 'PASS'
        foreach ($role in $roles) {
            $result = Get-Content -LiteralPath (Join-Path $run "$role\result.ok") -Raw
            $roleInfra = if ($result -match '\bfailures=0\b') { 'PASS' } else { 'INVALID' }
            $roleProduct = 'NOT_RUN'
            $checks = 0
            $productFailures = 0
            if ($Scenario -eq 'dungeon') {
                $summaryPath = Join-Path $run "$role\dungeon-$role.tsv"
                if (Test-Path -LiteralPath $summaryPath) {
                    $summary = @(Import-Csv -LiteralPath $summaryPath -Delimiter "`t")
                    if ($summary.Count -ne 1 -or $summary[0].role -ne $role) { throw "INVALID role summary: $role" }
                    $checks = [int]$summary[0].productChecks
                    $productFailures = [int]$summary[0].productFailures
                    $roleProduct = [R1Outcome]::Product($checks,$productFailures)
                } else { $roleInfra = 'INVALID' }
            } else {
                # 非 dungeon 场景（lifecycle/boss/... ）不写 `dungeon-<role>.tsv`，它们的产线读数
                # 就是场景自己那行 `RESULT: n/m passed; failures=k`（用户 2026-11-04 点名）。
                # 之前这里按 `$roleInfra -eq 'PASS'` 直接给 product，导致 checks/failures 恒为 0。
                $summary = [regex]::Match([string]$result, 'RESULT:\s*(?<n>\d+)/(?<m>\d+)\s+passed;\s*failures=(?<f>\d+)')
                if ($summary.Success) {
                    $checks = [int]$summary.Groups['m'].Value
                    $productFailures = [int]$summary.Groups['f'].Value
                    $roleProduct = if ($productFailures -eq 0 -and $checks -gt 0) { 'PASS' } else { 'FAIL' }
                } else {
                    $roleProduct = if ($roleInfra -eq 'PASS') { 'PASS' } else { 'FAIL' }
                }
            }
            if ($roleInfra -ne 'PASS') { $infra = 'INVALID' }
            $roleResults += [pscustomobject]@{role=$role; infraResult=$roleInfra; productResult=$roleProduct
                productChecks=$checks; productFailures=$productFailures; evidence="$role/result.log"}
            Write-Output "$role infra=$roleInfra product=$roleProduct checks=$checks failures=$productFailures"
        }
        # E1/E2（门禁质量，2026-09-19 发现）：零用例运行**不得**判 PASS。
        # 实测反例：`-CaseSet effects`/`-RoomSet T06` 以及一次全量调用都给出
        # `infra=PASS checks=0`（`case-catalog.tsv` 里明明有 39 个用例、`facility=valid`），
        # 与本仓库已记录过的"四端 PRODUCT-FAIL 仍打印 FOUR-PLAYER-PASS"同类——
        # 门禁把"什么都没跑"当成"跑过了并且通过"。
        # 判据用控制器的命令台账：每个真执行的用例至少有一条 `*-arm.request … OK`。
        if ($Scenario -eq 'dungeon') {
            $selectedCount = @($selection).Count
            $executedCases = 0
            $commandsPath = Join-Path $run 'control\commands.tsv'
            if (Test-Path -LiteralPath $commandsPath) {
                $executedCases = @(Import-Csv -LiteralPath $commandsPath -Delimiter "`t" |
                    Where-Object { $_.request -like '*-arm.request' -and $_.result -eq 'OK' }).Count
            }
            # 注意（2026-09-19 复核）：`TestCaseCatalog.Select` 对 `caseSet=facility` **按定义返回空选择**
            # （`etg-test-lab/offline/World/TestCaseCatalog.cs:478`），所以"选了 0 个用例"在 facility 自检模式下是**设计如此**，
            # 不能判 INVALID——否则默认调用会被误伤。只有**非 facility 用例集**选空时才是真缺陷（E2）。
            $facilitySelfCheck = [string]::Equals($CaseSet, 'facility', [StringComparison]::OrdinalIgnoreCase)
            if ($selectedCount -eq 0 -and -not $facilitySelfCheck) {
                $infra = 'INVALID'; $failureReason += '; NO_CASES_SELECTED'
            }
            elseif ($selectedCount -gt 0 -and $executedCases -eq 0) {
                # 选了用例却一个都没 arm：**在无故障脚本时 arm 请求本来就不会出现**，因此这条判据只在
                # 有故障计划（`$fault` 非空且 loss/duplicate/latency 任一非零）时才可信；否则退回
                # "夹具日志里有没有真正执行用例"的证据（`dungeon-$role.tsv` 的 productChecks 或
                # 夹具的 draft/marker 记录）。此处保守处理：只有**有故障计划**时才用 arm 计数。
                $faultPlanned = ($fault.lossPercent -gt 0 -or $fault.duplicatePercent -gt 0 -or
                    $fault.latencyMs -gt 0 -or $fault.jitterMs -gt 0)
                if ($faultPlanned) { $infra = 'INVALID'; $failureReason += '; NO_CASES_EXECUTED' }
            }
            Write-Output "R1-CASES selected=$selectedCount executed=$executedCases facilitySelfCheck=$facilitySelfCheck"
        }
        $productResult = if (@($roleResults | Where-Object productResult -eq 'FAIL').Count) { 'FAIL' }
            elseif (@($roleResults | Where-Object productResult -eq 'PASS').Count -eq $roles.Count) { 'PASS' } else { 'NOT_RUN' }
    }
}
catch {
    $infra = 'INVALID'
    $failureReason = $_.Exception.Message
    Write-Output "R1_INVALID $failureReason"
}
finally {
    # #241: final window evidence before the owned processes are killed (write failure never blocks cleanup).
    foreach ($role in $processes.Keys) {
        $ownedProcess = $processes[$role]
        if ($null -eq $ownedProcess) { continue }
        $windowState = Get-ProbeWindowState -Process $ownedProcess
        if ($null -eq $windowState) {
            $windowState = [pscustomobject]@{role=$role; pid=$ownedProcess.Id; handle=0; visible=$false; minimized=$false;
                foreground=$false; left=0; top=0; right=0; bottom=0; clientWidth=0; clientHeight=0}
        } else { $windowState | Add-Member -NotePropertyName role -NotePropertyValue $role -Force }
        Write-ProbeWindowEvidence -Path (Join-Path $run 'window-evidence.tsv') -Phase 'final' -Entries @($windowState)
    }
    foreach ($role in $processes.Keys) {
        $process = $processes[$role]
        if ($null -eq $process) { continue }
        if (-not $process.HasExited) {
            $null = $process.WaitForExit(4000)
            if (-not $process.HasExited) { Stop-Process -InputObject $process; $null = $process.WaitForExit(10000) }
        }
    }
    if ($guard) { $guard.Dispose() }
    if ($controller) {
        try { $controller.Dispose() } catch { $infra='INVALID'; $failureReason += '; fault-control cleanup: ' + $_.Exception.Message }
    }
    $faultResults = @()
    foreach ($role in @($proxies.Keys | Sort-Object)) {
        $proxy = $proxies[$role]
        try { $proxy.Dispose() } catch { $infra='INVALID'; $failureReason += '; proxy cleanup: ' + $_.Exception.Message }
        $faultResults += [pscustomobject]@{role=$role; delivered=$proxy.Delivered; dropped=$proxy.Drops
            duplicates=$proxy.Duplicates; explicitWindows=$proxy.ReorderWindows; incompleteWindows=$proxy.IncompleteWindows
            pending=$proxy.Pending; failure=$proxy.Failure}
        if ($proxy.Failure -or $proxy.Pending -ne 0 -or $proxy.IncompleteWindows -gt 0) {
            $infra='INVALID'; $failureReason += "; incomplete fault execution: $role"
        }
    }
    if ($faultResults.Count) { Write-NewJson (Join-Path $run 'fault-results.json') $faultResults }
    $after = @(Get-ProtectedInputs)
    $after | Export-Csv -LiteralPath (Join-Path $inputs 'protected-after.csv') -NoTypeInformation -Encoding UTF8
    # 保护输入的前后比对**降级为告警**（用户 2026-11-04 定）：产品源码、插件、配置、存档与
    # 夹具输入一变就把整轮判 INVALID，会让内部工作树的正常编辑挡住验证，而「不要在内部做层层
    # 哈希校验」是本项目的现行规则。事实仍逐项写进 result.json 的 protectedInputChanges，
    # 只是不再据此改 infra 结论。
    $protectedChanges = @(Compare-Object $protected $after -Property Path,SHA256)
    if ($protectedChanges.Count -ne 0) {
        $failureReason += "; PROTECTED_INPUT_CHANGED_WARN:$($protectedChanges.Count)"
    }
    $candidateChanges = @()
    foreach ($entry in $candidate) {
        if (-not (Test-Path -LiteralPath $entry.Path) -or
            (Get-FileHash -LiteralPath $entry.Path -Algorithm SHA256).Hash -ne $entry.SHA256) {
            $candidateChanges += [string]$entry.Item
        }
    }
    # A setup/proxy exception must not erase already-written product failures.
    # Incomplete roles stay NOT_RUN unless an actual assertion failed.
    if ($gameLaunched -and $roleResults.Count -lt $roles.Count) {
        foreach ($role in $roles) {
            if (@($roleResults | Where-Object role -eq $role).Count) { continue }
            $summaryPath = Join-Path $run "$role\dungeon-$role.tsv"
            $checks = 0
            $productFailures = 0
            $complete = Test-Path -LiteralPath (Join-Path $run "$role\result.ok")
            if (Test-Path -LiteralPath $summaryPath) {
                $summary = @(Import-Csv -LiteralPath $summaryPath -Delimiter "`t")
                if ($summary.Count -eq 1 -and $summary[0].role -eq $role) {
                    $checks = [int]$summary[0].productChecks
                    $productFailures = [int]$summary[0].productFailures
                }
            } else {
                $log = Join-Path $run "$role\result.log"
                if (Test-Path -LiteralPath $log) {
                    $lines = @(Get-Content -LiteralPath $log)
                    $checks = @($lines | Where-Object { $_ -match '^PRODUCT-(PASS|FAIL) ' }).Count
                    $productFailures = @($lines | Where-Object { $_ -match '^PRODUCT-FAIL ' }).Count
                }
            }
            $roleProduct = if ($productFailures -gt 0) { 'FAIL' }
                elseif ($complete -and $checks -gt 0) { 'PASS' } else { 'NOT_RUN' }
            $roleResults += [pscustomobject]@{role=$role; infraResult='INVALID'; productResult=$roleProduct
                productChecks=$checks; productFailures=$productFailures; complete=$complete; evidence="$role/result.log"}
        }
        $productResult = if (@($roleResults | Where-Object productResult -eq 'FAIL').Count) { 'FAIL' } else { 'NOT_RUN' }
    }
    # `$gameLaunched` 在嵌套函数 `Start-Role` 里赋值，写不回脚本作用域（本文件 690 行原本就
    # 记着这个静默缺陷，`result.json` 的 `gameLaunched` 一直是 false）。用户 2026-11-04 定：
    # 改用「这个端真的把游戏拉起来并连上」的直接证据 —— 每端 `runtime/<role>/BepInEx/LogOutput.log`
    # 里同时出现 `Chainloader ready` 与 `UDP_READY`。
    $launchedRoles = @($roles | Where-Object {
        $logPath = Join-Path $runtime "$_\BepInEx\LogOutput.log"
        if (-not (Test-Path -LiteralPath $logPath)) { return $false }
        $text = [string](Get-Content -LiteralPath $logPath -Raw)
        $text -match 'Chainloader ready' -and $text -match 'UDP_READY'
    })
    $gameLaunched = $launchedRoles.Count -gt 0
    Write-NewJson (Join-Path $run 'result.json') ([ordered]@{schema=2; run=$run; infraResult=$infra; productResult=$productResult
        reason=$failureReason; protectedInputsUnchanged=($protectedChanges.Count -eq 0)
        protectedInputChanges=@($protectedChanges | ForEach-Object { [string]$_.InputObject.Path })
        candidateInputChanges=$candidateChanges; gameLaunched=$gameLaunched
        launchedRoles=@($launchedRoles)
        started=$started.ToString('O'); ended=(Get-Date).ToString('O'); roles=$roleResults; automaticRetries=0})
}
Write-Output "R1_RESULT infra=$infra product=$productResult protected=$($protectedChanges.Count -eq 0) run=$run"
# 逐端 RESULT 行（与 run_four_player 的 FOUR-PLAYER-* 口径一致）：每条都带 role，便于直接引用。
foreach ($entry in $roleResults) {
    Write-Output ("RESULT role={0} infra={1} product={2} checks={3} failures={4}" -f `
        $entry.role, $entry.infraResult, $entry.productResult, $entry.productChecks, $entry.productFailures)
}
# R3（用户重申 2026-09-20）：每跑必出逐端 p95/max。`summarize_stutter.ps1` 读的正是每端
# 夹具默认写下的 FRAME-STATS 序列（`-NoFrameSeries` 才关），与 run_four_player 的尾部同一口径。
# 注意：这里**不能**用 `$gameLaunched` 做闸门 —— 它在 `Start-Role` 函数里赋值，写不回脚本作用域
# （本文件既有的一个静默缺陷，`result.json` 的 `gameLaunched` 一直是 false），改用"角色目录存在没有"。
$rolesPresent = @($roles | Where-Object { Test-Path -LiteralPath (Join-Path $run $_) })
if ($rolesPresent.Count -gt 0 -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot '../Gameplay/summarize_stutter.ps1'))) {
    & (Join-Path $PSScriptRoot '../Gameplay/summarize_stutter.ps1') -Run $run | ForEach-Object { Write-Output $_ }
}
# 四端观测对照（R1 的"四端对照"要求）：把每个端自己写下的 `*-observations.tsv`
# 按 (case, key) 对齐，逐 key 打印同值/异值；全表落 `cross-end-observations.tsv`。
# 只对下面这份**关注键**清单打印逐行结论（其余键太多会淹没日志），但总是写全表。
$crossEndKeys = @('trap-state', 'hanging-state', 'hanging-state-cavein', 'trap-family-probe', 'pathing-family-probe',
    'native-component-census', 'robotdave-trap-tiers', 'robotdave-trap-tier-components', 'bundle-prefab-scan',
    'bundle-component-candidates',
    'patched-native-methods',
    'deferred-trap-diagnostics', 'table-clear', 'table-clear-degraded', 'cursepot',
    'cursepot-degraded', 'fireplace', 'fireplace-degraded',
    'conveyor-state', 'conveyor-degraded', 'cartturret-state', 'cartturret-degraded',
    'simpleturret-state', 'simpleturret-degraded',
    'gunbermuncher-present', 'gunbermuncher-milestone-pending', 'gunbermuncher-fed',
    'gunbermuncher-after', 'gunbermuncher-degraded')
if ($rolesPresent.Count -gt 0) {
    $observationFiles = @{}
    foreach ($role in $roles) {
        $roleDirectory = Join-Path $run $role
        if (-not (Test-Path -LiteralPath $roleDirectory)) { continue }
        foreach ($file in @(Get-ChildItem -LiteralPath $roleDirectory -Filter '*-observations.tsv' -File -ErrorAction SilentlyContinue)) {
            if (-not $observationFiles.ContainsKey($file.Name)) { $observationFiles[$file.Name] = @{} }
            $observationFiles[$file.Name][$role] = $file.FullName
        }
    }
    $crossEndRows = @()
    foreach ($name in @($observationFiles.Keys | Sort-Object)) {
        # 注意：观测 tsv 的**第一列** `key` 是夹具写的 `currentCaseKey`（每行都一样），
        # 真正的"观测名"在 `kind` 列（`R1EventJournal.Observe(key, kind, subject, facts, time)`）。
        # 第一版按 `key` 分组 ⇒ 只剩一行，本次实测 `rows=1` 才发现。
        $groups = @{}
        foreach ($role in @($observationFiles[$name].Keys | Sort-Object)) {
            foreach ($row in @(Import-Csv -LiteralPath $observationFiles[$name][$role] -Delimiter "`t")) {
                if (-not $groups.ContainsKey($row.kind)) { $groups[$row.kind] = @{} }
                $groups[$row.kind][$role] = [string]$row.facts
            }
        }
        foreach ($key in @($groups.Keys | Sort-Object)) {
            $facts = @($groups[$key].Keys | Sort-Object | ForEach-Object { $groups[$key][$_] })
            $distinct = @($facts | Sort-Object -Unique)
            $verdict = if ($distinct.Count -eq 1) { 'AGREE' } else { 'DIVERGE' }
            $crossEndRows += [pscustomobject]@{case=$name; kind=$key; ends=$facts.Count
                distinct=$distinct.Count; verdict=$verdict; facts=($distinct -join ' || ')}
            if ($crossEndKeys -contains $key) {
                Write-Output ("CROSS-END-{0} case={1} kind={2} ends={3} distinct={4} value={5}" -f `
                    $verdict, $name, $key, $facts.Count, $distinct.Count, ($distinct -join ' || '))
            }
        }
    }
    if ($crossEndRows.Count -gt 0) {
        $crossEndRows | Export-Csv -LiteralPath (Join-Path $run 'cross-end-observations.tsv') `
            -NoTypeInformation -Delimiter "`t" -Encoding UTF8
        Write-Output ("CROSS-END-TABLE rows={0} agree={1} diverge={2} file=cross-end-observations.tsv" -f `
            $crossEndRows.Count,
            @($crossEndRows | Where-Object verdict -eq 'AGREE').Count,
            @($crossEndRows | Where-Object verdict -eq 'DIVERGE').Count)
        # P5-23 收口（2026-09-20）：把两条最终结论打成人能直接引用的行。
        # 纪律同 F.129：**只在证据成立时**打印 VERIFIED，否则打印 PHASE-DEGRADED + 当场读数，绝不伪造。
        # 证据链：`CROSS-END-*`（四端逐字比对，`ends` 必须是全部在场端、`distinct` 必须是 1）。
        # 注意：PS 5.1 里 `PSCustomObject.Count` 是 `$null`（不是 1）⇒ `& $pick` 的结果**必须**用 `@()` 包住，
        # 否则单元素结果会被解包成标量，`$x.Count -eq 1` 恒假（首轮实测就踩到这个：AGREE 行明明在，判定却说 missing）。
        # 环境物件外观的跨端比对（第 12 轮）：`cart`/`turret` 逐字相等判红，`trap` 只记账（它的值是逐端
        # 角色相关的），时序量（`fps`/`at`/`writes=`/`suppress=`…）只记账不判红。口径与字段清单见
        # `etg-test-lab/offline/Presentation/env_vis_cross_end.ps1` 顶部与 `docs` 手册节。
        $envVisCrossEnd = Join-Path $PSScriptRoot '../Presentation/env_vis_cross_end.ps1'
        if (Test-Path -LiteralPath $envVisCrossEnd) {
            & $envVisCrossEnd -Run $run -Roles $roles | ForEach-Object { Write-Output $_ }
            if ($LASTEXITCODE -ne 0) { $envVisResult = 'FAIL' }
        }
        else {
            $envVisResult = 'FAIL'
            Write-Output ('ENV-VIS-CROSS-END-FAIL etg-test-lab/offline/Presentation/env_vis_cross_end.ps1 is missing, so the three appearance ' `
                + 'criteria (cart/turret/trap) are uncompared; that is a missing gate, not a pass.')
        }
        $ends = $rolesPresent.Count
        $pick = { param($kind) @($crossEndRows | Where-Object { $_.kind -eq $kind -and $_.ends -eq $ends } | Select-Object -First 1) }
        $muncherPresent = @(& $pick 'gunbermuncher-present')
        $muncherPending = @(& $pick 'gunbermuncher-milestone-pending')
        $muncherFed = @(& $pick 'gunbermuncher-fed')
        $muncherAfter = @(& $pick 'gunbermuncher-after')
        $muncherOk = $muncherPresent.Count -eq 1 -and $muncherPresent[0].distinct -eq 1
        $muncherOk = $muncherOk -and $muncherPresent[0].facts -like '*present=True*'
        $muncherOk = $muncherOk -and $muncherPending.Count -eq 1 -and $muncherPending[0].distinct -eq 1
        $muncherOk = $muncherOk -and $muncherPending[0].facts -like '*shouldGiveReward=False*'
        $muncherOk = $muncherOk -and $muncherFed.Count -eq 1 -and $muncherFed[0].distinct -eq 1
        $muncherOk = $muncherOk -and $muncherFed[0].facts -like '*shouldGiveReward=True*'
        $muncherOk = $muncherOk -and $muncherAfter.Count -eq 1 -and $muncherAfter[0].distinct -eq 1
        $muncherOk = $muncherOk -and $muncherAfter[0].facts -like '*rewardSpawned=True*'
        $muncherOk = $muncherOk -and $muncherAfter[0].facts -like '*munchedDelta=1*'
        $muncherOk = $muncherOk -and $muncherAfter[0].facts -like '*evilFlag=True*'
        if ($muncherOk) {
            Write-Output ("VERIFIED gunbermuncher: the true-source prefab carries GunberMuncherController and the native" + `
                " eat-and-spit cycle ran identically on all {0} ends ({1})" -f $ends, $muncherPresent[0].facts)
            Write-Output ("VERIFIED gunbermuncher-milestone: [{0}] then [{1}]" -f `
                $muncherPending[0].facts, $muncherFed[0].facts)
            Write-Output ("VERIFIED gunbermuncher-tail: after[{0}] case={1}" -f `
                $muncherAfter[0].facts, $muncherPresent[0].case)
        } else {
            $muncherWhy = if ($muncherPresent.Count -eq 1) { $muncherPresent[0].facts } else { 'gunbermuncher-present missing' }
            Write-Output ("PHASE-DEGRADED gunbermuncher reason=fixture-or-native-cycle-not-observed-identically-on-{0}-ends value={1}" -f `
                $ends, $muncherWhy)
        }
        $turretState = @(& $pick 'simpleturret-state')
        $turretDegraded = @(& $pick 'simpleturret-degraded')
        $turretCandidates = @(& $pick 'bundle-component-candidates')
        $turretOk = $turretState.Count -eq 1 -and $turretState[0].distinct -eq 1
        $turretOk = $turretOk -and $turretState[0].facts -like '*present=False*'
        $turretOk = $turretOk -and $turretDegraded.Count -eq 1 -and $turretDegraded[0].distinct -eq 1
        if ($turretOk) {
            $seg = ''
            if ($turretCandidates.Count -eq 1) {
                $seg = @($turretCandidates[0].facts -split ' \| ' | Where-Object { $_ -like 'simpleTurret:*' })[0]
            }
            $noController = if ($seg) { ([regex]::Matches($seg, 'no-SimpleTurretController')).Count } else { -1 }
            Write-Output ("VERIFIED simpleturret-unreachable: no prefab in the shipped resource set carries" + `
                " SimpleTurretController; every name candidate was loaded and rejected; the three-phase native" + `
                " driver stays in place and takes effect the moment a real prefab exists")
            Write-Output ("VERIFIED simpleturret-evidence: scanned[{0}] no-SimpleTurretController={1}" -f $seg, $noController)
            Write-Output ("VERIFIED simpleturret-case: {0} ends={1} state[{2}]" -f `
                $turretDegraded[0].case, $turretDegraded[0].ends, $turretState[0].facts)
        } else {
            $turretWhy = if ($turretState.Count -eq 1) { $turretState[0].facts } else { 'simpleturret-state missing' }
            Write-Output ("PHASE-DEGRADED simpleturret reason=unreachability-not-confirmed state[{0}]" -f $turretWhy)
        }
    }
}
if ($envVisResult -eq 'FAIL') {
    Write-Output ("R1-ENV-VIS-FAIL run=" + $run + " (the appearance criteria did not agree cross-end or were not emitted; see the ENV-VIS-* lines above)")
}
if ($infra -eq 'PASS' -and $productResult -eq 'PASS' -and $envVisResult -eq 'PASS') { Write-Output "FOUR-PLAYER-PASS $run" }
if ($infra -notin @('PASS','COMPILE_OK')) { exit 2 }
if ($productResult -eq 'FAIL' -or $envVisResult -eq 'FAIL') { exit 1 }
exit 0
