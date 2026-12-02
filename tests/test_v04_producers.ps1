#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [switch]$Smoke
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1')

$root = Split-Path -Parent $PSScriptRoot

# === K2 owned-Temp + bounded-child harness ====================================
# Shape ported from the reviewed tests/run_work_governor_review.ps1
# (Assert-FreshRoot / Invoke-Child / Get-ScopeSize) with four hard rules:
#   * every write is gated on $exactOwnedRoot, which is set only after this
#     runner exclusively created its own fresh GUID directory; a rejected
#     directory therefore receives ZERO writes (no receipt, no error file);
#   * receipts use FileMode::CreateNew + Flush(true) + read-back under numbered
#     names, so no earlier receipt can ever be overwritten;
#   * every child is bounded (wait timeout, kill + bounded re-verify, bounded
#     drain) and carries pid + start time + image hash; an unverified kill is
#     UNKNOWN, and a stream that only ended because the child was killed is not
#     counted as drained;
#   * the closing fence checks scope, identity and liveness independently and
#     merges every failure into .problems instead of losing the rest of the
#     evidence to one error file.
$runId = [guid]::NewGuid().ToString('N')
$ownershipTag = 'etgm-k2-v04'
$script:k2Children = New-Object System.Collections.Generic.List[object]
$script:k2Clock = New-Object System.Collections.Generic.List[object]
$script:k2Frozen = New-Object System.Collections.Generic.List[object]
$script:k2Toolchain = New-Object System.Collections.Generic.List[object]
$script:k2Problems = New-Object System.Collections.Generic.List[string]
$identity = New-Object System.Collections.Generic.List[object]
$identityRoot = $root
$script:k2FrozenBySource = @{}
$k2Ledger = $identity
$exactOwnedRoot = $null
$k2OrigField = 'path'; $k2OrigHash = 'sha256Before'; $k2DerivedField = ''; $k2DerivedHash = ''
$k2Status = 'UNKNOWN'; $k2Failure = ''; $k2ScopeBefore = $null
function Get-K2AncestorChain([string]$Path) {
    $list = @(); $cur = [IO.Path]::GetFullPath($Path)
    while ($cur) {
        $list += $cur
        $parent = [IO.Path]::GetDirectoryName($cur)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $cur) { break }
        $cur = $parent
    }
    return ,$list
}
function Add-K2Problem([string]$Text) { $script:k2Problems.Add([string]$Text) }
function Add-K2ToolIdentity([string]$Path, [string]$Role) {
    try {
        if ($Path -and (Test-Path -LiteralPath $Path -PathType Leaf)) {
            $item = Get-Item -LiteralPath $Path
            $script:k2Toolchain.Add([pscustomobject]@{ role = $Role; path = $item.FullName; bytes = $item.Length
                sha256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash; sha256After = ''; missing = $false })
        } else {
            $script:k2Toolchain.Add([pscustomobject]@{ role = $Role; path = [string]$Path; bytes = $null; sha256 = ''; sha256After = ''; missing = $true })
        }
    } catch { Add-K2Problem('tool identity failed for ' + $Role + ': ' + ($_ | Out-String).Trim()) }
}
function Get-K2IdentityEntry([string]$Path) {
    $item = Get-Item -LiteralPath $Path -ErrorAction Stop
    $full = $item.FullName
    $baseFull = [IO.Path]::GetFullPath($identityRoot) + [IO.Path]::DirectorySeparatorChar
    if ($full.StartsWith($baseFull, [StringComparison]::OrdinalIgnoreCase)) {
        $kind = 'original'; $rel = $full.Substring($baseFull.Length)
    } else {
        $kind = 'generated'; $rel = $full
    }
    return [pscustomobject]@{ kind = $kind; path = $full; relative = $rel; bytes = $item.Length
        sha256Before = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash; sha256After = '' }
}
Add-K2ToolIdentity $PSCommandPath 'runner'
function Get-K2ControllerChain {
    $chain = New-Object System.Collections.Generic.List[int]
    try {
        $cursor = $PID
        for ($i = 0; $i -lt 16; $i++) {
            $proc = Get-CimInstance Win32_Process -Filter ('ProcessId=' + $cursor) -ErrorAction Stop
            if (-not $proc -or -not $proc.ParentProcessId -or [int]$proc.ParentProcessId -eq $cursor) { break }
            $chain.Add([int]$proc.ParentProcessId)
            $cursor = [int]$proc.ParentProcessId
        }
    } catch { Add-K2Problem('controller chain walk failed: ' + ($_ | Out-String).Trim()) }
    return $chain
}
function Assert-K2FreshRoot([string]$Path) {
    if (-not [IO.Path]::IsPathFullyQualified($Path)) { throw "ROOT_NOT_ABSOLUTE: $Path" }
    if ((Split-Path -Leaf $Path) -notmatch ('^' + [regex]::Escape($ownershipTag) + '-[0-9a-f]{32}$')) { throw "ROOT_LEAF_MISMATCH: $Path" }
    $tempFull = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if (-not ([IO.Path]::GetFullPath($Path) + [IO.Path]::DirectorySeparatorChar).StartsWith($tempFull, [StringComparison]::OrdinalIgnoreCase)) {
        throw "ROOT_OUTSIDE_TEMP: $Path"
    }
    if (Test-Path -LiteralPath $Path) { throw "ROOT_EXISTS: $Path" }
    foreach ($p in (Get-K2AncestorChain $Path)) {
        if (-not (Test-Path -LiteralPath $p)) { continue }
        if (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "REPARSE_ANCESTOR: $p" }
    }
    $null = New-Item -ItemType Directory -Path $Path
    if (-not (Test-Path -LiteralPath $Path -PathType Container)) { throw "ROOT_NOT_CREATED: $Path" }
    if (@(Get-ChildItem -LiteralPath $Path -Force).Count -ne 0) { throw "ROOT_NOT_EMPTY: $Path" }
    return $Path
}
$script:k2Artifacts = New-Object System.Collections.Generic.List[object]
$script:k2Consumers = @{}
function Register-K2Artifact([string]$Path, [string]$Role, [string]$Generator, [string]$Source, [string]$Stage, [string]$GenerationId = '', [string]$PredecessorGenId = '') {
    # Source intent (stage=intent) at the real write/compile/copy call site: round,
    # case in flight, producer and inputs.  A path that merely sits outside the
    # repository is NOT evidence of generation; only Complete-K2Artifact, which
    # binds this round's real output identity, turns an intent into a credential.
    if ([string]::IsNullOrEmpty($Path)) { return }
    if ([string]::IsNullOrEmpty($GenerationId)) { $script:k2GenSeq++; $GenerationId = 'g' + $script:k2GenSeq.ToString('D4') }
    $full = [IO.Path]::GetFullPath($Path)
    $script:k2Artifacts.Add([pscustomobject]@{ path = $full; role = $Role
        case = [string]$script:k2CaseName; generator = $Generator; source = $Source; stage = $Stage
        genId = $GenerationId; completedBy = ''; predecessorGenId = $PredecessorGenId; consumers = @()
        supersededBy = ''; supersededAt = ''
        completedSha256 = ''; completedBytes = 0L; completedAt = ''; purpose = '' })
}
function Complete-K2Artifact([string]$Path, [string]$Purpose, [string]$Stage = 'completed', [string]$GenerationId = '') {
    $full = [IO.Path]::GetFullPath($Path)
    foreach ($a in $script:k2Artifacts) {
        if ($a.path -ne $full -or $a.stage -eq 'completed' -or $a.stage -eq 'leftover' -or $a.stage -eq 'partial' -or $a.stage -eq 'unproven' -or $a.stage -eq 'superseded') { continue }
        if (-not [string]::IsNullOrEmpty($GenerationId) -and -not [string]::IsNullOrEmpty($a.genId) -and $a.genId -cne $GenerationId) {
            # A different call/child claiming this path must not complete the intent.
            Add-K2Problem('artifact completion generation mismatch: ' + $full + ' (' + $a.genId + ' != ' + $GenerationId + ')')
            continue
        }
        if (-not [string]::IsNullOrEmpty($GenerationId)) { $a.completedBy = $GenerationId }
        try {
            $k2Exists = Test-Path -LiteralPath $full -PathType Leaf
            if ($k2Exists) {
                $a.completedSha256 = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
                $a.completedBytes = (Get-Item -LiteralPath $full).Length
                $a.completedAt = [DateTime]::UtcNow.ToString('o')
            }
            $a.purpose = $Purpose; $a.stage = $Stage
            if ($script:k2Consumers.ContainsKey($full)) { $a.consumers = [object[]]$script:k2Consumers[$full] }
            if (-not $k2Exists -and $Stage -eq 'completed') {
                $a.stage = 'unproven'; Add-K2Problem('artifact completion unproven (missing output): ' + $full)
            }
        } catch { Add-K2Problem('artifact completion unreadable: ' + $full + ' : ' + ($_ | Out-String).Trim()) }
    }
}
function Write-K2Bytes([string]$Path, [byte[]]$Bytes, [string]$Role, [string]$Generator, [string]$Source) {
    # Real binary creation point: the ledger entry is bound here, not at cleanup.
    # Generation-before order: the intent (unique id, input identity, purpose) is
    # registered BEFORE the real write, so an interrupted or throwing write still
    # leaves a recorded intent instead of an unregistered product.
    $k2GenId = 'g' + ([guid]::NewGuid().ToString('N').Substring(0, 12))
    $k2Pre = Resolve-K2Predecessor $Path
    Register-K2Artifact $Path $Role $Generator ('input-bytes:sha256:' + (Get-K2BytesSha $Bytes) + ' len:' + $Bytes.Length + ' ' + $Source + ' ' + (Get-K2Prestate $Path)) 'intent' $k2GenId $(if ($k2Pre) { $k2Pre.genId } else { '' })
    [IO.File]::WriteAllBytes($Path, $Bytes)
    Complete-K2Artifact $Path ($Role + ': produced by ' + $Generator + ' in this round') 'completed' $k2GenId
    Close-K2Superseded $k2Pre $Path $k2GenId
}
function Copy-K2Artifact([string]$From, [string]$To, [string]$Role) {
    # Real copy point: the source identity is hashed here and carried with the copy.
    $k2SrcSha = ''
    try { $k2SrcSha = (Get-FileHash -LiteralPath $From -Algorithm SHA256).Hash }
    catch { Add-K2Problem('copy source unreadable: ' + $From + ' : ' + ($_ | Out-String).Trim()) }
    $k2GenId = 'g' + ([guid]::NewGuid().ToString('N').Substring(0, 12))
    $k2Pre = Resolve-K2Predecessor $To
    Register-K2Artifact $To $Role ('Copy-Item from ' + $From) (('sha256:' + $k2SrcSha) + ' ' + (Get-K2Prestate $To)) 'intent' $k2GenId $(if ($k2Pre) { $k2Pre.genId } else { '' })
    if (-not $k2SrcSha) {
        # An unprovable source must not be copied: keep the intent as unfinished
        # failure evidence instead of producing an unattributable file.
        Add-K2Problem('copy source identity unproven, copy refused: ' + $From + ' -> ' + $To)
        Complete-K2Artifact $To 'copy refused: source identity unproven' 'partial' $k2GenId
        return
    }
    Copy-Item -LiteralPath $From -Destination $To -Force
    Complete-K2Artifact $To ($Role + ': copied from ' + $From + ' in this round') 'completed' $k2GenId
    Close-K2Superseded $k2Pre $To $k2GenId
}
function Set-K2Text([string]$Path, [string]$Text, [string]$Role, [string]$Source, [string]$Encoding = 'utf8') {
    # Real text/transform/log point: the produced content is the completion identity.
    $k2GenId = 'g' + ([guid]::NewGuid().ToString('N').Substring(0, 12))
    $k2Pre = Resolve-K2Predecessor $Path
    Register-K2Artifact $Path $Role 'Set-Content' ('input-text:sha256:' + (Get-K2TextSha $Text) + ' chars:' + $Text.Length + ' ' + $Source + ' ' + (Get-K2Prestate $Path)) 'intent' $k2GenId $(if ($k2Pre) { $k2Pre.genId } else { '' })
    Set-Content -LiteralPath $Path -Value $Text -Encoding $Encoding
    Complete-K2Artifact $Path ($Role + ': written in this round') 'completed' $k2GenId
    Close-K2Superseded $k2Pre $Path $k2GenId
}
function Get-K2Prestate([string]$Path) {
    # Prior-state identity of a rewrite: the exact bytes the path held before this write.
    # A transform can only be reproduced if the input it started from is named, not implied.
    $full = [IO.Path]::GetFullPath($Path)
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        return 'prestate:sha256:' + (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    }
    return 'prestate:absent'
}
function Add-K2Consumer([string]$Path, [string]$Consumer) {
    # Real consumption relation: who reads this artifact and in which role. Cleanup must
    # decide retention from these recorded relations, not from a role string or a case label.
    if ([string]::IsNullOrEmpty($Path)) { return }
    $k = [IO.Path]::GetFullPath($Path)
    if (-not $script:k2Consumers.ContainsKey($k)) { $script:k2Consumers[$k] = New-Object System.Collections.Generic.List[string] }
    if (-not $script:k2Consumers[$k].Contains($Consumer)) { $script:k2Consumers[$k].Add($Consumer) }
}
function Resolve-K2Predecessor([string]$Path) {
    # The predecessor is verified against the real pre-write bytes: exactly one live
    # credential for this path whose recorded output identity equals what is on disk
    # right now.  Text labels are never proof, an absent path with live credentials is
    # unknown, and two matching credentials are ambiguous: both are refused rather than
    # blanket-closed by path.
    $full = [IO.Path]::GetFullPath($Path)
    $k2PreSha = ''; $k2PreBytes = -1L
    try {
        if (Test-Path -LiteralPath $full -PathType Leaf) {
            $k2PreSha = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
            $k2PreBytes = (Get-Item -LiteralPath $full).Length
        }
    } catch { Add-K2Problem('predecessor prestate unreadable: ' + $full + ' : ' + ($_ | Out-String).Trim()); return $null }
    $k2Live = New-Object System.Collections.Generic.List[object]
    $k2AnyLive = $false
    foreach ($a in $script:k2Artifacts) {
        if ($a.path -ne $full) { continue }
        if ($a.stage -notin @('completed', 'leftover', 'partial')) { continue }
        $k2AnyLive = $true
        if (-not $k2PreSha) { continue }
        if ([string]$a.completedSha256 -cne $k2PreSha) { continue }
        if ([long]$a.completedBytes -ne $k2PreBytes) { continue }
        $k2Live.Add($a)
    }
    if (-not $k2PreSha -and $k2AnyLive) {
        Add-K2Problem('artifact predecessor unknown (path absent with live credentials): ' + $full)
        return $null
    }
    if ($k2Live.Count -gt 1) {
        Add-K2Problem('artifact predecessor ambiguous: ' + $full + ' (' + $k2Live.Count + ' live credentials match the pre-write identity)')
        return $null
    }
    if ($k2Live.Count -eq 1) { return $k2Live[0] }
    return $null
}
function Close-K2Superseded($Predecessor, [string]$Path, [string]$GenerationId) {
    # Only the predecessor verified against the real pre-write identity is closed, and
    # only after the new generation completed under the same id.  Nothing is closed by
    # path alone and nothing is deleted: the record keeps its own SHA/bytes as history.
    if (-not $Predecessor) { return }
    $full = [IO.Path]::GetFullPath($Path)
    if ($Predecessor.path -ne $full) { Add-K2Problem('artifact predecessor path mismatch: ' + $full); return }
    if ($Predecessor.stage -notin @('completed', 'leftover', 'partial')) { return }
    $Predecessor.stage = 'superseded'
    $Predecessor.supersededBy = $GenerationId
    $Predecessor.supersededAt = [DateTime]::UtcNow.ToString('o')
    $Predecessor.purpose = 'superseded by generation ' + $GenerationId + ' in this round (verified pre-write identity)'
}
function Get-K2TextSha([string]$Text) {
    # Content identity of an in-memory pre-transform text: the mutant is only reproducible
    # if the exact text it was derived from is named, not merely the case it belonged to.
    if ($null -eq $Text) { return 'absent' }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '') }
    finally { $sha.Dispose() }
}
function Get-K2BytesSha([byte[]]$Bytes) {
    # Byte-exact identity of the in-memory payload about to be written: no truncation,
    # no re-encoding, no "close enough" length - the ledger names these very bytes.
    if ($null -eq $Bytes) { return 'absent' }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '') }
    finally { $sha.Dispose() }
}
function Write-K2Exclusive([string]$Path, [string]$Text, [string]$Role = 'generated-source') {
    $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
    # Generation-before order: intent first (exact input bytes + purpose), then the
    # exclusive create and readback, then completion under the same generation id.
    $k2InSha = ([BitConverter]::ToString([System.Security.Cryptography.SHA256]::Create().ComputeHash($bytes))).Replace('-', '')
    $k2GenId = 'g' + ([guid]::NewGuid().ToString('N').Substring(0, 12))
    $k2Purpose = if ($Role -eq 'generated-source') { 'generated source: regenerable only once no later case needs it' } else { $Role + ': retained evidence for this round' }
    $k2Pre = Resolve-K2Predecessor $Path
    Register-K2Artifact $Path $Role 'Write-K2Exclusive' (('sha256:' + $k2InSha) + ' ' + (Get-K2Prestate $Path)) 'intent' $k2GenId $(if ($k2Pre) { $k2Pre.genId } else { '' })
    $fs = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
    $back = [IO.File]::ReadAllText($Path)
    if ($back -cne $Text) { throw "RECEIPT_READBACK_MISMATCH: $Path" }
    Complete-K2Artifact $Path $k2Purpose 'completed' $k2GenId
    Close-K2Superseded $k2Pre $Path $k2GenId
}
function Test-K2WriteGate([string]$Root) {
    $reasons = New-Object System.Collections.Generic.List[string]
    if (-not $exactOwnedRoot) { $reasons.Add('owned root never established') }
    elseif ($exactOwnedRoot -ne $Root) { $reasons.Add('owned root mismatch') }
    if (-not $Root -or -not [IO.Path]::IsPathFullyQualified($Root)) { $reasons.Add('root not absolute') }
    elseif (-not (Test-Path -LiteralPath $Root -PathType Container)) { $reasons.Add('root not a directory') }
    else {
        $tempFull = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        if (-not ([IO.Path]::GetFullPath($Root) + [IO.Path]::DirectorySeparatorChar).StartsWith($tempFull, [StringComparison]::OrdinalIgnoreCase)) { $reasons.Add('root outside temp') }
        try {
            foreach ($p in (Get-K2AncestorChain $Root)) {
                if (-not (Test-Path -LiteralPath $p)) { continue }
                if (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $reasons.Add('reparse on write path: ' + $p) }
            }
        } catch { $reasons.Add('write-path ancestor check failed: ' + ($_ | Out-String).Trim()) }
    }
    return [pscustomobject]@{ reasons = [object[]]$reasons }
}
function Write-K2Receipt([string]$BaseName, $Value) {
    $gate = Test-K2WriteGate $exactOwnedRoot
    [object[]]$gateReasons = $gate.reasons
    if ($gateReasons.Count -ne 0) {
        Add-K2Problem('receipt refused: ' + ($gateReasons -join '; '))
        return ''
    }
    $json = $Value | ConvertTo-Json -Depth 10
    $stem = [IO.Path]::GetFileNameWithoutExtension($BaseName)
    $ext = [IO.Path]::GetExtension($BaseName)
    for ($i = 0; $i -lt 8; $i++) {
        $name = if ($i -eq 0) { $BaseName } else { $stem + '-' + $i + $ext }
        $candidate = Join-Path $exactOwnedRoot $name
        if ([IO.File]::Exists($candidate)) { continue }
        Write-K2Exclusive $candidate $json 'identity-or-result'
        return $candidate
    }
    Add-K2Problem('receipt slots exhausted: ' + $BaseName)
    return ''
}
function Get-K2Scope([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return [pscustomobject]@{ files = 0; bytes = 0L } }
    $items = @(Get-ChildItem -LiteralPath $Path -Recurse -File -Force -ErrorAction Stop)
    $bytes = 0L; foreach ($i in $items) { $bytes += $i.Length }
    return [pscustomobject]@{ files = $items.Count; bytes = $bytes }
}
function Invoke-K2Child([string]$FilePath, [string[]]$Arguments, [string]$Name, [int]$TimeoutMs, [string]$WorkingDirectory) {
    $psi = [Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $FilePath
    foreach ($a in $Arguments) { $null = $psi.ArgumentList.Add($a) }
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.WorkingDirectory = $WorkingDirectory
    # Generation intent is fixed before the process exists so no registration
    # failure can escape the bounded child lifecycle; completion is bound later.
    # Input identity is the content of the files handed to this child, not the
    # command line that merely mentions them.  Generation intent is fixed before
    # the process exists so no registration failure can escape the bounded child
    # lifecycle; completion is bound later from this child's real exit state.
    $k2Inputs = New-Object System.Collections.Generic.List[string]
    $k2InputProblems = New-Object System.Collections.Generic.List[string]
    foreach ($argIn in @($Arguments)) {
        # -lib: is five characters and -r: is three; a single Substring(3) silently
        # corrupted every library reference and dropped it from the closure.
        $cand = if ($argIn -like '-r:*') { $argIn.Substring(3) } elseif ($argIn -like '-lib:*') { $argIn.Substring(5) } elseif ($argIn -notlike '-*') { $argIn } else { '' }
        if (-not $cand) { continue }
        $cand = $cand.Trim('"')
        if (-not (Test-Path -LiteralPath $cand -PathType Leaf)) { $k2InputProblems.Add('artifact input missing: ' + $cand); continue }
        try { $k2Inputs.Add([IO.Path]::GetFullPath($cand) + '=' + (Get-FileHash -LiteralPath $cand -Algorithm SHA256).Hash) }
        catch { $k2InputProblems.Add('artifact input unreadable: ' + $cand) }
    }
    # The audited compilation set is bound from the toolchain ledger as real
    # path+SHA identities (compiler, response file and every csc.rsp reference),
    # not from a literal placeholder that proves nothing.
    foreach ($k2Tool in $script:k2Toolchain.ToArray()) {
        if ([string]$k2Tool.role -notlike 'csc.*') { continue }
        if ([string]::IsNullOrEmpty($k2Tool.path)) { $k2InputProblems.Add('toolchain input path empty: ' + [string]$k2Tool.role); continue }
        if (-not (Test-Path -LiteralPath $k2Tool.path -PathType Leaf)) { $k2InputProblems.Add('toolchain input missing: ' + [string]$k2Tool.path); continue }
        try { $k2Inputs.Add([IO.Path]::GetFullPath($k2Tool.path) + '=' + (Get-FileHash -LiteralPath $k2Tool.path -Algorithm SHA256).Hash) }
        catch { $k2InputProblems.Add('toolchain input unreadable: ' + [string]$k2Tool.path) }
    }
    $k2InputDigest = ($k2Inputs -join ';')
    $script:k2ChildSeq++
    $k2ChildId = $Name + '#' + $script:k2ChildSeq
    # The child is the real consumer of every file in its audited input closure:
    # this relation, not a role string, is what cleanup must consult.
    foreach ($k2Input in $k2Inputs.ToArray()) {
        Add-K2Consumer (([string]$k2Input).Split('=')[0]) ('child ' + $k2ChildId + ' reads input (' + $Name + ')')
    }
    foreach ($argOut in @($Arguments | Where-Object { $_ -like '-out:*' })) {
        Register-K2Artifact ($argOut.Substring(5).Trim('"')) 'intended-output' $FilePath $k2InputDigest 'intent' $k2ChildId
        Add-K2Consumer ($argOut.Substring(5).Trim('"')) ('case ' + $script:k2CaseName + ' reads this child output')
    }
    if ($k2InputProblems.Count -ne 0) {
        # Generation must not start on an unprovable input closure: keep the intent
        # as unfinished failure evidence and report, instead of running the child
        # and discovering the gap only after it produced output.
        foreach ($k2Ip in $k2InputProblems) { Add-K2Problem($k2Ip) }
        foreach ($a in $script:k2Artifacts.ToArray()) {
            if ($a.genId -eq $k2ChildId -and $a.stage -eq 'intent') {
                Complete-K2Artifact $a.path 'child not started: input identity unproven' 'partial' $k2ChildId
            }
        }
        return [pscustomobject]@{ name = $Name; childId = $k2ChildId; file = $FilePath; imageSha256 = ''; pid = 0
            startTimeUtc = ''; timeoutMs = $TimeoutMs; waitMs = $null
            timedOut = $false; killAttempted = $false; killVerified = $false; boundedReverify = $false
            exitCode = $null; finalState = 'REFUSED'; drainComplete = $true; streamsEnded = $true
            stdout = ''; stderr = ''; error = 'input identity unproven: ' + ($k2InputProblems -join '; ') }
    }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = [Diagnostics.Process]::Start($psi)
    # Minimal identity is registered the instant the process exists; every
    # metadata read afterwards is bounded, so a failing read cannot lose a
    # process that is already running.
    $record = [pscustomobject]@{ name = $Name; childId = $k2ChildId; file = $FilePath; imageSha256 = ''; pid = $p.Id
        startTimeUtc = ''; timeoutMs = $TimeoutMs; waitMs = $null
        timedOut = $false; killAttempted = $false; killVerified = $false; boundedReverify = $false
        exitCode = $null; finalState = 'STARTED'; drainComplete = $false; streamsEnded = $false
        stdout = ''; stderr = ''; error = '' }
    $script:k2Children.Add($record)
    try { $record.startTimeUtc = $p.StartTime.ToUniversalTime().ToString('o') }
    catch { Add-K2Problem('child start time unreadable: ' + $Name + ': ' + ($_ | Out-String).Trim()) }
    try {
        if (Test-Path -LiteralPath $FilePath -PathType Leaf) { $record.imageSha256 = (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash }
        else { Add-K2Problem('child image missing: ' + $FilePath) }
    } catch { Add-K2Problem('child image hash failed: ' + $Name + ': ' + ($_ | Out-String).Trim()) }
    try {
        $outTask = $p.StandardOutput.ReadToEndAsync()
        $errTask = $p.StandardError.ReadToEndAsync()
        $exited = $p.WaitForExit($TimeoutMs)
        $record.timedOut = -not $exited
        if (-not $exited) {
            $record.killAttempted = $true
            try { $p.Kill($true) } catch { $record.error = ('kill: ' + ($_ | Out-String).Trim()) }
            $record.killVerified = $p.WaitForExit(10000)
            $record.boundedReverify = $record.killVerified
        }
        $deadline = [DateTime]::UtcNow.AddSeconds(10)
        while ((-not $outTask.IsCompleted -or -not $errTask.IsCompleted) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 50 }
        if ($outTask.IsCompleted) { $record.stdout = $outTask.Result }
        if ($errTask.IsCompleted) { $record.stderr = $errTask.Result }
        $record.streamsEnded = ($outTask.IsCompleted -and $errTask.IsCompleted)
        # A stream that only ended because the child was killed is not "drained".
        $record.drainComplete = ($exited -and $record.streamsEnded)
        if ($exited) { $record.exitCode = $p.ExitCode; $record.finalState = 'EXITED'
            $k2Stage = if ($p.ExitCode -eq 0) { 'completed' } else { 'leftover' }
            $k2Why = if ($p.ExitCode -eq 0) { 'case ' + $script:k2CaseName + ' produced this output (exit 0)' } else { 'compile failed in this round (exit ' + $p.ExitCode + '): current failure evidence only' }
            foreach ($a in $script:k2Artifacts.ToArray()) {
                # Attribution is the unique child id minted before Process.Start,
                # not the generator path plus the case name (which two children of
                # the same case would share).
                if ($a.genId -eq $k2ChildId -and $a.stage -eq 'intent') {
                    Complete-K2Artifact $a.path $k2Why $k2Stage $k2ChildId
                }
            }
        }
        elseif ($record.killVerified) { $record.finalState = 'KILLED'
            foreach ($a in $script:k2Artifacts.ToArray()) {
                if ($a.genId -eq $k2ChildId -and $a.stage -eq 'intent') {
                    Complete-K2Artifact $a.path 'timed out and killed in this round: partial output is current failure evidence only' 'partial' $k2ChildId
                }
            }
        }
        else { $record.finalState = 'UNKNOWN'; Add-K2Problem('child kill unverified: ' + $Name) }
    }
    catch {
        $record.error = ($_ | Out-String).Trim(); $record.finalState = 'UNKNOWN'
        $record.killAttempted = $true
        try { if (-not $p.HasExited) { $null = $p.Kill($true) } } catch { Write-Host ('K2 CATCH: ' + ($_ | Out-String).Trim()) }
        try { $record.killVerified = $p.WaitForExit(10000); $record.boundedReverify = $record.killVerified } catch { Write-Host ('K2 CATCH: ' + ($_ | Out-String).Trim()) }
        if (-not $record.killVerified) { Add-K2Problem('child kill unverified after fault: ' + $Name) }
    }
    finally { $sw.Stop(); $record.waitMs = $sw.ElapsedMilliseconds; try { $p.Dispose() } catch { Write-Host ('K2 CATCH: ' + ($_ | Out-String).Trim()) } }
    return $record
}
function Get-K2LiveConclusion([string]$Root) {
    $pathMatched = New-Object System.Collections.Generic.List[object]
    $orphans = New-Object System.Collections.Generic.List[object]
    $unknown = New-Object System.Collections.Generic.List[string]
    $reused = New-Object System.Collections.Generic.List[object]
    $controllers = Get-K2ControllerChain
    try {
        $hits = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
                ($_.CommandLine -and $_.CommandLine.IndexOf($Root, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
                ($_.ExecutablePath -and $_.ExecutablePath.IndexOf($Root, [StringComparison]::OrdinalIgnoreCase) -ge 0) })
        foreach ($h in $hits) {
            if ($h.ProcessId -eq $PID -or $controllers.Contains([int]$h.ProcessId)) {
                $pathMatched.Add([pscustomobject]@{ pid = $h.ProcessId; name = $h.Name; executablePath = [string]$h.ExecutablePath; verdict = 'known-controller' })
                continue
            }
            $exe = ''
            try { $exe = [string]$h.ExecutablePath } catch { $exe = '' }
            if (-not $exe) {
                $pathMatched.Add([pscustomobject]@{ pid = $h.ProcessId; name = $h.Name; executablePath = ''; verdict = 'unknown-consumer' })
                $unknown.Add('consumer with unreadable image path: pid ' + $h.ProcessId + ' ' + $h.Name)
                continue
            }
            $rootFull = [IO.Path]::GetFullPath($Root) + [IO.Path]::DirectorySeparatorChar
            if ([IO.Path]::GetFullPath($exe).StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase)) {
                $pathMatched.Add([pscustomobject]@{ pid = $h.ProcessId; name = $h.Name; executablePath = $exe; verdict = 'orphan' })
                $orphans.Add($pathMatched[$pathMatched.Count - 1])
            } else {
                $pathMatched.Add([pscustomobject]@{ pid = $h.ProcessId; name = $h.Name; executablePath = $exe; verdict = 'unknown-consumer' })
                $unknown.Add('external consumer referencing the owned root: pid ' + $h.ProcessId + ' ' + $h.Name)
            }
        }
    } catch { $unknown.Add('process scan failed: ' + ($_ | Out-String).Trim()) }
    # Precise child liveness: a query failure is NOT "the process is gone", and a bare
    # PID hit is NOT proof that the recorded instance is still running.
    foreach ($c in $script:k2Children) {
        if (-not $c.pid) { continue }
        try { $k2Child = Get-Process -Id $c.pid -ErrorAction Stop }
        catch {
            if ($_.FullyQualifiedErrorId -notlike 'NoProcessFoundForGivenId*') {
                $unknown.Add('liveness unknown for child ' + $c.name + ' pid ' + $c.pid + ': ' + ($_.Exception.Message))
            }
            continue
        }
        if ([string]::IsNullOrEmpty($c.startTimeUtc)) {
            $unknown.Add('liveness unknown for child ' + $c.name + ' pid ' + $c.pid + ': recorded start time unavailable')
            continue
        }
        try { $k2LiveStart = $k2Child.StartTime.ToUniversalTime().ToString('o') }
        catch {
            $unknown.Add('liveness unknown for child ' + $c.name + ' pid ' + $c.pid + ': live start time unavailable')
            continue
        }
        if ($k2LiveStart -cne $c.startTimeUtc) {
            # The recorded instance demonstrably ended (terminal exit + both streams
            # drained) and this PID now belongs to a different instance: that is a
            # known difference, not an unknown live child. A new instance that still
            # references the owned root is rejected by the independent consumer scan.
            if ($c.finalState -eq 'EXITED' -and $c.drainComplete) {
                $reused.Add([pscustomobject]@{ pid = $c.pid; name = $c.name; executablePath = $c.file; verdict = 'recorded-child-instance-ended-pid-reused'; recordedStartUtc = $c.startTimeUtc; liveStartUtc = $k2LiveStart })
            } else {
                $unknown.Add('pid reused by a different instance without a confirmed exit for child ' + $c.name + ' pid ' + $c.pid + ': recorded ' + $c.startTimeUtc + ' != live ' + $k2LiveStart)
            }
            continue
        }
        $orphans.Add([pscustomobject]@{ pid = $c.pid; name = $c.name; executablePath = $c.file; verdict = 'recorded-child-alive' })
    }
    return [pscustomobject]@{ pathMatched = $pathMatched; orphans = $orphans; unknown = $unknown; reused = $reused }
}
function Invoke-K2Cleanup([string]$Root, [string]$Status) {
    $removed = New-Object System.Collections.Generic.List[object]
    $retained = New-Object System.Collections.Generic.List[object]
    $problems = New-Object System.Collections.Generic.List[string]
    if ($script:k2CleanupAttempted) {
        # Cleanup is attempted at most once per round: after the first refusal or
        # interruption the failure trap records evidence instead of retrying removal,
        # and it keeps reading the first attempt's real record instead of a blank one.
        if ($script:k2LastCleanup) { return $script:k2LastCleanup }
        return [pscustomobject]@{ status = 'ALREADY-ATTEMPTED'; reason = 'cleanup already attempted in this round'; removed = @(); retained = @() }
    }
    $script:k2CleanupAttempted = $true
    if (-not $exactOwnedRoot -or $exactOwnedRoot -ne $Root) {
        return [pscustomobject]@{ status = 'BLOCKED'; reason = 'ownership not proven for ' + $Root
            removed = @(); removedBytes = 0L; retained = @(); problems = [object[]]$problems }
    }
    try {
        foreach ($p in (Get-K2AncestorChain $Root)) {
            if (-not (Test-Path -LiteralPath $p)) { continue }
            if (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $problems.Add('reparse on cleanup path: ' + $p) }
        }
    } catch { $problems.Add('cleanup ancestor check failed: ' + ($_ | Out-String).Trim()) }
    try {
        $reparse = @(Get-ChildItem -LiteralPath $Root -Recurse -Force -ErrorAction Stop |
            Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
        foreach ($s in $reparse) { $problems.Add('reparse in owned root: ' + $s.FullName) }
    } catch { $problems.Add('cleanup scan failed: ' + ($_ | Out-String).Trim()) }
    if ($problems.Count -ne 0) {
        return [pscustomobject]@{ status = 'BLOCKED'; reason = 'unsafe cleanup preconditions'; removed = @()
            removedBytes = 0L; retained = @(); problems = [object[]]$problems }
    }
    # Retention policy: every removal needs a generation credential bound at this
    # round's real write/compile point (role, case, input digest, output identity).
    # Identity/result evidence, necessary inputs, the current failing case's own
    # artifacts and any unfinished or partial output stay.  Unknown provenance is
    # refused with a concrete BLOCKED entry instead of being removed or blanket-kept.
    try {
        $files = @(Get-ChildItem -LiteralPath $Root -Recurse -File -Force -ErrorAction Stop)
        $keepNames = @('k2-harness', 'inputs.csv', 'clock-provider', 'result.json')
        # Only a real failure may call an artifact "current failing case" evidence;
        # on PASS the last case name is not a purpose and must not decide retention.
        $failCase = if ($Status -eq 'PASS') { '' } else { [string]$script:k2CaseName }
        foreach ($file in $files) {
            $rel = $file.FullName.Substring($Root.Length + 1)
            # A path can carry several ledger entries (an earlier round's credential
            # and this round's rewrite).  Taking the first entry would compare a
            # rewritten product against a stale identity, so only an unambiguous
            # completed credential may authorize removal; ambiguity is retained.
            $k2Creds = @($script:k2Artifacts.ToArray() | Where-Object { $_.path -eq $file.FullName })
            $cred = $null
            if ($k2Creds.Count -eq 1) { $cred = $k2Creds[0] }
            elseif ($k2Creds.Count -gt 1) {
                $k2Done = @($k2Creds | Where-Object { $_.stage -eq 'completed' })
                if ($k2Done.Count -eq 1) { $cred = $k2Done[0] }
                else {
                    $problems.Add('cleanup refuses ambiguous generation credentials: ' + $rel + ' (' + $k2Creds.Count + ' entries, ' + $k2Done.Count + ' completed)')
                    $retained.Add([pscustomobject]@{ name = $rel; bytes = $file.Length; purpose = 'ambiguous generation credentials: BLOCKED' })
                    continue
                }
            }
            $k2NowSha = ''
            try { $k2NowSha = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
            catch { $problems.Add('cleanup identity unreadable: ' + $rel + ' : ' + $_.Exception.Message) }
            # Dependency review: a file whose current content is an input of the
            # current failing case stays, whatever its own case label says.
            $k2DepShas = New-Object System.Collections.Generic.List[string]
            foreach ($a in $script:k2Artifacts.ToArray()) {
                if ($failCase -and $a.case -eq $failCase -and $a.source) {
                    foreach ($mm in [regex]::Matches([string]$a.source, '=([0-9A-Fa-f]{64})')) { $k2DepShas.Add($mm.Groups[1].Value.ToUpperInvariant()) }
                }
            }
            $keep = $false; $why = 'identity-or-result'
            if ($k2NowSha -and $k2DepShas -contains $k2NowSha) { $keep = $true; $why = 'shared input/dependency of the current failing case' }
            foreach ($k in $keepNames) { if ($file.Name -like ($k + '*')) { $keep = $true; break } }
            if (-not $keep -and $cred) {
                # No role may pre-empt the purpose review: a retained file must name a real
                # relation (current failing case, unfinished stage) or a blocked identity.
                if ($failCase -and $cred.case -eq $failCase) { $keep = $true; $why = 'current failing case artifact (' + $cred.role + ', ' + $cred.stage + ')' }
                elseif ($cred.stage -ne 'completed') { $keep = $true; $why = 'unfinished output retained as failure evidence (' + $cred.stage + ')' }
            }
            if (-not $keep -and -not $cred) {
                $problems.Add('cleanup refuses unregistered file: ' + $rel)
                $retained.Add([pscustomobject]@{ name = $rel; bytes = $file.Length; purpose = 'unregistered: BLOCKED, no generation credential' })
                continue
            }
            if ($keep) {
                $retained.Add([pscustomobject]@{ name = $rel; bytes = $file.Length; purpose = $why })
                continue
            }
            $len = $file.Length
            # Removal is only allowed for a file whose CURRENT identity still equals
            # the credential this round wrote; a replaced or rewritten file is kept
            # and reported instead of being deleted on a stale label.
                        $k2Cons = @()
            if ($script:k2Consumers.ContainsKey($file.FullName)) { $k2Cons = $script:k2Consumers[$file.FullName].ToArray() }
            if ($k2Cons.Count -eq 0) {
                # A kept file must never fall through to the removal below: a retained
                # reason without continue is exactly how necessary inputs got deleted.
                $retained.Add([pscustomobject]@{ name = $rel; bytes = $file.Length; purpose = 'no recorded consumer relation (' + $cred.role + ')' })
                continue
            }
            if ($failCase -and @($k2Cons | Where-Object { $_ -like ('*' + $failCase + '*') }).Count -ne 0) {
                $retained.Add([pscustomobject]@{ name = $rel; bytes = $file.Length; purpose = 'recorded consumer of the current failing case (' + $cred.role + ')' })
                continue
            }
if (-not $cred -or $cred.stage -ne 'completed' -or -not $k2NowSha -or $k2NowSha -ne $cred.completedSha256 -or [long]$len -ne [long]$cred.completedBytes `
                -or -not $cred.genId -or $cred.completedBy -cne $cred.genId) {
                $problems.Add('cleanup refuses identity mismatch: ' + $rel + ' (credential ' + [string]$cred.completedSha256 + '/' + [string]$cred.completedBytes + ' gen ' + [string]$cred.genId + '/' + [string]$cred.completedBy + ' current ' + $k2NowSha + '/' + $len + ')')
                $retained.Add([pscustomobject]@{ name = $rel; bytes = $len; purpose = 'current identity does not match the generation credential: BLOCKED' })
                continue
            }
            try {
                Remove-Item -LiteralPath $file.FullName -Force -ErrorAction Stop
                $removed.Add([pscustomobject]@{ name = $rel; bytes = $len
                    purpose = 'superseded case output verified against credential (' + $cred.role + ', case ' + $cred.case + ', input ' + $cred.source + ')' })
            } catch { $problems.Add('cleanup remove failed: ' + $file.Name + ' : ' + $_.Exception.Message) }
        }
        foreach ($dir in @(Get-ChildItem -LiteralPath $Root -Directory -Force -ErrorAction Stop)) {
            try {
            } catch { $problems.Add('cleanup dir remove failed: ' + $dir.Name + ' : ' + $_.Exception.Message) }
        }
    } catch { $problems.Add('cleanup enumeration failed: ' + ($_ | Out-String).Trim()) }
    $bytes = 0L; foreach ($r in $removed) { $bytes += [long]$r.bytes }
    return [pscustomobject]@{ status = if ($problems.Count -eq 0) { 'DONE' } else { 'PARTIAL' }
        reason = if ($Status -eq 'PASS') { 'passing round: only credential-proven regenerable outputs removed' } else { 'failure round: necessary inputs/identity/current failure evidence retained; superseded outputs removed by credential' }
        removed = $removed; removedBytes = $bytes; retained = $retained; problems = [object[]]$problems }
}
$script:k2CaseName = ''
$script:k2CleanupAttempted = $false
$script:k2LastCleanup = $null
function Invoke-K2Fence([string]$Status, [string]$Failure, $Ledger, [string]$OrigField, [string]$OrigHash, [string]$DerField, [string]$DerHash) {
    if (-not $exactOwnedRoot -or $exactOwnedRoot -ne $out) {
        Add-K2Problem('fence refused: owned root not established')
        return $null
    }
    $scopeBeforeCleanup = $null; $scopeProblem = ''
    try { $scopeBeforeCleanup = Get-K2Scope $out } catch { $scopeProblem = 'scope sizing failed: ' + ($_ | Out-String).Trim() }
    $drift = New-Object System.Collections.Generic.List[string]
    $hashProblem = ''
    # A derived copy that this round's cleanup already removed with a proven identity
    # is an expected removal, not input drift.
    $k2RemovedNames = New-Object System.Collections.Generic.List[string]
    if ($script:k2LastCleanup) { foreach ($k2Removed in @($script:k2LastCleanup.removed)) { $k2RemovedNames.Add([string]$k2Removed.name) } }
    try {
        foreach ($e in [object[]]$Ledger) {
            $srcPath = $e.$OrigField
            if ($srcPath) {
                $now = if (Test-Path -LiteralPath $srcPath) { (Get-FileHash -LiteralPath $srcPath -Algorithm SHA256).Hash } else { '' }
                if ($now -cne $e.$OrigHash) { $drift.Add('original drift: ' + $srcPath) }
            }
            if ($DerField) {
                $dPath = $e.$DerField
                if ($dPath) {
                    $k2Rel = if ($dPath.StartsWith($out, [StringComparison]::OrdinalIgnoreCase)) { $dPath.Substring($out.Length).TrimStart('\', '/') } else { '' }
                    if ($k2Rel -and $k2RemovedNames -contains $k2Rel) { continue }
                    $dn = if (Test-Path -LiteralPath $dPath) { (Get-FileHash -LiteralPath $dPath -Algorithm SHA256).Hash } else { '' }
                    if ($dn -cne $e.$DerHash) { $drift.Add('derived drift: ' + $dPath) }
                }
            }
        }
    } catch { $hashProblem = 'identity re-check failed: ' + ($_ | Out-String).Trim() }
    # Toolchain re-hash: runner / csc / csc.rsp / pwsh / implicit framework refs.
    $toolProblems = New-Object System.Collections.Generic.List[string]
    if ($script:k2Toolchain.Count -eq 0) { $toolProblems.Add('toolchain identity never collected') }
    foreach ($tool in $script:k2Toolchain) {
        try {
            if (-not $tool.path -or -not (Test-Path -LiteralPath $tool.path -PathType Leaf)) {
                $tool.sha256After = ''
                $toolProblems.Add('toolchain entry missing: ' + $tool.role + ' ' + [string]$tool.path)
                continue
            }
            $after = (Get-FileHash -LiteralPath $tool.path -Algorithm SHA256).Hash
            $tool.sha256After = $after
            if ($after -cne $tool.sha256) { $toolProblems.Add('toolchain drift: ' + $tool.role + ' ' + $tool.path) }
        } catch { $toolProblems.Add('toolchain re-hash failed: ' + $tool.role + ' : ' + ($_ | Out-String).Trim()) }
    }
    # Liveness AND terminal states are decided before anything is deleted.
    $live = $null; $liveProblem = ''
    try { $live = Get-K2LiveConclusion $out } catch { $liveProblem = 'liveness check failed: ' + ($_ | Out-String).Trim() }
    $unproven = New-Object System.Collections.Generic.List[string]
    foreach ($c in $script:k2Children) {
        if ($c.finalState -ne 'EXITED' -or -not $c.drainComplete) {
            $unproven.Add($c.name + ': state=' + $c.finalState + ' drain=' + $c.drainComplete)
        }
    }
    $livenessConclusion = 'CLEAR'
    if ($liveProblem) { $livenessConclusion = 'UNKNOWN' }
    elseif ($live -and (([object[]]$live.unknown).Count -ne 0)) { $livenessConclusion = 'UNKNOWN' }
    elseif ($live -and (([object[]]$live.orphans).Count -ne 0)) { $livenessConclusion = 'ORPHANS' }
    # Counts are assembled from the real collections before cleanup: neither the
    # pre-cleanup snapshot nor the final receipt may wrap a List[object] with @()
    # (PowerShell 7.6.5 fails that with "Argument types do not match").
    $k2LiveCount = if ($live -and $live.orphans) { $live.orphans.Count } else { 0 }
    $k2LiveUnknown = if ($live -and $live.unknown) { $live.unknown.Count } else { 0 }
    $k2LiveReusedCount = if ($live -and $live.reused) { $live.reused.Count } else { 0 }
    # Cleanup may only start when every real identity check already passed: scope
    # sizing, toolchain presence and drift, child completion, live processes, and
    # generation credentials that are still intent/unknown/mismatched.  Reporting
    # these only after cleanup ran would be too late.
    $k2GenProblems = @($script:k2Artifacts.ToArray() | Where-Object {
        $_.stage -notin @('completed', 'leftover', 'partial', 'superseded') -or -not $_.genId -or $_.completedBy -cne $_.genId })
    $cleanupGate = ($livenessConclusion -eq 'CLEAR') -and ($unproven.Count -eq 0) -and (-not $scopeProblem) `
        -and ($toolProblems.Count -eq 0) -and ($k2GenProblems.Count -eq 0) `
        -and (-not $hashProblem) -and ($drift.Count -eq 0) -and ($script:k2Problems.Count -eq 0)
    # The round's ledger must survive the deletion it authorizes: this pre-cleanup
    # snapshot is written BEFORE any removal, so a later failure cannot leave the round
    # with no persistent record of its generations, inputs, consumers, current
    # identities and process conclusions.  Cleanup still runs at most once, and the
    # final receipt is written after it.
    try {
        $k2PreProblemsBefore = $script:k2Problems.Count
        # The snapshot must carry the current consumer relations, not the snapshot taken
        # when each artifact completed; the post-deletion refresh below stays where it is.
        foreach ($a in $script:k2Artifacts) {
            if ($script:k2Consumers.ContainsKey($a.path)) { $a.consumers = $script:k2Consumers[$a.path].ToArray() }
        }
        $k2PreOrphans = @(); $k2PreReused = @(); $k2PreMatched = @()
        if ($live) { $k2PreOrphans = $live.orphans.ToArray(); $k2PreReused = $live.reused.ToArray(); $k2PreMatched = $live.pathMatched.ToArray() }
        $k2PreCleanupReceipt = [ordered]@{
            runner = $PSCommandPath; runId = $runId; ownershipTag = $ownershipTag; output = $out
            ownedRootProven = $true; status = $Status; phase = 'pre-cleanup'
            recordedAt = [DateTime]::UtcNow.ToString('o')
            inputs = [object[]]$Ledger; toolchain = [object[]]$script:k2Toolchain
            children = [object[]]$script:k2Children; artifacts = [object[]]$script:k2Artifacts
            clockProvider = [object[]]$script:k2Clock; frozenMutationSources = [object[]]$script:k2Frozen
            livenessConclusion = $livenessConclusion
            liveProcesses = $k2PreOrphans; liveReused = $k2PreReused; pathMatchedProcesses = $k2PreMatched
            unprovenChildren = [object[]]$unproven; drift = [object[]]$drift
            problems = [object[]]$script:k2Problems; cleanupGate = $cleanupGate
            scopeBeforeCleanup = $scopeBeforeCleanup
            cleanup = [pscustomobject]@{ status = 'NOT-STARTED'; reason = 'pre-cleanup snapshot'; removed = @(); retained = @() }
        }
        $k2PreReceiptPath = Write-K2Receipt 'k2-harness.json' $k2PreCleanupReceipt
    } catch { Add-K2Problem('pre-cleanup receipt failed: ' + ($_ | Out-String).Trim()) }
    # The deletion gate may only open on a receipt that really exists, reads back as this
    # round's pre-cleanup snapshot, added no problem and left no unfinished generation.
    # A refused or empty receipt seals the round with zero deletions.
    $k2PreReceiptOk = $false
    if ($k2PreReceiptPath) {
        try {
            $k2PreParsed = (Get-Content -LiteralPath $k2PreReceiptPath -Raw) | ConvertFrom-Json
            if ([string]$k2PreParsed.phase -ceq 'pre-cleanup' -and [string]$k2PreParsed.runId -ceq [string]$runId) { $k2PreReceiptOk = $true }
            else { Add-K2Problem('pre-cleanup receipt readback mismatch: ' + [string]$k2PreReceiptPath) }
        } catch { Add-K2Problem('pre-cleanup receipt readback failed: ' + ($_ | Out-String).Trim()) }
    } else { Add-K2Problem('pre-cleanup receipt refused (empty path)') }
    if ($script:k2Problems.Count -ne $k2PreProblemsBefore) { $k2PreReceiptOk = $false }
    $k2UnfinishedGen = @($script:k2Artifacts.ToArray() | Where-Object { $_.stage -notin @('completed', 'leftover', 'partial', 'superseded') })
    if ($k2UnfinishedGen.Count -ne 0) { Add-K2Problem('pre-cleanup receipt withheld: ' + $k2UnfinishedGen.Count + ' unfinished generation(s)'); $k2PreReceiptOk = $false }
    if (-not $k2PreReceiptOk) {
        $cleanupGate = $false
        $script:k2CleanupAttempted = $true
        Add-K2Problem('cleanup refused: pre-cleanup receipt not proven')
    }
    $cleanup = $null; $cleanupProblem = ''
    if ($cleanupGate) {
        try { $cleanup = Invoke-K2Cleanup $out $Status } catch { $cleanupProblem = 'cleanup failed: ' + ($_ | Out-String).Trim() }
        if ($cleanup) { $script:k2LastCleanup = $cleanup }
    } else {
        $reasons = New-Object System.Collections.Generic.List[string]
        $reasons.Add('liveness=' + $livenessConclusion)
        if ($scopeProblem) { $reasons.Add('scope ' + $scopeProblem) }
        foreach ($tp in $toolProblems) { $reasons.Add('toolchain ' + $tp) }
        if ($hashProblem) { $reasons.Add('identity ' + $hashProblem) }
        foreach ($d in $drift) { $reasons.Add('drift ' + $d) }
        foreach ($p in $script:k2Problems) { $reasons.Add('recorded problem ' + $p) }
        if ($k2GenProblems.Count -ne 0) { $reasons.Add('generation credentials incomplete: ' + $k2GenProblems.Count) }
        foreach ($u in $unproven) { $reasons.Add('unproven-child ' + $u) }
        $cleanup = [pscustomobject]@{ status = 'BLOCKED'; reason = ($reasons -join '; '); removed = @()
            removedBytes = 0L; retained = @(); problems = @() }
        # The first fence decision seals deletion for this round: a later trap fence must
        # not turn a transient liveness change into a first cleanup attempt.
        $script:k2CleanupAttempted = $true
    }
    $scopeAfterCleanup = $null
    try { $scopeAfterCleanup = Get-K2Scope $out } catch { Add-K2Problem('scope sizing after cleanup failed: ' + ($_ | Out-String).Trim()) }
    $problems = New-Object System.Collections.Generic.List[string]
    foreach ($p in $script:k2Problems) { $problems.Add($p) }
    if ($scopeProblem) { $problems.Add($scopeProblem) }
    if ($hashProblem) { $problems.Add($hashProblem) }
    if ($liveProblem) { $problems.Add($liveProblem) }
    if ($cleanupProblem) { $problems.Add($cleanupProblem) }
    foreach ($tp in $toolProblems) { $problems.Add($tp) }
    foreach ($u in $unproven) { $problems.Add('child terminal state unproven: ' + $u) }
    foreach ($d in $drift) { $problems.Add($d) }
    if ($live) {
        foreach ($u in $live.unknown) { $problems.Add($u) }
        foreach ($o in $live.orphans) { $problems.Add('live orphan: pid ' + $o.pid + ' ' + $o.name) }
    }
    if ($cleanup) { foreach ($cp in $cleanup.problems) { $problems.Add('cleanup: ' + $cp) } }
    $receipt = [ordered]@{}
    $receipt['runner'] = $PSCommandPath
    $receipt['runId'] = $runId
    $receipt['ownershipTag'] = $ownershipTag
    $receipt['output'] = $out
    $receipt['ownedRootProven'] = $true
    # A fence called with PASS must not report PASS when its own checks failed: the
    # recorded status follows the evidence, not the caller's intent.
    $k2LiveCount = if ($live -and $live.orphans) { $live.orphans.Count } else { 0 }
    $k2EffectiveStatus = $Status
    if ($Status -eq 'PASS' -and (@($problems).Count -ne 0 -or @($drift).Count -ne 0 -or $k2LiveCount -ne 0 -or -not $cleanup -or $cleanup.status -ne 'DONE' -or $k2GenProblems.Count -ne 0)) { $k2EffectiveStatus = 'FAIL' }
    $receipt['status'] = $k2EffectiveStatus
    $receipt['failure'] = $Failure
    $receipt['instrumented'] = $true
    $receipt['claimScope'] = 'children/clock/inputs in this receipt are this run only; K2 also ran PS-only harness probes in %TEMP% (documented in docs/current)'
    $receipt['clockProvider'] = [object[]]$script:k2Clock
    $receipt['frozenMutationSources'] = [object[]]$script:k2Frozen
    $receipt['toolchain'] = [object[]]$script:k2Toolchain
    $receipt['inputs'] = [object[]]$Ledger
    $receipt['children'] = [object[]]$script:k2Children
    # A conditional expression that yields an empty array collapses to $null, which the
    # final fence counts as one entry: the empty case must stay a real empty array.
    $receipt['liveProcesses'] = @()
    $receipt['liveReused'] = @()
    $receipt['pathMatchedProcesses'] = @()
    if ($live) {
        $receipt['liveProcesses'] = $live.orphans.ToArray()
        $receipt['liveReused'] = $live.reused.ToArray()
        $receipt['pathMatchedProcesses'] = $live.pathMatched.ToArray()
    }
    $receipt['livenessConclusion'] = $livenessConclusion
    $receipt['cleanupGate'] = $cleanupGate
    $receipt['unprovenChildren'] = [object[]]$unproven
    $receipt['drift'] = [object[]]$drift
    $receipt['frozenCopies'] = [object[]]$script:k2FrozenBySource.Values
    $receipt['cleanup'] = $cleanup
    foreach ($a in $script:k2Artifacts) { if ($script:k2Consumers.ContainsKey($a.path)) { $a.consumers = [object[]]$script:k2Consumers[$a.path] } }
$receipt['artifacts'] = [object[]]$script:k2Artifacts
    $receipt['problems'] = [object[]]$problems
    $receipt['scopeBeforeCleanup'] = $scopeBeforeCleanup
    $receipt['scopeAfterCleanup'] = $scopeAfterCleanup
    $path = Write-K2Receipt 'k2-harness.json' $receipt
    $receipt['receiptPath'] = $path
    $receipt['receiptWritten'] = ($path -ne '')
    if ($path -eq '') {
        # The refusal fact must survive in the receipt AND on stdout; nothing is
        # ever written into a refused location.
        $refused = New-Object System.Collections.Generic.List[string]
        foreach ($p in [object[]]$receipt['problems']) { $refused.Add($p) }
        foreach ($p in $script:k2Problems) { if ($p -like 'receipt refused*') { $refused.Add($p) } }
        $receipt['problems'] = [object[]]$refused
    }
    return $receipt
}
$k2KnownChecks = $null; $k2KnownFailures = $null; $k2KnownMutants = $null
trap {
    $k2Failure = ($_ | Out-String).Trim()
    # An exception must never leave the round reported as PASS, and the failure trap
    # must not become a second cleanup attempt.
    $k2Status = 'FAIL'
    if ($exactOwnedRoot -and $out -eq $exactOwnedRoot -and (Test-Path -LiteralPath $exactOwnedRoot -PathType Container)) {
        try { $null = Invoke-K2Fence $k2Status $k2Failure $k2Ledger $k2OrigField $k2OrigHash $k2DerivedField $k2DerivedHash } catch { Write-Host ('K2 CATCH: ' + ($_ | Out-String).Trim()) }
        # A failed round still owes result.json, but only inside the directory this
        # round exclusively created and verified: a refused or unknown root stays 0-write.
        try {
            $k2FailGate = Test-K2WriteGate $exactOwnedRoot
            if (@($k2FailGate.reasons).Count -eq 0) {
                $k2FailChecks = if ($null -ne $k2KnownChecks) { [int]$k2KnownChecks } else { $null }
                $k2FailFailures = if ($null -ne $k2KnownFailures) { $k2KnownFailures } else { $null }
                $k2FailMutants = if ($null -ne $k2KnownMutants) { @($k2KnownMutants) } else { $null }
                $k2FailPath = Join-Path $out 'result.json'
                # Failure evidence never overwrites an existing record: an already written
                # result.json is preserved and the failure goes to its own file.
                if (Test-Path -LiteralPath $k2FailPath) { $k2FailPath = Join-Path $out 'result-failure.json' }
                $k2FailJson = [pscustomobject]@{ status = 'FAIL'; checks = $k2FailChecks; failures = $k2FailFailures
                    mutants = $k2FailMutants; failure = $k2Failure
                    boundary = 'failure-trap: completed baseline/mutants retained, unreached items null, not zero' } | ConvertTo-Json -Depth 5
                Set-K2Text $k2FailPath $k2FailJson 'result.json' 'failure-trap'
                try {
                    $k2FailParsed = (Get-Content -LiteralPath $k2FailPath -Raw) | ConvertFrom-Json
                    if ([string]$k2FailParsed.status -cne 'FAIL') { Add-K2Problem('failure result.json readback mismatch: status ' + [string]$k2FailParsed.status) }
                } catch { Add-K2Problem('failure result.json is not valid JSON: ' + ($_ | Out-String).Trim()) }
            } else { Write-Host ('K2 FAILURE-RESULT REFUSED: ' + ((@($k2FailGate.reasons)) -join '; ')) }
} catch { Write-Host ('K2 FAILURE-RESULT SAVE ERROR: ' + ($_ | Out-String).Trim() + ' ; original failure: ' + $k2Failure + ' ; cleanupAttempted=' + [string]$script:k2CleanupAttempted) }
    }
    exit 1
}
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $out = Join-Path ([IO.Path]::GetTempPath()) ($ownershipTag + '-' + $runId)
} else {
    $out = [IO.Path]::GetFullPath($OutputDirectory)
}
$out = Assert-K2FreshRoot $out
$exactOwnedRoot = $out
$k2ScopeBefore = Get-K2Scope $out

$utf8Bom = New-Object System.Text.UTF8Encoding($true)

# --- K2/D3: deterministic fixture clock ---------------------------------------
# The product moved its governor/transfer clock sites to
# System.Diagnostics.Stopwatch (real wall clock, machine-uptime domain), while
# this fixture drives time with its own `Time.realtimeSinceStartup` shim through
# SendBoundaryTests.cs.  The extracted product text below is therefore compiled
# with the two canonical provider expressions rewritten back to that same
# deterministic domain.  Only those spans change; the repository sources are
# never touched, and the before/after provider-text counts are asserted so a new
# or renamed clock site fails loudly instead of silently reintroducing the mixed
# clock.
$clockMsCanon = '(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)'
$clockSecCanon = '(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency)'
$clockMsText = 'Time.realtimeSinceStartup * 1000.0'
$clockSecText = 'Time.realtimeSinceStartup'
$clockMsToken = '__ETGM_K2_CLOCK_MS__'
$clockSecToken = '__ETGM_K2_CLOCK_SEC__'
$clockMsTextPattern = 'Time\.realtimeSinceStartup \* 1000\.0'
$clockBareTextPattern = 'Time\.realtimeSinceStartup(?! \* 1000\.0)'
$clockExpect = @{ 'TickGoopBaselineOutbox' = @(2, 1) }
$clockExpectedTotal = 3
function Get-ClockSpans([string]$Text, [string]$Pattern) { return ([regex]::Matches($Text, $Pattern)).Count }
function Sync-ClockProviderText {
    param([string]$Text, [string]$Label, [int]$ExpectMs = -1, [int]$ExpectSec = -1)
    $ms = Get-ClockSpans $Text ([regex]::Escape($clockMsCanon))
    $sec = Get-ClockSpans $Text ([regex]::Escape($clockSecCanon))
    if ($ExpectMs -ge 0 -and $ms -ne $ExpectMs) { throw "Clock ms site count changed: $Label ($ms != $ExpectMs)" }
    if ($ExpectSec -ge 0 -and $sec -ne $ExpectSec) { throw "Clock sec site count changed: $Label ($sec != $ExpectSec)" }
    if ($ms -eq 0 -and $sec -eq 0) { return [pscustomobject]@{ text = $Text; ms = 0; sec = 0; changed = $false } }
    $preMs = Get-ClockSpans $Text $clockMsTextPattern
    $preBare = Get-ClockSpans $Text $clockBareTextPattern
    $new = $Text.Replace($clockMsCanon, $clockMsToken).Replace($clockSecCanon, $clockSecToken)
    $new = $new.Replace($clockMsToken, $clockMsText).Replace($clockSecToken, $clockSecText)
    if ((Get-ClockSpans $new $clockMsTextPattern) -ne ($preMs + $ms)) { throw "Clock ms provider count mismatch: $Label" }
    if ((Get-ClockSpans $new $clockBareTextPattern) -ne ($preBare + $sec)) { throw "Clock sec provider count mismatch: $Label" }
    return [pscustomobject]@{ text = $new; ms = $ms; sec = $sec; changed = $true }
}

function Get-OneMethod {
    param([string]$SourcePath, [string]$Name)
    $text = [System.IO.File]::ReadAllText($SourcePath, $utf8Bom)
    $pattern = '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($Name) + '\b.*?^        \{.*?^        \}'
    $found = [regex]::Matches($text, $pattern)
    if ($found.Count -ne 1) { throw "Extraction mismatch: $SourcePath $Name ($($found.Count))" }
    return $found[0].Value
}

function Get-OnePattern {
    param([string]$Label, [string]$Text, [string]$Pattern)
    $found = [regex]::Matches($Text, $Pattern)
    if ($found.Count -ne 1) { throw "Extraction mismatch: $Label ($($found.Count))" }
    return $found[0].Value
}

$frozenDir = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $frozenDir
$script:k2FrozenBySource = @{}
function New-K2FrozenCopy([string]$Path, [string]$Role) {
    $full = [IO.Path]::GetFullPath($Path)
    if ($script:k2FrozenBySource.ContainsKey($full)) { return $script:k2FrozenBySource[$full] }
    $entry = Get-K2IdentityEntry $full
    $dest = Join-Path $frozenDir ($Role + '-' + (Split-Path -Leaf $entry.path))
    Copy-K2Artifact $entry.path $dest 'frozen-input'
    $copySha = (Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash
    if ($copySha -cne $entry.sha256Before) { throw "FROZEN_COPY_MISMATCH: $Path" }
    if (-not ($identity | Where-Object { $_.path -eq $entry.path })) { $identity.Add($entry) }
    $result = [pscustomobject]@{ frozen = $dest; source = $entry.path; sha256 = $copySha }
    $script:k2FrozenBySource[$full] = $result
    return $result
}
# Every actual input is frozen before it is read: extraction and compilation use
# the frozen copies only, and the originals are re-verified by the closing fence.
$modFrozen = New-K2FrozenCopy (Join-Path $root 'src/EtgMultiplayerMod.cs') 'mod'
$worldFrozen = New-K2FrozenCopy (Join-Path $root 'src/EtgMultiplayerWorld.cs') 'world'
$goopFrozen = New-K2FrozenCopy (Join-Path $root 'src/EtgMultiplayerGoopBaseline.cs') 'goop'
$wireFrozen = New-K2FrozenCopy (Join-Path $root 'src/EtgMultiplayerGoopWire.cs') 'wiregoop'
$modPath = $modFrozen.frozen
$worldPath = $worldFrozen.frozen
$goopPath = $goopFrozen.frozen
$wirePath = $wireFrozen.frozen

$bodies = New-Object System.Collections.Generic.List[string]
$clockHits = New-Object System.Collections.Generic.List[object]
$clockTotal = 0
$bodySpecs = @(
    @($modPath, 'SendTo'), @($modPath, 'TrySendTo'), @($modPath, 'InnerTypeOf'), @($modPath, 'ChannelIdOf'),
    @($worldPath, 'TrySendWorldPacketToPeer'), @($worldPath, 'WrapWorldPacket'), @($goopPath, 'TickGoopBaselineOutbox')
)
foreach ($bodySpec in $bodySpecs) {
    $sourcePath = $bodySpec[0]
    $methodName = $bodySpec[1]
    $expect = if ($clockExpect.ContainsKey($methodName)) { $clockExpect[$methodName] } else { $null }
    $raw = if ($methodName -eq 'InnerTypeOf') {
        $text = [IO.File]::ReadAllText($sourcePath)
        (Get-FixtureInnerTypeOverloads $text | ForEach-Object { $_.ToString() }) -join "`n"
    } else { Get-OneMethod $sourcePath $methodName }
    $label = (Split-Path -Leaf $sourcePath) + '::' + $methodName
    $sync = if ($expect) {
        Sync-ClockProviderText -Text $raw -Label $label -ExpectMs $expect[0] -ExpectSec $expect[1]
    } else {
        Sync-ClockProviderText -Text $raw -Label $label
    }
    $clockTotal += $sync.ms + $sync.sec
    $srcIdentity = Get-K2IdentityEntry $sourcePath
    if (-not ($identity | Where-Object { $_.path -eq $srcIdentity.path })) { $identity.Add($srcIdentity) }
    $clockHits.Add([pscustomobject]@{
        source = $srcIdentity.relative; sourcePath = $srcIdentity.path
        originalSha256 = $srcIdentity.sha256Before; transformedArtifact = 'V04ProductMethods.cs'
        method = $methodName; ms = $sync.ms; sec = $sync.sec; changed = $sync.changed; instrumented = $true
    })
    $script:k2Clock.Add($clockHits[$clockHits.Count - 1])
    $bodies.Add($sync.text)
}
if ($clockTotal -ne $clockExpectedTotal) { throw "Clock provider hit total changed: $clockTotal != $clockExpectedTotal" }
Set-K2Text ((Join-Path $out 'clock-provider.json')) ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider' 'Sync-ClockProviderText'

$worldText = [System.IO.File]::ReadAllText($worldPath, $utf8Bom)
$msgWorldEnvelope = Get-OnePattern 'EtgMultiplayerWorld.cs MsgWorldEnvelope' $worldText '(?m)^        private const byte MsgWorldEnvelope = [^\r\n]*;'
$worldEnvelopeSize = Get-OnePattern 'EtgMultiplayerWorld.cs WorldEnvelopeSize' $worldText '(?m)^        private const int WorldEnvelopeSize = [^\r\n]*;'
$wireText = [System.IO.File]::ReadAllText($wirePath, $utf8Bom)
$msgGoopChunk = Get-OnePattern 'EtgMultiplayerGoopWire.cs MsgGoopChunk' $wireText '(?m)^        public const byte MsgGoopChunk = [^\r\n]*;'

$productMethods = Join-Path $out 'V04ProductMethods.cs'
$builder = New-Object System.Text.StringBuilder
[void]$builder.AppendLine('// Generated by tests/test_v04_producers.ps1: clock-instrumented product methods and constants.
// The two canonical Stopwatch provider expressions were rewritten to the fixture
// clock (Time.realtimeSinceStartup[ * 1000.0]); hits, source hashes and the frozen
// input copies are recorded in k2-harness.json and clock-provider.json.')
[void]$builder.AppendLine('using System;')
[void]$builder.AppendLine('using System.Collections.Generic;')
[void]$builder.AppendLine('namespace EtgMultiplayer')
[void]$builder.AppendLine('{')
[void]$builder.AppendLine('    public partial class EtgMultiplayerPlugin')
[void]$builder.AppendLine('    {')
[void]$builder.AppendLine($msgWorldEnvelope)
[void]$builder.AppendLine($worldEnvelopeSize)
[void]$builder.AppendLine($msgGoopChunk)
foreach ($body in $bodies) {
    [void]$builder.AppendLine('')
    [void]$builder.AppendLine($body)
}
[void]$builder.AppendLine('    }')
[void]$builder.AppendLine('}')
Write-K2Bytes $productMethods ($utf8Bom.GetBytes($builder.ToString())) 'derived-source' 'main-script' ('Get-OneMethod extraction from frozen ' + $modFrozen + ' | ' + $worldFrozen + ' | ' + $goopFrozen + ' | ' + $wireFrozen + ' ; bodies=' + [string]$bodies.Count)

$fixtureFrozen = New-K2FrozenCopy (Join-Path $root 'tests/SendBoundaryTests.cs') 'fixture'
$fixtureSource = $fixtureFrozen.frozen
$fixtureCopy = Join-Path $out 'SendBoundaryFixture.cs'
$fixtureText = [System.IO.File]::ReadAllText($fixtureSource, $utf8Bom)
$patched = $fixtureText.Replace('internal static class Time', 'internal static partial class Time')
if ($patched -eq $fixtureText) {
    throw 'Fixture patch did not apply (SendBoundaryTests.cs changed shape)'
}
Write-K2Bytes $fixtureCopy ($utf8Bom.GetBytes($patched)) 'derived-source' 'main-script' ('patched from frozen fixture ' + $fixtureSource + ' ; input-sha256:' + (Get-K2TextSha $fixtureText) + ' ; patch=Time->partial')

$sources = @(
    (Join-Path $root 'src/EtgMultiplayerTransport.cs'),
    (Join-Path $root 'src/EtgMultiplayerSteamSocketsTransport.cs'),
    (Join-Path $root 'src/EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $root 'src/EtgMultiplayerSteamSocketsNative.cs'),
    (Join-Path $root 'src/EtgMultiplayerProtocol.cs'),
    (Join-Path $root 'src/EtgMultiplayerReliableStream.cs'),
    (Join-Path $root 'src/EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $root 'src/EtgMultiplayerBaselineTransfer.cs'),
    (Join-Path $root 'tests/steam-sockets/FakeBridgeExports.cs'),
    $fixtureCopy,
    (Join-Path $root 'tests/V04ProducerTests.cs'),
    $productMethods
)

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'

# Toolchain identity: the runner itself, the C# compiler, its response file and
# the implicit framework references are part of the input set.
Add-K2ToolIdentity $PSCommandPath 'runner'
Add-K2ToolIdentity $compiler 'csc'
# Bare csc reads its own csc.rsp: the real reference set is mscorlib plus every
# /r: assembly listed there (38 in this framework), so those assemblies are part
# of the input identity and are fenced before/after like the compiler itself.
$cscRspPath = $compiler -replace 'csc\.exe$', 'csc.rsp'
Add-K2ToolIdentity $cscRspPath 'csc.rsp'
$rspRefDeclared = 0; $rspRefCount = 0; $rspRefMissing = 0
if (Test-Path -LiteralPath $cscRspPath) {
    foreach ($rspLine in (Get-Content -LiteralPath $cscRspPath)) {
        # Every /r token on the line is captured - case-insensitively and without
        # filtering on the file extension - because the real csc.rsp mixes Foo.dll
        # with System.Windows.Forms.Dll.  The declared-vs-captured assertion below
        # makes a silently skipped reference impossible instead of quietly
        # shrinking the fenced set, and every captured path is checked on disk.
        $rspDeclared = ([regex]::Matches($rspLine, '(?i)/r:')).Count
        if ($rspDeclared -eq 0) { continue }
        $rspRefDeclared += $rspDeclared
        foreach ($rspToken in [regex]::Matches($rspLine, '(?i)/r:([^\s>]+)')) {
            $rspRefCount++
            $rspRel = $rspToken.Groups[1].Value.Trim('"')
            $rspRefPath = Join-Path (Split-Path -Parent $compiler) $rspRel
            if (Test-Path -LiteralPath $rspRefPath) { Add-K2ToolIdentity $rspRefPath ('csc.rsp-ref:' + (Split-Path -Leaf $rspRefPath)) }
            else { $rspRefMissing++ }
        }
    }
}
if ($rspRefDeclared -ne $rspRefCount) {
    throw "csc.rsp /r declarations not fully parsed: captured $rspRefCount of $rspRefDeclared"
}
# A bare csc invocation compiles against every /r in csc.rsp plus the implicit
# mscorlib: 38 + 1 = 39 assemblies on this toolchain.  The total is asserted so a
# dropped, renamed or silently unparsed reference throws instead of shrinking the
# fence, and the summary entry carries the rsp's own hash so the closing fence
# verifies it like every other input (an empty hash would always report drift).
$rspRefExpected = 39
if ($rspRefCount + 1 -ne $rspRefExpected) {
    throw "csc.rsp reference set changed: $rspRefCount parsed plus 1 implicit mscorlib != $rspRefExpected"
}
if ($rspRefMissing -ne 0) { throw "csc.rsp references missing on disk: $rspRefMissing" }
$cscRspSha = if (Test-Path -LiteralPath $cscRspPath) { (Get-FileHash -LiteralPath $cscRspPath -Algorithm SHA256).Hash } else { '' }
$cscRspBytes = if (Test-Path -LiteralPath $cscRspPath) { (Get-Item -LiteralPath $cscRspPath).Length } else { $null }
$script:k2Toolchain.Add([pscustomobject]@{ role = 'csc.rsp-summary'; path = $cscRspPath; bytes = $cscRspBytes
    sha256 = $cscRspSha; sha256After = ''; missing = $false; rspRefCount = $rspRefCount; rspRefMissing = $rspRefMissing; rspRefExpected = $rspRefExpected })
try { Add-K2ToolIdentity (Get-Process -Id $PID).Path 'pwsh' } catch { Add-K2Problem('pwsh identity failed: ' + ($_ | Out-String).Trim()) }
foreach ($fw in @('mscorlib.dll', 'System.dll', 'System.Core.dll')) { Add-K2ToolIdentity (Join-Path (Split-Path -Parent $compiler) $fw) ('framework:' + $fw) }
$exe = Join-Path $out 'V04ProducerTests.exe'
$compileLog = Join-Path $out 'compile.log'
$runLog = Join-Path $out 'run.log'

# Input identity is taken BEFORE any child runs: originals (product/test files
# under $root) and generated artifacts (files this runner wrote into its own
# Temp root) are labelled apart and re-hashed after the run.
# Compile the frozen copies only; the live originals are re-verified by the fence.
$frozenSources = @()
foreach ($s in $sources) {
    $fc = New-K2FrozenCopy $s 'src'
    $frozenSources += $fc.frozen
    $frozenEntry = Get-K2IdentityEntry $fc.frozen
    if (-not ($identity | Where-Object { $_.path -eq $frozenEntry.path })) { $identity.Add($frozenEntry) }
}

$compileArgs = @(
    '-nologo', '-codepage:65001', '-langversion:5', '-target:exe',
    '-main:EtgMultiplayer.V04ProducerMain', "-out:$exe"
)
$script:k2CaseName = 'v04'
$compileChild = Invoke-K2Child $compiler ($compileArgs + $frozenSources) 'v04-csc' 600000 $out
Set-K2Text ($compileLog) (($compileChild.stdout + "`n[stderr]`n" + $compileChild.stderr)) 'compile-log' ('Invoke-K2Child ' + [string]$compileChild.childId)
$k2Back = @(Get-Content -LiteralPath $compileLog)
if ($k2Back.Count -ne @(($compileChild.stdout + "`n[stderr]`n" + $compileChild.stderr) -split "`r?`n").Count -or $k2Back[0] -cne (($compileChild.stdout + "`n[stderr]`n" + $compileChild.stderr) -split "`r?`n")[0] -or $k2Back[-1] -cne (($compileChild.stdout + "`n[stderr]`n" + $compileChild.stderr) -split "`r?`n")[-1]) { Add-K2Problem('compile log readback content mismatch') }
Add-K2Consumer $compileLog ('case ' + $script:k2CaseName + ' read this log back from disk after write')
if ($compileChild.finalState -ne 'EXITED' -or $compileChild.exitCode -ne 0) {
    throw "V04 producer fixture failed to compile (state=$($compileChild.finalState) exit=$($compileChild.exitCode)); see $compileLog"
}
if (-not $compileChild.drainComplete) { throw 'V04 compile streams not drained' }

$runArgs = @()
if ($Smoke) { $runArgs += '--smoke' }
$runChild = Invoke-K2Child $exe $runArgs 'v04-run' 600000 $out
$runOutput = @($runChild.stdout -split "`r?`n") + @('[stderr]') + @($runChild.stderr -split "`r?`n")
$runExit = $runChild.exitCode
Set-K2Text ($runLog) ($runOutput -join "`r`n") 'case-log' ('Invoke-K2Child ' + [string]$runChild.childId)
$k2Back = @(Get-Content -LiteralPath $runLog)
if ($k2Back.Count -ne @($runOutput).Count -or $k2Back[0] -cne $runOutput[0] -or $k2Back[-1] -cne $runOutput[-1]) { Add-K2Problem('run log readback content mismatch') }
Add-K2Consumer $runLog ('case ' + $script:k2CaseName + ' read this log back from disk after write')
$runOutput | ForEach-Object { Write-Host $_ }
if ($runChild.finalState -ne 'EXITED' -or -not $runChild.drainComplete) {
    throw "V04 producer fixture did not exit cleanly (state=$($runChild.finalState) drain=$($runChild.drainComplete))"
}

$k2SummaryLines = @($runOutput | Select-String -Pattern '^V04 checks=(\d+) failures=(\d+)')
if ($k2SummaryLines.Count -ne 1) { throw ('V04 producer summary missing or ambiguous: ' + [string]$k2SummaryLines.Count + ' matching lines (exit ' + [string]$runExit + ')') }
$summary = $k2SummaryLines[0]
if (-not $summary) {
    throw "V04 producer tests printed no summary (exit $runExit); see $runLog"
}
$checks = [int]$summary.Matches[0].Groups[1].Value
$k2KnownChecks = $checks
$failed = [int]$summary.Matches[0].Groups[2].Value
$k2KnownFailures = $failed

Set-K2Text ((Join-Path $out 'clock-provider.json')) ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider' 'Sync-ClockProviderText'
foreach ($entry in $identity) {
    $entry.sha256After = if (Test-Path -LiteralPath $entry.path) { (Get-FileHash -LiteralPath $entry.path -Algorithm SHA256).Hash } else { '' }
}
$k2Csv = @($identity | ConvertTo-Csv -NoTypeInformation)
Set-K2Text -Path (Join-Path $out 'inputs.csv') -Text ($k2Csv -join "`r`n") -Role 'inputs-manifest' -Source ('identity list of this round: ' + [string]$identity.Count + ' entries, hashed before the writes') -Encoding 'utf8'

Write-Host "V04 checks=$checks failures=$failed"
Write-Host "V04_OUTPUT $out"
if ($failed -ne 0 -or $runExit -ne 0) {
    throw "V04 producer tests failed (failures=$failed exit=$runExit)"
}
$k2Ledger = $identity
$receipt = Invoke-K2Fence 'PASS' '' $k2Ledger $k2OrigField $k2OrigHash $k2DerivedField $k2DerivedHash
if ($null -eq $receipt) { throw 'Final fence did not write its receipt' }
if (-not $receipt.receiptWritten) { Write-Host ('K2 RECEIPT-REFUSED ' + ((@($receipt.problems)) -join '; ')); throw 'Final fence receipt was refused' }
if (@($receipt.problems).Count -ne 0) { throw ('FINAL FENCE problems: ' + (@($receipt.problems) -join '; ')) }
if (@($receipt.drift).Count -ne 0) { throw ('FINAL FENCE drift: ' + (@($receipt.drift) -join '; ')) }
if (@($receipt.liveProcesses).Count -ne 0) { throw ('FINAL FENCE live processes: ' + (@($receipt.liveProcesses) -join ',')) }
if (-not $receipt.cleanup -or $receipt.cleanup.status -ne 'DONE') { throw ('FINAL FENCE cleanup missing or not DONE: ' + [string]$receipt.cleanup.status) }
if (@(@($receipt.artifacts) | Where-Object { $_.stage -notin @('completed', 'leftover', 'partial', 'superseded') -or -not $_.genId -or $_.completedBy -cne $_.genId }).Count -ne 0) { throw 'FINAL FENCE generation credentials incomplete (intent/unknown/mismatched)' }
$k2Status = 'PASS'
Set-K2Text (Join-Path $out 'result.json') ([pscustomobject]@{ status='PASS'; checks=$checks; failures=$failed; realApiCompile=$false; nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false } | ConvertTo-Json -Depth 5) 'result-json' 'case-transform'
