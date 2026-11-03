#requires -Version 7.0
# Dedicated native wrapper for one admitted projectile instance (tests/projectile-instances/<id>.json).
# g168: the red shotgun entry (issue #36, parent #23). It keeps the same safety gates as the
# bashellisk wrapper: private source-bound manifest, formal save backup plus after-audit, real child
# exit code, remaining process receipt, and a two-peer world-ID/identity check. The graphics-threading
# single-thread switch remains a motion diagnostic only.
#
# The single volley (default) and the full 64-volley pressure run (WaveMode script-overlap)
# both use this entry; Performance omits detailed trajectory rows on both peers and never reduces
# the original five-shot volleys or normal damage/collision/effects.
[CmdletBinding()]
param(
    [ValidateSet('red-shotgun-spread')][string]$Instance = 'red-shotgun-spread',
    [string]$Out,
    [string]$ProductPath,
    [ValidateRange(5,90)][int]$Seconds = 15,
    [ValidateSet('Motion','Performance')][string]$Measurement = 'Motion',
    [ValidateSet('default','single')][string]$GraphicsThreading = 'default',
    [ValidateSet('legacy','script-overlap')][string]$WaveMode = 'legacy'
)
$ErrorActionPreference = 'Stop'
if ($Measurement -eq 'Performance' -and $WaveMode -ne 'script-overlap') {
    throw 'Performance requires the real overlapping 64-volley load.'
}
if ($GraphicsThreading -ne 'default' -and $Measurement -ne 'Motion') {
    throw 'GraphicsThreading single is admitted only as a motion diagnostic.'
}
$project = Split-Path $PSScriptRoot -Parent
$instancePath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "projectile-instances\$Instance.json"))
if (-not $instancePath.StartsWith($PSScriptRoot + '\projectile-instances\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Instance record escaped the instance test directory.'
}
$instanceCaseSha256 = (Get-FileHash -LiteralPath $instancePath).Hash
$instanceCase = Get-Content -LiteralPath $instancePath -Raw | ConvertFrom-Json
if ((Get-FileHash -LiteralPath $instancePath).Hash -cne $instanceCaseSha256) {
    throw 'Instance record changed while reading admission.'
}
if ($instanceCase.schema -ne 1 -or $instanceCase.issue_id -lt 1 -or -not $instanceCase.native_entry -or
    $instanceCase.native_entry.admitted -ne $true) {
    throw 'Instance record does not admit a native entry.'
}
# The volley size is the single value the run really fires with: it comes from the admitted instance
# record and is used both for the runner argv (-ProjectileCount) and for the peer identity check.
# g173: the argv previously referenced an unbound $VolleySize, so the runner never received a count.
$volleySize = [int]$instanceCase.native_entry.volley_size
if ($volleySize -lt 1) { throw "Admitted instance record has no usable volley size: $volleySize" }
if (-not $Out) { throw 'A fresh build child is required with -Out.' }
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { throw 'Verified PowerShell 7 is unavailable.' }
foreach ($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')) {
    [Environment]::SetEnvironmentVariable($name,$null,'Process')
}
$receipt = [ordered]@{
    schema=1; instance=$Instance; case=$Instance; issue=$instanceCase.issue_id; mode='Native'; status='INCOMPLETE'
    instanceCase=$instancePath; instanceCaseSha256=$instanceCaseSha256
    wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    head=(git -C $project rev-parse HEAD); startedAt=(Get-Date).ToString('o')
    measurement=$Measurement; seconds=$Seconds; targetFrameRate=60
    volleySize=$volleySize; waveMode=$WaveMode
    requestedGraphicsThreading=$GraphicsThreading
    nativeDiagnostic=($GraphicsThreading -ne 'default')
    diagnosticScope=if ($GraphicsThreading -ne 'default') {
        'single-variable-graphics-threading-motion-observation; not a default-performance acceptance label'
    } else { 'original red shotgun observation; final issue verdict requires all ticket evidence' }
    defaultPerformanceEligible=($Measurement -eq 'Performance' -and $GraphicsThreading -eq 'default')
    nativeIsolationVerified=$false; issueClosureEligible=$false; peerIdMatch=$false
    # g168: this wrapper always asks for the deterministic fixture arena; both ends must prove it.
    arenaRequested=$false; arenaIdentityMatch=$false
    # The volley schedule the run really produced, read back from the host evidence.
    volleysDispatched=$null; spreadMatch=$null; spreadDirectionMatch=$null
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
if (-not $ProductPath) { throw 'A source-bound -ProductPath is required.' }
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$receipt.productPath = $ProductPath
$receipt.productSha256 = (Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    throw 'ProductPath must match a successful source-bound private build manifest.'
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or
    $manifest.retained.state -cne 'RETAINED' -or $manifest.retained.path -ine $ProductPath -or
    $manifest.retained.sha256 -cne $receipt.productSha256) {
    throw 'ProductPath must match a successful source-bound private build manifest.'
}
$receipt.productManifest = @{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash
    sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
$null = New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup = Join-Path $Out 'formal-save-backup'
$null = New-Item -ItemType Directory -Path $backup
$before = @(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
$native = Join-Path $Out 'native'

# A/B world-ID and identity check. The host fires five real bullets per volley, so the host's real
# host world IDs must exactly equal the client's observed replica IDs (set equality), and both ends
# must self-declare the same instance/issue/role. The volley count and the aimed/relative geometry
# are validated from the real evidence fields, not from this wrapper's request.
function Assert-NativePeerIdentity {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Native, [Parameter(Mandatory)][string]$Instance,
        [Parameter(Mandatory)][int]$Issue, [Parameter(Mandatory)][int]$VolleySize,
        [Parameter(Mandatory)][System.Collections.IDictionary]$Receipt)
    $Receipt.peerIdMatch = $false
    try {
        $hostEvidence = Get-Content -LiteralPath (Join-Path $Native 'A\projectile-instance.json') -Raw | ConvertFrom-Json
        $clientEvidence = Get-Content -LiteralPath (Join-Path $Native 'B\projectile-instance.json') -Raw | ConvertFrom-Json
        if ($hostEvidence.schema -ne 1 -or $clientEvidence.schema -ne 1 -or
            $hostEvidence.instanceId -cne $Instance -or $clientEvidence.instanceId -cne $Instance -or
            $hostEvidence.role -cne 'A' -or $clientEvidence.role -cne 'B' -or
            $hostEvidence.issue -ne $Issue -or $clientEvidence.issue -ne $Issue) {
            throw 'Native instance evidence identity mismatch between peers.'
        }
        if ($hostEvidence.bullets -isnot [array] -or $clientEvidence.replicas -isnot [array]) {
            throw 'Native instance evidence is missing its structured projectile arrays.'
        }
        foreach ($peer in @($hostEvidence, $clientEvidence)) {
            if ($peer.checks -isnot [array] -or $peer.checks.Count -eq 0 -or
                @($peer.checks | Where-Object { $_.passed -cne $true }).Count -ne 0) {
                throw 'Native instance evidence is missing checks or reports failed checks.'
            }
        }
        # g201 (#36): the expected load comes from the PLAN, not from whatever the host happened to
        # dispatch. Deriving `expected` from volleyCount made a short run self-consistent (63 volleys
        # -> 315 bullets -> "match") and hid the real defect (606 volleys against a 320-bullet plan
        # read as "volleyCount=606, captured=3030, no mismatch"). The three numbers must all agree:
        # planned (requestedVolleys) == requested (requestedCount / volleySize) == dispatched.
        $requestedVolleys = [int]$hostEvidence.requestedVolleys
        $volleys = [int]$hostEvidence.volleyCount
        $dispatchedVolleys = [int]$hostEvidence.volleysDispatched
        if ($requestedVolleys -lt 1) {
            throw "Native host evidence publishes no planned volley count: requestedVolleys=$requestedVolleys"
        }
        if ($volleys -ne $requestedVolleys -or $dispatchedVolleys -ne $requestedVolleys) {
            throw ("Native host volley count disagrees with its own plan: planned=$requestedVolleys " `
                + "requestedVolleys=$requestedVolleys volleyCount=$volleys volleysDispatched=$dispatchedVolleys")
        }
        $expectedBullets = $requestedVolleys * $VolleySize
        if ($hostEvidence.bullets.Count -ne $expectedBullets -or $clientEvidence.replicas.Count -ne $expectedBullets) {
            throw ("Native volley size mismatch: planned=$requestedVolleys expected=$expectedBullets " `
                + "hostBullets=$($hostEvidence.bullets.Count) clientReplicas=$($clientEvidence.replicas.Count) " `
                + "volleySize=$VolleySize")
        }
        # The original aimed geometry must be present and match -12/-6/0/6/12 at speed 5.
        $angles = @($hostEvidence.aimedRelativeAnglesDegrees)
        if ($angles.Count -ne $VolleySize) {
            throw "Native host evidence has no $VolleySize aimed relative angles: got $($angles.Count)"
        }
        for ($i = 0; $i -lt $VolleySize; $i++) {
            $expected = ($i - [int]($VolleySize / 2)) * 6
            if ([double]$angles[$i] -ne [double]$expected) {
                throw "Native host aimed angle $i is $($angles[$i]), expected $expected"
            }
        }
        if ([double]$hostEvidence.aimedSpeed -ne 5 -or [double]$clientEvidence.aimedSpeed -ne 5) {
            throw "Native aimed speed is not 5: host=$($hostEvidence.aimedSpeed) client=$($clientEvidence.aimedSpeed)"
        }
        $hostIds = @($hostEvidence.bullets | ForEach-Object { [uint32]$_.worldId } | Sort-Object -Unique)
        $clientIds = @($clientEvidence.replicas | ForEach-Object { [uint32]$_.worldId } | Sort-Object -Unique)
        $Receipt.hostWorldIds = $hostIds
        $Receipt.clientWorldIds = $clientIds
        if ($hostIds.Count -ne $expectedBullets -or $clientIds.Count -ne $expectedBullets -or
            $hostIds -contains 0 -or $clientIds -contains 0 -or
            (Compare-Object -ReferenceObject $hostIds -DifferenceObject $clientIds)) {
            throw "Native instance world IDs differ between peers: A=$($hostIds -join ',') B=$($clientIds -join ',')"
        }
        # All three published counts are recorded on the receipt, so a later reader never has to
        # re-derive them (and cannot mistake "what happened" for "what was planned").
        $Receipt.requestedVolleys = $requestedVolleys
        $Receipt.volleysDispatched = $dispatchedVolleys
        $Receipt.volleyCount = $volleys
        $Receipt.expectedBullets = $expectedBullets
        $Receipt.peerIdMatch = $true
    } catch {
        $Receipt.status = 'FAIL_PEER_IDENTITY'
        $Receipt.peerIdentityError = $_.Exception.Message
        throw
    }
}

# g168 场地身份核对：与 bashellisk 入口共用同一个确定性空场地（T00ARENA33，冻结几何）。两路
# 原生入口都**总是**申请它，所以两端都必须自证"测量房就是夹具自己造的原型，且是真实生成的入口房"，
# 并给出同一个布局索引；缺字段/为假一律判红，绝不当成"跳过检查"。
function Assert-NativeArenaIdentity {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Native, [Parameter(Mandatory)][string]$Instance,
        [Parameter(Mandatory)][System.Collections.IDictionary]$Receipt)
    $Receipt.arenaRequested = $false
    $Receipt.arenaIdentityMatch = $false
    try {
        $hostEvidence = Get-Content -LiteralPath (Join-Path $Native 'A\projectile-instance.json') -Raw | ConvertFrom-Json
        $clientEvidence = Get-Content -LiteralPath (Join-Path $Native 'B\projectile-instance.json') -Raw | ConvertFrom-Json
        foreach ($peer in @($hostEvidence, $clientEvidence)) {
            if ($peer.instanceId -cne $Instance) {
                throw 'Native instance evidence does not belong to the admitted instance.'
            }
            foreach ($name in @('arenaRequested', 'arenaIdentityOk', 'arenaEntrance')) {
                $field = $peer.PSObject.Properties[$name]
                if ($null -eq $field -or $field.Value -isnot [bool]) {
                    throw "Native arena field '$name' must be a JSON boolean."
                }
            }
            foreach ($name in @('arenaRoomIndex', 'arenaPrototypeIndex', 'arenaOpenCells', 'arenaTotalCells')) {
                $field = $peer.PSObject.Properties[$name]
                if ($null -eq $field -or
                    ($field.Value -isnot [int] -and $field.Value -isnot [long]) -or
                    $field.Value -lt 0 -or $field.Value -gt [int]::MaxValue) {
                    throw "Native arena field '$name' must be a nonnegative JSON integer."
                }
            }
            if ($peer.arenaRequested -ne $true) {
                throw 'Native instance evidence does not report the requested deterministic fixture arena.'
            }
            if ($peer.arenaIdentityOk -ne $true -or $peer.arenaEntrance -ne $true) {
                throw ("Native instance evidence reports a room that is not the fixture arena entrance " `
                    + "(role=$($peer.role) arenaIdentityOk=$($peer.arenaIdentityOk) arenaEntrance=$($peer.arenaEntrance) " `
                    + "problem=$($peer.arenaProblem)).")
            }
            if ($peer.arenaIdentity -isnot [string] -or [string]::IsNullOrWhiteSpace($peer.arenaIdentity) -or
                $peer.arenaLayoutHash -isnot [string] -or $peer.arenaLayoutHash -cnotmatch '^[0-9A-F]{8}$' -or
                $peer.arenaLayoutHash -ceq '00000000') {
                throw ("Native instance evidence has no fixture arena identity or layout index " `
                    + "(role=$($peer.role) identity=$($peer.arenaIdentity) layout=$($peer.arenaLayoutHash)).")
            }
        }
        $pairs = @(
            @{ name = 'arenaIdentity'; host = $hostEvidence.arenaIdentity; client = $clientEvidence.arenaIdentity },
            @{ name = 'arenaLayoutHash'; host = $hostEvidence.arenaLayoutHash; client = $clientEvidence.arenaLayoutHash },
            @{ name = 'arenaRoomIndex'; host = [int]$hostEvidence.arenaRoomIndex; client = [int]$clientEvidence.arenaRoomIndex },
            @{ name = 'arenaPrototypeIndex'; host = [int]$hostEvidence.arenaPrototypeIndex; client = [int]$clientEvidence.arenaPrototypeIndex },
            @{ name = 'arenaOpenCells'; host = [int]$hostEvidence.arenaOpenCells; client = [int]$clientEvidence.arenaOpenCells },
            @{ name = 'arenaTotalCells'; host = [int]$hostEvidence.arenaTotalCells; client = [int]$clientEvidence.arenaTotalCells }
        )
        foreach ($pair in $pairs) {
            if ($pair.host -cne $pair.client) {
                throw ("Native fixture arena $($pair.name) differs between peers: A=$($pair.host) B=$($pair.client)")
            }
        }
        $Receipt.arenaRequested = $true
        $Receipt.arenaIdentity = $hostEvidence.arenaIdentity
        $Receipt.arenaLayoutHash = $hostEvidence.arenaLayoutHash
        $Receipt.arenaRoomIndex = [int]$hostEvidence.arenaRoomIndex
        $Receipt.arenaPrototypeIndex = [int]$hostEvidence.arenaPrototypeIndex
        $Receipt.arenaOpenCells = [int]$hostEvidence.arenaOpenCells
        $Receipt.arenaTotalCells = [int]$hostEvidence.arenaTotalCells
        $Receipt.arenaIdentityMatch = $true
    } catch {
        $Receipt.status = 'FAIL_ARENA_IDENTITY'
        $Receipt.arenaIdentityError = $_.Exception.Message
        throw
    }
}

try {
    $arguments = @('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$Instance,'-ProjectileInstanceArena','-ProjectileSeconds',$Seconds,
        '-ProjectileWaveMode',$WaveMode,'-ProjectileObservation',$Measurement,
        '-ProjectileCount',$volleySize,'-ProjectileFrameRate',60,'-OutputDirectory',$native,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading',$GraphicsThreading,'-ScreenshotCapture','unity','-TimeoutSeconds',300)
    & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit = $LASTEXITCODE
    $receipt.status = if ($LASTEXITCODE -eq 0) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } else { 'FAIL_NATIVE' }
    $nativeReceipt = Get-Content -LiteralPath (Join-Path $native 'result.json') -Raw | ConvertFrom-Json
    # `projectileInstanceCaseSha256` 自 7a9556e0 起在 runner 里恒为 $null，改成只比用例文件本身。
    $receipt.instanceInputMatch = (Get-FileHash -LiteralPath $instancePath).Hash -ceq $instanceCaseSha256
    if (-not $receipt.instanceInputMatch) {
        $receipt.status = 'FAIL_INSTANCE_INPUT'
        throw 'Native instance input differs from wrapper admission.'
    }
    if ($receipt.childExit -eq 0) {
        foreach ($peerRole in @('A','B')) {
            $summary = Get-Content -LiteralPath (Join-Path $native "$peerRole\red-shotgun-summary.json") -Raw | ConvertFrom-Json
            if ($summary.issue -ne 36 -or $summary.role -cne $peerRole -or $summary.instanceId -cne $Instance -or
                $summary.measurement -cne $Measurement -or $summary.capturedCount -ne $summary.requestedCount) {
                throw ("Red shotgun measurement identity or captured load differs " `
                    + "(role=$peerRole captured=$($summary.capturedCount) requested=$($summary.requestedCount))")
            }
            # g201 (#36): planned == requested == dispatched, and the bullet total is the plan times
            # the admitted five-shot volley. A peer that dispatched a different number of volleys than
            # it planned (measured: 606 against a 320-bullet plan) can no longer pass as "consistent".
            $plannedVolleys = [int]$summary.requestedVolleys
            $dispatchedVolleys = [int]$summary.volleysDispatched
            if ($plannedVolleys -lt 1 -or $dispatchedVolleys -ne $plannedVolleys -or
                [int]$summary.requestedCount -ne $plannedVolleys * $volleySize -or
                [int]$summary.plannedVolleySize -ne $volleySize) {
                throw ("Red shotgun volley plan disagrees with what was dispatched " `
                    + "(role=$peerRole planned=$plannedVolleys dispatched=$dispatchedVolleys " `
                    + "requestedCount=$($summary.requestedCount) volleySize=$($summary.plannedVolleySize)/$volleySize)")
            }
            if ($Measurement -eq 'Performance' -and
                ($summary.requestedCount -ne 320 -or $summary.trajectoryRows -ne 0 -or $plannedVolleys -ne 64)) {
                throw 'Performance must retain all 320 native bullets (64 real volleys) without detailed trajectory rows.'
            }
            # g202 (#36): the load-window frame distribution must really be produced. This entry used to
            # write loadFrames=0 with every percentile 0 on both axes, so the ticket's "frame cost and
            # stutter under the dense five-shot waves" question could not be answered from the run at all.
            # An empty window or a distribution that does not increase now fails here instead of being
            # published as a set of zeros that reads like a measurement.
            $loadFrames = [int]$summary.loadFrames
            $loadP50 = [double]$summary.loadP50Ms
            $loadP95 = [double]$summary.loadP95Ms
            $loadP99 = [double]$summary.loadP99Ms
            $loadMax = [double]$summary.loadMaximumMs
            if ($loadFrames -lt 1 -or $loadP50 -gt $loadP95 -or $loadP95 -gt $loadP99 -or $loadP99 -gt $loadMax) {
                throw ("Load-window frame distribution is missing or inconsistent " +
                    "(role=$peerRole loadFrames=$loadFrames p50=$loadP50 p95=$loadP95 p99=$loadP99 max=$loadMax)")
            }
        }
        Assert-NativePeerIdentity -Native $native -Instance $Instance -Issue $instanceCase.issue_id `
            -VolleySize $volleySize -Receipt $receipt
        Assert-NativeArenaIdentity -Native $native -Instance $Instance -Receipt $receipt
        $hostEvidence = Get-Content -LiteralPath (Join-Path $native 'A\projectile-instance.json') -Raw | ConvertFrom-Json
        $receipt.spreadMatch = @($hostEvidence.checks | Where-Object {
            $_.name -like '*original -12/-6/0/6/12 spread*' -and $_.passed -eq $true }).Count -eq 1
        $clientEvidence = Get-Content -LiteralPath (Join-Path $native 'B\projectile-instance.json') -Raw | ConvertFrom-Json
        $receipt.spreadDirectionMatch = @($clientEvidence.checks | Where-Object {
            $_.name -like '*same per-volley 6-degree spacing*' -and $_.passed -eq $true }).Count -eq 1
        if (-not ($receipt.spreadMatch -and $receipt.spreadDirectionMatch)) {
            $receipt.status = 'FAIL_SPREAD'
            throw 'Both peers must report the original volley spread check as passed.'
        }
    }
} catch {
    if ($receipt.status -in @('INCOMPLETE','NATIVE_OBSERVED_REVIEW_REQUIRED')) { $receipt.status = 'FAIL_WRAPPER' }
    $receipt.error = $_.Exception.ToString()
    throw
} finally {
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.backup = $backup
    $receipt.backupBytes = [long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.saveAudit = $audit
    $receipt.nativeRun = $native
    $receipt.saveChangesAuthorized = $true
    $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt = (Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
if ($receipt.childExit -ne 0) { throw 'Native instance failed; inspect the independent receipt.' }
$receipt | ConvertTo-Json -Depth 8
