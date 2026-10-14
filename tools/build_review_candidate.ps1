<#
.SYNOPSIS
    Private-candidate build review for the whole current product source set (issue #4, rework F9).

.DESCRIPTION
    Reuses the authoritative BuildOnly rules declared by build_and_run.ps1 - the compiler path,
    the compile flags, the 17 references and the PNG resource rule - but resolves them through
    the PowerShell AST of the entry (real assignments and the real csc invocation), not through
    a text search. Every output - response file, candidate, logs - goes into a fresh GUID
    directory under %TEMP%. The shared build output, the shared response file, BepInEx\plugins,
    saves and configuration are never written.

    Full input identity (per-item hashes + set membership + group digests) is captured before the
    compile, after the compile and once more in the final fence for sources, resources,
    references, the build entry, this tool, the control runner and the compiler itself. A byte
    change inside an equally-sized file, a membership change or an entry change all fail as DRIFT.

    A successful compile is a build qualification only: not native acceptance, not a runtime
    test, not a deployment.

.PARAMETER PlanOnly
    Compute identity and parity only; never invoke the compiler.

.PARAMETER RetainCandidate
    Retain exactly one active private candidate (DLL + manifest) under local\issue4-<stamp>-<guid>\,
    but ONLY after every fence and the cleanup confirmation have passed. Refused with -PlanOnly.

.PARAMETER SyntheticInputRoot
    Synthetic mirror (controls only) providing src\, docs\lobby-v1\assets\, managed\, bepinex\core\
    and build_and_run.ps1. Real sources and game references are never modified.

.PARAMETER SyntheticMutateAfterPre
    Controls only: after the pre-identity is captured, mutate one mirrored input with an
    equal-length byte change. One of: source, resource, reference, entry, tool, runner.

.PARAMETER SyntheticDropResource / SyntheticDropReference
    Controls only: remove one mirrored resource / reference after the pre-identity so set
    membership must fail.

.PARAMETER SyntheticExtraSource
    Controls only: compile one extra synthetic file so a genuine compiler error must be surfaced.

.PARAMETER SyntheticMissingReferenceFile
    Controls only: add a reference whose file does not exist.

.PARAMETER SyntheticEntryDrift
    Controls only: corrupt one AST-resolved entry value so the parity gate must fire.

.PARAMETER SyntheticCsc
    Controls only: point the compiler at a path that does not exist.

.PARAMETER CompileTimeoutSeconds
    Bounded wait for the compiler; on expiry the child is terminated and the run fails.
#>
param(
    [switch]$PlanOnly,
    [switch]$RetainCandidate,
    [switch]$SyntheticFenceDrift,
    [string]$SyntheticInputRoot,
    [string]$SyntheticMutateAfterPre = 'none',
    [switch]$SyntheticDropResource,
    [switch]$SyntheticDropReference,
    [switch]$SyntheticExtraSource,
    [switch]$SyntheticMissingReferenceFile,
    [switch]$SyntheticEntryDrift,
    [string]$SyntheticCsc,
    [int]$CompileTimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
if ($PlanOnly -and $RetainCandidate) { throw 'CONFLICTING_MODES: -PlanOnly and -RetainCandidate' }
# Explicit memory bound for the candidate bytes that are held for retention.
$MaxCandidateBytes = 67108864
$mutations = @('none', 'source', 'resource', 'reference', 'entry', 'tool', 'runner')
if ($mutations -notcontains $SyntheticMutateAfterPre) { throw ('CONFLICTING_MODES: unknown -SyntheticMutateAfterPre ' + $SyntheticMutateAfterPre) }

$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')

# ---- destructive synthetic switches are refused before anything is created or changed ----
# Without a controlled synthetic mirror these switches would mutate the real product sources or
# delete real game assemblies, so they are rejected up front, not merely documented.
$destructive = @()
if ($SyntheticMutateAfterPre -ne 'none') { $destructive += ('SyntheticMutateAfterPre=' + $SyntheticMutateAfterPre) }
if ($SyntheticDropResource) { $destructive += 'SyntheticDropResource' }
if ($SyntheticDropReference) { $destructive += 'SyntheticDropReference' }
if ($destructive.Count -gt 0 -and -not $SyntheticInputRoot) {
    throw ('DESTRUCTIVE_SYNTHETIC_WITHOUT_MIRROR: ' + ($destructive -join ',') + ' requires -SyntheticInputRoot')
}

function Assert-SyntheticMirror([string]$path, [string]$projectRoot) {
    $full = [IO.Path]::GetFullPath($path).TrimEnd('\')
    if (-not $full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw ('SYNTHETIC_MIRROR_NOT_UNDER_TEMP: ' + $full) }
    if (-not (Split-Path -Leaf $full).StartsWith('issue4-mirror-', [StringComparison]::Ordinal)) { throw ('SYNTHETIC_MIRROR_NOT_OWNED: ' + $full) }
    # The mirror must not be, contain, or live inside the real project or the game installation.
    $realRoots = @($projectRoot, (Split-Path -Parent $projectRoot), (Join-Path $projectRoot 'local'))
    foreach ($real in $realRoots) {
        $realFull = [IO.Path]::GetFullPath($real).TrimEnd('\')
        if ($full -eq $realFull -or $full.StartsWith($realFull + '\', [StringComparison]::OrdinalIgnoreCase) -or $realFull.StartsWith($full + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw ('SYNTHETIC_MIRROR_INTERSECTS_REAL_ROOT: ' + $full + ' vs ' + $realFull)
        }
    }
    # No reparse point on the mirror itself, on any ancestor, or anywhere inside it: a link must
    # not be able to redirect a destructive switch at the real tree.
    $current = $full
    while ($true) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw ('SYNTHETIC_MIRROR_REPARSE_ANCESTOR: ' + $current) }
        }
        $parent = [IO.Path]::GetDirectoryName($current)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $current) { break }
        $current = $parent
    }
    foreach ($item in @(Get-ChildItem -LiteralPath $full -Recurse -Force -ErrorAction Stop)) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw ('SYNTHETIC_MIRROR_REPARSE_DESCENDANT: ' + $item.FullName) }
    }
    return $full
}

$stamp = Get-Date -Format 'yyyyMMdd-HHmmssfff'
$fixture = Join-Path $tempRoot ('issue4-candidate-build-' + [guid]::NewGuid().ToString('N'))
$localDir = Join-Path $project ('local\issue4-' + $stamp + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))

# Input roots. A synthetic mirror may replace all of them; the real tree is the default.
$mirror = $null
if ($SyntheticInputRoot) {
    if (-not (Test-Path -LiteralPath $SyntheticInputRoot)) { throw ('SYNTHETIC_MIRROR_MISSING: ' + $SyntheticInputRoot) }
    $mirror = Assert-SyntheticMirror $SyntheticInputRoot $project
}
$roots = [ordered]@{
    src = $(if ($mirror) { Join-Path $mirror 'src' } else { Join-Path $project 'src' })
    assets = $(if ($mirror) { Join-Path $mirror 'docs\lobby-v1\assets' } else { Join-Path $project 'docs\lobby-v1\assets' })
    managed = $(if ($mirror) { Join-Path $mirror 'managed' } else { Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed' })
    bepinex = $(if ($mirror) { Join-Path $mirror 'bepinex\core' } else { Join-Path (Split-Path -Parent $project) 'BepInEx\core' })
    entry = $(if ($mirror) { Join-Path $mirror 'build_and_run.ps1' } else { Join-Path $project 'build_and_run.ps1' })
    tool = $(if ($mirror) { Join-Path $mirror 'build_review_candidate.ps1' } else { $PSCommandPath })
    runner = $(if ($mirror) { Join-Path $mirror 'test_build_review_candidate.ps1' } else { Join-Path $project 'tests\test_build_review_candidate.ps1' })
}
$pwshPath = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName

$state = @{ ok = $false; failure = $null; stage = 'init'; drift = $false; cleanup = 'NOT_ATTEMPTED'; residual = @() }

function Assert-Under([string]$path, [string]$root, [string]$label) {
    $full = [IO.Path]::GetFullPath($path)
    $rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\')
    if (-not $full.StartsWith($rootFull + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "PATH_ESCAPES_ROOT($label): $full" }
    return $full
}
function Assert-NoReparseAncestors([string]$path) {
    $current = [IO.Path]::GetFullPath($path)
    while ($true) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_ANCESTOR: $current" }
        }
        $parent = [IO.Path]::GetDirectoryName($current)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $current) { break }
        $current = $parent
    }
}
function Assert-TreeNoReparse([string]$root) {
    if (-not (Test-Path -LiteralPath $root)) { return }
    foreach ($item in Get-ChildItem -LiteralPath $root -Recurse -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_DESCENDANT: $($item.FullName)" }
    }
}
function Get-TreeStat([string]$root) {
    if (-not (Test-Path -LiteralPath $root)) { return [ordered]@{ bytes = [long]0; files = 0 } }
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -Force -File)
    $sum = [long]0
    foreach ($file in $files) { $sum += $file.Length }
    return [ordered]@{ bytes = $sum; files = $files.Count }
}
function Get-RowBytes([object[]]$rows) {
    $sum = [long]0
    foreach ($row in $rows) { if ($row.state -eq 'PRESENT') { $sum += [long]$row.bytes } }
    return $sum
}
function Get-ChildTerminal($process) {
    try { if ($process.WaitForExit(0)) { return 'EXITED' } } catch { return 'UNKNOWN' }
    return 'RUNNING'
}
function Wait-ChildTerminal($process, [int]$attempts, [int]$milliseconds) {
    for ($i = 0; $i -lt $attempts; $i++) {
        try { if ($process.WaitForExit($milliseconds)) { return 'EXITED' } } catch { return 'UNKNOWN' }
    }
    return 'UNTERMINATED'
}
function Get-BytesHash([byte[]]$bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '') } finally { $sha.Dispose() }
}
function Get-LiveFixtureProcesses([string]$root) {
    $live = @()
    try {
        foreach ($process in @(Get-Process -ErrorAction Stop)) {
            try {
                if ($process.Path -and $process.Path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { $live += ($process.Id.ToString() + ':' + $process.Path) }
            } catch { }
        }
    } catch {
        # A failed process scan is UNKNOWN, not empty: the caller must refuse to delete.
        return [ordered]@{ live = $live; scanned = $false; error = $_.Exception.Message }
    }
    return [ordered]@{ live = $live; scanned = $true; error = $null }
}
function Read-Log([string]$path) { return (Get-Content -LiteralPath $path -Raw -ErrorAction SilentlyContinue) }
function Get-FileRow([string]$path, [string]$label) {
    if (-not (Test-Path -LiteralPath $path)) { return [ordered]@{ name = $label; path = $path; state = 'MISSING' } }
    $item = Get-Item -LiteralPath $path
    return [ordered]@{ name = $label; path = $path; state = 'PRESENT'; bytes = $item.Length; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
function Get-GroupDigest([object[]]$rows) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    foreach ($row in @($rows | Sort-Object { $_.name })) {
        $line = ($row.name + ':' + $(if ($row.state -eq 'PRESENT') { $row.sha256 } else { 'MISSING' }))
        $bytes = [Text.Encoding]::UTF8.GetBytes($line)
        $null = $sha.TransformBlock($bytes, 0, $bytes.Length, $null, 0)
    }
    $null = $sha.TransformFinalBlock([byte[]]@(), 0, 0)
    return ([BitConverter]::ToString($sha.Hash) -replace '-', '')
}

# ---- AST-resolved rules from the authoritative entry ----
function Get-EntryRules([string]$entryPath) {
    if (-not (Test-Path -LiteralPath $entryPath)) { throw ('ENTRY_MISSING: ' + $entryPath) }
    $tokens = $null; $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($entryPath, [ref]$tokens, [ref]$errors)
    if ($errors -and $errors.Count -gt 0) { throw ('ENTRY_PARSE_ERROR: ' + $errors[0].Message) }
    $tracked = @('$csc', '$compileArgs', '$references', '$spriteResources')
    $assignments = @($ast.FindAll({ param($node) $node -is [System.Management.Automation.Language.AssignmentStatementAst] }, $true))
    $byName = @{}
    $assigned = @{}
    foreach ($assignment in $assignments) {
        $left = $assignment.Left.Extent.Text
        # In-place edits such as `$compileArgs[0] = ...` or `$references.Add(...)` change the
        # effective arguments without a second assignment, so they are refused explicitly.
        if ($assignment.Left -is [System.Management.Automation.Language.IndexExpressionAst] -or $assignment.Left -is [System.Management.Automation.Language.MemberExpressionAst]) {
            foreach ($name in $tracked) {
                if ($left.StartsWith($name + '[') -or $left.StartsWith($name + '.')) {
                    throw ('PARITY_UNSUPPORTED: ' + $left + ' modifies ' + $name + ' in place')
                }
            }
            continue
        }
        if ($tracked -notcontains $left) { continue }
        # Only a single literal assignment is modelled. An append or a second assignment changes
        # the effective arguments in a way this resolver does not reproduce, so it is refused
        # instead of being silently reported as parity.
        if ($assignment.Operator -ne 'Equals') { throw ('PARITY_UNSUPPORTED: ' + $left + ' is modified with "' + $assignment.Operator + '"') }
        if ($assigned.ContainsKey($left)) { throw ('PARITY_UNSUPPORTED: ' + $left + ' is assigned more than once') }
        $assigned[$left] = $true
        $byName[$left] = $assignment
    }
    if (-not $byName.ContainsKey('$csc')) { throw 'PARITY_AST_UNRESOLVED: $csc assignment' }
    if (-not $byName.ContainsKey('$compileArgs')) { throw 'PARITY_AST_UNRESOLVED: $compileArgs assignment' }
    if (-not $byName.ContainsKey('$references')) { throw 'PARITY_AST_UNRESOLVED: $references assignment' }
    if (-not $byName.ContainsKey('$spriteResources')) { throw 'PARITY_AST_UNRESOLVED: $spriteResources assignment' }

    # PowerShell wraps assignment right-hand sides in a CommandExpressionAst / PipelineAst,
    # so every value is resolved by descending into the real expression tree.
    $cscLiterals = @($byName['$csc'].Right.FindAll({ param($n)
        $n -is [System.Management.Automation.Language.StringConstantExpressionAst] -or $n -is [System.Management.Automation.Language.ExpandableStringExpressionAst] }, $true))
    if ($cscLiterals.Count -eq 0) { throw 'PARITY_AST_UNRESOLVED: $csc is not a literal string' }
    $cscPath = $cscLiterals[0].Value

    # Array literals are reached through the real expressions of the entry: `@(...) + $x + $y`
    # for the compile arguments and `@(...) | ForEach-Object { ... }` for the references.
    function Get-ArrayLiterals($node) {
        return @($node.FindAll({ param($n) $n -is [System.Management.Automation.Language.ArrayLiteralAst] }, $true))
    }
    function Get-LiteralStrings($elements) {
        $out = @()
        foreach ($element in $elements) {
            if ($element -is [System.Management.Automation.Language.StringConstantExpressionAst] -or $element -is [System.Management.Automation.Language.ExpandableStringExpressionAst]) { $out += $element.Value }
        }
        return $out
    }
    # PowerShell flattens nested array literals at runtime, and the authoritative entry relies
    # on exactly that (its $references list has a missing comma before the last three entries,
    # so the AST sees 14 elements plus one nested 3-element array). Collecting every array
    # literal under the assignment reproduces the runtime value instead of the first array only.
    $compileLiterals = Get-ArrayLiterals $byName['$compileArgs'].Right
    if ($compileLiterals.Count -eq 0) { throw 'PARITY_AST_UNRESOLVED: $compileArgs has no array literal' }
    $flagLiterals = @()
    foreach ($literal in $compileLiterals) { $flagLiterals += @(Get-LiteralStrings $literal.Elements) }
    $flags = @()
    $outTemplate = $null
    foreach ($value in $flagLiterals) {
        if ($value -like '-out:*') { $outTemplate = $value; continue }
        if ($value -like '-r:*' -or $value -like '-resource:*') { continue }
        if ($value.StartsWith('-')) { $flags += $value }
    }
    if ($flags.Count -eq 0) { throw 'PARITY_AST_UNRESOLVED: $compileArgs has no literal flags' }
    if (-not $outTemplate) { throw 'PARITY_AST_UNRESOLVED: $compileArgs has no -out: element' }

    $referenceLiterals = Get-ArrayLiterals $byName['$references'].Right
    if ($referenceLiterals.Count -eq 0) { throw 'PARITY_AST_UNRESOLVED: $references has no array literal' }
    $referenceKeys = @()
    foreach ($literal in $referenceLiterals) {
        foreach ($value in @(Get-LiteralStrings $literal.Elements)) {
            $match = [regex]::Match($value, '^\$managed\\(.+\.dll)$')
            if ($match.Success) { $referenceKeys += ('managed:' + $match.Groups[1].Value); continue }
            $match = [regex]::Match($value, '^\$root\\BepInEx\\core\\(.+\.dll)$')
            if ($match.Success) { $referenceKeys += ('bepinex:' + $match.Groups[1].Value) }
        }
    }
    if ($referenceKeys.Count -eq 0) { throw 'PARITY_AST_UNRESOLVED: $references has no literal entries' }

    $spriteFolders = @()
    foreach ($literal in @(Get-ArrayLiterals $byName['$spriteResources'].Right)) {
        foreach ($value in @(Get-LiteralStrings $literal.Elements)) { $spriteFolders += $value }
    }
    if ($spriteFolders.Count -eq 0) { throw 'PARITY_AST_UNRESOLVED: sprite folder list' }
    # The emitted resource argument must be exactly the supported shape. Token presence is not
    # enough -- "...EtgmSprites.$folder.$($_.Name)BAD" contains every token -- so the whole
    # interpolated literal is compared and any other -resource literal is refused.
    $resourceStrings = @($byName['$spriteResources'].Right.FindAll({ param($n)
        ($n -is [System.Management.Automation.Language.StringConstantExpressionAst] -or $n -is [System.Management.Automation.Language.ExpandableStringExpressionAst]) -and
        $n.Value -like '*-resource:*' }, $true))
    if ($resourceStrings.Count -ne 1) { throw ('PARITY_UNSUPPORTED: expected exactly one -resource literal, found ' + $resourceStrings.Count) }
    if ($resourceStrings[0].Value -ne '-resource:$($_.FullName),EtgmSprites.$folder.$($_.Name)') {
        throw ('PARITY_UNSUPPORTED: unsupported -resource argument: ' + $resourceStrings[0].Value)
    }
    $spriteText = $byName['$spriteResources'].Right.Extent.Text
    foreach ($required in @('Get-ChildItem', 'docs\lobby-v1\assets', '-Filter ''*.png''', 'foreach')) {
        if ($spriteText.IndexOf($required) -lt 0) {
            throw ('PARITY_UNSUPPORTED: $spriteResources does not use the supported resource rule (missing ' + $required + ')')
        }
    }

    # `& $csc ...` has a VariableExpressionAst as its first element, so GetCommandName() is
    # empty; the invocation is identified by that element instead.
    $invocations = @($ast.FindAll({ param($node)
        $node -is [System.Management.Automation.Language.CommandAst] -and
        $node.CommandElements.Count -gt 0 -and $node.CommandElements[0].Extent.Text -eq '$csc' }, $true))
    if ($invocations.Count -ne 1) { throw ('PARITY_AST_UNRESOLVED: expected exactly one $csc invocation, found ' + $invocations.Count) }
    $invocationText = $invocations[0].Extent.Text
    # Every invocation argument must be modelled: the call is exactly `& $csc -noconfig "@$response"`,
    # so an extra argument (or a different order) is refused instead of being accepted.
    $elements = @($invocations[0].CommandElements)
    if ($elements.Count -ne 3) { throw ('PARITY_UNSUPPORTED: $csc invocation has ' + $elements.Count + ' elements, expected 3') }
    if ($elements[1].Extent.Text -ne '-noconfig') { throw ('PARITY_UNSUPPORTED: $csc invocation argument 1 is ' + $elements[1].Extent.Text) }
    if ($elements[2].Extent.Text -ne '"@$response"') { throw ('PARITY_UNSUPPORTED: $csc invocation argument 2 is ' + $elements[2].Extent.Text) }
    return [ordered]@{ csc = $cscPath; flags = $flags; out = $outTemplate; referenceKeys = $referenceKeys
        referenceArrayLiterals = $referenceLiterals.Count; compileArrayLiterals = $compileLiterals.Count
        spriteFolders = $spriteFolders; invocation = $invocationText }
}

$rules = Get-EntryRules $roots.entry
if ($SyntheticEntryDrift) { $rules.flags[0] = '__synthetic_parity_drift__' }
$requiredFlags = @('-nologo', '-utf8output', '-codepage:65001', '-nostdlib+', '-target:library', '-langversion:5', '-optimize+')
foreach ($flag in $requiredFlags) {
    if ($rules.flags -notcontains $flag) { throw ("PARITY_MISMATCH: AST-resolved compile flags lack " + $flag) }
}
if (@(Compare-Object ($rules.spriteFolders | Sort-Object) (@('sprites', 'browser-sprites') | Sort-Object)).Count -ne 0) {
    throw 'PARITY_MISMATCH: AST-resolved sprite folders differ from the expected rule'
}

# ---- identity ----
function Get-SourceRows {
    $rows = @()
    if (-not (Test-Path -LiteralPath $roots.src)) { throw ('SOURCE_ROOT_MISSING: ' + $roots.src) }
    foreach ($file in @(Get-ChildItem -LiteralPath $roots.src -Filter '*.cs' -File | Sort-Object Name)) { $rows += (Get-FileRow $file.FullName $file.Name) }
    return $rows
}
function Get-ResourceRows {
    $rows = @()
    foreach ($folder in @('sprites', 'browser-sprites')) {
        $dir = Join-Path $roots.assets $folder
        if (-not (Test-Path -LiteralPath $dir)) { throw ('RESOURCE_ROOT_MISSING: ' + $dir) }
        foreach ($file in @(Get-ChildItem -LiteralPath $dir -Filter '*.png' -File | Sort-Object Name)) {
            $row = Get-FileRow $file.FullName ($folder + '/' + $file.Name)
            $row.folder = $folder
            $row.logical = ('EtgmSprites.' + $folder + '.' + $file.Name)
            $rows += $row
        }
    }
    return $rows
}
function Get-ReferenceRows([object[]]$referenceKeys) {
    $rows = @()
    foreach ($key in $referenceKeys) {
        $name = $key.Substring($key.IndexOf(':') + 1)
        $dir = $(if ($key.StartsWith('managed:')) { $roots.managed } else { $roots.bepinex })
        $rows += (Get-FileRow (Join-Path $dir $name) $key)
    }
    return $rows
}
function Get-FullIdentity {
    $sourceRows = @(Get-SourceRows)
    $resourceRows = @(Get-ResourceRows)
    $referenceRows = @(Get-ReferenceRows $rules.referenceKeys)
    return [ordered]@{
        sources = [ordered]@{ count = $sourceRows.Count; bytes = (Get-RowBytes $sourceRows); digest = (Get-GroupDigest $sourceRows); missing = @($sourceRows | Where-Object state -eq 'MISSING' | ForEach-Object { $_.name }); rows = $sourceRows }
        resources = [ordered]@{ count = $resourceRows.Count; bytes = (Get-RowBytes $resourceRows); digest = (Get-GroupDigest $resourceRows); missing = @($resourceRows | Where-Object state -eq 'MISSING' | ForEach-Object { $_.name }); rows = $resourceRows }
        references = [ordered]@{ count = $referenceRows.Count; bytes = (Get-RowBytes $referenceRows); digest = (Get-GroupDigest $referenceRows); missing = @($referenceRows | Where-Object state -eq 'MISSING' | ForEach-Object { $_.name }); rows = $referenceRows }
        entry = (Get-FileRow $roots.entry 'build_and_run.ps1')
        tool = (Get-FileRow $roots.tool 'build_review_candidate.ps1')
        runner = (Get-FileRow $roots.runner 'test_build_review_candidate.ps1')
        compiler = (Get-FileRow $(if ($SyntheticCsc) { $SyntheticCsc } else { $rules.csc }) 'csc.exe')
        shell = (Get-FileRow $pwshPath 'pwsh.exe')
    }
}
function Compare-Identity($before, $after) {
    $moved = @()
    foreach ($group in @('sources', 'resources', 'references')) {
        if ($before.$group.digest -ne $after.$group.digest) { $moved += ($group + ':content') }
        if ($before.$group.count -ne $after.$group.count) { $moved += ($group + ':count') }
        $beforeNames = @($before.$group.rows | ForEach-Object { $_.name })
        $afterNames = @($after.$group.rows | ForEach-Object { $_.name })
        if (@(Compare-Object $beforeNames $afterNames).Count -ne 0) { $moved += ($group + ':membership') }
        if (@($after.$group.missing).Count -gt 0) { $moved += ($group + ':missing') }
        # Item level: every entry is compared by state and SHA256, so an equally sized content
        # change is reported by name instead of only as a group digest difference.
        $beforeRows = @{}
        foreach ($row in @($before.$group.rows)) { $beforeRows[[string]$row.name] = ([string]$row.state + ':' + [string]$row.sha256) }
        foreach ($row in @($after.$group.rows)) {
            $key = [string]$row.name
            if (-not $beforeRows.ContainsKey($key)) { $moved += ($group + ':added:' + $key); continue }
            if ($beforeRows[$key] -ne ([string]$row.state + ':' + [string]$row.sha256)) { $moved += ($group + ':changed:' + $key) }
        }
    }
    foreach ($single in @('entry', 'tool', 'runner', 'compiler', 'shell')) {
        if ($before.$single.state -ne $after.$single.state) { $moved += ($single + ':state'); continue }
        if ($before.$single.state -eq 'PRESENT' -and $before.$single.sha256 -ne $after.$single.sha256) { $moved += ($single + ':content') }
    }
    return $moved
}

function Invoke-SyntheticMutation([string]$kind) {
    if ($kind -eq 'none') { return }
    $target = switch ($kind) {
        'source' { (Get-ChildItem -LiteralPath $roots.src -Filter '*.cs' -File | Sort-Object Name)[0].FullName }
        'resource' { (Get-ChildItem -LiteralPath (Join-Path $roots.assets 'sprites') -Filter '*.png' -File | Sort-Object Name)[0].FullName }
        'reference' { (Get-ChildItem -LiteralPath $roots.managed -Filter '*.dll' -File | Sort-Object Name)[0].FullName }
        'entry' { $roots.entry }
        'tool' { $roots.tool }
        'runner' { $roots.runner }
    }
    $bytes = [IO.File]::ReadAllBytes($target)
    $bytes[0] = $bytes[0] -bxor 0x01
    [IO.File]::WriteAllBytes($target, $bytes)
}
function Invoke-SyntheticRemoval {
    if ($SyntheticDropResource) { Remove-Item -LiteralPath (Get-ChildItem -LiteralPath (Join-Path $roots.assets 'sprites') -Filter '*.png' -File | Sort-Object Name)[0].FullName -Force }
    if ($SyntheticDropReference) { Remove-Item -LiteralPath (Get-ChildItem -LiteralPath $roots.managed -Filter '*.dll' -File | Sort-Object Name)[0].FullName -Force }
}

$cases = New-Object System.Collections.ArrayList
$identityBefore = $null; $identityAfter = $null; $identityFence = $null
$cleanupStat = [ordered]@{ beforeDelete = $null; afterDelete = $null; residual = @(); state = 'NOT_ATTEMPTED' }
$compileChild = $null
$diagnostics = @(); $candidate = $null; $retained = $null; $moved = @()

if (Test-Path -LiteralPath $fixture) { throw "FIXTURE_ROOT_NOT_FRESH: $fixture" }
$fixture = Assert-Under $fixture $tempRoot 'fixture'
Assert-NoReparseAncestors $fixture
if (Test-Path -LiteralPath $localDir) { throw "RESULT_DIR_EXISTS: $localDir" }

try {
    $state.stage = 'identity-before'
    New-Item -ItemType Directory -Path $fixture | Out-Null
    $identityBefore = Get-FullIdentity
    if (@($identityBefore.sources.missing).Count -gt 0) { throw ('SOURCE_MISSING: ' + (@($identityBefore.sources.missing) -join ',')) }
    if (@($identityBefore.references.missing).Count -gt 0) { throw ('REFERENCE_MISSING: ' + (@($identityBefore.references.missing) -join ',')) }
    if (@($identityBefore.resources.missing).Count -gt 0) { throw ('RESOURCE_MISSING: ' + (@($identityBefore.resources.missing) -join ',')) }
    if ($identityBefore.sources.count -eq 0) { throw 'NO_SOURCES: the source scan found no .cs files' }
    if ($identityBefore.resources.count -eq 0) { throw 'NO_RESOURCES: the resource scan found no .png files' }
    if ($identityBefore.references.count -ne $rules.referenceKeys.Count) { throw ('REFERENCE_SET_MISMATCH: identity=' + $identityBefore.references.count + ' entry=' + $rules.referenceKeys.Count) }
    foreach ($single in @('entry', 'tool', 'runner', 'compiler', 'shell')) {
        if ($identityBefore.$single.state -ne 'PRESENT') { throw ($single.ToUpper() + '_MISSING: ' + $identityBefore.$single.path) }
    }
    if ($SyntheticMissingReferenceFile) {
        $identityBefore.references.rows += (Get-FileRow (Join-Path $roots.managed '__synthetic_missing__.dll') 'managed:__synthetic_missing__.dll')
        $identityBefore.references.count += 1
        $identityBefore.references.missing = @('managed:__synthetic_missing__.dll')
        throw 'REFERENCE_MISSING: managed:__synthetic_missing__.dll'
    }
    Invoke-SyntheticMutation $SyntheticMutateAfterPre
    Invoke-SyntheticRemoval

    if ($PlanOnly) {
        [void]$cases.Add([ordered]@{ name = 'plan-only'; ran = $false; note = 'identity + AST parity only; the compiler was not invoked' })
        $state.stage = 'plan-only'
        $state.ok = $true
    } else {
        $state.stage = 'compile'
        $privateOut = Join-Path $fixture 'EtgMultiplayerMod.dll'
        $response = Join-Path $fixture 'product-compile.rsp'
        $null = Assert-Under $privateOut $fixture 'output'
        $null = Assert-Under $response $fixture 'response'
        $compileArgs = @($rules.flags) + @($rules.out.Replace('$out', $privateOut))
        foreach ($row in $identityBefore.sources.rows) { $compileArgs += $row.path }
        foreach ($row in $identityBefore.references.rows) { $compileArgs += ('-r:' + $row.path) }
        foreach ($row in $identityBefore.resources.rows) { $compileArgs += ('-resource:' + $row.path + ',' + $row.logical) }
        if ($SyntheticExtraSource) {
            $broken = Join-Path $fixture 'synthetic-broken.cs'
            Set-Content -LiteralPath $broken -Value "public class SyntheticBroken { public void M() { int x = ; } }" -Encoding utf8
            $compileArgs += $broken
        }
        [IO.File]::WriteAllLines($response, @($compileArgs | ForEach-Object { '"' + $_ + '"' }), [Text.UTF8Encoding]::new($true))
        $compileOut = Join-Path $fixture 'compile.out'; $compileErr = Join-Path $fixture 'compile.err'
        $compileChild = Start-Process -FilePath $identityBefore.compiler.path -ArgumentList ("-noconfig `"@" + $response + "`"") -WindowStyle Hidden -PassThru `
            -WorkingDirectory $fixture -RedirectStandardOutput $compileOut -RedirectStandardError $compileErr
        # The live child is registered immediately, so every later path -- including a throw from
        # the log readers -- still knows exactly which process this round started.
        $childIdentity = 'UNKNOWN'
        try { $childIdentity = $compileChild.StartTime.ToString('o') } catch { }
        $waited = $true
        try { $null = Wait-Process -Id $compileChild.Id -Timeout $CompileTimeoutSeconds -ErrorAction Stop } catch { $waited = $false }
        $terminal = Get-ChildTerminal $compileChild
        if ($terminal -ne 'EXITED') {
            # Bounded compile: only this round's exact child object is signalled -- never a fresh
            # PID lookup -- so a recycled PID can not be killed by mistake.
            try { $compileChild.Kill() } catch { }
            $terminal = Wait-ChildTerminal $compileChild 40 100
            if ($terminal -eq 'EXITED') { $terminal = 'TERMINATED_TIMEOUT' }
            $waited = $false
        }
        $drained = $true
        $compileLog = ''
        try {
            # A real read of both redirected streams: an unreadable log is UNKNOWN, not drained.
            $compileLog = [IO.File]::ReadAllText($compileOut) + [IO.File]::ReadAllText($compileErr)
        } catch {
            $drained = $false
            $state.childReadError = $_.Exception.Message
        }
        foreach ($match in [regex]::Matches($compileLog, '([^\r\n]*error CS\d+:[^\r\n]+)')) { $diagnostics += $match.Groups[1].Value.Trim() }
        $exitCode = -1
        if ($terminal -eq 'EXITED') { try { $exitCode = $compileChild.ExitCode } catch { $exitCode = -1 } }
        [void]$cases.Add([ordered]@{ name = 'full-product-compile'; ran = $true; pid = $compileChild.Id; started = $childIdentity
            waited = $waited; terminal = $terminal; exit = $exitCode; drained = $drained; diagnostics = $diagnostics.Count })
        $state.childPid = $compileChild.Id
        $state.childTerminal = $terminal
        $state.childDrained = $drained
        if ($terminal -eq 'UNTERMINATED' -or $terminal -eq 'UNKNOWN') { $state.childUnterminated = $true; throw ('COMPILE_CHILD_NOT_TERMINAL: ' + $terminal) }
        if (-not $drained) { $state.childUndrained = $true; throw 'COMPILE_OUTPUT_NOT_DRAINED' }
        if (-not $waited) { throw ('COMPILE_TIMEOUT: pid=' + $compileChild.Id + ' exceeded ' + $CompileTimeoutSeconds + 's terminal=' + $terminal) }
        if ($terminal -ne 'EXITED' -and $terminal -ne 'TERMINATED_TIMEOUT') { throw ('COMPILE_CHILD_NOT_TERMINAL: ' + $terminal) }
        if ($exitCode -ne 0) {
            throw ("PRODUCT_COMPILE_FAILED: exit=" + $exitCode + " diagnostics=" + $diagnostics.Count + " first=" + $(if ($diagnostics.Count -gt 0) { $diagnostics[0] } else { 'none' }))
        }
        if (-not (Test-Path -LiteralPath $privateOut)) { throw 'COMPILE_OK_BUT_NO_OUTPUT' }
        $candidate = [ordered]@{ path = $privateOut; bytes = (Get-Item -LiteralPath $privateOut).Length; sha256 = (Get-FileHash -LiteralPath $privateOut -Algorithm SHA256).Hash }
        if ($candidate.bytes -gt $MaxCandidateBytes) { throw ('CANDIDATE_TOO_LARGE: ' + $candidate.bytes + ' > ' + $MaxCandidateBytes) }
        $candidateBytes = [IO.File]::ReadAllBytes($privateOut)
        $byteHash = Get-BytesHash $candidateBytes
        if ($byteHash -ne $candidate.sha256) { throw ('CANDIDATE_BYTE_IDENTITY_MISMATCH: ' + $byteHash) }
        $state.stage = 'identity-after'
        $identityAfter = Get-FullIdentity
        $moved = Compare-Identity $identityBefore $identityAfter
        if ($moved.Count -gt 0) { $state.drift = $true; throw ('DRIFT: concurrent change during the compile window: ' + ($moved -join ',')) }
        $state.stage = 'compiled'
        $state.ok = $true
    }
} catch {
    $state.failure = $_.Exception.Message
} finally {
    try {
        $state.phase = 'fence'
        $identityFence = Get-FullIdentity
        if ($SyntheticFenceDrift -and $null -ne $identityFence.sources -and @($identityFence.sources.rows).Count -gt 0) {
            # In-memory only: proves that a final-fence failure refuses retention. No real input
            # file is touched, so this cannot be mistaken for a product-tree mutation.
            $identityFence.sources.rows[0].sha256 = 'SYNTHETIC_FENCE_DRIFT'
        }
        if ($null -ne $identityBefore) {
            $moved = @($moved) + @(Compare-Identity $identityBefore $identityFence)
            $moved = @($moved | Select-Object -Unique)
            if ($moved.Count -gt 0) {
                $state.drift = $true
                $state.ok = $false
                if (-not $state.failure) { $state.failure = 'DRIFT_FINAL_FENCE: ' + ($moved -join ',') }
            }
        }
    } catch {
        $state.ok = $false
        if (-not $state.failure) { $state.failure = 'IDENTITY_FENCE_ERROR: ' + $_.Exception.Message }
    }
    try {
        $state.phase = 'cleanup'
        Assert-Under $fixture $tempRoot 'cleanup'
        Assert-NoReparseAncestors $fixture
        Assert-TreeNoReparse $fixture
        $cleanupStat.beforeDelete = Get-TreeStat $fixture
        $scan = Get-LiveFixtureProcesses $fixture
        $cleanupStat.scanned = $scan.scanned
        $live = @($scan.live)
        if (-not $scan.scanned) {
            $cleanupStat.state = 'BLOCKED_SCAN_UNKNOWN'
            $cleanupStat.residual += ('scan:' + $scan.error)
            $state.ok = $false
            $live += 'scan-unknown'
        }
        # The compiler child is tracked through its exact process object, never a PID lookup.
        if ($null -ne $compileChild) {
            $childState = Get-ChildTerminal $compileChild
            $cleanupStat.childTerminal = $childState
            if ($childState -ne 'EXITED') { $live += ('compiler-child:' + $compileChild.Id + ':' + $childState) }
        }
        if ($state.childUnterminated -or $state.childUndrained) {
            $state.ok = $false
            $live += ('child-state:' + [string]$state.childTerminal + ':' + [string]$state.childDrained)
        }
        if ($live.Count -gt 0) {
            $cleanupStat.state = 'BLOCKED_LIVE_PROCESS'
            $cleanupStat.residual += $live
            $state.ok = $false
        } else {
            $cleanupStat.confirmed = $true
            if (Test-Path -LiteralPath $fixture) {
                Remove-Item -LiteralPath $fixture -Recurse -Force
                if (Test-Path -LiteralPath $fixture) { $cleanupStat.state = 'BLOCKED_RESIDUAL'; $state.ok = $false } else { $cleanupStat.state = 'DELETED' }
            } else {
                $cleanupStat.state = 'DELETED'
            }
        }
        $cleanupStat.afterDelete = Get-TreeStat $fixture
        if ($cleanupStat.state -eq 'DELETED' -and ($cleanupStat.afterDelete.bytes -ne 0 -or $cleanupStat.afterDelete.files -ne 0)) {
            $cleanupStat.state = 'BLOCKED_RESIDUAL'; $state.ok = $false
        }
        $state.cleanup = $cleanupStat.state
        # Retention is the last step: the candidate bytes were read into memory right after the
        # compile, and they are written out only once every fence and the cleanup confirmation
        # have passed and the fixture is verifiably gone. Nothing is ever copied from a path the
        # cleanup already removed, and an unqualified DLL never reaches local/.
        if ($RetainCandidate -and $state.ok -and -not $state.drift -and $null -ne $candidateBytes -and $cleanupStat.state -eq 'DELETED') {
            $retainedPath = $null
            try {
                if (Test-Path -LiteralPath $localDir) { throw "RESULT_DIR_EXISTS: $localDir" }
                Assert-NoReparseAncestors $localDir
                New-Item -ItemType Directory -Path $localDir | Out-Null
                $retainedPath = Join-Path $localDir 'EtgMultiplayerMod.dll'
                if (Test-Path -LiteralPath $retainedPath) { throw ('RETAIN_PATH_EXISTS: ' + $retainedPath) }
                # CreateNew, flush to disk, close, then re-read and re-hash: an existing file is
                # never overwritten and the written artifact must match the compile identity.
                $stream = [IO.File]::Open($retainedPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
                try { $stream.Write($candidateBytes, 0, $candidateBytes.Length); $stream.Flush($true) } finally { $stream.Dispose() }
                $retainedHash = (Get-FileHash -LiteralPath $retainedPath -Algorithm SHA256).Hash
                if ($retainedHash -ne $candidate.sha256) {
                    # The file stays on disk: an unqualified artifact is recorded as residue and is
                    # never removed through a side channel.
                    $retained = [ordered]@{ state = 'UNQUALIFIED_RESIDUE'; path = $retainedPath
                        bytes = (Get-Item -LiteralPath $retainedPath).Length; sha256 = $retainedHash; expected = $candidate.sha256 }
                    $state.ok = $false
                    if (-not $state.failure) { $state.failure = 'RETAIN_HASH_MISMATCH: ' + $retainedHash }
                } else {
                    $retained = [ordered]@{ state = 'RETAINED'; path = $retainedPath; bytes = (Get-Item -LiteralPath $retainedPath).Length; sha256 = $retainedHash }
                }
            } catch {
                $state.ok = $false
                if (-not $state.failure) { $state.failure = 'RETAIN_FAILED: ' + $_.Exception.Message }
            }
        } elseif ($RetainCandidate) {
            $retained = [ordered]@{ state = 'REFUSED'; reason = 'every fence and the cleanup confirmation must pass before retention' }
        }
    } catch {
        $cleanupStat.state = 'BLOCKED_SAFETY'
        $state.cleanup = 'BLOCKED_SAFETY'
        $state.ok = $false
        if (-not $state.failure) { $state.failure = 'CLEANUP_ERROR: ' + $_.Exception.Message }
    }
}

# Retention ran inside the cleanup segment above: it is gated on the final fence and on the
# cleanup confirmation, and it copies before the fixture holding the artifact is removed.

if (-not (Test-Path -LiteralPath $localDir)) { Assert-NoReparseAncestors $localDir; New-Item -ItemType Directory -Path $localDir | Out-Null }
$report = [ordered]@{
    task = 'issue4-dsh-candidate-build-review-20261013'
    rework = 'F9'
    taskId = 'task_e8a4ddbfd989'
    dispatchId = 'ctx_48d11d9e3f2b'
    command = 'pwsh -NoProfile -File tools/build_review_candidate.ps1'
    mode = $(if ($PlanOnly) { 'PlanOnly' } else { 'PrivateCompile' })
    synthetic = [ordered]@{ mirror = $mirror; mutateAfterPre = $SyntheticMutateAfterPre; dropResource = [bool]$SyntheticDropResource
        dropReference = [bool]$SyntheticDropReference; extraSource = [bool]$SyntheticExtraSource
        entryDrift = [bool]$SyntheticEntryDrift; csc = $SyntheticCsc; fenceDrift = [bool]$SyntheticFenceDrift }
    baseline = [ordered]@{ head = (& git rev-parse HEAD 2>$null); originMain = (& git rev-parse origin/main 2>$null) }
    authority = [ordered]@{
        entry = $roots.entry
        resolvedBy = 'PowerShell AST: $csc / $compileArgs / $references / $spriteResources assignments plus the single $csc invocation'
        flags = $rules.flags
        outTemplate = $rules.out
        referenceKeys = $rules.referenceKeys
        spriteFolders = $rules.spriteFolders
        invocation = $rules.invocation
        neverWritten = @('build/EtgMultiplayerMod.dll', 'build/product-compile.rsp', 'BepInEx/plugins', 'saves', 'configuration')
    }
    identityBefore = $identityBefore
    identityAfter = $identityAfter
    identityFence = $identityFence
    moved = $moved
    cases = $cases
    candidate = $candidate
    retained = $retained
    diagnostics = $diagnostics
    drift = $state.drift
    fixture = [ordered]@{ root = $fixture; cleanup = $cleanupStat }
    stage = $state.stage
    ok = $state.ok
    failure = $state.failure
    evidenceLimits = @(
        'A successful full-product compile qualifies the build only. It is not native acceptance, not a runtime test and not a deployment.',
        'No Unity native method body, no EtG process and no game assembly execution happens here; the compiler reads the game assemblies as references.',
        'Any concurrent change - content, membership, entry, tool, runner, compiler or shell - is reported as DRIFT and never presented as qualified.'
    )
}
$resultWritten = $false
try {
    $stream = [IO.File]::Open((Join-Path $localDir 'result.json'), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    $writer = New-Object IO.StreamWriter($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.Write(($report | ConvertTo-Json -Depth 8)) } finally { $writer.Dispose(); $stream.Dispose() }
    $resultWritten = $true
} catch {
    Write-Host ("FAIL result-write: " + $_.Exception.Message)
    $state.ok = $false
    if (-not $state.failure) { $state.failure = 'RESULT_WRITE_FAILED: ' + $_.Exception.Message }
}

if (-not $state.ok) {
    Write-Host ("FAIL stage=" + $state.stage + " cleanup=" + $state.cleanup + " drift=" + $state.drift + " moved=" + ($moved -join ',') + " written=" + $resultWritten + " retained=" + $(if ($retained) { $retained.state } else { 'none' }) + " reason=" + $state.failure + " result=" + (Join-Path $localDir 'result.json'))
    throw ("ISSUE4_CANDIDATE_FAILED: " + $state.failure)
}
Write-Host ("PASS stage=" + $state.stage + " sources=" + $identityBefore.sources.count + "/" + $identityBefore.sources.bytes + " png=" + $identityBefore.resources.count + " refs=" + $identityBefore.references.count + " dll=" + $(if ($candidate) { $candidate.sha256 } else { 'not-built' }) + " retained=" + $(if ($retained -and $retained.path) { 'yes' } else { 'no' }) + " cleanup=" + $cleanupStat.state + " bytes=" + $cleanupStat.beforeDelete.bytes + '/' + $cleanupStat.beforeDelete.files + '->' + $cleanupStat.afterDelete.bytes + '/' + $cleanupStat.afterDelete.files + " result=" + (Join-Path $localDir 'result.json'))
