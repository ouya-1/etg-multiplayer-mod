param([string]$OutputDirectory = '')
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
$ownershipTag = 'etgm-k2-dw'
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
                $k2FailMutants = if ($null -ne $results) { @($results) }
                    elseif ($script:k2PartialResults -and $script:k2PartialResults.Count -ne 0) { $script:k2PartialResults.ToArray() }
                    else { $null }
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
    'EtgMultiplayerMod.cs' = @(26, 0, 0)
    'EtgMultiplayerWorld.cs' = @(9, 0, 0)
    'EtgMultiplayerDemonWallDeathHost.cs' = @(4, 0, 0)
}
$clockExpectedTotal = 39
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
$clockHits = New-Object System.Collections.Generic.List[object]
$clockTotal = 0
$inputs = foreach ($path in @('src\EtgMultiplayerDemonWallDeathSampler.cs', 'tests\DemonWallDeathTests.cs', 'tests\test_demon_wall_death.ps1',
    'src\EtgMultiplayerDemonWallDeathCapture.cs', 'tests\DemonWallDeathCaptureApi.cs',
    'tests\DemonWallDeathCaptureTests.cs', 'src\EtgMultiplayerMod.cs',
    'src\EtgMultiplayerDemonWallDeathWire.cs', 'src\EtgMultiplayerDemonWallDeathReplay.cs',
    'tests\DemonWallDeathWireTests.cs', 'src\EtgMultiplayerProtocol.cs', 'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerDemonWallDeathResources.cs', 'src\EtgMultiplayerDemonWallDeathVisual.cs',
    'tests\DemonWallDeathVisualTests.cs', 'src\EtgMultiplayerDemonWallDeathTransport.cs',
    'tests\DemonWallDeathTransportTests.cs', 'src\EtgMultiplayerWorld.cs', 'src\EtgMultiplayerTransportPolicy.cs',
    'src\EtgMultiplayerDemonWallDeathHost.cs', 'tests\DemonWallDeathHostTests.cs',
    'src\EtgMultiplayerTransport.cs', 'src\EtgMultiplayerWorkScheduler.cs', 'decompiled\tk2dBaseSprite.cs')) {
    $source = Join-Path $project $path
    $snapshot = Join-Path $out (Split-Path -Leaf $source)
    Copy-K2Artifact $source $snapshot 'case-input-snapshot'
    $live = (Get-FileHash -LiteralPath $snapshot).Hash
    $leaf = Split-Path -Leaf $source
    # Frozen, never-transformed original for mutation anchors (see Get-K2FrozenText).
    $frozen = Join-Path $out ('frozen-' + $leaf)
    Copy-K2Artifact $source $frozen 'frozen-input-copy'
    $script:k2Frozen.Add([pscustomobject]@{ source = $source; sourceSha256 = $live
        frozen = $frozen; frozenSha256 = (Get-FileHash -LiteralPath $frozen).Hash })
    $expect = if ($clockExpect.ContainsKey($leaf)) { $clockExpect[$leaf] } else { $null }
    $sync = if ($expect) {
        Sync-ClockProviderFile -Path $snapshot -Label $path -ExpectMs $expect[0] -ExpectSec $expect[1] -ExpectResidual $expect[2]
    } else {
        Sync-ClockProviderFile -Path $snapshot -Label $path
    }
    $sync = $sync | Add-Member -NotePropertyName originalSha256 -NotePropertyValue $live -PassThru |
        Add-Member -NotePropertyName instrumented -NotePropertyValue $true -PassThru
    $clockHits.Add($sync)
    $script:k2Clock.Add($sync)
    $clockTotal += $sync.ms + $sync.sec
    [pscustomobject]@{ source=$source; snapshot=$snapshot; sha256=$live
        sha256Clock=(Get-FileHash -LiteralPath $snapshot).Hash; clock=$sync }
}
# Bind the failure-path ledger the moment the first inputs exist.
$k2Ledger = $inputs
if ($clockTotal -ne $clockExpectedTotal) { throw "Clock provider hit total changed: $clockTotal != $clockExpectedTotal" }
Set-K2Text (Join-Path $out 'clock-provider.json') ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider-conversion' 'Sync-ClockProviderFile'
Set-K2Text (Join-Path $out 'inputs.json') ($inputs | ConvertTo-Json -Depth 5) 'frozen-input-manifest' 'main-script: inputs manifest'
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
$native = Get-Content -LiteralPath $inputs[23].snapshot -Raw
function Native-Section([string]$Start, [string]$End) {
    $from = $native.IndexOf($Start, [StringComparison]::Ordinal)
    $to = $native.IndexOf($End, [StringComparison]::Ordinal)
    if ($from -lt 0 -or $to -le $from -or $native.LastIndexOf($Start, [StringComparison]::Ordinal) -ne $from) {
        throw "Native sprite section changed: $Start"
    }
    $native.Substring($from, $to - $from)
}
$tilt = Native-Section 'public bool ShouldDoTilt' 'public float HeightOffGround'
$positions = Native-Section 'protected void SetPositions(' 'protected void SetColors('
# C# 5 has no ref locals; replace only the five decompiler array aliases.
$refs = [regex]'ref Vector3 (?<alias>reference\d*) = ref (?<target>positions\[[^\]]+\]);\s*\k<alias> = (?<value>[^;]+);'
if ($refs.Matches($positions).Count -ne 5) { throw 'Native sprite ref-local adapter shape changed' }
$positions = $refs.Replace($positions, '${target} = ${value};')
$nativeSnapshot = Join-Path $out 'NativeSpriteTilt.cs'
Set-K2Text $nativeSnapshot ("using UnityEngine; public partial class tk2dBaseSprite {`n" + $tilt + $positions + "`n}") 'native-adapter-source' 'native-transform'
function Invoke-Case([string]$Name, [string]$Source, [string]$Capture = $inputs[3].snapshot,
    [string]$Wire = $inputs[7].snapshot, [string]$Replay = $inputs[8].snapshot,
    [string]$Resources = $inputs[12].snapshot, [string]$Visual = $inputs[13].snapshot,
    [string]$Transport = $inputs[15].snapshot, [string]$HostSource = $inputs[19].snapshot) {
    $exe = Join-Path $out ($Name + '.exe')
    $caseArgs = @('-nologo', '-utf8output', '-langversion:5', "-out:$exe", $Source, $Capture, $Wire, $Replay, $inputs[1].snapshot)
    $caseArgs += @($inputs[4..5].snapshot) + @($inputs[9..11].snapshot) + @($Resources, $Visual, $inputs[14].snapshot)
    $caseArgs += @($Transport, $inputs[16].snapshot, $HostSource) + @($inputs[20..22].snapshot) + @($nativeSnapshot)
    $compile = Invoke-K2Child $compiler $caseArgs ($Name + '-csc') 600000 $out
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
    $summary = [regex]::Matches($text, '(?m)^DemonWall death: (\d+) checks, (\d+) failures\.\s*$')
    if ($summary.Count -ne 1) { throw "Case did not complete: $Name`n$text" }
    [pscustomobject]@{ name=$Name; exit=$code; checks=[int]$summary[0].Groups[1].Value;
        failures=[int]$summary[0].Groups[2].Value; text=$text }
}
$baseline = Invoke-Case 'baseline' $inputs[0].snapshot
if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -le 0) { throw "Baseline failed: $($baseline.text)" }
$baseline.text | Write-Host
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$apiInputs = foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll')) {
    $path = Join-Path $managed $name
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
$harmonyPath = Join-Path (Split-Path -Parent $project) 'BepInEx\core\0Harmony.dll'
$apiInputs += [pscustomobject]@{ source=$harmonyPath; sha256=(Get-FileHash -LiteralPath $harmonyPath).Hash }
Set-K2Text (Join-Path $out 'api-inputs.json') ($apiInputs | ConvertTo-Json) 'api-input-manifest' 'main-script: api inputs manifest'
$apiArgs = @('-noconfig', '-nologo', '-utf8output', '-nostdlib+', '-langversion:5', '-target:library',
    "-out:$(Join-Path $out 'real-engine-api.dll')")
$apiArgs += @($apiInputs | ForEach-Object { '-r:' + $_.source })
$apiArgs += @($inputs[@(0,3,4,7,8,10,11,12,13,15,19,21,22)].snapshot)
# Register every real API reference with the toolchain identity ledger at the point the
# compile actually reads it, so the existing pre-deletion toolProblems gate refuses a
# missing or drifted reference instead of discovering it after cleanup.  The trailing
# per-input check stays in place.
foreach ($k2ApiRef in $apiInputs) { Add-K2ToolIdentity $k2ApiRef.source ('api-ref:' + (Split-Path -Leaf $k2ApiRef.source)) }
$apiCompile = Invoke-K2Child $compiler $apiArgs 'real-engine-api-csc' 600000 $out
Set-K2Text (Join-Path $out 'real-engine-api.log') ($apiCompile.stdout + "`n[stderr]`n" + $apiCompile.stderr) 'api-compile-log' ('Invoke-K2Child api childId ' + [string]$apiCompile.childId)
if ($apiCompile.finalState -ne 'EXITED' -or $apiCompile.exitCode -ne 0) { throw 'DemonWall real API compile failed' }
$mod = Get-Content -LiteralPath $inputs[6].snapshot -Raw
$integrationChecks = 0
foreach ($pattern in @(
    'try \{ InstallDemonWallDeathCapture\(h\); \}',
    'TickBashelliskDeathCaptures\(\);\s*TickDemonWallDeathCaptures\(\);\s*TickDemonWallDeathStreams\(\);\s*TickDemonWallDeathSender\(\);\s*TickBashelliskDeathStreams\(\);',
    'ClearBashelliskDeathCaptures\(\);\s*ClearDemonWallDeathCaptures\(\);\s*ClearDemonWallDeathStreams\(\);\s*ClearStatueEyeGlow\(\);',
    'bool wallDeath = hadState && TryRetainDemonWallDeath\(id, st\);\s*if \(wallDeath\) DropBossChildren\(id, true\);\s*bool streamedDeath = wallDeath \|\|',
    'if \(!streamedDeath && \(flags & DeathFlagsBoss\) != 0\) ReplayBossDeathShow\(st\);',
    'else if \(type == DemonWallDeathWire.Message\) \{ if \(IsClient\) HandleDemonWallDeath\(data\); \}',
    'case DemonWallDeathWire.Message:\s*return DemonWallDeathWire.Validate\(data, ProtocolRevision\);'
)) {
    if ([regex]::Matches($mod, $pattern).Count -ne 1) { throw "DemonWall callsite absent: $pattern" }
    $integrationChecks++
}
$world = Get-Content -LiteralPath $inputs[17].snapshot -Raw
$policy = Get-Content -LiteralPath $inputs[18].snapshot -Raw
# The policy row is pinned by its full five-argument form — opcode, channel,
# delivery, source and the wire message name — so a reverted four-argument
# signature, a retargeted name, a missing row or a duplicated row all throw;
# the opcode is additionally pinned to exactly one row.  This is the check the
# real product row at src/EtgMultiplayerTransportPolicy.cs:336 must satisfy.
if ([regex]::Matches($world, 'type == DemonWallDeathWire.Message').Count -ne 1 `
    -or [regex]::Matches($policy, 'Row\(0xBE, ChannelId\.State, DeliveryKind\.UnreliableNoDelay, TransportPolicySource\.Audited, "MsgDemonWallDeath"\)').Count -ne 1 `
    -or [regex]::Matches($policy, 'Row\(0xBE,').Count -ne 1) {
    throw 'DemonWall world/policy registration absent'
}
$integrationChecks += 2
# An anchor whose fault site is deliberately repeated (the same guard or release
# in several entry points) declares its exact occurrence count as an optional
# sixth element; the count is still asserted, so product-text drift throws
# instead of silently mutating fewer sites than the anchor was written for.
$mutants = @(
    @('shadow-enabled','!actor.HasShadow','false','shadow enrollment 0'),
    @('shadow-prefab-name','actor.ShadowPrefab.name != "DemonWallShadow"','false','shadow enrollment 2'),
    @('shadow-collection-name','sprite.Collection.name != ShadowCollectionName','false','shadow enrollment 3'),
    @('shadow-prefab-id','sprite.spriteId != 0','false','shadow enrollment 4'),
    @('shadow-definition-name','sprite.Collection.spriteDefinitions[0].name != "demonwall_shadow_001"','false','shadow enrollment 5'),
    @('shadow-live-parent','actor.ShadowObject.transform.parent != root.transform','false','shadow enrollment 7'),
    @('shadow-live-id','sprite.spriteId != prefab.spriteId','false','shadow enrollment 9'),
    @('shadow-subtree','node.transform.childCount != 0','false','shadow enrollment 11'),
    @('shadow-outline','sprites[0].IsOutlineSprite','false','shadow enrollment 13'),
    @('guid','actor.EnemyGuid != Guid','false','resource 0'),
    @('collection-name','collection.name != CollectionName','false','resource 5'),
    @('body-source','sources[0].gameObject != root','false','resource 6'),
    @('death-eyes','sources[1].gameObject != death.deathEyes','false','resource 7'),
    @('death-oil','sources[2].gameObject != death.deathOil','false','resource 8'),
    @('child-duplicate','result != null || sprites.Length != 1','sprites.Length != 1','resource 10'),
    @('child-subtree','child.childCount != 0','false','resource 12'),
    @('sprite-kind','source.GetType() != typeof(tk2dSprite)','false','resource 13'),
    @('resource-collection','source.Collection != CollectionFor(i)','false','resource 14',2),
    @('outline-resource','|| source.IsOutlineSprite','|| false','resource 17'),
    @('extra-renderer','if (!found) throw new InvalidOperationException(','if (false) throw new InvalidOperationException(','resource 18'),
    @('outline-renderer-owner','sprite.IsOutlineSprite && sprite.renderer == renderer','sprite.IsOutlineSprite','outline extra renderer rejected'),
    @('renderer-diagnostic-id','renderer.GetInstanceID()','root.GetInstanceID()','renderer diagnostic identity'),
    @('renderer-diagnostic-path','node = node.parent;','node = null;','renderer diagnostic hierarchy'),
    @('renderer-diagnostic-depth','depth++ < 16','depth++ < 1','renderer diagnostic hierarchy'),
    @('renderer-diagnostic-components','i < 12','i < 0','renderer diagnostic hierarchy'),
    @('renderer-diagnostic-material','Material material = renderer.sharedMaterial;','Material material = null;','renderer diagnostic visibility and material'),
    @('renderer-diagnostic-sprite','text.Append(" sprite=").Append(sprite.spriteId);','text.Append(" sprite=").Append(-1);','renderer diagnostic sprite identity'),
    @('renderer-diagnostic-name-bound','name.Length > 96','false','renderer diagnostic bounded single line'),
    @('renderer-diagnostic-lines',"name.Replace('\r', '?').Replace('\n', '?').Replace('\t', '?')",'name','renderer diagnostic bounded single line'),
    @('visible-enabled','renderer.enabled && source.gameObject.activeInHierarchy','source.gameObject.activeInHierarchy','hidden not missing'),
    @('visible-active','renderer.enabled && source.gameObject.activeInHierarchy','renderer.enabled','parent inactive'),
    @('sprite-id','SpriteId = source.spriteId','SpriteId = 0','sprite identity 0'),
    @('rotation','Rotation = transform.rotation','Rotation = new Quaternion()','world pose 0'),
    @('transform-scale','TransformScale = transform.lossyScale','TransformScale = source.scale','independent scales 0'),
    @('sprite-scale','SpriteScale = source.scale','SpriteScale = transform.lossyScale','independent scales 0'),
    @('height','Height = source.HeightOffGround','Height = 0','sprite style 0'),
    @('flip','FlipX = source.FlipX','FlipX = false','sprite style 0'),
    @('sorting','SortingOrder = renderer.sortingOrder','SortingOrder = 0','sorting 1'),
    @('ended','scratch.Ended = ended;','scratch.Ended = false;','root ends all parts'),
    @('clock-monotonic','now < lastSample','false','invalid clock 1'),
    @('clock-negative','now < 0f','false','initial negative clock'),
    @('finite-nan','!float.IsNaN(value) &&','true &&','invalid state 7'),
    @('finite-infinity','!float.IsInfinity(value)','true','invalid state 8'),
    @('pose-validation','if (!Valid(state))','if (false)','invalid state 12'),
    @('null-definition','source.Collection.spriteDefinitions[source.spriteId] == null','false','invalid state 6'),
    @('sample-clock','lastSample = now;','lastSample = -1f;','invalid clock 1'),
    @('buffers','scratch = previous;','scratch = new Frame();','two frame buffers')
)
$script:k2PartialResults = New-Object System.Collections.Generic.List[object]
$results = foreach ($mutation in $mutants) {
    $name = [string]$mutation[0]; $before = [string]$mutation[1]; $after = [string]$mutation[2]; $expected = [string]$mutation[3]
    $source = Get-K2FrozenText 0
    $mutExpected = if ($mutation.Count -gt 0 -and $mutation[$mutation.Count - 1] -is [int]) { [int]$mutation[$mutation.Count - 1] } else { 1 }
    $mutHit = ([regex]::Matches($source, [regex]::Escape($before))).Count
    if ($mutHit -ne $mutExpected) { throw "Mutation pattern hit count $mutHit != $mutExpected for $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    $source = $source.Replace($before, $after)
    if ($name -eq 'child-duplicate') {
        $source = $source.Replace('if (!found) throw new InvalidOperationException(', 'if (false) throw new InvalidOperationException(')
    }
    Set-K2Text $path $source 'case-source' ('case ' + $script:k2CaseName)
    $clockHits.Add((Sync-ClockProviderFile -Path $path -Label (Split-Path -Leaf $path)))

    $result = Invoke-Case $name $path
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $script:k2PartialResults.Add($result)
    $result
}
$captureMutants = @(
    @('capture-client','!IsClient && hosting','hosting','capture admission 0'),
    @('capture-host','&& hosting && sessionStarted','&& sessionStarted','capture admission 1'),
    @('capture-session','&& sessionStarted && sessionEpoch','&& sessionEpoch','capture admission 2'),
    @('capture-ready','&& CanCreateEnemyDummies()','&& true','capture admission 3'),
    @('capture-epoch','sessionEpoch != 0','true','capture admission 4'),
    @('capture-session-id','wireSessionId != Guid.Empty','true','capture admission 5'),
    @('capture-loading','&& !gm.IsLoadingLevel','&& true','capture admission 6'),
    @('capture-guid','actor.EnemyGuid != DemonWallDeathSampler.Guid','false','capture admission 9'),
    @('capture-companion','actor.CompanionOwner != null','false','capture admission 10'),
    @('capture-floor','pair.Value.floor != hostFloorCounter','false','capture admission 11'),
    @('capture-tombstone','IsEnemyTombstoned(pair.Key)','false','capture admission 12'),
    @('capture-owner-reference','!object.ReferenceEquals(pair.Value.actor, actor)','false','capture admission 13'),
    @('capture-id-low','pair.Key < 0','false','capture id bound -1'),
    @('capture-id-high','pair.Key > ushort.MaxValue','false','capture id bound 65536'),
    @('capture-cap','demonWallDeathCaptures.Count >= 32','false','capture bounded closed owners and errors'),
    @('capture-error-cap','++demonWallCaptureErrors <= 8','++demonWallCaptureErrors <= 9','capture bounded closed owners and errors'),
    @('capture-world-scope','object.ReferenceEquals(demonWallCaptureWorld, GameManager.Instance.Dungeon)','true','capture scope closes 7'),
    @('capture-floor-scope','demonWallCaptureFloor == hostFloorCounter','true','capture scope closes 6'),
    @('capture-epoch-scope','demonWallCaptureEpoch == sessionEpoch','true','capture scope closes 4'),
    @('capture-session-scope','demonWallCaptureSession == wireSessionId','true','capture scope closes 5'),
    @('capture-cadence','sampleAt = now + 0.05f;','sampleAt = now;','capture cadence'),
    @('capture-before-frame','yield return endOfFrame;','if (sampleAt != 0f) yield return endOfFrame;','capture waits for native frame'),
    @('capture-clock-nan','float.IsNaN(now)','false','capture invalid clock'),
    @('capture-clock-infinity','float.IsInfinity(now)','false','capture invalid clock'),
    @('capture-clock-monotonic','now < demonWallCaptureClock || now < sampleAt','false','capture invalid clock'),
    @('capture-wrap','if (capture.sequence == 0) capture.sequence = 1;',';','capture nonzero wrap'),
    @('capture-replacement','&& !object.ReferenceEquals(state.actor, capture.actorIdentity)','&& false','capture live replacement closes'),
    @('capture-same-root','!object.ReferenceEquals(state.actor, capture.actorIdentity)',
        '!object.ReferenceEquals(state.actor.gameObject, capture.root)','capture same root actor replacement closes'),
    @('capture-actor-release','capture.actorIdentity = null;',';','capture root terminal releases'),
    @('capture-root-release','capture.root = null;',';','capture root terminal releases'),
    @('capture-sampler-release','capture.sampler = null;',';','capture root terminal releases'),
    @('capture-end-once','if (capture.closed) return;',';','capture exception terminal once'),
    @('capture-exception-return','return __exception;','return null;','capture native exception preserved'),
    @('capture-stop','if (routine != null) StopCoroutine(routine);',';','capture generation cannot resume'),
    @('capture-after-yield','if (!object.ReferenceEquals(generation, demonWallCaptureGeneration)) yield break;',';',
        'capture generation cannot resume'),
    @('capture-old-finally','if (object.ReferenceEquals(generation, demonWallCaptureGeneration))',
        'if (true)','capture generation cannot resume'),
    @('capture-idle-world','!object.ReferenceEquals(demonWallCaptureWorld, null)','demonWallCaptureWorld != null',
        'capture destroyed idle world releases'),
    @('capture-native-removal','EnemyState state;',
        'EnemyState state; if (!enemyStates.ContainsKey(capture.id)) { EndDemonWallDeathCapture(capture); continue; }',
        'capture retains native corpse'),
    @('capture-deadline','capture.sampler.Sample(now);',
        'if (now > 120f) { EndDemonWallDeathCapture(capture); continue; } capture.sampler.Sample(now);',
        'capture no artificial corpse deadline')
)
$results += foreach ($mutation in $captureMutants) {
    $name = [string]$mutation[0]; $before = [string]$mutation[1]; $after = [string]$mutation[2]; $expected = [string]$mutation[3]
    $source = Get-K2FrozenText 3
    $mutExpected = if ($mutation.Count -gt 0 -and $mutation[$mutation.Count - 1] -is [int]) { [int]$mutation[$mutation.Count - 1] } else { 1 }
    $mutHit = ([regex]::Matches($source, [regex]::Escape($before))).Count
    if ($mutHit -ne $mutExpected) { throw "Mutation pattern hit count $mutHit != $mutExpected for $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    Set-K2Text $path ($source.Replace($before, $after)) 'mutant-source' ('pristine-text:sha256:' + (Get-K2TextSha $source) + ' producer: mutant-generation in case ' + $script:k2CaseName)
    $clockHits.Add((Sync-ClockProviderFile -Path $path -Label (Split-Path -Leaf $path)))

    $result = Invoke-Case $name $inputs[0].snapshot $path
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $script:k2PartialResults.Add($result)
    $result
}
$wireMutants = @(
    @(7,'wire-magic','Get(data, 0) != WireProtocol.Magic','false','wire invalid field 0'),
    @(7,'wire-message','data[4] != Message','false','wire invalid field 1'),
    @(7,'wire-revision','data[5] != revision','false','wire invalid field 2'),
    @(7,'wire-header-flags','data[6] > 1','false','wire invalid field 3'),
    @(7,'wire-header-reserved','data[7] != 0','false','wire invalid field 4'),
    @(7,'wire-part-count','data[10] != PartCount','false','wire invalid field 5'),
    @(7,'wire-header-reserved-two','data[11] != 0','false','wire invalid field 6'),
    @(7,'wire-zero-sequence','Get(data, 12) == 0','false','wire invalid field 7'),
    @(7,'wire-record-flags','data[at] > 31','false','wire invalid field 8'),
    @(7,'wire-record-layer','data[at + 1] > 31','false','wire invalid field 9'),
    @(7,'wire-record-reserved','data[at + 2] != 0','false','wire invalid field 10'),
    @(7,'wire-record-reserved-two','data[at + 3] != 0','false','wire invalid field 11'),
    @(7,'wire-negative-sprite','unchecked((int)Get(data, at + 4)) < 0','false','wire invalid field 12'),
    @(7,'wire-material-zero','Get(data, at + 8) == 0','false','wire invalid field 13'),
    @(7,'wire-absent-canonical','if (data[at + n] != 0) return false;',';','wire invalid field 15'),
    @(7,'wire-finite-nan','!float.IsNaN(value)','true','wire all nonfinite fields'),
    @(7,'wire-finite-infinity','!float.IsInfinity(value)','true','wire all nonfinite fields'),
    @(7,'wire-terminal-count','&& data[10] == 0','&& true','wire terminal count'),
    @(7,'wire-terminal-length','data.Length == HeaderSize &&','true &&','wire terminal payload'),
    @(7,'wire-encode-sequence','frame.Sequence == 0','false','wire encode sequence'),
    @(7,'wire-encode-part-valid','if (!ValidPart(part)) return false;',';','wire encode invalid 0',2),
    @(7,'wire-capture-material','MaterialKey = materialKey(i, source)','MaterialKey = 1','wire capture material mapping'),
    @(7,'wire-capture-collection','source.Collection.name != (i == (int)DemonWallDeathSampler.Part.Shadow
                        ? DemonWallDeathSampler.ShadowCollectionName : DemonWallDeathSampler.CollectionName)','false','wire capture collection'),
    @(7,'wire-capture-null-material','source.Material == null','false','wire capture material'),
    @(7,'wire-capture-clock','!Finite(sample.SampledAt)','false','wire capture clock'),
    @(7,'wire-capture-sequence','sequence == 0','false','wire capture zero sequence'),
    @(7,'wire-capture-pose','Position = source.Position','Position = source.TransformScale','wire capture full pose'),
    @(7,'wire-capture-sprite-scale','SpriteScale = source.SpriteScale','SpriteScale = source.TransformScale','wire capture full pose'),
    @(7,'wire-capture-terminal','sample.Ended && (source.Present || source.Visible)','false','wire capture terminal shape'),
    @(7,'wire-capture-absent','if (source.Visible) return false;',';','wire capture absent visible'),
    @(7,'wire-sprite-identity','SpriteId = unchecked((int)Get(data, at + 4))','SpriteId = 0','wire metadata 0'),
    @(7,'wire-material-identity','MaterialKey = Get(data, at + 8)','MaterialKey = 1','wire metadata 1'),
    @(7,'wire-sorting','SortingOrder = unchecked((int)Get(data, at + 16))','SortingOrder = 0','wire metadata 0'),
    @(7,'wire-height-bits','Height = Float(data, at + 88)','Height = 0','wire exact floats 0'),
    @(7,'wire-visible','Visible = (data[at] & 2) != 0','Visible = true','wire metadata 1'),
    @(8,'replay-duplicate','unchecked((int)(sequence - entry.Sequence)) <= 0','unchecked((int)(sequence - entry.Sequence)) < 0','replay duplicate no renewal'),
    @(8,'replay-sequence','unchecked((int)(sequence - entry.Sequence)) <= 0','false','replay older and half range'),
    @(8,'replay-closed','entry.Closed ||','false ||','replay end never resurrects'),
    @(8,'replay-end-release','entry.Frame = frame.Ended ? null : frame;','entry.Frame = frame;','replay end never resurrects'),
    @(8,'replay-terminal-close','entry.Closed = frame.Ended;','entry.Closed = false;','replay end never resurrects'),
    @(8,'replay-cap','entries.Count >= MaxOwners','entries.Count > MaxOwners','replay bounded owners',2),
    @(8,'replay-expiry','now - entry.Received >= StaleSeconds','false','replay expiry preserves sequence'),
    @(8,'replay-ingress-expiry','Expire(now);',';','replay ingress expires before duplicate'),
    @(8,'replay-retire','entry.Closed = true;',';','replay early retirement'),
    @(8,'replay-retire-release','entry.Frame = null;', ';','replay retirement releases',2),
    @(8,'replay-clock','now < clock','false','replay invalid initial clock'),
    @(8,'replay-clock-nan','!DemonWallDeathWire.Finite(now)','float.IsInfinity(now)','replay invalid initial clock'),
    @(8,'replay-clock-infinity','!DemonWallDeathWire.Finite(now)','float.IsNaN(now)','replay invalid initial clock'),
    @(8,'replay-clear-clock','clock = 0;',';','replay wrap and clear'),
    @(8,'replay-admission','!DemonWallDeathWire.Validate(data, revision)','false','replay malformed no admission or clock')
)
$results += foreach ($mutation in $wireMutants) {
    $index = [int]$mutation[0]; $name = [string]$mutation[1]; $before = [string]$mutation[2]; $after = [string]$mutation[3]; $expected = [string]$mutation[4]
    $source = Get-K2FrozenText $index
    $mutExpected = if ($mutation.Count -gt 0 -and $mutation[$mutation.Count - 1] -is [int]) { [int]$mutation[$mutation.Count - 1] } else { 1 }
    $mutHit = ([regex]::Matches($source, [regex]::Escape($before))).Count
    if ($mutHit -ne $mutExpected) { throw "Mutation pattern hit count $mutHit != $mutExpected for $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    Set-K2Text $path ($source.Replace($before, $after)) 'mutant-source' ('pristine-text:sha256:' + (Get-K2TextSha $source) + ' producer: mutant-generation in case ' + $script:k2CaseName)
    $clockHits.Add((Sync-ClockProviderFile -Path $path -Label (Split-Path -Leaf $path)))

    $wire = if ($index -eq 7) { $path } else { $inputs[7].snapshot }
    $replay = if ($index -eq 8) { $path } else { $inputs[8].snapshot }
    $result = Invoke-Case $name $inputs[0].snapshot $inputs[3].snapshot $wire $replay
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $script:k2PartialResults.Add($result)
    $result
}
$poseBeforeTilt = [regex]::Match((Get-Content -LiteralPath $inputs[13].snapshot -Raw),
    'sprite\.transform\.rotation = part\.Rotation;\s*sprite\.transform\.localScale = part\.TransformScale;\s*sprite\.IsPerpendicular = part\.Perpendicular;').Value
if (-not $poseBeforeTilt) { throw 'Native tilt pose-before-build sequence absent' }
$visualMutants = @(
    @(12,'shadow-authored-material','state.Material == shadowAuthored ||','false ||','shadow authored material key'),
    @(12,'shadow-instanced-material','|| state.Material == shadowInstance','|| false','shadow instanced material key'),
    @(13,'shadow-part-resolution','resources.TryResolve(i, frame.Parts[i].SpriteId','resources.TryResolve(0, frame.Parts[i].SpriteId',
        'shadow host to client exact native resource and pose'),
    @(12,'shadow-material-key','state.Material == shadowAuthored || state.Material == shadowInstance','true','shadow foreign material rejected'),
    @(12,'shadow-source-key','state.Collection == shadowSource','true','shadow foreign collection rejected'),
    @(12,'shadow-client-key','key != 3 || !SafeShadow(spriteId)','!SafeShadow(spriteId)','shadow cross part key rejected'),
    @(12,'shadow-physics','definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics3D','true','shadow physics drift rejected',2),
    @(12,'shadow-material-drift','shadowCollection.materialInsts[0] != shadowInstance','false','shadow material drift rejected'),
    @(12,'resource-authored-duplicate','authored[i] == authored[1 - i]','false','visual resource 4'),
    @(12,'resource-instance-duplicate','instances[i] == instances[1 - i]','false','visual resource 5'),
    @(12,'resource-physics','definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics3D','true','visual resource 9',2),
    @(12,'resource-definition-material','definition.material == authored[definition.materialId]','true','visual resource 12'),
    @(12,'resource-definition-instance','definition.materialInst == instances[definition.materialId]','true','visual resource 13'),
    @(12,'resource-foreign-collection','state.Collection != sourceCollection','false','visual foreign collection rejected'),
    @(12,'resource-part-bounds','part < 0 || part >= DemonWallDeathSampler.PartCount','false','visual part bounds',2),
    @(12,'resource-absent','!state.Present','false','visual absent material rejected'),
    @(12,'resource-authored-key','state.Material == authored[i] ||','false ||','visual authored material key'),
    @(12,'resource-instance-key','|| state.Material == instances[i]','|| false','visual instance material key'),
    @(12,'resource-key-slot','return (uint)i + 1;','return 1;','visual authored material key'),
    @(12,'resource-instance-drift','collection.materialInsts[i] != instances[i]','false','visual resource drift 1'),
    @(12,'resource-authored-drift','collection.materials[i] != authored[i]','false','visual resource drift 2'),
    @(12,'resource-collection-drift','sourceCollection.inst != collection','false','visual resource drift 4'),
    @(13,'view-duplicate','unchecked((int)(frame.Sequence - sequence)) <= 0','unchecked((int)(frame.Sequence - sequence)) < 0','visual duplicate rejected'),
    @(13,'view-owner','frame.Enemy != enemy','false','visual wrong enemy rejected'),
    @(13,'view-validation','!DemonWallDeathWire.ValidFrame(frame)','false','visual malformed frame unchanged'),
    @(13,'view-shared-material','sprite.renderer.sharedMaterial = materials[i];','sprite.renderer.sharedMaterial = admittedMaterials[i];','visual owned material 0'),
    @(13,'view-material-reuse','materials[i] == null || materialKeys[i] != part.MaterialKey','true','visual wrap reuses material'),
    @(13,'view-material-change','materialKeys[i] != part.MaterialKey','false','visual material change and reappearance'),
    @(13,'view-override','SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX','SpriteMaterialOverrideMode.NONE','visual owned material 0'),
    @(13,'view-sprite','part.SpriteId);','0);','visual frame identity 0'),
    @(13,'view-rotation','sprite.transform.rotation = part.Rotation;',';','visual full world pose 0'),
    @(13,'view-transform-scale','sprite.transform.localScale = part.TransformScale;','sprite.transform.localScale = part.SpriteScale;','visual independent scales 0'),
    @(13,'view-sprite-scale','sprite.scale = part.SpriteScale;','sprite.scale = part.TransformScale;','visual independent scales 0'),
    @(13,'view-height','sprite.HeightOffGround = part.Height;','sprite.HeightOffGround = 0;','visual full style 0'),
    @(13,'view-color','sprite.color = part.Color;',';','visual full style 0'),
    @(13,'view-flip','sprite.FlipX = part.FlipX;','sprite.FlipX = false;','visual full style 0'),
    @(13,'view-perpendicular','sprite.IsPerpendicular = part.Perpendicular;','sprite.IsPerpendicular = false;','visual full style 0'),
    @(13,'view-tilt-old-order',$poseBeforeTilt,
        'sprite.IsPerpendicular = part.Perpendicular; sprite.transform.rotation = part.Rotation; sprite.transform.localScale = part.TransformScale;','visual native tilt step 0 part 0'),
    @(13,'view-tilt-rotation-late',$poseBeforeTilt,
        'sprite.transform.localScale = part.TransformScale; sprite.IsPerpendicular = part.Perpendicular; sprite.transform.rotation = part.Rotation;','visual native tilt step 1 part 0'),
    @(13,'view-tilt-scale-late',$poseBeforeTilt,
        'sprite.transform.rotation = part.Rotation; sprite.IsPerpendicular = part.Perpendicular; sprite.transform.localScale = part.TransformScale;','visual native tilt step 2 part 0'),
    @(13,'view-tilt-skip-same','sprite.IsPerpendicular = part.Perpendicular;','if (sprite.IsPerpendicular != part.Perpendicular) sprite.IsPerpendicular = part.Perpendicular;','visual native tilt step 1 part 0'),
    @(13,'view-depth-autonomy','sprite.ignoresTiltworldDepth = true;','sprite.ignoresTiltworldDepth = false;','visual sorting depth 0'),
    @(13,'view-sorting-layer','sprite.renderer.sortingLayerID = part.SortingLayer;',';','visual sorting depth 0'),
    @(13,'view-sorting-order','sprite.renderer.sortingOrder = part.SortingOrder;',';','visual sorting depth 0'),
    @(13,'view-layer','sprite.gameObject.layer = part.Layer;',';','visual sorting depth 0'),
    @(13,'view-hidden','sprites[i].renderer.enabled = frame.Parts[i].Visible;','sprites[i].renderer.enabled = true;','visual hidden and absent'),
    @(13,'view-absent','if (!part.Present) { DestroyPart(i); continue; }','if (!part.Present) { continue; }','visual hidden and absent'),
    @(13,'view-precision','sprite.transform.position = part.Position;',
        'sprite.transform.position = new Vector3(part.Position.x, part.Position.y, part.Position.z + part.Height - part.Height);','visual full world pose 0',2),
    @(13,'view-owned-material-release','if (materials[i] != null) UnityEngine.Object.Destroy(materials[i]);',';','visual explicit disposal',2)
)
$results += foreach ($mutation in $visualMutants) {
    $index = [int]$mutation[0]; $name = [string]$mutation[1]; $before = [string]$mutation[2]; $after = [string]$mutation[3]; $expected = [string]$mutation[4]
    $source = Get-K2FrozenText $index
    $mutExpected = if ($mutation.Count -gt 0 -and $mutation[$mutation.Count - 1] -is [int]) { [int]$mutation[$mutation.Count - 1] } else { 1 }
    $mutHit = ([regex]::Matches($source, [regex]::Escape($before))).Count
    if ($mutHit -ne $mutExpected) { throw "Mutation pattern hit count $mutHit != $mutExpected for $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    Set-K2Text $path ($source.Replace($before, $after)) 'mutant-source' ('pristine-text:sha256:' + (Get-K2TextSha $source) + ' producer: mutant-generation in case ' + $script:k2CaseName)
    $clockHits.Add((Sync-ClockProviderFile -Path $path -Label (Split-Path -Leaf $path)))

    $resources = if ($index -eq 12) { $path } else { $inputs[12].snapshot }
    $visual = if ($index -eq 13) { $path } else { $inputs[13].snapshot }
    $result = Invoke-Case $name $inputs[0].snapshot $inputs[3].snapshot $inputs[7].snapshot $inputs[8].snapshot $resources $visual
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $script:k2PartialResults.Add($result)
    $result
}
$transportMutants = @(
    @('client-role','!IsClient || !sessionStarted','!sessionStarted','transport ingress admission 0'),
    @('client-session','!sessionStarted || sessionEpoch','false || sessionEpoch','transport ingress admission 1'),
    @('client-epoch','sessionEpoch == 0','false','transport ingress admission 2'),
    @('client-session-id','wireSessionId == Guid.Empty','false','transport ingress admission 3'),
    @('client-loading','gm.IsLoadingLevel','false','transport ingress admission 5'),
    @('client-readiness','!CanCreateEnemyDummies() || !DemonWallDeathWire.Validate','!DemonWallDeathWire.Validate','transport ingress admission 7'),
    @('client-world','!object.ReferenceEquals(demonWallDeathWorld, gm.Dungeon)','object.ReferenceEquals(demonWallDeathWorld, null)','transport scope cleanup 0'),
    @('client-floor','demonWallDeathFloor != myFloor','false','transport scope cleanup 1'),
    @('client-epoch-change','demonWallDeathEpoch != sessionEpoch','false','transport scope cleanup 2'),
    @('client-session-change','demonWallDeathSession != wireSessionId','false','transport scope cleanup 3'),
    @('client-clock-finite','!DemonWallDeathWire.Finite(now) ||','false ||','transport invalid clock 0'),
    @('client-clock-order','now < demonWallDeathClock','false','transport invalid clock 4'),
    @('client-capacity','demonWallDeathStreams.Count >= DemonWallDeathReplay.MaxOwners','false','transport capacity still consumes terminal'),
    @('client-tombstone','!stream.Terminal && IsEnemyTombstoned(id)','false','transport unproven tombstone rejected'),
    @('client-descriptor','state.actor.EnemyGuid != DemonWallDeathSampler.Guid','false','transport wrong descriptor rejected',2),
    @('client-descriptor-floor','state.floor != myFloor','false','transport wrong descriptor floor rejected',3),
    @('client-terminal-guid','state.actor.EnemyGuid != DemonWallDeathSampler.Guid) return false;','false) return false;','transport other boss untouched'),
    @('client-terminal-role','if (!IsClient || state == null','if (state == null','transport host terminal untouched'),
    @('client-terminal-provenance','stream.Terminal = true;',';','transport packet before terminal'),
    @('client-terminal-position','Mathf.FloorToInt(state.net.x)','0','transport authoritative room position'),
    @('client-terminal-finite','!DemonWallDeathWire.Finite(state.net.x)','false','transport terminal admission 6'),
    @('client-terminal-bounds','data.CheckInBoundsAndValid(cell)','true','transport terminal admission 2'),
    @('client-terminal-room','!object.ReferenceEquals(gm.PrimaryPlayer.CurrentRoom, stream.Room)','false','transport terminal admission 5',2),
    @('client-collision-others','body.CollideWithOthers = false;',';','transport synchronous collision and render disposal'),
    @('client-collision-map','body.CollideWithTileMap = false;',';','transport synchronous collision and render disposal'),
    @('client-collision-enabled','body.enabled = false;',';','transport synchronous collision and render disposal'),
    @('client-collision-velocity','body.Velocity = Vector2.zero;',';','transport synchronous collision and render disposal'),
    @('client-render-off','renderer.enabled = false;',';','transport synchronous collision and render disposal'),
    @('client-replica-disposal','UnityEngine.Object.Destroy(actor.gameObject);',';','transport synchronous collision and render disposal'),
    @('client-preterminal-view','stream.Closed || !stream.Terminal','stream.Closed','transport frame cannot kill alive replica'),
    @('client-actor-identity','!object.ReferenceEquals(state.actor, stream.Actor)','false','transport actor replacement retires',2),
    @('client-readiness-hide','!CanCreateEnemyDummies() || !demonWallDeathReplay.TryGet','!demonWallDeathReplay.TryGet','transport readiness hides without retirement'),
    @('client-drawn-once','if (stream.View != null && stream.Drawn == frame.Sequence) continue;',';','transport duplicate does not reallocate'),
    @('client-view-disposal','if (stream.View != null) stream.View.Dispose();',';','transport duplicate cannot renew lease'),
    @('client-actor-release','stream.Actor = null;',';','transport explicit end releases'),
    @('client-resource-release','stream.Resources = null;',';','transport explicit end releases'),
    @('client-room-release','stream.Room = null;',';','transport explicit end releases'),
    @('client-errors-bound','++demonWallDeathErrors <= 8','++demonWallDeathErrors <= 9','transport errors bounded')
)
$results += foreach ($mutation in $transportMutants) {
    $name = [string]$mutation[0]; $before = [string]$mutation[1]; $after = [string]$mutation[2]; $expected = [string]$mutation[3]
    $source = Get-K2FrozenText 15
    $mutExpected = if ($mutation.Count -gt 0 -and $mutation[$mutation.Count - 1] -is [int]) { [int]$mutation[$mutation.Count - 1] } else { 1 }
    $mutHit = ([regex]::Matches($source, [regex]::Escape($before))).Count
    if ($mutHit -ne $mutExpected) { throw "Mutation pattern hit count $mutHit != $mutExpected for $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    Set-K2Text $path ($source.Replace($before, $after)) 'mutant-source' ('pristine-text:sha256:' + (Get-K2TextSha $source) + ' producer: mutant-generation in case ' + $script:k2CaseName)
    $clockHits.Add((Sync-ClockProviderFile -Path $path -Label (Split-Path -Leaf $path)))

    $result = Invoke-Case $name $inputs[0].snapshot $inputs[3].snapshot $inputs[7].snapshot $inputs[8].snapshot `
        $inputs[12].snapshot $inputs[13].snapshot $path
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $script:k2PartialResults.Add($result)
    $result
}
$hostMutants = @(
    @(19,'host-scope','if (!EnsureDemonWallCaptureScope()) return;','if (false) return;','host scope cannot rewrap stale packet'),
    @(19,'host-clock-finite','!DemonWallDeathWire.Finite(now)','false','host invalid clock'),
    @(19,'host-clock-order','now < demonWallSendClock','false','host invalid clock'),
    @(19,'host-pump-once','if (demonWallSentFrame && demonWallSendFrame == workGovernor.FrameId) return;',';',
        'host receipt and once per frame'),
    @(19,'host-peer-slot','pair.Value.assignedSlot > 0',
        '(pair.Value.assignedSlot == 0 ? (pair.Value.assignedSlot = 1) : pair.Value.assignedSlot) > 0','host peer admission 0'),
    @(19,'host-peer-timeout','pair.Value.lastRx < PeerTimeout','true','host peer admission 2'),
    @(19,'host-peer-reset','capture.sentSequence[peer] = 0;',';','host replaced peer gets current sample'),
    @(19,'host-sent-sequence','capture.sentSequence[peer] == capture.','false && capture.sentSequence[peer] == capture.','host same sample sent once',2),
    @(19,'host-deadline','now - capture.encodedAt >= DemonWallSendSeconds','false','host deadline uses sample not encode clock'),
    @(19,'host-freshness-origin','now - capture.updatedAt >= DemonWallSendSeconds',
        'now - demonWallSendClock >= DemonWallSendSeconds','host stale sample never encoded'),
    @(19,'host-stale-release','capture.packet = null;',';','host deadline uses sample not encode clock'),
    @(19,'host-encode-latest','capture.encodedSequence != capture.sequence','false','host latest single packet supersedes backpressure'),
    @(19,'host-material-resolver','capture.frame, capture.materialKey, out frame',
        'capture.frame, delegate(int i, DemonWallDeathSampler.SpriteState s) { return 0; }, out frame',
        'host cloned material keeps the authored slot instead of closing'),
    @(19,'host-real-receipt','result == SendResult.Sent','true','host receipt and once per frame'),
    @(19,'host-hard-limit','attempts < DemonWallSendLimit','true','host hard packet limit'),
    @(19,'host-round-robin','demonWallSendCursor = (index + 1) % slots;','demonWallSendCursor = 0;',
        'host independent three peer receipts'),
    @(19,'host-reserve-units',('start = ' + $clockMsCanon + ';'),
        ('start = ' + $clockSecCanon + ';'),'host reservation measures open phase milliseconds'),
    @(19,'host-settle-units',($clockMsCanon + ' - start'),
        ($clockSecCanon + ' - start'),'host exception settles measured milliseconds'),
    @(19,'host-error-bound','++demonWallSendErrors <= 8','++demonWallSendErrors <= 9','host errors bounded'),
    @(19,'host-clear-peers','Array.Clear(demonWallSendPeers, 0, demonWallSendPeers.Length);',';','host clear releases send state'),
    @(19,'host-clear-frame','demonWallSentFrame = false;',';','host clear releases send state'),
    @(19,'host-clear-clock','demonWallSendClock = -1f;','demonWallSendClock = 0f;','host clear releases send state',2),
    @(3,'host-sample-clock','capture.updatedAt = now;','capture.updatedAt = 0;','host actual capture and material roundtrip'),
    @(3,'host-terminal-clock','capture.updatedAt = DemonWallDeathWire.Finite(now) && now >= 0 ? now : -1f;',
        'capture.updatedAt = capture.frame == null ? 0 : capture.frame.SampledAt;',
        'host end uses actual terminal clock and releases resources'),
    @(3,'host-resource-release','capture.resources = null;',';','host end uses actual terminal clock and releases resources'),
    @(3,'host-resolver-release','capture.materialKey = null;',';','host end uses actual terminal clock and releases resources'),
    @(3,'host-clear-capture','ClearDemonWallDeathSender();',';','host clear releases send state'),
    @(19,'host-encode-first','for (int pass = 0; pass < 2; pass++)',
        'for (int pass = 1; pass < 2; pass++)','host sustained captures cannot starve queued sends'),
    @(19,'host-cached-clock','capture.encodedAt = capture.updatedAt;','capture.encodedAt = now;',
        'host deadline uses sample not encode clock'),
    @(19,'host-cached-renewal','now - capture.encodedAt >= DemonWallSendSeconds',
        'now - capture.updatedAt >= DemonWallSendSeconds','host new sample cannot renew cached deadline'),
    @(19,'host-cached-receipt','capture.sentSequence[peer] = capture.encodedSequence;',
        'capture.sentSequence[peer] = capture.sequence;','host cached receipt cannot consume newer sample'),
    @(19,'host-attempt-once','capture.attemptedSequence[peer] == capture.encodedSequence','false',
        'host cached failure attempted once per frame'),
    @(19,'host-attempt-reset','Array.Clear(capture.attemptedSequence, 0, capture.attemptedSequence.Length);',
        ';','host cached failure attempted once per frame')
)
$results += foreach ($mutation in $hostMutants) {
    $index = [int]$mutation[0]; $name = [string]$mutation[1]; $before = [string]$mutation[2]; $after = [string]$mutation[3]; $expected = [string]$mutation[4]
    $source = Get-K2FrozenText $index
    $mutExpected = if ($mutation.Count -gt 0 -and $mutation[$mutation.Count - 1] -is [int]) { [int]$mutation[$mutation.Count - 1] } else { 1 }
    $mutHit = ([regex]::Matches($source, [regex]::Escape($before))).Count
    if ($mutHit -ne $mutExpected) { throw "Mutation pattern hit count $mutHit != $mutExpected for $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    Set-K2Text $path ($source.Replace($before, $after)) 'mutant-source' ('pristine-text:sha256:' + (Get-K2TextSha $source) + ' producer: mutant-generation in case ' + $script:k2CaseName)
    $clockHits.Add((Sync-ClockProviderFile -Path $path -Label (Split-Path -Leaf $path)))

    $capture = if ($index -eq 3) { $path } else { $inputs[3].snapshot }
    $hostSource = if ($index -eq 19) { $path } else { $inputs[19].snapshot }
    $result = Invoke-Case $name $inputs[0].snapshot $capture $inputs[7].snapshot $inputs[8].snapshot `
        $inputs[12].snapshot $inputs[13].snapshot $inputs[15].snapshot $hostSource
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $script:k2PartialResults.Add($result)
    $result
}
Set-K2Text (Join-Path $out 'clock-provider.json') ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider-conversion' 'Sync-ClockProviderFile'
$k2Ledger = $inputs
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
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) { throw "API drift: $($entry.source)" }
}
Set-K2Text (Join-Path $out 'result.json') ([ordered]@{ status='PASS'; checks=$baseline.checks; mutants=@($results).Count; integrationChecks=$integrationChecks; realApiCompile=$true;
    nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false; mutationResults=@($results) } |
    ConvertTo-Json -Depth 6) 'result-json' 'case-transform'
Write-Host "PASS $($baseline.checks) checks, $(@($results).Count) mutants, real API compile. $out"
