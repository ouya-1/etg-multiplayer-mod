# Producer-side receipts only. Actual cleanup always goes through prune_local.ps1.
function Get-PruneOutputIdentity([string]$Path, [string]$Project) {
    $full = [IO.Path]::GetFullPath($Path)
    if (-not $full.StartsWith($Project.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'OUTPUT_RECEIPT_OUTSIDE_PROJECT'
    }
    $item = Get-Item -LiteralPath $full -Force
    if ($item.PSIsContainer -or $item.Length -gt 2097152) { throw 'OUTPUT_RECEIPT_FILE_LIMIT' }
    $ancestor = $item
    while ($ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_RECEIPT_REPARSE' }
        $ancestor = if ($ancestor -is [IO.FileInfo]) { $ancestor.Directory } else { $ancestor.Parent }
    }
    return [ordered]@{ path = [IO.Path]::GetRelativePath($Project, $item.FullName).Replace('\', '/')
        bytes = $item.Length; sha256 = (Get-FileHash -LiteralPath $item.FullName).Hash }
}
function Write-PruneOutputReceipt([string]$Path, $Data) {
    $stream = [IO.FileStream]::new($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write,
        [IO.FileShare]::Read, 4096, [IO.FileOptions]::WriteThrough)
    try {
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($Data | ConvertTo-Json -Depth 16))
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
}
function Assert-PruneOutputCaller([string]$Producer, [string]$Project) {
    $path = [IO.Path]::GetFullPath($Producer)
    $relative = [IO.Path]::GetRelativePath($Project, $path).Replace('\', '/')
    if ($relative -cnotmatch '^(tools|tests)/[A-Za-z0-9_./-]+\.ps1$' -or
        $relative.Split('/') -contains '..' -or
        -not @(Get-PSCallStack | Where-Object ScriptName -CEQ $path).Count) { throw 'PRODUCER_CALLER_MISMATCH' }
    return Get-PruneOutputIdentity $path $Project
}
function Start-PruneOutputRun([string]$Output, [string]$Producer, [string[]]$GeneratedNames) {
    $project = Split-Path $PSScriptRoot -Parent
    $producerIdentity = Assert-PruneOutputCaller $Producer $project
    $full = [IO.Path]::GetFullPath($Output)
    $relative = [IO.Path]::GetRelativePath($project, $full).Replace('\', '/')
    if ($relative -cnotmatch '^local/[A-Za-z0-9_-]+-\d{8}(?:-[A-Za-z0-9]+)*$' -or
        (Test-Path -LiteralPath $full) -or -not $GeneratedNames -or $GeneratedNames.Count -gt 16) {
        throw 'NEW_DECLARED_OUTPUT_SCOPE_REQUIRED'
    }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($name in $GeneratedNames) {
        if ($name -cnotmatch '^[A-Za-z0-9_-][A-Za-z0-9_.-]*\.(cs|exe|log)$' -or
            $name -match '^(?i:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\.' -or
            -not $names.Add($name)) { throw 'GENERATED_NAME_NOT_LITERAL_OR_DUPLICATE' }
    }
    $ancestor = Get-Item -LiteralPath (Join-Path $project 'local') -Force
    while ($ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_RECEIPT_REPARSE' }
        $ancestor = $ancestor.Parent
    }
    $null = New-Item -ItemType Directory -Path $full -ErrorAction Stop
    $record = [ordered]@{
        schema = 'prune-output-start-v1'; runId = [guid]::NewGuid().ToString('D')
        output = $relative; startedAtUtc = [datetime]::UtcNow.ToString('o')
        producer = $producerIdentity
        recorder = (Get-PruneOutputIdentity (Join-Path $PSScriptRoot 'prune_local_outputs.ps1') $project)
        processId = $PID; processStartedUtc = (Get-Process -Id $PID).StartTime.ToUniversalTime().ToString('o')
        declared = @($GeneratedNames | ForEach-Object { @{ name = $_; existedBefore = $false } })
    }
    foreach ($name in $GeneratedNames) {
        if (Test-Path -LiteralPath (Join-Path $full $name)) { throw 'GENERATED_TARGET_ALREADY_EXISTS' }
    }
    $startPath = Join-Path $full 'run-start.json'
    Write-PruneOutputReceipt $startPath $record
    return [pscustomobject]@{ record = $record; start = (Get-PruneOutputIdentity $startPath $project); project = $project }
}
function Complete-PruneOutputRun($Run, [ValidateSet('PASS', 'FAIL', 'CANCELLED')][string]$Outcome) {
    $project = Split-Path $PSScriptRoot -Parent
    if (-not $Run -or $Run.project -cne $project -or $Run.record.processId -ne $PID -or
        $Run.record.processStartedUtc -cne (Get-Process -Id $PID).StartTime.ToUniversalTime().ToString('o')) {
        throw 'OUTPUT_RUN_OWNER_CHANGED'
    }
    $producer = Assert-PruneOutputCaller (Join-Path $project $Run.record.producer.path) $project
    $start = Get-PruneOutputIdentity (Join-Path $project $Run.start.path) $project
    $recorder = Get-PruneOutputIdentity (Join-Path $PSScriptRoot 'prune_local_outputs.ps1') $project
    if ($producer.sha256 -cne $Run.record.producer.sha256 -or $start.sha256 -cne $Run.start.sha256 -or
        $recorder.sha256 -cne $Run.record.recorder.sha256) { throw 'OUTPUT_RUN_INPUT_CHANGED' }
    $record = Get-Content -LiteralPath (Join-Path $project $Run.start.path) -Raw |
        ConvertFrom-Json -AsHashtable -DateKind String
    if ($record.runId -cne $Run.record.runId -or $record.output -cne $Run.record.output -or
        $record.declared.Count -ne $Run.record.declared.Count) {
        throw 'OUTPUT_RUN_TOKEN_CHANGED'
    }
    for ($i = 0; $i -lt $record.declared.Count; $i++) {
        if ($record.declared[$i].name -cne $Run.record.declared[$i].name -or
            $Run.record.declared[$i].existedBefore -isnot [bool] -or
            $record.declared[$i].existedBefore -ne $Run.record.declared[$i].existedBefore) {
            throw 'OUTPUT_RUN_TOKEN_CHANGED'
        }
    }
    $outputs = [Collections.Generic.List[object]]::new()
    $missing = [Collections.Generic.List[string]]::new()
    foreach ($declared in $Run.record.declared) {
        $path = Join-Path (Join-Path $project $Run.record.output) $declared.name
        if (Test-Path -LiteralPath $path) { $outputs.Add((Get-PruneOutputIdentity $path $project)) }
        else { $missing.Add($declared.name) }
    }
    $completed = [ordered]@{
        schema = 'prune-output-completed-v1'; runId = $Run.record.runId; output = $Run.record.output
        startedAtUtc = $Run.record.startedAtUtc; completedAtUtc = [datetime]::UtcNow.ToString('o')
        outcome = $Outcome; producer = $producer; recorder = $recorder; start = $start
        processId = $PID; processStartedUtc = $Run.record.processStartedUtc
        outputs = $outputs.ToArray(); notProduced = $missing.ToArray()
    }
    $path = Join-Path (Join-Path $project $Run.record.output) 'run-completed.json'
    Write-PruneOutputReceipt $path $completed
    return Get-PruneOutputIdentity $path $project
}
