Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$ledger = [IO.Path]::GetFullPath($PSScriptRoot)
$project = [IO.Directory]::GetParent([IO.Directory]::GetParent($ledger).FullName).FullName
$game = [IO.Directory]::GetParent($project).FullName
$audit = Join-Path $project 'local\sync-audit-20261010-203940-539'
$live = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^(EtG|python|py|csc|dotnet)\.exe$' })
if ($live.Count) { throw 'Relevant process still live; do not snapshot a moving source.' }
$validation = Get-Content -LiteralPath (Join-Path $audit 'audit-validation.json') -Raw | ConvertFrom-Json
$protection = Get-Content -LiteralPath (Join-Path $audit 'protection-check.json') -Raw | ConvertFrom-Json
if ($validation.status -ne 'FAIL' -or $validation.checks.protected_baseline_unchanged) {
    throw 'Expected failed protection gate not present.'
}
$out = Join-Path $ledger ('v46-protection-drift-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[void](New-Item -ItemType Directory -Path $out)
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'capture-v46-protection-drift.ps1')
$rows = @()
foreach ($path in @($protection.drift.path) + @($protection.newProtectedFiles)) {
    $absolute = (Resolve-Path -LiteralPath $path).Path
    if (-not $absolute.StartsWith($game + '\BepInEx\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unexpected drift ownership: $absolute"
    }
    $relative = [IO.Path]::GetRelativePath($game, $absolute)
    $frozen = [IO.Path]::GetFullPath((Join-Path (Join-Path $out 'observed') $relative))
    if (-not $frozen.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Snapshot path escaped ledger.'
    }
    [void](New-Item -ItemType Directory -Path (Split-Path -Parent $frozen) -Force)
    $item = Get-Item -LiteralPath $absolute
    $beforeCopy = (Get-FileHash -LiteralPath $absolute -Algorithm SHA256).Hash
    Copy-Item -LiteralPath $absolute -Destination $frozen
    $sha = (Get-FileHash -LiteralPath $frozen -Algorithm SHA256).Hash
    if ($sha -cne $beforeCopy -or $sha -cne (Get-FileHash -LiteralPath $absolute -Algorithm SHA256).Hash) {
        throw "Source changed during snapshot: $absolute"
    }
    $prior = @($protection.drift | Where-Object { $_.path -ceq $absolute })
    $rows += [ordered]@{ path = $absolute; frozen = $frozen; size = $item.Length; sha256 = $sha;
        auditBeforeSha256 = $(if ($prior.Count) { $prior[0].before } else { $null });
        auditAfterSha256 = $(if ($prior.Count) { $prior[0].after } else { $null });
        creationTimeUtc = $item.CreationTimeUtc; lastWriteTimeUtc = $item.LastWriteTimeUtc }
}
$evidence = @()
foreach ($name in @('audit-validation.json', 'protection-check.json', 'inputs.json', 'index.json',
    'pipeline-execution.json', 'pipeline-manifest.json', 'artifact-repeatability.json')) {
    $path = Join-Path $audit $name
    $frozen = Join-Path $out $name
    Copy-Item -LiteralPath $path -Destination $frozen
    $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($sha -cne (Get-FileHash -LiteralPath $frozen -Algorithm SHA256).Hash) {
        throw "Evidence changed: $path"
    }
    $evidence += @{ path = $path; frozen = $frozen; sha256 = $sha }
}
$buildPath = Join-Path $ledger 'build-recovery-journal-income-20261010-2032\result.json'
$build = Get-Content -LiteralPath $buildPath -Raw | ConvertFrom-Json
foreach ($source in $build.sources) {
    if ((Get-FileHash -LiteralPath $source.path -Algorithm SHA256).Hash -cne $source.sha256) {
        throw "Product source changed after real API build: $($source.path)"
    }
}
$matrixPath = Join-Path $ledger 'matrix-v45.json'
$matrix = Get-Content -LiteralPath $matrixPath -Raw | ConvertFrom-Json
$progressPath = Join-Path $project 'tools\sync_implementation_progress.json'
if ((Get-FileHash -LiteralPath $progressPath -Algorithm SHA256).Hash -cne $matrix.checkpoint.progress.sha256) {
    throw 'Published progress changed before verification.'
}
$inputs = Get-Content -LiteralPath (Join-Path $audit 'inputs.json') -Raw | ConvertFrom-Json
$plugin = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$pluginInput = @($inputs.files | Where-Object { $_.path -ceq $plugin })
if ($pluginInput.Count -ne 1 -or
    (Get-FileHash -LiteralPath $plugin -Algorithm SHA256).Hash -cne $pluginInput[0].sha256) {
    throw 'Installed plugin changed; investigate separately.'
}
$result = [ordered]@{
    status = 'EVIDENCE_CAPTURED_NOT_ACCEPTED'; auditStatus = 'FAIL'; audit = $audit;
    changedFiles = $protection.drift.Count; newFiles = $protection.newProtectedFiles.Count;
    snapshots = $rows; evidence = $evidence; liveRelevantProcesses = 0;
    currentProductSourcesMatchBuild = $build.sources.Count;
    installedPluginUnchanged = $true; publishedVersion = 45; candidatePublished = $false;
    formalFilesWrittenByThisScript = $false; restored = $false; newExceptionsAdded = $false;
    scope = 'Formal runtime file drift observed during audit. Origin is not yet user-confirmed. No rollback or baseline adoption.';
    matrixSha256 = (Get-FileHash -LiteralPath $matrixPath -Algorithm SHA256).Hash;
    progressSha256 = (Get-FileHash -LiteralPath $progressPath -Algorithm SHA256).Hash;
    scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
}
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
[ordered]@{ status = $result.status; changed = $result.changedFiles; added = $result.newFiles; out = $out } |
    ConvertTo-Json -Compress | Write-Output
