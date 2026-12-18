function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = "Stop"
$Repo = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $Repo "build\EtgMultiplayerMod.dll"
if (-not (Test-Path $dll)) { throw "Missing $dll" }

$passed = 0
function Assert-True([bool]$cond, [string]$msg) {
    if (-not $cond) { throw "ASSERT FAILED: $msg" }
    $script:passed++
}

# 1. PlayerMeshes zero-alloc grow-only + childless non-tiled fast-path
$pmSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerPlayerMeshes.cs') -Raw
Assert-True ($pmSrc -match 'if \(!customBody && projectile\.transform\.childCount == 0\) continue;') "childless non-tiled bullets skip GetComponentsInChildren"
Assert-True ($pmSrc -match 'frame\.vertices\.Length < activeVertices') "ReadLocalPlayerMesh uses grow-only capacity"
Assert-True ($pmSrc -match 'for \(int i = 0; i < activeVertices; i\+\+\)') "ReadLocalPlayerMesh loops activeVertices, not full buffer capacity"

# 2. PastSceneVisual zero-alloc mesh/particle scratch buffers & MarkDynamic
$psvSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerPastSceneVisual.cs') -Raw
Assert-True ($psvSrc -match 'mesh\.MarkDynamic\(\);') "PastSceneVisual mesh marked dynamic"
Assert-True ($psvSrc -match 'scratchVertices\.Clear\(\);') "PastSceneVisual reuses scratch vertex lists"
Assert-True ($psvSrc -match 'mesh\.SetVertices\(scratchVertices\);') "PastSceneVisual uses zero-alloc mesh.SetVertices"
Assert-True ($psvSrc -match 'scratchParticles\.Length < count') "PastSceneVisual reuses particle scratch array"
Assert-True ($psvSrc -match 'string\[\] existing = target\.shaderKeywords;') "ApplyMaterial skips redundant empty shaderKeywords assignment"

# 3. MimicBeam UV epsilon clamp
$mbSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerMimicBeam.cs') -Raw
Assert-True ($mbSrc -match 'if \(u >= -0\.001f && u <= 1\.001f\) u = Mathf\.Clamp01\(u\);') "MimicBeam clamps epsilon U overshoot"
Assert-True ($mbSrc -match 'if \(vv >= -0\.001f && vv <= 1\.001f\) vv = Mathf\.Clamp01\(vv\);') "MimicBeam clamps epsilon V overshoot"

# 4. EnemyChildAnimator pending TTL raised (without slowing table retry)
$ecSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerEnemyChildAnimator.cs') -Raw
Assert-True ($ecSrc -match 'EnemyChildPendingSeconds = 4\.0f;') "EnemyChildPendingSeconds raised to 4.0f"
Assert-True ($ecSrc -match 'EnemyChildTableRetrySeconds = 1\.5f;') "EnemyChildTableRetrySeconds kept at 1.5f"

# 5. Environment client unknown breakable short-TTL cooldown (dispatch + queue)
$envSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerEnvironment.cs') -Raw
$envSrc += [Environment]::NewLine + (Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerEnvironmentRequests.cs') -Raw)
Assert-True ($envSrc -match 'UnknownBreakableCooldownSeconds = 2\.0f;') "Unknown breakable cooldown uses short TTL"
Assert-True ($envSrc -match 'DispatchEnvironmentRequest[\s\S]{0,120}if \(IsKnownUnknownBreakableRequest\(packet\)\) return;') "DispatchEnvironmentRequest checks unknown breakable cooldown"
Assert-True ($envSrc -match 'TickEnvironmentSends[\s\S]{0,500}if \(IsKnownUnknownBreakableRequest\(packet\)\)') "TickEnvironmentSends checks unknown breakable cooldown"
Assert-True ($envSrc -match 'RecordKnownUnknownBreakable\(pending\.packet, pending\.id\);') "HandleEnvironmentAck records unknown breakables"
Assert-True ($envSrc -match 'clientKnownUnknownBreakables\.Clear\(\);') "clientKnownUnknownBreakables cleared on floor reset"

# 6. Log spam gating & deduplication
$gpSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerGunPresentation.cs') -Raw
$viewSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerWeaponRemoteVisual.cs') -Raw
$gate = 'TakeRemoteGunPresentationLog\(IHost host, int slot\)\s*\{\s*if \(!host\.Verbose\) return false;\s*float now = Time\.unscaledTime;'
$sites = [regex]::Matches($gpSrc, '(?m)^\s*LogRemoteGunPresentation\(host, slot,')
$guarded = $sites.Count -eq 9
foreach ($site in $sites) {
    if ($gpSrc.Substring(0,$site.Index) -notmatch 'if \(TakeRemoteGunPresentationLog\(host, slot\)\)\s*$') { $guarded = $false }
}
Assert-True ($guarded -and $gpSrc -match $gate -and
    $viewSrc -match 'bool RemoteGunPresentationService\.IHost\.Verbose\s*\{\s*get\s*\{\s*return verboseLogs;') "REMOTE-GUN-LOOP gated before formatting"

$gcpSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerGunChildPresentation.cs') -Raw
Assert-True ($gcpSrc -match 'if \(verboseLogs\) LogBoth\("REMOTE-GUN-CHILD retire-all') "REMOTE-GUN-CHILD retire-all gated by verboseLogs"
Assert-True ($gcpSrc -match 'if \(record == null \|\| !verboseLogs\) return;') "REMOTE-GUN-CHILD per-slot gated by verboseLogs"

$jamSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerJammed.cs') -Raw
Assert-True ($jamSrc -match 'if \(mirror\.loggedInstance != instance \|\| mirror\.loggedJammed != jammed\)') "JAMMED-REPLAY deduplicated per instance+state"

Write-Host "BATCH3_TESTS_OK passed=$passed"
