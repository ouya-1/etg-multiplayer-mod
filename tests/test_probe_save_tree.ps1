param([switch]$SkipMutations, [string]$Out = '')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $project ('build/save-tree-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$null = New-Item -ItemType Directory -Path $run
$rules = Join-Path $PSScriptRoot 'ProbeRunRules.ps1'
. $rules
$script:checks = 0; $script:failures = 0
$lines = [Collections.Generic.List[string]]::new()
function Check([bool]$Value, [string]$Name) {
    $script:checks++
    if (-not $Value) { $script:failures++ }
    $lines.Add($(if ($Value) { 'PASS ' } else { 'FAIL ' }) + $Name)
}
function Independent-State([string]$Path) {
    # Deliberately independent of the product snapshot and its schema.
    $items = @((Get-Item -LiteralPath $Path -Force)) +
        @(Get-ChildItem -LiteralPath $Path -Recurse -Force)
    $rows = foreach ($item in ($items | Sort-Object FullName)) {
        [ordered]@{ name=$item.FullName; directory=$item.PSIsContainer; attributes=[long]$item.Attributes
            created=$item.CreationTimeUtc.Ticks; written=$item.LastWriteTimeUtc.Ticks
            length=$(if ($item.PSIsContainer) { 0L } else { $item.Length }) }
    }
    return ConvertTo-Json -InputObject @($rows) -Compress
}
$stamp = [datetime]'2001-02-03T04:05:06Z'
foreach ($case in @('unchanged','same-bytes','mtime','ctime','attributes','root-mtime','directory-ctime',
    'empty-added','empty-missing','empty-renamed','file-to-directory','directory-to-file','json-baseline','hidden-file')) {
    $formal = Join-Path $run $case
    $empty = Join-Path $formal 'empty'
    $null = New-Item -ItemType Directory -Path $empty
    $file = Join-Path $formal 'SlotA.save'
    [IO.File]::WriteAllText($file, 'same-content')
    [IO.File]::SetCreationTimeUtc($file, $stamp)
    [IO.File]::SetLastWriteTimeUtc($file, $stamp)
    [IO.Directory]::SetCreationTimeUtc($empty, $stamp)
    [IO.Directory]::SetLastWriteTimeUtc($formal, $stamp)
    $before = @(Get-ProbeSaveSnapshot -Directory $formal)
    Check ($before.Count -eq 3 -and @($before | Where-Object Kind -eq Directory).Count -eq 2) "root and empty directory captured $case"
    switch ($case) {
        'same-bytes' { [IO.File]::WriteAllText($file, 'same-content') }
        'mtime' { [IO.File]::SetLastWriteTimeUtc($file, $stamp.AddSeconds(2)) }
        'ctime' { [IO.File]::SetCreationTimeUtc($file, $stamp.AddSeconds(2)) }
        'attributes' { [IO.File]::SetAttributes($file, ([IO.File]::GetAttributes($file) -bor [IO.FileAttributes]::ReadOnly)) }
        'root-mtime' { [IO.Directory]::SetLastWriteTimeUtc($formal, $stamp.AddSeconds(2)) }
        'directory-ctime' { [IO.Directory]::SetCreationTimeUtc($empty, $stamp.AddSeconds(2)) }
        'empty-added' { $null = New-Item -ItemType Directory -Path (Join-Path $formal 'new-empty') }
        'empty-missing' { Remove-Item -LiteralPath $empty }
        'empty-renamed' { Rename-Item -LiteralPath $empty -NewName 'renamed-empty' }
        'file-to-directory' { Remove-Item -LiteralPath $file; $null = New-Item -ItemType Directory -Path $file }
        'directory-to-file' { Remove-Item -LiteralPath $empty; [IO.File]::WriteAllText($empty, '') }
        'json-baseline' { $before = @(ConvertTo-Json -InputObject $before -Depth 5 | ConvertFrom-Json) }
        'hidden-file' {
            [IO.File]::WriteAllText((Join-Path $formal 'hidden'), 'hidden-content')
            [IO.File]::SetAttributes((Join-Path $formal 'hidden'), [IO.FileAttributes]::Hidden)
        }
    }
    $independentBefore = Independent-State $formal
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    Check ((Independent-State $formal) -ceq $independentBefore) "audit preserves observed metadata $case"
    Check ($audit.readOnly -and $audit.snapshotVersion -eq 2 -and -not $audit.contentCompared) "audit identifies metadata-only scope $case"
    switch ($case) {
        { $_ -in @('unchanged','json-baseline') } {
            Check ($audit.failures.Count -eq 0 -and $audit.files.Count -eq 1 -and $audit.entries.Count -eq 3) "valid tree passes $case"
        }
        { $_ -in @('same-bytes','mtime','ctime','attributes','root-mtime','directory-ctime') } {
            Check ($audit.failures -contains 'FORMAL_SAVE_METADATA_CHANGED' -and $audit.changed.Count -eq 0) "metadata-only discrepancy rejected $case"
        }
        { $_ -in @('empty-added','hidden-file') } {
            Check ($audit.failures -contains 'SAVE_FILE_SET_CHANGED' -and $audit.added.Count -eq 1) "added node rejected $case"
        }
        'empty-missing' { Check ($audit.failures -contains 'FORMAL_SAVE_MISSING' -and $audit.missing.Count -eq 1) 'missing empty directory rejected' }
        'empty-renamed' { Check ($audit.added.Count -eq 1 -and $audit.missing.Count -eq 1) 'renamed empty directory rejected' }
        { $_ -in @('file-to-directory','directory-to-file') } {
            Check ($audit.failures -contains 'FORMAL_SAVE_CHANGED' -and $audit.changed.Count -eq 1) "node kind change rejected $case"
        }
    }
}
$formal = Join-Path $run 'baseline-shape'
$null = New-Item -ItemType Directory -Path (Join-Path $formal 'nested')
$file = Join-Path $formal 'nested/state'
[IO.File]::WriteAllText($file, 'state')
foreach ($case in @('legacy','empty','duplicate','missing-root','missing-parent','wrong-root','bad-version',
    'missing-field','negative-length','string-length','array-kind',
    'invalid-created','invalid-written','reparse-baseline')) {
    $before = @(Get-ProbeSaveSnapshot -Directory $formal)
    $leaf = @($before | Where-Object Kind -eq File)[0]
    switch ($case) {
        'legacy' { $before = @([pscustomobject]@{ Path=$file; Hash='obsolete' }) }
        'empty' { $before = @() }
        'duplicate' { $before += $before[0] }
        'missing-root' { $before = @($before | Where-Object Path -ne $formal) }
        'missing-parent' { $before = @($before | Where-Object Path -ne (Split-Path $file)) }
        'wrong-root' { $leaf.Path = Join-Path ($formal + '-sibling') 'state' }
        'bad-version' { $leaf.SnapshotVersion = 1 }
        'missing-field' { $leaf.PSObject.Properties.Remove('CreationTimeUtcTicks') }
        'negative-length' { $leaf.Length = -1L }
        'string-length' { $leaf.Length = '5' }
        'array-kind' { $leaf.Kind = @($leaf.Kind) }
        'invalid-created' { $leaf.CreationTimeUtcTicks = [long]::MaxValue }
        'invalid-written' { $leaf.LastWriteTimeUtcTicks = [long]::MaxValue }
        'reparse-baseline' { $leaf.Attributes = [long][IO.FileAttributes]::ReparsePoint }
    }
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    Check ($audit.formalSaveConclusion -ceq 'FORMAL_SAVE_AUDIT_FAILED') "incomplete baseline never reports unchanged $case"
    Check ($audit.failures -contains 'FORMAL_SAVE_AUDIT_FAILED' -and
        $audit.failureStage -eq 'validate-baseline' -and $audit.error.Length -gt 0) "invalid baseline rejected $case"
}
$emptyRoot = Join-Path $run 'truly-empty'
$null = New-Item -ItemType Directory -Path $emptyRoot
$before = @(Get-ProbeSaveSnapshot -Directory $emptyRoot)
$audit = Get-ProbeSaveAudit -Directory $emptyRoot -Before $before
Check ($audit.formalSaveConclusion -ceq 'FORMAL_SAVE_METADATA_UNCHANGED') 'completed empty-root comparison is unchanged'
Check ($before.Count -eq 1 -and $audit.failures.Count -eq 0 -and $audit.files.Count -eq 0) 'empty root has real baseline identity'
$audit = Get-ProbeSaveAudit -Directory ($emptyRoot + [IO.Path]::DirectorySeparatorChar) -Before $before
Check ($audit.failures.Count -eq 0) 'trailing directory separator retains root identity'
# Validate drive-root identity without enumerating any real drive.
$drive = [IO.Path]::GetPathRoot($emptyRoot)
$synthetic = [pscustomobject]@{SnapshotVersion=2; Path=$drive; Kind='Directory'; Hash=''; Length=0L
    CreationTimeUtcTicks=1L; LastWriteTimeUtcTicks=1L; Attributes=[long][IO.FileAttributes]::Directory}
$rootIndex = ConvertTo-ProbeSaveSnapshotIndex -Entries @($synthetic) -Directory $drive
Check ($rootIndex.Count -eq 1 -and $rootIndex.ContainsKey($drive)) 'drive root schema validation preserves separator'

# Observe traversal independently: the linked target is never enumerated.
$target = Join-Path $run 'external-target'
$linkRoot = Join-Path $run 'link-root'
$null = New-Item -ItemType Directory -Path $target,$linkRoot
$before = @(Get-ProbeSaveSnapshot -Directory $linkRoot)
$link = Join-Path $linkRoot 'junction'
$null = New-Item -ItemType Junction -Path $link -Value $target
$visited = [Collections.Generic.List[string]]::new()
function Get-ChildItem {
    param([string]$LiteralPath, [switch]$Force, $ErrorAction)
    $visited.Add($LiteralPath)
    Microsoft.PowerShell.Management\Get-ChildItem @PSBoundParameters
}
try { $audit = Get-ProbeSaveAudit -Directory $linkRoot -Before $before }
finally { Remove-Item Function:Get-ChildItem }
Check ($audit.formalSaveConclusion -ceq 'FORMAL_SAVE_AUDIT_FAILED') 'failed current-tree capture never reports unchanged'
Check ($audit.failures -contains 'FORMAL_SAVE_AUDIT_FAILED' -and $visited.Count -eq 1 -and
    $visited[0] -eq $linkRoot -and $audit.failureStage -eq 'capture-current' -and
    $audit.error.Contains($link)) 'junction rejected before descent'
$caught = $false
try { $null = Get-ProbeSaveSnapshot -Directory $link } catch {
    $caught = $_.Exception.Message -ceq "Formal save root is not an ordinary directory: $link"
}
Check $caught 'root junction snapshot rejected directly'

$baselineChecks = $checks
$mutations = @()
if (-not $SkipMutations -and $failures -eq 0) {
    $text = [IO.File]::ReadAllText($rules)
    $mutations = @(
        @{name='ignore-metadata'; old="if (`$formalMetadataChanged.Count) { `$issues.Add('FORMAL_SAVE_METADATA_CHANGED') }"; new=''},
        @{name='ignore-empty-added'; old="if (`$formalAdded.Count) { `$issues.Add('SAVE_FILE_SET_CHANGED') }"; new=''},
        @{name='ignore-empty-missing'; old="if (`$formalMissing.Count) { `$issues.Add('FORMAL_SAVE_MISSING') }"; new=''},
        @{name='drop-root'; old='$entries | Sort-Object Path'; new='$entries | Where-Object Path -ne $root.FullName | Sort-Object Path'},
        @{name='repair-timestamp'; old='$metadataChanged.Add($entry.Path)'; new='$metadataChanged.Add($entry.Path); [IO.File]::SetLastWriteTimeUtc($entry.Path, [datetime]::new($previous.LastWriteTimeUtcTicks,[DateTimeKind]::Utc))'},
        @{name='ignore-root-reparse'; old='-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint)'; new='-not $root.PSIsContainer'},
        @{name='ignore-tree-reparse'; old='if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)'; new='if ($false)'},
        @{name='ignore-version'; old='$entry.SnapshotVersion -ne 2'; new='$entry.SnapshotVersion -ne $entry.SnapshotVersion'},
        @{name='accept-legacy'; old="`$issues.Add('FORMAL_SAVE_AUDIT_FAILED')"; new=''}
    )
    foreach ($mutation in $mutations) {
        if ([regex]::Matches($text,[regex]::Escape($mutation.old)).Count -ne 1) { throw 'Mutation target not unique' }
        $folder = Join-Path $run ('mutants/' + $mutation.name + '/tests')
        $null = New-Item -ItemType Directory -Path $folder
        [IO.File]::WriteAllText((Join-Path $folder 'ProbeRunRules.ps1'), $text.Replace($mutation.old,$mutation.new))
        Copy-Item -LiteralPath $PSCommandPath -Destination $folder
        $log = Join-Path (Split-Path $folder) 'mutation.log'
        & (Get-Process -Id $PID).Path -NoProfile -NonInteractive -File (Join-Path $folder 'test_probe_save_tree.ps1') -SkipMutations *> $log
        $output = [IO.File]::ReadAllText($log)
        Check ($LASTEXITCODE -eq 1 -and $output -match "SAVE_TREE checks=$baselineChecks failures=[1-9][0-9]* mutations=0") "mutation rejected by completed assertions $($mutation.name)"
    }
}
$lines.Add("SAVE_TREE checks=$checks failures=$failures mutations=$($mutations.Count) launched=False")
$lines | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding utf8
[ordered]@{checks=$checks; failures=$failures; mutations=$mutations.Count; launched=$false; fixtureOnly=$true} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
$lines | Write-Output
Write-Output "EVIDENCE $run"
if ($failures) { exit 1 }
