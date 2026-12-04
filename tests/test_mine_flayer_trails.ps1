param(
    [string]$OutputDirectory = '',
    [string]$GameRoot = '',
    [string]$NativeRoot = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot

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
$ownershipTag = 'etgm-k2-mf'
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
$k2OrigField = 'source'; $k2OrigHash = 'sha256'; $k2DerivedField = 'snapshot'; $k2DerivedHash = 'sha256Clock'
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
$script:k2Artifacts = New-Object System.Collections.Generic.List[object]
$script:k2Consumers = @{}
$script:k2CaseName = ''
# Unique generation identity: every entry is minted here (or inherits the
# producing child's id), so cleanup proves which call produced a file instead of
# matching by path or by generator+case name.
$script:k2GenSeq = 0
$script:k2ChildSeq = 0
$script:k2LastCleanup = $null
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
function Get-K2BytesSha([byte[]]$Bytes) {
    # Byte-exact identity of the in-memory payload about to be written: no truncation,
    # no re-encoding, no "close enough" length - the ledger names these very bytes.
    if ($null -eq $Bytes) { return 'absent' }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '') }
    finally { $sha.Dispose() }
}
function Get-K2TextSha([string]$Text) {
    # Content identity of an in-memory pre-transform text: the mutant is only reproducible
    # if the exact text it was derived from is named, not merely the case it belonged to.
    if ($null -eq $Text) { return 'absent' }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '') }
    finally { $sha.Dispose() }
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
}function Get-K2FrozenText([int]$Index) {
    # Pristine mutation text must be the frozen copy this round actually created and read
    # (same 'frozen-<leaf>' name as the copy loop), never a live source or an absent file.
    $src = [string]$inputs[$Index].source
    $leaf = Split-Path -Leaf $src
    $frozen = Join-Path $out ('frozen-' + $leaf)
    if (-not (Test-Path -LiteralPath $frozen -PathType Leaf)) { throw ('Frozen mutation source missing: ' + $frozen) }
    return [IO.File]::ReadAllText($frozen)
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
        try { if (-not $p.HasExited) { $null = $p.Kill($true) } } catch { }
        try { $record.killVerified = $p.WaitForExit(10000); $record.boundedReverify = $record.killVerified } catch { }
        if (-not $record.killVerified) { Add-K2Problem('child kill unverified after fault: ' + $Name) }
    }
    finally { $sw.Stop(); $record.waitMs = $sw.ElapsedMilliseconds; try { $p.Dispose() } catch { } }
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
                if (@(Get-ChildItem -LiteralPath $dir.FullName -Recurse -File -Force -ErrorAction Stop).Count -eq 0) { Remove-Item -LiteralPath $dir.FullName -Recurse -Force -ErrorAction Stop }
            } catch { $problems.Add('cleanup dir remove failed: ' + $dir.Name + ' : ' + $_.Exception.Message) }
        }
    } catch { $problems.Add('cleanup enumeration failed: ' + ($_ | Out-String).Trim()) }
    $bytes = 0L; foreach ($r in $removed) { $bytes += [long]$r.bytes }
    return [pscustomobject]@{ status = if ($problems.Count -eq 0) { 'DONE' } else { 'PARTIAL' }
        reason = if ($Status -eq 'PASS') { 'passing round: only credential-proven regenerable outputs removed' } else { 'failure round: necessary inputs/identity/current failure evidence retained; superseded outputs removed by credential' }
        removed = $removed; removedBytes = $bytes; retained = $retained; problems = [object[]]$problems }
}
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
trap {
    $k2Failure = ($_ | Out-String).Trim()
    # An exception must never leave the round reported as PASS, and the failure trap
    # must not become a second cleanup attempt.
    $k2Status = 'FAIL'
    if ($exactOwnedRoot -and $out -eq $exactOwnedRoot -and (Test-Path -LiteralPath $exactOwnedRoot -PathType Container)) {
        try { $null = Invoke-K2Fence $k2Status $k2Failure $k2Ledger $k2OrigField $k2OrigHash $k2DerivedField $k2DerivedHash } catch { }
        # A failed round still owes result.json, but only inside the directory this
        # round exclusively created and verified: a refused or unknown root stays 0-write.
        try {
            $k2FailGate = Test-K2WriteGate $exactOwnedRoot
            if (@($k2FailGate.reasons).Count -eq 0) {
                $k2FailChecks = if ($null -ne $baseline) { [int]$baseline.checks } else { $null }
                $k2FailFailures = if ($null -ne $baseline) { $baseline.failures } else { $null }
                $k2FailMutants = if ($null -ne $results) { @($results) } else { $null }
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
        } catch { }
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

# --- K2/D3: deterministic fixture clock ---------------------------------------
# The product moved every governor clock site to System.Diagnostics.Stopwatch
# (real wall clock, machine-uptime domain) while this fixture drives time with
# its own `Time.realtimeSinceStartup` shim.  The compiled *copies* of the
# product must read that same deterministic domain, otherwise every reservation
# computes a huge elapsed time and is refused.  Only the two canonical provider
# expressions are rewritten, and only in copies under $out; the repository
# sources are never touched.  Provider-text counts before/after are asserted, so
# a new or renamed clock site fails loudly instead of silently reintroducing the
# mixed clock.  Mutation anchors stay on the live product text (see below).
$clockMsCanon = '(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)'
$clockSecCanon = '(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency)'
$clockMsText = 'Time.realtimeSinceStartup * 1000.0'
$clockSecText = 'Time.realtimeSinceStartup'
$clockMsToken = '__ETGM_K2_CLOCK_MS__'
$clockSecToken = '__ETGM_K2_CLOCK_SEC__'
$clockMsTextPattern = 'Time\.realtimeSinceStartup \* 1000\.0'
$clockBareTextPattern = 'Time\.realtimeSinceStartup(?! \* 1000\.0)'
$clockExpect = @{
    'EtgMultiplayerMod.cs' = @(27, 0, 2)
    'EtgMultiplayerWorld.cs' = @(9, 0, 1)
    'EtgMultiplayerProjectiles.cs' = @(2, 0, 1)
    'EtgMultiplayerMineFlayerTrailHost.cs' = @(4, 0, 0)
}
$clockExpectedTotal = 42
function Get-ClockSpans([string]$Text, [string]$Pattern) { return ([regex]::Matches($Text, $Pattern)).Count }
function Sync-ClockProviderText {
    param([string]$Text, [string]$Label, [int]$ExpectMs = -1, [int]$ExpectSec = -1)
    $ms = Get-ClockSpans $Text ([regex]::Escape($clockMsCanon))
    $sec = Get-ClockSpans $Text ([regex]::Escape($clockSecCanon))
    if ($ExpectMs -ge 0 -and $ms -ne $ExpectMs) { throw "Clock ms site count changed: $Label ($ms != $ExpectMs)" }
    if ($ExpectSec -ge 0 -and $sec -ne $ExpectSec) { throw "Clock sec site count changed: $Label ($sec != $ExpectSec)" }
    if ($ms -eq 0 -and $sec -eq 0) { return [pscustomobject]@{ text = $Text; ms = 0; sec = 0; residual = 0; changed = $false } }
    $preMs = Get-ClockSpans $Text $clockMsTextPattern
    $preBare = Get-ClockSpans $Text $clockBareTextPattern
    $new = $Text.Replace($clockMsCanon, $clockMsToken).Replace($clockSecCanon, $clockSecToken)
    $new = $new.Replace($clockMsToken, $clockMsText).Replace($clockSecToken, $clockSecText)
    if ((Get-ClockSpans $new $clockMsTextPattern) -ne ($preMs + $ms)) { throw "Clock ms provider count mismatch: $Label" }
    if ((Get-ClockSpans $new $clockBareTextPattern) -ne ($preBare + $sec)) { throw "Clock sec provider count mismatch: $Label" }
    return [pscustomobject]@{ text = $new; ms = $ms; sec = $sec; residual = 0; changed = $true }
}
function Sync-ClockProviderFile {
    param([string]$Path, [string]$Label, [int]$ExpectMs = -1, [int]$ExpectSec = -1, [int]$ExpectResidual = -1)
    # Only C# product sources carry the provider expression.  Non-.cs inputs
    # (this runner's own .ps1 copy is one of them) contain the canonical strings
    # as literals and must neither be rewritten nor counted as hits.
    if ([IO.Path]::GetExtension($Path) -ne '.cs') {
        return [pscustomobject]@{ label = $Label; ms = 0; sec = 0; residual = 0
            sha256 = (Get-FileHash -LiteralPath $Path).Hash; changed = $false }
    }
    $bytes = [IO.File]::ReadAllBytes($Path)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $offset = if ($bom) { 3 } else { 0 }
    $text = [Text.Encoding]::UTF8.GetString($bytes, $offset, $bytes.Length - $offset)
    $residual = (Get-ClockSpans $text ([regex]::Escape('System.Diagnostics.Stopwatch.GetTimestamp()')))
    $sync = Sync-ClockProviderText -Text $text -Label $Label -ExpectMs $ExpectMs -ExpectSec $ExpectSec
    $rest = $residual - $sync.ms - $sync.sec
    if ($ExpectResidual -ge 0 -and $rest -ne $ExpectResidual) {
        throw "Non-provider Stopwatch site count changed: $Label ($rest != $ExpectResidual)"
    }
    if ($sync.changed) {
        $payload = (New-Object System.Text.UTF8Encoding($false)).GetBytes($sync.text)
        if ($bom) { $payload = (New-Object System.Text.UTF8Encoding($true)).GetPreamble() + $payload }
        Write-K2Bytes $Path $payload 'mutant-source' ('Sync-ClockProviderFile ' + $Label) ('case ' + $script:k2CaseName + ' consumer: current case')
    }
    return [pscustomobject]@{ label = $Label; ms = $sync.ms; sec = $sync.sec; residual = $rest
        sha256 = (Get-FileHash -LiteralPath $Path).Hash; changed = $sync.changed }
}
$paths = @('src\EtgMultiplayerMineFlayerTrailResources.cs', 'src\EtgMultiplayerMineFlayerTrailSampler.cs',
    'src\EtgMultiplayerMineFlayerTrailVisual.cs', 'src\EtgMultiplayerMineFlayerTrailCapture.cs',
    'tests\MineFlayerTrailTests.cs', 'tests\MineFlayerTrailCaptureTests.cs',
    'src\EtgMultiplayerMineFlayerTrailWire.cs', 'src\EtgMultiplayerMineFlayerTrailReplay.cs',
    'tests\MineFlayerTrailWireTests.cs', 'src\EtgMultiplayerProtocol.cs', 'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerMineFlayerTrailTransport.cs', 'tests\MineFlayerTrailTransportTests.cs',
    'src\EtgMultiplayerMineFlayerTrailSender.cs', 'src\EtgMultiplayerTransport.cs',
    'tests\MineFlayerTrailSenderTests.cs', 'src\EtgMultiplayerMineFlayerTrailHost.cs',
    'src\EtgMultiplayerWorkScheduler.cs', 'tests\MineFlayerTrailHostTests.cs',
    'decompiled\CustomTrailRenderer.cs', 'tests\MineFlayerNativeTrailFixture.cs')
$clockHits = New-Object System.Collections.Generic.List[object]
$clockTotal = 0
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    if (-not (Test-Path -LiteralPath $source) -and $path.StartsWith('decompiled\')) {
        $decompiledBase = if ($NativeRoot) { $NativeRoot }
            elseif (Test-Path -LiteralPath 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled') {
                'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled'
            } else { '' }
        if ($decompiledBase) { $source = Join-Path $decompiledBase $path.Substring('decompiled\'.Length) }
    }
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-K2Artifact $source $copy 'case-input-snapshot'
    $live = (Get-FileHash -LiteralPath $copy).Hash
    $leaf = Split-Path -Leaf $source
    # Frozen, never-transformed original for mutation anchors (see Get-K2FrozenText).
    $frozen = Join-Path $out ('frozen-' + $leaf)
    Copy-K2Artifact $source $frozen 'frozen-input-copy'
    $script:k2Frozen.Add([pscustomobject]@{ source = $source; sourceSha256 = $live
        frozen = $frozen; frozenSha256 = (Get-FileHash -LiteralPath $frozen).Hash })
    $expect = if ($clockExpect.ContainsKey($leaf)) { $clockExpect[$leaf] } else { $null }
    $sync = if ($expect) {
        Sync-ClockProviderFile -Path $copy -Label $path -ExpectMs $expect[0] -ExpectSec $expect[1] -ExpectResidual $expect[2]
    } else {
        Sync-ClockProviderFile -Path $copy -Label $path
    }
    $sync = $sync | Add-Member -NotePropertyName originalSha256 -NotePropertyValue $live -PassThru |
        Add-Member -NotePropertyName instrumented -NotePropertyValue $true -PassThru
    $clockHits.Add($sync)
    $script:k2Clock.Add($sync)
    $clockTotal += $sync.ms + $sync.sec
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=$live
        sha256Clock=(Get-FileHash -LiteralPath $copy).Hash; clock=$sync }
}
$scriptSnapshot = Join-Path $out (Split-Path -Leaf $PSCommandPath)
Copy-K2Artifact $PSCommandPath $scriptSnapshot 'runner-snapshot'
$manifest = @($inputs) + @([pscustomobject]@{
    source=$PSCommandPath; snapshot=$scriptSnapshot; sha256=(Get-FileHash -LiteralPath $scriptSnapshot).Hash
    sha256Clock=(Get-FileHash -LiteralPath $scriptSnapshot).Hash
})
# Bind the failure-path ledger the moment the first inputs exist.
$k2Ledger = $manifest
$extra = foreach ($path in @('tests\MineFlayerTrailCaptureRealApi.cs',
    'src\EtgMultiplayerMod.cs', 'src\EtgMultiplayerProjectiles.cs',
    'src\EtgMultiplayerWorld.cs', 'src\EtgMultiplayerTransportPolicy.cs')) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-K2Artifact $source $copy 'case-input-snapshot'
    $live = (Get-FileHash -LiteralPath $copy).Hash
    $leaf = Split-Path -Leaf $source
    # Frozen, never-transformed original for mutation anchors (see Get-K2FrozenText).
    $frozen = Join-Path $out ('frozen-' + $leaf)
    Copy-K2Artifact $source $frozen 'frozen-input-copy'
    $script:k2Frozen.Add([pscustomobject]@{ source = $source; sourceSha256 = $live
        frozen = $frozen; frozenSha256 = (Get-FileHash -LiteralPath $frozen).Hash })
    $expect = if ($clockExpect.ContainsKey($leaf)) { $clockExpect[$leaf] } else { $null }
    $sync = if ($expect) {
        Sync-ClockProviderFile -Path $copy -Label $path -ExpectMs $expect[0] -ExpectSec $expect[1] -ExpectResidual $expect[2]
    } else {
        Sync-ClockProviderFile -Path $copy -Label $path
    }
    $sync = $sync | Add-Member -NotePropertyName originalSha256 -NotePropertyValue $live -PassThru |
        Add-Member -NotePropertyName instrumented -NotePropertyValue $true -PassThru
    $clockHits.Add($sync)
    $script:k2Clock.Add($sync)
    $clockTotal += $sync.ms + $sync.sec
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=$live
        sha256Clock=(Get-FileHash -LiteralPath $copy).Hash; clock=$sync }
}
$manifest += @($extra)
if ($clockTotal -ne $clockExpectedTotal) { throw "Clock provider hit total changed: $clockTotal != $clockExpectedTotal" }
Set-K2Text (Join-Path $out 'clock-provider.json') ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider-conversion' 'Sync-ClockProviderFile'
Set-K2Text (Join-Path $out 'inputs.json') ($manifest | ConvertTo-Json -Depth 5) 'frozen-input-manifest' 'main-script: inputs manifest'
# Only C# syntax and array-to-list test-engine adapters change; native update arithmetic stays intact.
$native = Get-Content -LiteralPath $inputs[19].snapshot -Raw
$refs = [regex]'ref Vector[23] (?<local>\w+) = ref (?<target>array\d*\[[^\r\n;]+\]);\s*\k<local> = (?<value>[^\r\n;]+);'
if ($refs.Matches($native).Count -ne 4) { throw 'Native trail ref-local adapter shape changed' }
$native = $refs.Replace($native, '${target} = ${value};')
$property = 'public float timeAlive => BraveTime.ScaledTimeSinceStartup - timeCreated;'
if (-not $native.Contains($property)) { throw 'Native trail age property changed' }
$native = $native.Replace($property,
    'public float timeAlive { get { return BraveTime.ScaledTimeSinceStartup - timeCreated; } }')
foreach ($adapter in @(
    @('mesh.vertices = array;', 'mesh.vertices = new System.Collections.Generic.List<Vector3>(array);'),
    @('mesh.colors = array4;', 'mesh.colors = new System.Collections.Generic.List<Color>(array4);'),
    @('mesh.uv = array2;', 'mesh.uv = new System.Collections.Generic.List<Vector2>(array2);'),
    @('mesh.triangles = array3;', 'mesh.triangles = new System.Collections.Generic.List<int>(array3);'))) {
    if (-not $native.Contains($adapter[0])) { throw 'Native trail mesh adapter shape changed' }
    $native = $native.Replace($adapter[0], $adapter[1])
}
$nativeSnapshot = Join-Path $out 'NativeCustomTrailRenderer.cs'
Set-K2Text $nativeSnapshot $native 'native-adapter-source' 'native-transform'
$caseSources = @($inputs.snapshot)
$caseSources[19] = $nativeSnapshot
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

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
function Invoke-Case([string]$Name, [string[]]$Sources) {
    $exe = Join-Path $out ($Name + '.exe')
    $compile = Invoke-K2Child $compiler (@('-nologo', '-utf8output', '-langversion:5', "-out:$exe") + $Sources) ($Name + '-csc') 600000 $out
    Set-K2Text (Join-Path $out ($Name + '-compile.log')) ($compile.stdout + "`n[stderr]`n" + $compile.stderr) 'compile-log' ('Invoke-K2Child ' + $Name + ' childId ' + [string]$compile.childId)
    Add-K2Consumer (Join-Path $out ($Name + '-compile.log')) ('case ' + $script:k2CaseName + ' reads this compile output')
    if ($compile.finalState -ne 'EXITED' -or $compile.exitCode -ne 0) {
        throw "Case compile failed: $Name (state=$($compile.finalState) exit=$($compile.exitCode))"
    }
    if (-not $compile.drainComplete) { throw "Case compile streams not drained: $Name" }
    $run = Invoke-K2Child $exe @() $Name 600000 $out
    $text = $run.stdout + "`n[stderr]`n" + $run.stderr
    $code = $run.exitCode
    Set-K2Text (Join-Path $out ($Name + '.log')) $text 'case-log' ('Invoke-K2Child ' + $Name + ' childId ' + [string]$run.childId)
    Add-K2Consumer (Join-Path $out ($Name + '.log')) ('case ' + $script:k2CaseName + ' reads this case output')
    if ($run.finalState -ne 'EXITED' -or -not $run.drainComplete) {
        throw "Case did not exit cleanly: $Name (state=$($run.finalState) drain=$($run.drainComplete))"
    }
    $matches = [regex]::Matches($text, '(?m)^Mine Flayer trails: (\d+) checks, (\d+) failures\.\s*$')
    if ($matches.Count -ne 1) { throw "Case did not complete: $Name`n$text" }
    [pscustomobject]@{ name=$Name; exit=$code; checks=[int]$matches[0].Groups[1].Value;
        failures=[int]$matches[0].Groups[2].Value; text=$text }
}
$baseline = Invoke-Case 'baseline' $caseSources
if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -le 0) {
    throw "Baseline failed: $($baseline.text)"
}
$baseline.text | Write-Host
$resolvedGameRoot = if ($GameRoot) { $GameRoot }
    elseif (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed')) { Split-Path -Parent $project }
    else { 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' }
$managed = Join-Path $resolvedGameRoot 'EtG_Data\Managed'
$references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
    'UnityEngine.ParticleSystemModule.dll')
$apiInputs = foreach ($name in $references) {
    $path = Join-Path $managed $name
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
Set-K2Text (Join-Path $out 'api-inputs.json') ($apiInputs | ConvertTo-Json) 'api-input-manifest' 'main-script: api inputs manifest'
$apiArgs = @('-noconfig', '-nologo', '-utf8output', '-nostdlib+', '-langversion:5', '-target:library',
    "-out:$(Join-Path $out 'real-engine-api.dll')")
$apiArgs += @($apiInputs | ForEach-Object { '-r:' + $_.source })
$apiArgs += @($inputs[0,1,2,3,6,7,9,10,11,13,14,16,17].snapshot) + @($extra[0].snapshot)
# Register every real API reference with the toolchain identity ledger at the point the
# compile actually reads it, so the existing pre-deletion toolProblems gate refuses a
# missing or drifted reference instead of discovering it after cleanup.  The trailing
# per-input check stays in place.
foreach ($k2ApiRef in $apiInputs) { Add-K2ToolIdentity $k2ApiRef.source ('api-ref:' + (Split-Path -Leaf $k2ApiRef.source)) }
$apiCompile = Invoke-K2Child $compiler $apiArgs 'real-engine-api-csc' 600000 $out
Set-K2Text (Join-Path $out 'real-engine-api.log') ($apiCompile.stdout + "`n[stderr]`n" + $apiCompile.stderr) 'api-compile-log' ('Invoke-K2Child api childId ' + [string]$apiCompile.childId)
if ($apiCompile.finalState -ne 'EXITED' -or $apiCompile.exitCode -ne 0) { throw 'Mine Flayer trail real API compile failed' }
$mod = (Get-Content -LiteralPath $extra[1].snapshot -Raw).Replace("`r`n", "`n")
$projectiles = (Get-Content -LiteralPath $extra[2].snapshot -Raw).Replace("`r`n", "`n")
$world = (Get-Content -LiteralPath $extra[3].snapshot -Raw).Replace("`r`n", "`n")
$policy = (Get-Content -LiteralPath $extra[4].snapshot -Raw).Replace("`r`n", "`n")
# The capture call sites live inside fixed product methods and the product legitimately
# inserts reflection-cleanup statements between them, so the gate proves the real order
# inside the named method body instead of demanding byte adjacency.  Only the declared
# reflection-cleanup statements may sit between the anchors: any other statement - an
# extra early return, a duplicate call or a retargeted method - leaves residue and throws.
function Get-K2MineMethodBody([string]$Text, [string]$Signature) {
    # The declaration must be unique and carry exactly this signature; a duplicated or
    # retargeted declaration is refused instead of silently taking the first match.
    $decl = [regex]::Matches($Text, '(?m)^        private void ' + [regex]::Escape($Signature) + '\s*$')
    if ($decl.Count -ne 1) { return '' }
    $start = $decl[0].Index
    $open = [regex]::Match($Text.Substring($start), '\r?\n        \{\r?\n')
    if (-not $open.Success) { return '' }
    $bodyStart = $start + $open.Index + $open.Length
    $close = [regex]::Match($Text.Substring($bodyStart), '(?m)^        \}')
    if (-not $close.Success) { return '' }
    return $Text.Substring($bodyStart, $close.Index)
}
function Test-K2MineOrder([string]$Body, [string[]]$Anchors, [string[]]$Allowed) {
    if (-not $Body) { return $false }
    # Every allowed reflection-cleanup statement may appear at most once in the method:
    # a duplicated cleanup is refused instead of being stripped as if it were a single one.
    foreach ($k2AllowedPattern in $Allowed) {
        if (([regex]::Matches($Body, $k2AllowedPattern)).Count -gt 1) { return $false }
    }
    $pos = -1
    foreach ($a in $Anchors) {
        if (([regex]::Matches($Body, [regex]::Escape($a))).Count -ne 1) { return $false }
        $i = $Body.IndexOf($a)
        if ($i -lt $pos) { return $false }
        if ($pos -ge 0) {
            $gap = $Body.Substring($pos, $i - $pos)
            foreach ($k2AllowedPattern in $Allowed) { $gap = [regex]::Replace($gap, $k2AllowedPattern, '') }
            if ($gap -notmatch '^\s*$') { return $false }
        }
        $pos = $i + $a.Length
    }
    return $true
}
$k2RemoveBody = Get-K2MineMethodBody $projectiles 'RemoveHostProjectile(uint id)'
$k2ClearBody = Get-K2MineMethodBody $projectiles 'ClearProjectileState()'
$k2RemoveAnchors = @('if (!hostProjectiles.TryGetValue(id, out state)) return;', 'RetireHostProjectileReflection(state.projectile);', 'RemoveMineFlayerTrailCapture(id);', 'hostProjectiles.Remove(id);')
$k2RemoveAllowed = @('RetireHostProjectileReflection\(state\.projectile\)\s*;', 'if\s*\(\s*!ReferenceEquals\(state\.projectile,\s*null\)\s*\)\s*hostProjectileIds\.Remove\(state\.projectile\)\s*;')
$k2ClearAnchors = @('ClearMineFlayerTrailCaptures();', 'ClearMineFlayerTrailStreams();', 'ClearMineFlayerTrailSender();')
$k2ClearAllowed = @('ClearHostProjectileReflections\s*\(\s*\)\s*;', 'ClearProjectileReflectionTransport\s*\(\s*\)\s*;')
if (-not $mod.Contains("TickCannonbalrogSmokeCaptures();`n            TickCannonbalrogSmokeStreams();`n            TickCannonbalrogSmokeSender();`n            TickMineFlayerTrailCaptures();") `
    -or -not (Test-K2MineOrder $k2RemoveBody $k2RemoveAnchors $k2RemoveAllowed) `
    -or ([regex]::Matches($k2RemoveBody, '\breturn\s*;')).Count -ne 1 `
    -or -not (Test-K2MineOrder $k2ClearBody $k2ClearAnchors $k2ClearAllowed)) {
    throw 'Mine Flayer trail capture callsite integration missing'
}
$transportIntegration = @(
    $mod.Contains("TickMineFlayerTrailCaptures();`n            TickMineFlayerTrailStreams();`n            TickMineFlayerTrailSender();"),
    $mod.Contains('else if (type == MineFlayerTrailWire.Message) { if (IsClient) HandleMineFlayerTrail(data); }'),
    $mod.Contains("case MineFlayerTrailWire.Message:`n                    return MineFlayerTrailWire.Validate(data, ProtocolRevision);"),
    $world.Contains('|| type == MineFlayerTrailWire.Message'),
    # The policy row is pinned by its full five-argument form — opcode, channel,
    # delivery, source and the wire message name — plus opcode uniqueness, so a
    # reverted four-argument signature, a retargeted name, a missing row or a
    # duplicated row all throw instead of passing on a five-argument prefix
    # substring match (this replaces the former $policy.Contains prefix test).
    ([regex]::Matches($policy, 'Row\(0xBC, ChannelId\.State, DeliveryKind\.UnreliableNoDelay, TransportPolicySource\.Audited, "MsgMineFlayerTrail"\)').Count -eq 1 -and [regex]::Matches($policy, 'Row\(0xBC,').Count -eq 1),
    $projectiles.Contains("removedProjectileIds.Add(id);`n                RetireMineFlayerTrail(id);"),
    ((Get-K2MineMethodBody $projectiles 'DestroyRemoteProjectile(uint id, bool tombstone, byte terminalEffects = 0)') -match '(?ms)^            if \(tombstone\)\s*\{(?:(?!^            \}).)*?removedProjectileIds\.Add\(id\);.*?^            \}\s*RetireMineFlayerTrail\(id\);'),
    (Test-K2MineOrder $k2ClearBody $k2ClearAnchors $k2ClearAllowed)
)
if ($transportIntegration -contains $false) { throw 'Mine Flayer trail transport callsite integration missing' }
$mutants = @(
    @('collapsed-disabled',1,'bool collapsed = NativeCollapsedStrip(count);','bool collapsed = false;',
        'native collapsed bootstrap publishes empty'),
    @('collapsed-count',1,'count != 4 ||','count < 4 ||','collapsed near miss rejects atomically 8'),
    @('collapsed-x',1,'positions[i].x != first.x ||','false ||','collapsed near miss rejects atomically 0'),
    @('collapsed-y',1,'positions[i].y != first.y ||','false ||','collapsed near miss rejects atomically 1'),
    @('collapsed-z',1,'positions[i].z != first.z','false','collapsed near miss rejects atomically 2'),
    @('collapsed-nan',1,'!float.IsNaN(uv[i].x)','false','collapsed near miss rejects atomically 4'),
    @('collapsed-infinite-uv',1,'!float.IsNaN(uv[i].x)',
        '(!float.IsNaN(uv[i].x) && !float.IsInfinity(uv[i].x))','collapsed near miss rejects atomically 3'),
    @('collapsed-side',1,'uv[i].y != i % 2','false','collapsed near miss rejects atomically 5'),
    @('host-send-priority',16,'pass == 1 && mineFlayerTrailSender.HasPending','false',
        'host sustained captures cannot starve queued sends'),
    @('host-end-priority',16,'capture.ended != (pass == 0)','capture.ended != (pass == 1)',
        'host terminal preempts pending geometry'),
    @('host-double-pump',16,'if (!pumped) PumpMineFlayerTrailSender(now);','PumpMineFlayerTrailSender(now);',
        'host existing flight before replacement with one pump'),
    @('sender-pending-flight',13,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'peers[peer].IsValid && (false','sender reports blocked work'),
    @('sender-pending-latest',13,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'false','host existing flight before replacement with one pump'),
    @('sender-pending-used',13,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'owner.Latest != null','sender delivered latest is not pending'),
    @('sender-pending-peer',13,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'true && (owner.Flights[peer] != null','sender absent peers not pending'),
    @('guid',0,'actor.EnemyGuid != Guid','false','resource rejection 0'),
    @('bank-name',0,'entry.Name != "bounce"','(entry.Name != "bounce" && entry.Name != "other")','resource rejection 1'),
    @('ambiguous-bank',0,'prefab != null || entry.BulletObject == null','entry.BulletObject == null','resource rejection 2'),
    @('prefab-live',0,'object.ReferenceEquals(projectile, Template)','false','prefab not live source'),
    @('material-identity',0,'trail.material != Material','false','material identity not name'),
    @('child-ambiguity',0,'if (found != null) throw new InvalidOperationException("Mine Flayer trail child ambiguous");',
        'if (found != null) continue;','resource rejection 4'),
    @('unsafe-node',0,'throw new InvalidOperationException("Mine Flayer trail component not represented");','continue;','resource rejection 6'),
    @('subtree',0,'node.childCount != 0','false','resource rejection 8'),
    @('unrepresented-trail',0,'all.Length != 1','false','resource rejection 9'),
    @('controller',0,'controller.customTrailRenderer != trail','false','resource rejection 10'),
    @('rigidbody',0,'trail.specRigidbody != projectile.specRigidbody','false','resource rejection 11'),
    @('projectile-reference',0,'projectile.CustomTrailRenderer != trail','false','resource rejection 12'),
    @('world-transform',1,'source.transform.TransformPoint(positions[i])','positions[i]','native world transform'),
    @('color-precision',1,'pending.Colors[i] = colors[i];','pending.Colors[i] = new Color(1,0,0,1);','full precision uv and color'),
    @('uv',1,'pending.UV[i] = uv[i];','pending.UV[i] = new Vector2();','full precision uv and color'),
    @('render-enabled',1,'renderer.enabled && source.gameObject.activeInHierarchy','source.gameObject.activeInHierarchy','disabled renderer empty without read'),
    @('hierarchy-visible',1,'renderer.enabled && source.gameObject.activeInHierarchy','renderer.enabled','inactive hierarchy empty without read'),
    @('emit-hidden',1,'renderer != null && renderer.enabled','renderer != null && source.emit && renderer.enabled','native stopped emission retains mesh'),
    @('capture-indices',1,'if (indices[i] != StripIndex(i))','if (false)','atomic rejection 2'),
    @('oversize',1,'MaxVertices = 2048','MaxVertices = 4096','oversize rejected before getters'),
    @('finite',1,'return !float.IsNaN(v) && !float.IsInfinity(v);','return true;','atomic rejection 5'),
    @('atomic',1,'pending.Count = 0;','pending = current; pending.Count = 0;','atomic rejection 5'),
    @('buffer-swap',1,'pending = old;','pending = current;','double buffer reuse changing topology'),
    @('view-color',2,'colors.Add(frame.Colors[i]);','colors.Add(new Color(1,1,1,1));','exact view upload'),
    @('view-uv',2,'uv.Add(frame.UV[i]);','uv.Add(new Vector2());','exact view upload'),
    @('view-topology',2,'indices.Add(MineFlayerTrailSampler.StripIndex(i))','indices.Add(i % 4)','connected strip topology'),
    @('view-layer',2,'root.layer = frame.Layer;','root.layer = 0;','view render state'),
    @('view-sort',2,'renderer.sortingOrder = frame.SortingOrder;','renderer.sortingOrder = 0;','view render state'),
    @('view-visibility',2,'renderer.enabled = frame.Visible;','renderer.enabled = true;','empty view clear'),
    @('view-validation',1,'frame.Visible != (frame.Count != 0)','false','view validates before upload 3'),
    @('view-material',2,'material = new Material(resources.Material);','material = resources.Material;','owned authored material initially hidden'),
    @('view-hide',2,("mesh.Clear();`n        }"),(";`n        }"),'hide clear and recover'),
    @('dispose-mesh',2,'if (mesh != null) UnityEngine.Object.Destroy(mesh);',';','dispose owned only once'),
    @('construction-cleanup',2,'catch { Dispose(); throw; }','catch { throw; }','partial construction cleanup',2),
    @('capture-client',3,'!IsClient && hosting','hosting','capture session admission 0'),
    @('capture-host',3,'&& hosting &&','&&','capture session admission 1'),
    @('capture-session',3,'&& sessionStarted &&','&&','capture session admission 2'),
    @('capture-ready',3,'&& CanCreateEnemyDummies()','&& true','capture session admission 3'),
    @('capture-single',3,'|| mineFlayerTrailRoutine != null','|| false','capture single routine'),
    @('capture-early',3,'yield return endOfFrame;','SampleMineFlayerTrailCaptures(); yield return endOfFrame;','capture waits after native movement'),
    @('capture-clock',3,'float.IsNaN(now) || float.IsInfinity(now) ||','false ||','capture cadence finite clock'),
    @('capture-cadence',3,'now + ProjectileSnapshotInterval','now','capture cadence finite clock'),
    @('capture-id',3,'id != 0 &&','true &&','capture zero projectile rejected'),
    @('capture-state-id',3,'&& state.id == id','&& true','capture projectile admission 1'),
    @('capture-kind',3,'&& state.kind == 0','&& true','capture projectile admission 2'),
    @('capture-module',3,'state.module == 0 &&','true &&','capture projectile admission 3'),
    @('capture-variant',3,'&& state.variant == 0','&& true','capture projectile admission 4'),
    @('capture-map',3,'hostProjectileIds.TryGetValue(state.projectile, out mapped) && mapped == id','true','capture projectile admission 5'),
    @('capture-map-id',3,'&& mapped == id','&& true','capture projectile admission 6'),
    @('capture-active',3,'&& state.projectile.gameObject.activeInHierarchy','&& true','capture projectile admission 7'),
    @('capture-rigidbody',3,'&& state.projectile.specRigidbody.enabled','&& true','capture projectile admission 8'),
    @('capture-template',3,'bank.Bullets[state.template].Name != "bounce"','false','capture projectile admission 10'),
    @('capture-template-change',3,'capture.template != state.template','false','capture projectile invalidation 10'),
    @('capture-state-reference',3,'!object.ReferenceEquals(capture.state, state)','false','capture registry reference replacement'),
    @('capture-projectile-reference',3,'!object.ReferenceEquals(capture.projectile, state.projectile)','false','capture projectile reference replacement'),
    @('capture-world',3,'capture.floor != hostFloorCounter','false','capture world invalidation'),
    @('capture-owner-reference',3,'!object.ReferenceEquals(owner.actor, capture.actor)','false','capture destroyed owner replacement'),
    @('capture-dead',3,'owner.actor.healthHaver.IsDead','false','capture owner admission 4'),
    @('capture-tombstone',3,'IsEnemyTombstoned(state.owner)','false','capture owner admission 0'),
    @('capture-owner-guid',3,'owner.actor.EnemyGuid != MineFlayerTrailResources.Guid','false','capture owner admission 1'),
    @('capture-companion',3,'owner.actor.CompanionOwner != null','false','capture owner admission 2'),
    @('capture-gone',3,'owner.actor.IsGone','false','capture owner admission 3'),
    @('capture-sequence',3,'if (capture.sequence == 0) capture.sequence = 1;',';','capture nonzero sequence'),
    @('capture-end-release',3,'capture.sampler = null;',';','capture removal immediate release'),
    @('capture-end-actor',3,'capture.actor = null;',';','capture removal immediate release'),
    @('capture-closed',3,'if (capture.ended) continue;',';','capture closed no resample 0'),
    @('capture-remove',3,'mineFlayerTrailCaptures.Remove(id);',';','capture removal immediate release',2),
    @('capture-generation',3,'object.ReferenceEquals(generation, mineFlayerTrailGeneration)','true','capture stale coroutine cannot sample or clear replacement',3),
    @('capture-stop',3,'if (routine != null) StopCoroutine(routine);',';','capture clear stops coroutine and owners'),
    @('capture-capacity',3,'mineFlayerTrailCaptures.Count >= 256','mineFlayerTrailCaptures.Count >= 257','capture bounded projectiles'),
    @('capture-owner-capacity',3,'mineFlayerTrailOwners.Count >= 32','mineFlayerTrailOwners.Count >= 33','capture owner bound and bounded error log'),
    @('capture-log-bound',3,'++mineFlayerTrailErrors <= 8','++mineFlayerTrailErrors <= 9','capture owner bound and bounded error log'),
    @('capture-resource-reuse',3,'if (capture.sampler == null)','if (true)','capture buffer and resource reuse'),
    @('capture-owner-reuse',3,'if (!mineFlayerTrailOwners.TryGetValue(capture.owner, out resource)','if (!mineFlayerTrailOwners.TryGetValue(capture.owner, out resource) || true','capture shares exact owner resource'),
    @('capture-clear-owner',3,'mineFlayerTrailOwners.Clear();',';','capture clear stops coroutine and owners'),
    @('wire-id',6,'Message = 0xBC','Message = 0xBD','wire distinct exact layout'),
    @('wire-zero-projectile',6,'frame.ProjectileId == 0','false','wire invalid frame 0'),
    @('wire-zero-sequence',6,'frame.Sequence == 0','false','wire invalid frame 1'),
    @('wire-end-geometry',6,'frame.Ended ? frame.Mesh != null','frame.Ended ? false','wire invalid frame 3'),
    @('wire-magic',6,'Get32(data, offset) != WireProtocol.Magic','false','wire invalid header 0'),
    @('wire-message',6,'data[offset + 4] != Message','false','wire invalid header 4'),
    @('wire-revision',6,'data[offset + 5] != revision','false','wire invalid header 5'),
    @('wire-flags',6,'data[offset + 6] > 2','false','wire hidden invalid flags'),
    @('wire-reserved-23',6,'data[offset + 23] != 0','false','wire invalid header 23'),
    @('wire-reserved-31',6,'data[offset + 31] != 0','false','wire invalid header 31'),
    @('wire-receive-sequence',6,'Get32(data, offset + 8) == 0','false','wire zero identity 8'),
    @('wire-receive-id',6,'Get32(data, offset + 12) == 0','false','wire zero identity 12'),
    @('wire-visibility',6,'(data[offset + 6] == 1) != (count != 0)','false','wire visible flag 0'),
    @('wire-chunks',6,'chunks != ChunkCount(count)','false','wire invalid header 22'),
    @('wire-length',6,'length != HeaderSize + size * VertexSize','false','wire all truncations and surplus'),
    @('wire-finite',6,'!float.IsNaN(value) && !float.IsInfinity(value)','true','wire finite before allocation 0'),
    @('wire-end-render',6,'data[offset + 6] == 2 && (Get32(data, offset + 24) != 0 || Get16(data, offset + 28) != 0 || data[offset + 30] != 0)','false','wire end render zero 24'),
    @('wire-position',6,'PutFloat(data, at, p.x);','PutFloat(data, at, 0f);','wire lossless reverse roundtrip 4'),
    @('wire-color',6,'PutFloat(data, at + 20, c.r);','PutFloat(data, at + 20, 1f);','wire lossless reverse roundtrip 4'),
    @('wire-uv',6,'PutFloat(data, at + 12, uv.x);','PutFloat(data, at + 12, 0f);','wire lossless reverse roundtrip 4'),
    @('wire-sort-sign',6,'unchecked((short)Get16(data, offset + 28))','Get16(data, offset + 28)','wire lossless reverse roundtrip 4'),
    @('replay-clock',7,'now < clock','false','replay invalid clock -1'),
    @('replay-expiry',7,'now - entry.Pending.Started >= PendingSeconds','false','replay fixed pending expiry'),
    @('replay-stale',7,'now - entry.Received >= StaleSeconds','false','replay stale releases preserves order'),
    @('replay-tracked-cap',7,'entries.Count >= MaxTracked','entries.Count > MaxTracked','replay bounded identities',2),
    @('replay-closed',7,'entry.Closed ||','false ||','replay end never resurrects'),
    @('replay-owner',7,'entry.Owner != header.Owner','false','replay identity cannot rebind'),
    @('replay-template',7,'entry.Template != header.Template','false','replay identity cannot rebind'),
    @('replay-order',7,'unchecked((int)(header.Sequence - entry.Latest)) <= 0','false','replay sequence wrap'),
    @('replay-half-range',7,'unchecked((int)(header.Sequence - entry.Latest)) <= 0',
        'unchecked((int)(header.Sequence - entry.Latest)) < 0 && unchecked((int)(header.Sequence - entry.Latest)) != int.MinValue','replay half range rejected'),
    @('replay-pending-cap',7,'pendingCount >= MaxPending','pendingCount > MaxPending','replay pending capacity'),
    @('replay-byte-cap',7,'charge > MaxBytes - bytes','false','replay published byte budget'),
    @('replay-byte-charge',7,'bytes += charge;','bytes += 1;','replay published byte budget'),
    @('replay-metadata',7,'!MineFlayerTrailWire.Same(pending.Header, header)','false','replay conflict releases metadata 24'),
    @('replay-duplicate',7,'if (pending.Seen[header.Chunk])','if (false)','replay complete exactly once'),
    @('replay-conflict-payload',7,'!MineFlayerTrailWire.MatchesSlice(data, header, pending.Mesh)','false',
        'replay conflict releases payload 0:0'),
    @('replay-conflict-reopen',7,
        ("                // Keep Latest consumed: a contradictory sequence cannot restart its deadline.`n                DropPending(entry);`n                return false;"),
        ("                // Keep Latest consumed: a contradictory sequence cannot restart its deadline.`n                DropPending(entry); entry.Latest = 0;`n                return false;"),
        'replay conflict cannot reopen metadata 24'),
    @('replay-conflict-drop-published',7,'if (pending == null) return false;',
        'if (pending == null) return false; DropFrame(entry);','replay conflict preserves complete metadata 24'),
    @('replay-duplicate-writes',7,("if (pending.Seen[header.Chunk])`n            {"),
        ("if (pending.Seen[header.Chunk])`n            {`n                MineFlayerTrailWire.DecodeSlice(data, header, pending.Mesh);"),
        'replay conflict releases payload 0:0'),
    @('replay-compare-float-equality',6,'new FloatBits { Value = value }.Bits == Get32(data, at)',
        'value == GetFloat(data, at)','replay conflict releases signed zero'),
    @('replay-compare-start',6,("i = header.Chunk * ChunkVertices; at < data.Length; at += VertexSize, i++)`n            {`n                Vector3 p"),
        ("i = 0; at < data.Length; at += VertexSize, i++)`n            {`n                Vector3 p"),
        'replay complete exactly once'),
    @('replay-early-publish',7,'pending.Received != header.Chunks','pending.Received < 1','replay incomplete unpublished'),
    @('replay-no-decode',7,'MineFlayerTrailWire.DecodeSlice(data, header, pending.Mesh);',';','replay complete exactly once'),
    @('replay-retire-closed',7,'entry.Closed = true;','entry.Closed = false;','replay early retirement',2),
    @('replay-release-pending',7,'bytes -= entry.Pending.Bytes;',';','replay fixed pending expiry'),
    @('replay-release-published',7,'bytes -= entry.Bytes;',';','replay stale releases preserves order'),
    @('replay-clear-clock',7,'clock = 0f;',';','replay clear resets world and clock'),
    @('replay-header-count',6,'a.Count == b.Count','true','replay conflict releases count'),
    @('replay-schedule',7,'if (at < nextExpiry) nextExpiry = at;',';','replay schedules pending deadline'),
    @('transport-publish-client',11,("IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter`n                || !MineFlayerTrailHostScope()"),
        '!hosting || !sessionStarted || capture.floor != hostFloorCounter','transport publisher authority 0'),
    @('transport-publish-host',11,("IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter`n                || !MineFlayerTrailHostScope()"),
        'IsClient || !sessionStarted || capture.floor != hostFloorCounter','transport publisher authority 1'),
    @('transport-publish-session',11,("IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter`n                || !MineFlayerTrailHostScope()"),
        'IsClient || !hosting || capture.floor != hostFloorCounter','transport publisher authority 2'),
    @('transport-publish-floor',11,("IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter`n                || !MineFlayerTrailHostScope()"),
        'IsClient || !hosting || !sessionStarted','transport publisher authority 3'),
    @('transport-capture-send',3,'PublishMineFlayerTrailCapture(capture);',';','transport actual capture send receive view uint maximum',2),
    @('transport-clear-send',3,'EndMineFlayerTrailCapture(capture, false);','EndMineFlayerTrailCapture(capture, true);','transport current scope clear silent'),
    @('transport-receive-role',11,'if (!IsClient || !sessionStarted || !CanCreateEnemyDummies())','if (!sessionStarted || !CanCreateEnemyDummies())','transport receiver admission 0'),
    @('transport-receive-session',11,'if (!IsClient || !sessionStarted || !CanCreateEnemyDummies())','if (!IsClient || !CanCreateEnemyDummies())','transport receiver admission 1'),
    @('transport-receive-ready',11,'if (!IsClient || !sessionStarted || !CanCreateEnemyDummies())','if (!IsClient || !sessionStarted)','transport receiver admission 2'),
    @('transport-tombstone',11,'removedProjectileIds.Contains(header.ProjectileId)','false','transport early tombstone rejects before replay'),
    @('transport-end-dispose',11,'DisposeMineFlayerTrailStream(complete.ProjectileId);',';','transport capture removal end once'),
    @('transport-duplicate-upload',11,'if (stream.Drawn == frame.Sequence) continue;',';','transport duplicate no mesh upload'),
    @('transport-bind-state',11,'stream.State = state;',';','transport stale hides retains bound identity'),
    @('transport-state-identity',11,'!object.ReferenceEquals(stream.State, state)','false','transport bound projectile identity 10'),
    @('transport-projectile-identity',11,'!object.ReferenceEquals(stream.Projectile, state.projectile)','false','transport bound projectile identity 11'),
    @('transport-state-id',11,'state.id != id','false','transport bound projectile identity 2'),
    @('transport-state-kind',11,'state.kind != 0','false','transport bound projectile identity 3'),
    @('transport-state-module',11,'state.module != 0','false','transport bound projectile identity 4'),
    @('transport-state-variant',11,'state.variant != 0','false','transport bound projectile identity 5'),
    @('transport-state-owner',11,'state.owner != frame.Owner','false','transport bound projectile identity 6'),
    @('transport-state-template',11,'state.template != frame.Template','false','transport bound projectile identity 7'),
    @('transport-active',11,'!state.projectile.gameObject.activeInHierarchy','false','transport bound projectile identity 9'),
    @('transport-missing-descriptor',11,'if (stream.State != null)','if (false)','transport bound projectile identity 0'),
    @('transport-stale-remove',11,'if (stream.State == null) mineFlayerTrailStreamRemovals.Add(id);','mineFlayerTrailStreamRemovals.Add(id);','transport stale hides retains bound identity'),
    @('transport-ready',11,'bool ready = CanCreateEnemyDummies();','bool ready = true;','transport unready hides preserves ordering'),
    @('transport-stale-hide',11,'stream.View.Dispose();','stream.View.Hide();','transport world clears view resource ordering',2),
    @('transport-expire',11,'mineFlayerTrailReplay.Expire(now);',';','transport unknown expired visual drops slot'),
    @('transport-track-all-removals',11,'if (mineFlayerTrailReplay.Contains(id)) mineFlayerTrailReplay.Retire(id);',
        'mineFlayerTrailReplay.Retire(id);','transport unrelated projectile removals preserve capacity'),
    @('transport-view-bound',11,'mineFlayerTrailStreams.Count >= 256','mineFlayerTrailStreams.Count >= 257','transport view bound and error limit'),
    @('transport-log-bound',11,'++mineFlayerTrailStreamErrors <= 8','++mineFlayerTrailStreamErrors <= 9','transport view bound and error limit'),
    @('transport-clear-replay',11,'mineFlayerTrailReplay.Clear();',';','transport world clears view resource ordering'),
    @('transport-clear-resource',11,'mineFlayerTrailClientResource = null;',';','transport world clears view resource ordering'),
    @('transport-missing-guid',11,'if (string.IsNullOrEmpty(guid)) continue;',';','transport waits missing owner resource'),
    @('sender-wouldblock-progress',13,'if (result == SendResult.Sent)',
        'if (result == SendResult.Sent || result == SendResult.WouldBlock)','sender wouldblock no progress'),
    @('sender-disconnect-progress',13,'if (result == SendResult.Sent)',
        'if (result == SendResult.Sent || result == SendResult.NotConnected)','sender exact owned roundtrip'),
    @('sender-fatal-progress',13,'if (result == SendResult.Sent)',
        'if (result == SendResult.Sent || result == SendResult.Failed)','sender sent receipts do not prove lossless delivery'),
    @('sender-datagram-cap',13,'Math.Min(datagramBudget, MaxDatagramsPerPump)','datagramBudget','sender bounded fair pump'),
    @('sender-byte-budget',13,'byteBudget -= packet.Length;',';','sender byte budget'),
    @('sender-round-robin',13,'int index = cursor++ % slots;','int index = 0;','sender bounded fair pump'),
    @('sender-duplicate',13,'unchecked((int)(frame.Sequence - owner.Sequence)) <= 0',
        'unchecked((int)(frame.Sequence - owner.Sequence)) < 0','sender rejects duplicate sequence'),
    @('sender-owner',13,'owner.Resource != frame.Owner','false','sender owner immutable'),
    @('sender-template',13,'owner.Template != frame.Template','false','sender template immutable'),
    @('sender-end-close',13,'owner.Closed ||','false ||','sender end closes owner'),
    @('sender-end-cancel',13,'if (frame.Ended) for (int peer = 0; peer < MaxPeers; peer++) Drop(owner, peer);',
        ';','sender end cancels unfinished geometry'),
    @('sender-no-repeat',13,'candidate.Used[peer] != candidate.Sequence','true','sender completed not repeated'),
    @('sender-peer-progress',13,'if (keep || !peers[slot].IsValid) continue;',
        'if (!peers[slot].IsValid) continue;','sender peer reorder keeps progress'),
    @('sender-peer-duplicate',13,'if (current[i].Equals(current[j])) return false;',
        'if (false) return false;','sender rejects invalid peers'),
    @('sender-peer-valid',13,'if (!current[i].IsValid) return false;',
        'if (false) return false;','sender rejects invalid peers'),
    @('sender-flight-replace',13,'if (flight == null && candidate.Latest != null',
        'if (candidate.Latest != null','sender newer frame preserves in-flight completion'),
    @('sender-capture-deadline',13,'Captured = capturedAt','Captured = now','sender delayed encoding cannot extend deadline'),
    @('sender-capture-future',13,'capturedAt > now','false','sender capture deadline validates original time'),
    @('sender-capture-age',13,'now - capturedAt >= SendSeconds','false','sender capture deadline validates original time'),
    @('sender-clock-rollback',13,'now < clock','now < 0','sender clock never rolls back'),
    @('sender-flight-expire',13,'now - flight.Blob.Captured >= SendSeconds',
        'false','sender incomplete flight deadline'),
    @('sender-latest-expire',13,'now - owner.Latest.Captured >= SendSeconds',
        'false','sender expiry releases blobs keeps ordering'),
    @('sender-flight-revision',13,'if (flight.Blob.Revision != revision)',
        'if (false)','sender revision change aborts old flight'),
    @('sender-latest-revision',13,'if (candidate.Latest.Revision != revision) continue;',
        'candidate.Latest.Revision = revision;','sender revision change rejects unstarted encoding'),
    @('sender-wrong-revision-consumes',13,
        ("if (candidate.Latest.Revision != revision) continue;`n                            candidate.Used[peer] = candidate.Sequence;"),
        ("candidate.Used[peer] = candidate.Sequence;`n                            if (candidate.Latest.Revision != revision) continue;"),
        'sender wrong revision preserves unstarted frame for recovery'),
    @('sender-active-cap',13,'active.Count >= MaxActive','active.Count >= MaxActive + 1','sender active capacity'),
    @('sender-owner-cap',13,'owners.Count >= MaxOwners','owners.Count >= MaxOwners + 1','sender bounded ordering identities'),
    @('sender-memory-cap',13,'bytes > MaxBytes - charge - (owner == null ? OwnerBytes : 0)',
        'false','sender bounded encoded memory'),
    @('sender-reference-charge',13,'if (blob.References++ == 0) bytes += blob.Charge;',
        'blob.References++; bytes += blob.Charge;','sender charges latest and in-flight once'),
    @('sender-release-charge',13,'if (blob != null && --blob.References == 0) bytes -= blob.Charge;',
        'if (blob != null) { blob.References--; bytes -= blob.Charge; }','sender charges latest and in-flight once'),
    @('sender-clear-clock',13,'clock = 0;',';','sender clear resets clock'),
    @('sender-clear-peers',13,'Array.Clear(peers, 0, peers.Length);',';','sender clear releases all state and peers'),
    @('sender-clear-guard',13,'if (pumping) throw new InvalidOperationException("Trail sender cannot clear during send callback");',
        'if (pumping) return;','sender callback failure and reentrancy guarded'),
    @('host-capture-admission',16,'!CanCaptureMineFlayerTrails()','false','host scope discards old frames 0'),
    @('host-loading',16,'|| gm.IsLoadingLevel ||','||','host scope discards old frames 4'),
    @('host-dungeon-null',16,'|| gm.Dungeon == null','|| false','host scope discards old frames 5'),
    @('host-world',16,'object.ReferenceEquals(mineFlayerTrailWorld, gm.Dungeon)','true','host scope discards old frames 6'),
    @('host-floor',16,'mineFlayerTrailFloor == hostFloorCounter','true','host scope discards old frames 7'),
    @('host-epoch',16,'mineFlayerTrailEpoch == sessionEpoch','true','host scope discards old frames 8'),
    @('host-session',16,'mineFlayerTrailSession == wireSessionId','true','host scope discards old frames 9'),
    @('host-empty-epoch',16,'sessionEpoch == 0 ||','false ||','host empty session admission 0'),
    @('host-empty-session',16,'wireSessionId == Guid.Empty','false','host empty session admission 1'),
    @('host-pump-once',16,'if (mineFlayerTrailPumped && mineFlayerTrailPumpFrame == workGovernor.FrameId) return;',
        ';','host one pump per open frame'),
    @('host-peer-slot',16,'pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= MineFlayerTrailSender.MaxPeers',
        'true','host peer eligibility'),
    @('host-peer-age',16,'pair.Value.lastRx < PeerTimeout','true','host peer eligibility'),
    @('host-encode-reserve',16,'if (!ReserveMineFlayerTrailWork(out estimate, out start)) break;',
        'ReserveMineFlayerTrailWork(out estimate, out start);','host encoding budget defers'),
    @('host-send-reserve',16,'if (!ReserveMineFlayerTrailWork(out estimate, out start)) return SendResult.WouldBlock;',
        'ReserveMineFlayerTrailWork(out estimate, out start);','host datagram budget defers'),
    @('host-receipt',16,'return TrySendWorldPacketToPeer(packet, peer);',
        'TrySendWorldPacketToPeer(packet, peer); return SendResult.Sent;','host one pump per open frame'),
    @('host-reserve-units',16,('start = ' + $clockMsCanon + ';'),
        ('start = ' + $clockSecCanon + ';'),'host reservation includes open outer phase'),
    @('host-settle-units',16,($clockMsCanon + ' - start'),
        ($clockSecCanon + ' - start'),'host exception settles milliseconds'),
    @('host-log-bound',16,'++mineFlayerTrailHostErrors <= 8','++mineFlayerTrailHostErrors <= 80','transport send exceptions bounded'),
    @('host-no-encode',16,'if (mineFlayerTrailSender.Queue(new MineFlayerTrailWire.Frame {',
        'if (false && mineFlayerTrailSender.Queue(new MineFlayerTrailWire.Frame {','host real governor capture send'),
    @('host-queued-remove',16,'mineFlayerTrailPending.Remove(id);',';','host real governor capture send'),
    @('host-clear-pending',16,'mineFlayerTrailPending.Clear();',';','host scope discards old frames 0'),
    @('host-clear-sender',16,'mineFlayerTrailSender.Clear();',';','host scope discards old frames 0'),
    @('host-clear-world',16,'mineFlayerTrailWorld = null;',';','host clear releases all storage'),
    @('host-clear-clock',16,'mineFlayerTrailHostClock = 0;',';','host clear resets clock'),
    @('host-clock-finite',16,'!MineFlayerTrailWire.Finite(now)','false','host invalid clock preserves pending NaN'),
    @('host-clock-monotonic',16,'now < mineFlayerTrailHostClock','false','host invalid clock preserves pending 0.5'),
    @('host-sample-time',3,'capture.sampledAt = Time.unscaledTime;','capture.sampledAt = 0;','host real governor capture send',2),
    @('host-sample-finite',16,'!MineFlayerTrailWire.Finite(capture.sampledAt)','false','host invalid sample timestamp dropped NaN'),
    @('host-sample-future',16,'now < capture.sampledAt','false','host invalid sample timestamp dropped 2'),
    @('host-sample-floor',16,'capture.floor != hostFloorCounter','false','host sample floor dropped'),
    @('host-encode-time',16,'ProtocolRevision, now, capture.sampledAt','ProtocolRevision, now, now',
        'host delayed encode keeps original deadline'),
    @('host-pending-cap',11,'mineFlayerTrailPending.Count >= 256','mineFlayerTrailPending.Count >= 257',
        'host pending table rejects excess'),
    @('host-pending-replace',11,'!mineFlayerTrailPending.ContainsKey(capture.id) &&','true &&',
        'host pending table allows existing replacement')
)
foreach ($field in @(
    @('x', 'p.x, data, at', 0), @('y', 'p.y, data, at + 4', 1),
    @('z', 'p.z, data, at + 8', 2), @('u', 'uv.x, data, at + 12', 3),
    @('v', 'uv.y, data, at + 16', 4), @('r', 'c.r, data, at + 20', 5),
    @('g', 'c.g, data, at + 24', 6), @('b', 'c.b, data, at + 28', 7),
    @('a', 'c.a, data, at + 32', 8))) {
    $mutants += ,@("replay-compare-$($field[0])", 6, "!SameBits($($field[1]))", 'false',
        "replay conflict releases payload 0:$($field[2])")
}
$results = @()
foreach ($mutation in $mutants) {
    $name = [string]$mutation[0]; $index = [int]$mutation[1]; $before = [string]$mutation[2]; $after = [string]$mutation[3]; $expected = [string]$mutation[4]
    $source = Get-K2FrozenText $index
    $before = $before.Replace('\n', "`n")
    $after = $after.Replace('\n', "`n")
    # A mutation whose fault site is deliberately repeated (the same guard in two
    # entry points, every generation check) declares its exact occurrence count as
    # an optional sixth element.  The count is still asserted, so any drift in the
    # live product text throws instead of silently mutating fewer sites than the
    # anchor was written for.
    $mutExpected = if ($mutation.Count -gt 5) { [int]$mutation[5] } else { 1 }
    $mutHit = ([regex]::Matches($source, [regex]::Escape($before))).Count
    if ($mutHit -ne $mutExpected) { throw "Mutation pattern hit count $mutHit != $mutExpected for $name" }
    $mutated = Join-Path $out ("mutant-$name.cs")
    Set-K2Text $mutated ($source.Replace($before, $after)) 'mutant-source' ('pristine-text:sha256:' + (Get-K2TextSha $source) + ' producer: mutant-generation in case ' + $script:k2CaseName)
    $clockHits.Add((Sync-ClockProviderFile -Path $mutated -Label (Split-Path -Leaf $mutated)))
    $sources = @($caseSources); $sources[$index] = $mutated
    $result = Invoke-Case $name $sources
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $results += $result
}
Set-K2Text (Join-Path $out 'clock-provider.json') ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider-conversion' 'Sync-ClockProviderFile'
$k2Ledger = $manifest
# Cleanup runs inside the fence, so every value the final report needs is read and bound
# here, while the round's own outputs still exist.  The report below consumes this
# verified value instead of reading a file that cleanup may already have removed.
$k2NativeAdapterSha = ''
try { $k2NativeAdapterSha = (Get-FileHash -LiteralPath $nativeSnapshot -Algorithm SHA256 -ErrorAction Stop).Hash }
catch { throw ('native adapter identity unreadable before cleanup: ' + $nativeSnapshot + ' : ' + ($_ | Out-String).Trim()) }
if (-not $k2NativeAdapterSha) { throw 'native adapter identity empty before cleanup' }
# The read above is a real consumption of this round's own output, so it is bound to the
# current unique completed generation before the fence (cleanup) runs: the report's value
# must equal that credential's SHA and bytes, the generation must be complete and unique,
# and the consumption is registered so the pre-cleanup receipt shows the actual reader.
$k2AdapterFull = [IO.Path]::GetFullPath($nativeSnapshot)
$k2AdapterBytes = (Get-Item -LiteralPath $nativeSnapshot).Length
$k2AdapterCreds = @($script:k2Artifacts.ToArray() | Where-Object { $_.path -eq $k2AdapterFull -and $_.stage -eq 'completed' })
if ($k2AdapterCreds.Count -ne 1) { throw ('native adapter credential not unique: ' + $k2AdapterCreds.Count + ' completed generation(s) for ' + $nativeSnapshot) }
$k2AdapterCred = $k2AdapterCreds[0]
if ([string]$k2AdapterCred.completedSha256 -cne $k2NativeAdapterSha `
    -or [long]$k2AdapterCred.completedBytes -ne [long]$k2AdapterBytes `
    -or [string]::IsNullOrEmpty([string]$k2AdapterCred.genId) `
    -or [string]$k2AdapterCred.completedBy -cne [string]$k2AdapterCred.genId) {
    throw ('native adapter credential mismatch: sha/bytes/generation incomplete for ' + $nativeSnapshot)
}
Add-K2Consumer $nativeSnapshot 'final report nativeTrailAdapter (read before cleanup, completed)'
$receipt = Invoke-K2Fence 'PASS' '' $k2Ledger $k2OrigField $k2OrigHash $k2DerivedField $k2DerivedHash
if ($null -eq $receipt) { throw 'Final fence did not write its receipt' }
if (-not $receipt.receiptWritten) { Write-Host ('K2 RECEIPT-REFUSED ' + ((@($receipt.problems)) -join '; ')); throw 'Final fence receipt was refused' }
if (@($receipt.problems).Count -ne 0) { throw ('FINAL FENCE problems: ' + (@($receipt.problems) -join '; ')) }
if (@($receipt.drift).Count -ne 0) { throw ('FINAL FENCE drift: ' + (@($receipt.drift) -join '; ')) }
if (@($receipt.liveProcesses).Count -ne 0) { throw ('FINAL FENCE live processes: ' + (@($receipt.liveProcesses) -join ',')) }
if (-not $receipt.cleanup -or $receipt.cleanup.status -ne 'DONE') { throw ('FINAL FENCE cleanup missing or not DONE: ' + [string]$receipt.cleanup.status + ' ' + [string]$receipt.cleanup.reason) }
if (@(@($receipt.artifacts) | Where-Object { $_.stage -notin @('completed', 'leftover', 'partial', 'superseded') -or -not $_.genId -or $_.completedBy -cne $_.genId }).Count -ne 0) { throw 'FINAL FENCE generation credentials incomplete (intent/unknown/mismatched)' }
$k2Status = 'PASS'
foreach ($entry in $apiInputs) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) {
        throw "API drift: $($entry.source)"
    }
}
Set-K2Text (Join-Path $out 'result.json') ([ordered]@{ status='PASS'; checks=$baseline.checks; mutants=$results.Count;
    nativeTrailSource=$inputs[19].sha256; nativeTrailAdapter=$k2NativeAdapterSha;
    integrationChecks=(3 + $transportIntegration.Count);
    realApiCompile=$true; nativeUnityExecution=$false; productBuilt=$false;
    formalPluginDeployed=$false; mutationResults=$results } |
    ConvertTo-Json -Depth 6) 'result-json' 'case-transform'
Write-Host "PASS $($baseline.checks) checks, $($results.Count) mutants, real API compile. $out"
