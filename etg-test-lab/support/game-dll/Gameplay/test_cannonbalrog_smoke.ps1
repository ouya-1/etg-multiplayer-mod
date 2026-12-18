param([string]$OutputDirectory = '', [string]$GameRoot, [switch]$ReceiverFixtureOnly)
# Offline receiver subset: never enter the filesystem/process fence in this mode.
if ($ReceiverFixtureOnly) {
    if ($OutputDirectory) { throw 'No output directory in receiver fixture mode' }
    & "$PSScriptRoot/../../../offline/Gameplay/restored/test_t3_p3_w7_06.ps1" -SmokeFixtureOnly
    return
}
function Resolve-EtgmSrc([string]$Root, [string]$FileName, [switch]$Relative) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    if ($Relative) { return $hits[0].FullName.Substring($Root.Length + 1) }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))

# === K2 owned-Temp + bounded-child harness ====================================
# Shape ported from the reviewed etg-test-lab/offline/Infrastructure/run_work_governor_review.ps1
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
$ownershipTag = 'etgm-k2-cb'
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
# mixed clock.  Nothing else in the file is altered.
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
    'EtgMultiplayerCannonbalrogSmokeHost.cs' = @(4, 0, 0)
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
    # (the runner's own .ps1 copy in a few lists) contain the canonical strings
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
$paths = @((Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeResources.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeSampler.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeCodec.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeVisual.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeCapture.cs' -Relative),
    'etg-test-lab/offline/Gameplay/CannonbalrogSmokeTests.cs', 'etg-test-lab/contracts/CannonbalrogSmokeCodecTests.cs',
    'etg-test-lab/offline/Presentation/CannonbalrogSmokeVisualTests.cs', 'etg-test-lab/offline/Infrastructure/CannonbalrogSmokeCaptureTests.cs',
    'etg-test-lab/offline/Infrastructure/CannonbalrogSmokeCaptureRealApi.cs', (Resolve-EtgmSrc $project 'EtgMultiplayerMod.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeWire.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeReplay.cs' -Relative),
    'etg-test-lab/contracts/CannonbalrogSmokeWireTests.cs', (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeSender.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerTransport.cs' -Relative),
    'etg-test-lab/offline/Networking/CannonbalrogSmokeSenderTests.cs', (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeTransport.cs' -Relative),
    'etg-test-lab/contracts/CannonbalrogSmokeTransportTests.cs', (Resolve-EtgmSrc $project 'EtgMultiplayerWorld.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerTransportPolicy.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeHost.cs' -Relative),
    'etg-test-lab/offline/Networking/CannonbalrogSmokeHostTests.cs', (Resolve-EtgmSrc $project 'EtgMultiplayerWorkScheduler.cs' -Relative))
$clockHits = New-Object System.Collections.Generic.List[object]
$clockTotal = 0
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $leaf = Split-Path -Leaf $source
    $copy = Join-Path $out $leaf
    Copy-K2Artifact $source $copy 'frozen-input-copy'
    $live = (Get-FileHash -LiteralPath $copy).Hash
    # Frozen, never-transformed original: mutation anchors are applied to this
    # copy, so a failing run cannot lose its anchor to the transform and the
    # anchor provably belongs to the live source recorded here.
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
if ($clockTotal -ne $clockExpectedTotal) { throw "Clock provider hit total changed: $clockTotal != $clockExpectedTotal" }
Set-K2Text (Join-Path $out 'clock-provider.json') ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider-conversion' 'Sync-ClockProviderFile'
$scriptSnapshot = Join-Path $out (Split-Path -Leaf $PSCommandPath)
Copy-K2Artifact $PSCommandPath $scriptSnapshot 'runner-snapshot'
$manifest = @($inputs) + @([pscustomobject]@{
    source=$PSCommandPath; snapshot=$scriptSnapshot; sha256=(Get-FileHash -LiteralPath $scriptSnapshot).Hash
    sha256Clock=(Get-FileHash -LiteralPath $scriptSnapshot).Hash
})
# Bind the failure-path ledger the moment the first inputs exist.
$k2Ledger = $manifest
Set-K2Text (Join-Path $out 'inputs.json') ($manifest | ConvertTo-Json -Depth 5) 'frozen-input-manifest' 'main-script: inputs manifest'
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
    $script:k2CaseName = $Name
    $exe = Join-Path $out ($Name + '.exe')
    $compile = Invoke-K2Child $compiler (@('-nologo', '-langversion:5', "-out:$exe") + $Sources) ($Name + '-csc') 600000 $out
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
    $matches = [regex]::Matches($text, '(?m)^Cannonbalrog smoke: (\d+) checks, (\d+) failures\.\s*$')
    if ($matches.Count -ne 1) { throw "Case did not complete: $Name`n$text" }
    [pscustomobject]@{ name=$Name; exit=$code; checks=[int]$matches[0].Groups[1].Value;
        failures=[int]$matches[0].Groups[2].Value; text=$text }
}
$caseIndices = @(0..8) + @(11..20) + @(23..25)
$caseSources = @($inputs[$caseIndices].snapshot)
$baseline = Invoke-Case 'baseline' $caseSources
if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -le 0) {
    throw "Baseline failed: $($baseline.text)"
}
$baseline.text | Write-Host
$managed = Join-Path (Resolve-Path -LiteralPath $GameRoot -ErrorAction Stop).Path 'EtG_Data\Managed'
$references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
    'UnityEngine.ParticleSystemModule.dll')
$apiInputs = foreach ($name in $references) {
    $path = Join-Path $managed $name
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
Set-K2Text (Join-Path $out 'api-inputs.json') ($apiInputs | ConvertTo-Json) 'api-input-manifest' 'main-script: api inputs manifest'
$apiArgs = @('-noconfig', '-nologo', '-nostdlib+', '-langversion:5', '-target:library',
    "-out:$(Join-Path $out 'real-engine-api.dll')")
$apiArgs += @($apiInputs | ForEach-Object { '-r:' + $_.source })
$apiArgs += @($inputs[0..4].snapshot) + @($inputs[@(9,11,12,14,15,16,17,19,23,25)].snapshot)
# Register every real API reference with the toolchain identity ledger at the point the
# compile actually reads it, so the existing pre-deletion toolProblems gate refuses a
# missing or drifted reference instead of discovering it after cleanup.  The trailing
# per-input check stays in place.
foreach ($k2ApiRef in $apiInputs) { Add-K2ToolIdentity $k2ApiRef.source ('api-ref:' + (Split-Path -Leaf $k2ApiRef.source)) }
$apiCompile = Invoke-K2Child $compiler $apiArgs 'real-engine-api-csc' 600000 $out
Set-K2Text (Join-Path $out 'real-engine-api.log') ($apiCompile.stdout + "`n[stderr]`n" + $apiCompile.stderr) 'api-compile-log' ('Invoke-K2Child api childId ' + [string]$apiCompile.childId)
if ($apiCompile.finalState -ne 'EXITED' -or $apiCompile.exitCode -ne 0) { throw 'Cannonbalrog smoke real API compile failed' }
$integrationChecks = 0
$mod = Get-Content -LiteralPath $inputs[10].snapshot -Raw
foreach ($pattern in @(
    'TickDragunIntroCaptures\(\);\s*TickDragunIntroStreams\(\);\s*TickCannonbalrogSmokeCaptures\(\);\s*TickCannonbalrogSmokeStreams\(\);\s*TickCannonbalrogSmokeSender\(\);',
    'ClearDragunIntroCaptures\(\);\s*ClearDragunIntroStreams\(\);\s*ClearCannonbalrogSmokeCaptures\(\);\s*ClearCannonbalrogSmokeStreams\(\);\s*ClearCannonbalrogSmokeSender\(\);'
)) {
    if ([regex]::Matches($mod, $pattern).Count -ne 1) { throw "Smoke lifecycle integration absent: $pattern" }
    $integrationChecks++
}
. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')
$packetIndex=New-PacketDomainIndex
$whole=(Get-PacketEntryMembers $packetIndex).Whole
$dispatch=(Get-TestMember -Index $packetIndex -Id 'M:EtgMultiplayer.EtgMultiplayerPlugin.TryDownBossEffects(System.Byte,System.Byte[])').Source
if ([regex]::Matches($dispatch,'else if \(type == CannonbalrogSmokeWire\.Message\) \{ if \(IsClient\) HandleCannonbalrogSmoke\(data\); return true; \}').Count -ne 1) {
    throw 'Smoke client receive route absent'
}
if ($whole.Source -cmatch 'case CannonbalrogSmokeWire\.Message:') {
    if ([regex]::Matches($whole.Source,'case CannonbalrogSmokeWire\.Message:\s*return CannonbalrogSmokeWire\.Validate\(data, ProtocolRevision\);').Count -ne 1) {throw 'Smoke legacy Whole validator absent'}
} else {
    $bd=@(Get-PacketOuterCases $packetIndex (Get-PacketDomainValidator $packetIndex B04) | Where-Object Opcode -eq 0xBD)
    if ($bd.Count -ne 1 -or $bd[0].Section.ToString() -cnotmatch '(?s)if \(entry == PacketEntry\.Whole\).*?CannonbalrogSmokeWire\.Validate\(PacketInput\.Exact\(data, offset, length\), ProtocolRevision\);\s*return true;.*?CannonbalrogSmokeWire\.ValidateRange\(data, offset, length, ProtocolRevision\);\s*return true;') {
        throw 'Smoke Actors Whole/borrowed routes absent or reordered'
    }
}
$integrationChecks+=2
$world = Get-Content -LiteralPath $inputs[21].snapshot -Raw
$policy = Get-Content -LiteralPath $inputs[22].snapshot -Raw
if ([regex]::Matches($world, '\|\| type == CannonbalrogSmokeWire.Message').Count -ne 1) {
    throw 'Smoke world envelope registration absent'
}
# The policy row is pinned by its full five-argument form — opcode, channel,
# delivery, source and the wire message name — so a reverted four-argument
# signature, a retargeted name, a missing row or a duplicated row all throw
# instead of passing on a prefix match.  The opcode is additionally pinned to
# exactly one row, so a second row reusing 0xBD under another name cannot slip
# past the full-row pin.  This is the check the real product row at
# src/Networking/EtgMultiplayerTransportPolicy.cs:335 must satisfy verbatim.
if ([regex]::Matches($policy, 'Row\(0xBD, ChannelId\.State, DeliveryKind\.UnreliableNoDelay, TransportPolicySource\.Audited, "MsgCannonbalrogSmoke"\)').Count -ne 1 `
    -or [regex]::Matches($policy, 'Row\(0xBD,').Count -ne 1) {
    throw 'Smoke bounded replaceable state policy absent'
}
$integrationChecks += 2
# Every anchor must occur exactly once in its frozen source.  Where a statement
# repeats verbatim, the span carries its binding indentation (or the source's LF
# line break) so only the intended site is addressed.
$mutants = @(
    @('sender-metric-queued',16,'QueuedFrames++;',';','sender queue metrics count only owned encodings'),
    @('sender-metric-encoded',16,'QueuedEncodedBytes += prepared.EncodedBytes;',';',
        'sender queue metrics count only owned encodings'),
    @('sender-metric-bytes',16,'AcceptedBytes += flight.Packet.Length;',';',
        'sender byte receipts not remote completion metrics'),
    @('sender-metric-complete',16,'AdapterCompletedFlights++;',';',
        'sender adapter completion counts whole flights'),
    @('sender-metric-clear',16,'QueuedFrames = QueuedEncodedBytes = AcceptedBytes = AdapterCompletedFlights = 0;',
        ';','sender diagnostic counters cleared'),
    @('sample-metric-count',4,'capture.samples++;',';','smoke diagnostics retain actual sampled peaks'),
    @('sample-metric-peak',4,'Math.Max(capture.peakRoom, capture.frame.Systems[2].Count)',
        'capture.frame.Systems[2].Count','smoke diagnostics retain actual sampled peaks'),
    @('host-diagnostic-interval',23,'now - cannonbalrogSmokeHostState.cannonbalrogSmokeHostDiagAt < 10f','false',
        'smoke host diagnostic throttled'),
    @('host-diagnostic-cap',23,'if (reported++ == 8) break;',';',
        'smoke diagnostic owner cap'),
    @('host-diagnostic-reset',23,'cannonbalrogSmokeHostState.cannonbalrogSmokeHostDiagAt = 0;',';',
        'smoke diagnostic clock reset'),
    @('client-metric-complete',19,'cannonbalrogSmokeTransportState.cannonbalrogSmokeCompleted++;',';',
        'smoke client counts complete and applied once'),
    @('client-metric-applied',19,'cannonbalrogSmokeTransportState.cannonbalrogSmokeApplied++;',';',
        'smoke client counts complete and applied once'),
    @('client-metric-clear',19,'cannonbalrogSmokeTransportState.cannonbalrogSmokeCompleted = cannonbalrogSmokeTransportState.cannonbalrogSmokeApplied = 0;',';',
        'smoke client diagnostics cleared'),
    @('client-diagnostic-interval',19,'Time.unscaledTime - cannonbalrogSmokeTransportState.cannonbalrogSmokeClientDiagAt >= 10f','true',
        'smoke client diagnostic throttled'),
    @('client-diagnostic-reset',19,'cannonbalrogSmokeTransportState.cannonbalrogSmokeClientDiagAt = 0;',';',
        'smoke client diagnostic clock reset'),
    @('host-send-priority',23,'pass == 1 && cannonbalrogSmokeHostState.cannonbalrogSmokeSender.HasPending','false',
        'host sustained captures cannot starve queued sends'),
    @('host-end-priority',23,'capture.frame.Ended != (pass == 0)','capture.frame.Ended != (pass == 1)',
        'host terminal preempts pending particles'),
    @('host-double-pump',23,'if (!pumped) PumpCannonbalrogSmokeSender(now);','PumpCannonbalrogSmokeSender(now);',
        'host existing flight before replacement with one pump'),
    @('sender-pending-flight',16,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'peers[peer].IsValid && (false','sender reports blocked work'),
    @('sender-pending-latest',16,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'false','host existing flight before replacement with one pump'),
    @('sender-pending-used',16,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'owner.Latest != null','sender delivered latest is not pending'),
    @('sender-pending-peer',16,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'true && (owner.Flights[peer] != null','sender absent peers not pending'),
    @('host-role-ready', 23, '!CanCaptureCannonbalrogSmoke() ||', 'false ||', 'host invalidation 0'),
    @('host-loading', 23, 'gm.IsLoadingLevel ||', 'false ||', 'host invalidation 5'),
    @('host-dungeon', 23, 'gm.Dungeon == null', 'false', 'host invalidation 8'),
    @('host-epoch-admission', 23, 'sessionEpoch == 0', 'false', 'host invalidation 6'),
    @('host-session-admission', 23, 'wireSessionId == Guid.Empty', 'false', 'host invalidation 7'),
    @('host-invalid-clear-capture', 23, 'if (cannonbalrogSmokeHostState.cannonbalrogSmokeHostBound) ClearCannonbalrogSmokeCaptures();',
        ';', 'host invalidation 0'),
    @('host-clock-finite', 23, '!CannonbalrogSmokeWire.Finite(now)', 'false', 'host invalid clock 0'),
    @('host-clock-backwards', 23, 'now < cannonbalrogSmokeHostState.cannonbalrogSmokeHostClock', 'false', 'host invalid clock 4'),
    @('host-scope-world', 23, '!object.ReferenceEquals(cannonbalrogSmokeHostState.cannonbalrogSmokeWorld, gm.Dungeon)',
        'false', 'host changed scope 0'),
    @('host-scope-floor', 23, 'cannonbalrogSmokeHostState.cannonbalrogSmokeFloor != hostFloorCounter', 'false', 'host changed scope 1'),
    @('host-scope-epoch', 23, 'cannonbalrogSmokeHostState.cannonbalrogSmokeEpoch != sessionEpoch', 'false', 'host changed scope 2'),
    @('host-scope-session', 23, 'cannonbalrogSmokeHostState.cannonbalrogSmokeSession != wireSessionId', 'false', 'host changed scope 3'),
    @('host-bind', 23, 'cannonbalrogSmokeHostState.cannonbalrogSmokeHostBound = true;', ';', 'host changed scope 0'),
    @('host-pump-once', 23, 'if (cannonbalrogSmokeHostState.cannonbalrogSmokePumped && cannonbalrogSmokeHostState.cannonbalrogSmokePumpFrame == workGovernor.FrameId) return;',
        ';', 'host one pump per governor frame'),
    @('host-peer-slot-low', 23, 'pair.Value.assignedSlot > 0', 'true', 'host peer admission 0'),
    @('host-peer-slot-high', 23, 'pair.Value.assignedSlot <= CannonbalrogSmokeSender.MaxPeers',
        'true', 'host peer admission 1'),
    @('host-peer-timeout', 23, 'pair.Value.lastRx < PeerTimeout', 'true', 'host peer admission 2'),
    @('host-capture-floor', 23, 'capture.floor != hostFloorCounter', 'false', 'host excludes old floor capture'),
    @('host-encode-reservation', 23, 'if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) break;',
        'estimate = start = 0;', 'host budget defers encoding'),
    @('host-datagram-reservation', 23, 'if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) return SendResult.WouldBlock;',
        'estimate = start = 0;', 'host each datagram obeys measured budget'),
    @('host-encode', 23, 'cannonbalrogSmokeHostState.cannonbalrogSmokeSender.Queue(capture.frame, now, capture.sampledAt)',
        'false', 'host captured wire roundtrip'),
    @('host-adapter-receipt', 23, 'return TrySendWorldPacketToPeer(packet, peer);',
        'TrySendWorldPacketToPeer(packet, peer); return SendResult.Sent;', 'host uses adapter receipt'),
    @('host-pump', 23, 'CannonbalrogSmokeSender.MaxDatagramsPerPump,', '0,', 'host captured wire roundtrip'),
    @('host-reserve-units', 23, ('start = ' + $clockMsCanon + ';'),
        ('start = ' + $clockSecCanon + ';'), 'host reservation includes open outer phase'),
    @('host-settle-units', 23, ($clockMsCanon + ' - start'),
        ($clockSecCanon + ' - start'), 'host exception settles measured work'),
    @('host-phase-units', 23, ('workGovernor.Enter(FrameWorkGovernor.PhaseMesh, ' + $clockMsCanon + ');'),
        ('workGovernor.Enter(FrameWorkGovernor.PhaseMesh, ' + $clockMsCanon + ' + 10);'),
        'host exception settles measured work'),
    @('host-clear-sender', 23, 'cannonbalrogSmokeHostState.cannonbalrogSmokeSender.Clear();', ';', 'host invalidation 0'),
    @('host-clear-world', 23, 'cannonbalrogSmokeHostState.cannonbalrogSmokeWorld = null;', ';', 'host invalidation 0'),
    @('capture-sample-timestamp', 4, (' ' * 16 + 'capture.sampledAt = Time.unscaledTime;'),
        (' ' * 16 + 'capture.sampledAt = 0;'), 'host captured wire roundtrip'),
    @('sender-original-sample-time', 16, 'Queued = capturedAt', 'Queued = now',
        'sender retains sample origin deadline'),
    @('sender-capture-time-finite', 16, '!CannonbalrogSmokeWire.Finite(capturedAt)', 'false',
        'sender rejects invalid capture time NaN'),
    @('sender-capture-time-future', 16, 'capturedAt > now', 'false',
        'sender rejects invalid capture time 2'),
    @('sender-capture-time-old', 16, 'now - capturedAt >= SendSeconds', 'false',
        'sender rejects invalid capture time 0.8'),
    @('client-packet-role', 19, '!host.IsClient || !host.SessionStarted || !host.CanCreateEnemyDummies()',
        '!host.SessionStarted || !host.CanCreateEnemyDummies()', 'transport early admission 0'),
    @('client-packet-session', 19, '!host.IsClient || !host.SessionStarted || !host.CanCreateEnemyDummies()',
        '!host.IsClient || !host.CanCreateEnemyDummies()', 'transport early admission 1'),
    @('client-packet-ready', 19, '!host.IsClient || !host.SessionStarted || !host.CanCreateEnemyDummies()',
        '!host.IsClient || !host.SessionStarted', 'transport early admission 2'),
    @('client-packet-header', 19, 'if (!CannonbalrogSmokeWire.TryHeader(data, revision, out header)) return;',
        'CannonbalrogSmokeWire.TryHeader(data, revision, out header);', 'transport malformed no allocation'),
    @('client-owner-cap', 19, 'cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Count >= CannonbalrogSmokeReplay.MaxTracked',
        'false', 'transport bounded closed owners'),
    @('client-world', 19, '!object.ReferenceEquals(stream.World, gm.Dungeon)',
        'false', 'transport binds world before partial assembly'),
    @('client-floor', 19, 'stream.Floor != host.MyFloor', 'false', 'transport binds floor before partial assembly'),
    @('client-tombstone', 19, 'host.IsEnemyTombstoned(id)', 'false', 'transport admission 6'),
    @('client-actor-floor', 19, 'state.Floor != host.MyFloor', 'false', 'transport admission 8'),
    @('client-actor-guid', 19, 'state.Actor.EnemyGuid != CannonbalrogSmokeResources.Guid',
        'false', 'transport admission 7'),
    @('client-bound-actor', 19, '!object.ReferenceEquals(stream.Actor, state.Actor)',
        'false', 'transport bound identity closes 1'),
    @('client-bound-room', 19, '!object.ReferenceEquals(stream.Room, gm.PrimaryPlayer.CurrentRoom)',
        'false', 'transport bound identity closes 3'),
    @('client-bound-position', 19, '!CannonbalrogSmokeReplicaInRoom(state, stream.Room)',
        'false', 'transport bound identity closes 4'),
    @('client-tick-life', 19, 'if (!CannonbalrogSmokeStreamAlive(host, pair.Key, stream, gm)) continue;',
        'if (gm == null || stream.Closed) continue;', 'transport bound identity closes 1'),
    @('client-clock-finite', 19, '!CannonbalrogSmokeWire.Finite(now)', 'false', 'transport invalid clock 0'),
    @('client-clock-monotonic', 19, 'now < cannonbalrogSmokeTransportState.cannonbalrogSmokeClientClock', 'false', 'transport invalid clock 4'),
    @('client-tick-role', 19, 'if (!host.IsClient || !host.SessionStarted)', 'if (!host.SessionStarted)',
        'transport invalidation 0'),
    @('client-tick-session', 19, 'if (!host.IsClient || !host.SessionStarted)', 'if (!host.IsClient)',
        'transport invalidation 1'),
    @('client-ready-hide', 19, '!ready || !cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.TryGet',
        '!cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.TryGet', 'transport transient readiness hides only'),
    @('client-stale-expire', 19, 'cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.Expire(Time.unscaledTime);',
        ';', 'transport stale releases visual not owner'),
    @('client-initial-room', 19, '!CannonbalrogSmokeReplicaInRoom(state, gm.PrimaryPlayer.CurrentRoom)',
        'false', 'transport never displays other room'),
    @('client-binding', 19, 'stream.Bound = true;', 'stream.Bound = false;',
        'transport bound identity closes 1'),
    @('client-once', 19, 'if (stream.Drawn == frame.Sequence) continue;', ';',
        'transport once per completed sequence'),
    @('client-missing-template', 19, 'if (template == null) continue;', ';',
        'transport awaits missing template'),
    @('client-view-apply', 19, 'if (!stream.View.Apply(frame))', 'if (false)',
        'transport uses pure visual with all systems'),
    @('client-close-replay', 19, 'cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.Retire(id);', ';',
        'transport binds world before partial assembly'),
    @('client-close-flag', 19, 'stream.Closed = true;', 'stream.Closed = false;',
        'transport end cannot resurrect'),
    @('client-close-actor-release', 19, 'stream.Actor = null;', ';',
        'transport end cannot resurrect'),
    @('client-close-world-release', 19, 'stream.World = null;', ';',
        'transport end cannot resurrect'),
    @('client-close-room-release', 19, 'stream.Room = null;', ';',
        'transport end cannot resurrect'),
    @('client-dispose', 19, 'if (stream.View != null) stream.View.Dispose();', ';',
        'transport stale releases visual not owner'),
    @('client-hidden-sequence', 19, 'stream.Drawn = 0;', ';',
        'transport readiness resumes fresh frame'),
    @('client-clear-streams', 19, 'cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Clear();', ';',
        'transport clear releases replay and streams'),
    @('client-clear-replay', 19, 'cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.Clear();', ';',
        'transport clear releases replay and streams'),
    @('client-clear-clock', 19, 'cannonbalrogSmokeTransportState.cannonbalrogSmokeClientClock = 0;', ';',
        'transport clear resets clock and sequence'),
    @('client-clear-errors', 19, 'cannonbalrogSmokeTransportState.cannonbalrogSmokeStreamErrors = 0;', ';',
        'transport clear resets errors'),
    @('client-error-log-limit', 19, '++cannonbalrogSmokeTransportState.cannonbalrogSmokeStreamErrors <= 8',
        '++cannonbalrogSmokeTransportState.cannonbalrogSmokeStreamErrors <= 9', 'transport failed resources close and bounded log'),
    @('client-net-position', 19, 'Mathf.FloorToInt(state.Net.x), Mathf.FloorToInt(state.Net.y)',
        '0, 0', 'transport uses authoritative room coordinates'),
    @('sender-duplicate', 16, 'unchecked((int)(frame.Sequence - owner.Sequence)) <= 0',
        'unchecked((int)(frame.Sequence - owner.Sequence)) < 0', 'sender duplicate sequence'),
    @('sender-closed', 16, 'owner.Closed || unchecked', 'false || unchecked', 'sender terminal preempts and closes'),
    @('sender-owner-cap', 16, 'owner == null && owners.Count >= MaxOwners', 'false', 'sender owner bound'),
    @('sender-memory-cap', 16, 'bytes > MaxBytes - CannonbalrogSmokeCodec.MaxEncodedSize - BlobOverhead',
        'false', 'sender shared retained memory bound'),
    @('sender-blob-refcount', 16, 'if (blob.References++ == 0)', 'if (true)', 'sender expiry releases all blobs'),
    @('sender-flight-release', 16, 'Release(flight.Blob);', ';', 'sender expiry releases all blobs'),
    @('sender-flight-packet-release', 16, 'if (flight.Packet != null) bytes -= flight.Packet.Length;',
        ';', 'sender removed peer cached packet released'),
    @('sender-no-peers', 16, 'if (!anyPeer) return false;', ';', 'sender no peers no encode'),
    @('sender-duplicate-peers', 16, 'if (current[i].Equals(current[j])) return false;',
        ';', 'sender invalid peers atomic'),
    @('sender-invalid-peer', 16, 'if (!current[i].IsValid) return false;', ';', 'sender invalid peers atomic'),
    @('sender-clear-peer-flight', 16, 'DropFlight(owner, slot);', ';', 'sender new incarnation restarts whole frame'),
    @('sender-clear-peer-used', 16, 'owner.Used[slot] = 0;', ';', 'sender new incarnation restarts whole frame'),
    @('sender-expire-flight', 16, 'now - flight.Blob.Queued < SendSeconds', 'true',
        'sender fixed enqueue deadline'),
    @('sender-expire-latest', 16, 'now - owner.Latest.Queued >= SendSeconds', 'false',
        'sender expiry releases all blobs'),
    @('sender-expiry-closure', 16, 'owner.Latest = null;', 'owner.Latest = null; owner.Closed = false;',
        'sender closed survives expiry'),
    @('sender-terminal-preempt', 16, 'if (frame.Ended)', 'if (false)', 'sender terminal preempts and closes'),
    @('sender-pinned-frame', 16,
        ("            Release(owner.Latest);`n            owner.Latest = new Blob { Data = prepared, Queued = capturedAt };"),
        ("            for (int peer = 0; peer < MaxPeers; peer++) DropFlight(owner, peer); Release(owner.Latest);`n            owner.Latest = new Blob { Data = prepared, Queued = capturedAt };"),
        'sender finishes pinned frame before latest'),
    @('sender-datagram-limit', 16, 'Math.Min(datagramBudget, MaxDatagramsPerPump)', 'datagramBudget',
        'sender datagram pump bound'),
    @('sender-byte-budget', 16, 'byteBudget -= flight.Packet.Length;', ';', 'sender inner byte pump bound'),
    @('sender-backpressure-spin', 16, '|| blocked[peer]', '|| false', 'sender backpressure no spin or advance'),
    @('sender-retry-cache', 16, 'if (flight.Packet == null)', 'if (true)', 'sender retry owns same datagram'),
    @('sender-revision', 16, 'flight.Revision != revision', 'false', 'sender revision change cannot mix frame'),
    @('sender-delivery-receipt', 16, 'result == SendResult.Sent', 'result == SendResult.Sent || result == SendResult.BufferConsumed',
        'sender nonreceipt abort BufferConsumed'),
    @('sender-notconnected', 16, 'result == SendResult.NotConnected', 'false', 'sender notconnected preserves retry'),
    @('sender-wouldblock', 16, 'result == SendResult.WouldBlock', 'false', 'sender retry owns same datagram'),
    @('sender-infinite-clock', 16, '!CannonbalrogSmokeWire.Finite(now)', 'float.IsNaN(now)', 'sender invalid clock 1'),
    @('sender-backwards-clock', 16, 'now < clock', 'now < 0', 'sender invalid clock 4'),
    @('sender-sequence-memory', 16, 'owner.Sequence = frame.Sequence;', 'owner.Sequence = 0;',
        'sender duplicate sequence'),
    @('sender-repeat-completed', 16, 'candidate.Used[peer] != candidate.Sequence', 'true',
        'sender completed frame not resent'),
    @('sender-used-on-start', 16, 'candidate.Used[peer] = candidate.Sequence;', ';',
        'sender nonreceipt abort Dropped'),
    @('sender-clear-count', 16, 'owners.Clear();', ';', 'sender clear releases counters buffers peers'),
    @('sender-clear-clock', 16, 'cursor = 0; clock = 0;', 'cursor = 0;', 'sender clear and wrap'),
    @('sender-clear-counters', 16, 'AcceptedDatagrams = AbortedFlights = ExpiredBlobs = BudgetRejects = 0;',
        ';', 'sender clear releases counters buffers peers'),
    @('guid', 0, 'actor.EnemyGuid != Guid', 'false', 'exact guid'),
    @('ambiguity', 0, 'if (found != null) throw new InvalidOperationException("Cannonbalrog smoke child ambiguous");',
        'if (found != null) continue;', 'ambiguous main'),
    @('hierarchy', 0, 'main.childCount != 1', 'false', 'unexpected main subtree'),
    @('controller-owner', 0, 'controller.ParentAnimator == actor.aiAnimator', 'true', 'controller owner'),
    @('controller-rotation', 0, 'controller.RotationChild == rotation', 'true', 'controller rotation'),
    @('capacity', 0, 'system.main.maxParticles != Capacity(kind)', 'false', 'resource capacity change'),
    @('world', 0, 'system.main.simulationSpace != ParticleSystemSimulationSpace.World', 'false', 'resource world space'),
    @('unsafe-component', 0, 'throw new InvalidOperationException("Cannonbalrog smoke component not represented");', 'continue;', 'rotation component safety'),
    @('unrepresented-system', 0, 'if (all.Length != SystemCount)', 'if (false)', 'unrepresented native system'),
    @('atomic-publication', 1, 'for (int kind = 0; kind < CannonbalrogSmokeResources.SystemCount; kind++)',
        'pending = current; for (int kind = 0; kind < CannonbalrogSmokeResources.SystemCount; kind++)', 'atomic whole-sample publication'),
    @('position', 1, 'Position = source.position', 'Position = frame.Position', 'native particle world position'),
    @('current-size', 1, 'source.GetCurrentSize(system)', 'source.startSize', 'evaluated particle size and color'),
    @('current-color', 1, 'source.GetCurrentColor(system)', 'source.startColor', 'evaluated particle size and color'),
    @('seed', 1, 'Seed = source.randomSeed', 'Seed = 1', 'particle rotation lifetime and raw seed'),
    @('visible', 1, 'system.gameObject.activeInHierarchy && renderer.enabled', 'true', 'hidden systems empty without read'),
    @('partial', 1, '(frame.Visible && frame.Count != system.particleCount)', 'false', 'partial getparticles rejected'),
    @('invalid-pose', 1, '!Finite(frame.Position) || !Finite(frame.Euler) || !Finite(frame.Scale)', 'false', 'invalid pose'),
    @('invalid-particle', 1, '!Finite(value.Position)', 'false', 'invalid particle field 0'),
    @('negative-size', 1, 'value.Size < 0f', 'false', 'invalid particle field 3'),
    @('invalid-lifetime', 1, 'value.RemainingLifetime > value.StartLifetime', 'false', 'invalid particle field 9'),
    @('codec-seed', 2, 'Seed = Get32(data, offset + 32)', 'Seed = 1', 'codec full capacity bit exact'),
    @('codec-color', 2, 'data[offset + 31])', '(byte)255)', 'codec full capacity bit exact'),
    @('codec-rotation', 2, 'Rotation = GetFloat(data, offset + 16)', 'Rotation = 0', 'codec full capacity bit exact'),
    @('codec-reserved', 2, 'encoded[5] != 0 || encoded[6] != 0 || encoded[7] != 0', 'false', 'codec invalid header 2'),
    @('codec-encoded-length', 2, 'storedLength != encoded.Length - HeaderSize', 'storedLength > encoded.Length - HeaderSize', 'codec trailing bytes'),
    @('codec-excess', 2, 'decompressor.ReadByte() != -1', 'false', 'codec excess decompression'),
    @('codec-sequence', 2, 'Get32(body, 0) == 0', 'false', 'codec invalid body 0'),
    @('codec-hidden', 2, '(body[header] == 0 && count != 0)', 'false', 'codec invalid body 6'),
    @('codec-pose', 2, '!Finite(GetVector(body, header + 4))', 'false', 'codec invalid body 11'),
    @('codec-particle-finite', 2, 'Finite(value.Position) && Finite(value.Size)', 'Finite(value.Size)', 'codec nonfinite particle 0 0'),
    @('codec-particle-lifetime', 2, 'value.RemainingLifetime <= value.StartLifetime', 'true', 'codec particle domain 3'),
    @('codec-buffer-swap', 2, 'pending = old;', 'pending = current;', 'codec reusable double buffers'),
    @('codec-encode-hidden', 2, '(!system.Visible && system.Count != 0)', 'false', 'codec encode hidden particles'),
    @('visual-controller', 3, 'UnityEngine.Object.DestroyImmediate(behaviour);', ';', 'visual strips native controllers'),
    @('visual-duplicate-trail', 3, 'while (instance.transform.childCount != 0)', 'if (false)', 'visual each system represented once'),
    @('visual-emission', 3, 'emission.enabled = false', 'emission.enabled = true', 'visual no autonomous emission or motion 0'),
    @('visual-color', 3, 'color.enabled = false', 'color.enabled = true', 'visual no double size color rotation evaluation 0'),
    @('visual-size', 3, 'size.enabled = false', 'size.enabled = true', 'visual no double size color rotation evaluation 0'),
    @('visual-rotation', 3, 'rotation.enabled = false', 'rotation.enabled = true', 'visual no double size color rotation evaluation 0'),
    @('visual-trigger', 3, 'triggers.enabled = false', 'triggers.enabled = true', 'visual no native simulation 0'),
    @('visual-uv', 3, 'system.Stop(false);', 'var uv = system.textureSheetAnimation; uv.enabled = false; system.Stop(false);',
        'visual keeps authored uv configuration 0'),
    @('visual-clock', 3, (' ' * 20 + 'system.Pause(false);'), (' ' * 20 + 'system.Play(false);'),
        'visual buffer reuse without simulation'),
    @('visual-position', 3, 'position = value.Position', 'position = snapshot.Position', 'visual full capacity exact upload 0'),
    @('visual-seed', 3, 'randomSeed = value.Seed', 'randomSeed = 1', 'visual full capacity exact upload 0'),
    @('visual-lifetime', 3, 'remainingLifetime = value.RemainingLifetime', 'remainingLifetime = value.StartLifetime',
        'visual full capacity exact upload 0'),
    @('visual-pose', 3, 'system.transform.rotation = Quaternion.Euler(snapshot.Euler);', ';', 'visual full world pose 0'),
    @('visual-visibility', 3, 'renderers[kind].enabled = snapshot.Visible;', 'renderers[kind].enabled = true;',
        'visual shrinking hidden and empty systems'),
    @('visual-sequence', 3, '(sequence != 0 && unchecked((int)(frame.Sequence - sequence)) <= 0)', 'false',
        'visual duplicate does not upload'),
    @('visual-owner', 3, 'frame.EnemyId != enemy', 'false', 'visual wrong owner'),
    @('visual-validation', 3, '!CannonbalrogSmokeCodec.ValidFrame(frame, out length)', 'false',
        'visual whole frame validation before upload'),
    @('visual-end', 3, 'disposed || ended || frame == null', 'disposed || frame == null', 'visual cannot resurrect ended owner'),
    @('visual-hide', 3, 'systems[kind].Clear(false);', 'systems[kind].Pause(false);', 'visual hide clears all'),
    @('visual-failure-cleanup', 3,
        ("                root.SetActive(true);`n            }`n            catch { Dispose(); throw; }"),
        ("                root.SetActive(true);`n            }`n            catch { throw; }"),
        'visual partial construction cleanup'),
    @('capture-client', 23, '!IsClient && hosting', 'hosting', 'capture session admission 0'),
    @('capture-host', 23, '!IsClient && hosting', '!IsClient', 'capture session admission 1'),
    @('capture-session', 23, '&& sessionStarted', '', 'capture session admission 2'),
    @('capture-ready', 23, '&& CanCreateEnemyDummies()', '', 'capture session admission 3'),
    @('capture-floor', 4, 'state.floor != host.Floor', 'false', 'capture owner admission 4'),
    @('capture-tombstone', 4, '|| host.IsTombstoned(id)', '', 'capture owner admission 5'),
    @('capture-guid', 4, 'actor.EnemyGuid == CannonbalrogSmokeResources.Guid', 'true', 'capture owner admission 6'),
    @('capture-companion', 4, 'actor.CompanionOwner == null', 'true', 'capture owner admission 7'),
    @('capture-gone', 4, '&& !actor.IsGone', '', 'capture owner admission 8'),
    @('capture-dead', 4, '(actor.healthHaver == null || !actor.healthHaver.IsDead)', 'true', 'capture owner admission 9'),
    @('capture-id-min', 4, 'id < 0 ||', '', 'capture owner id bounds 0'),
    @('capture-id-max', 4, 'id > ushort.MaxValue ||', '', 'capture owner id bounds 1'),
    @('capture-single-routine', 4, '|| cannonbalrogSmokeRoutine != null', '', 'capture single coroutine'),
    @('capture-frame-boundary', 4, 'yield return endOfFrame;', 'if (false) yield return endOfFrame; yield return null;',
        'capture waits until end of frame'),
    @('capture-early-sample', 4, 'yield return endOfFrame;',
        'SampleCannonbalrogSmokeCaptures(host); yield return endOfFrame;', 'capture waits until end of frame'),
    @('capture-cadence', 4, 'if (now < sampleAt) continue;', ';', 'capture bounded sample cadence'),
    @('capture-clock', 4, 'if (float.IsNaN(now) || float.IsInfinity(now)) continue;', ';',
        'capture invalid clock does not sample'),
    @('capture-infinite-clock', 4, '|| float.IsInfinity(now)', '', 'capture infinite clock does not sample'),
    @('capture-world-change', 4, 'capture.floor != host.Floor', 'false',
        'capture world changes despite reenrollment'),
    @('capture-reference', 4, '|| !object.ReferenceEquals(state.actor, capture.actor)', '',
        'capture actor replacement closes old slot'),
    @('capture-capacity', 4, 'cannonbalrogSmokeCaptures.Count >= 32', 'cannonbalrogSmokeCaptures.Count > 32',
        'capture closed capacity and bounded errors'),
    @('capture-errors', 4, '++cannonbalrogSmokeCaptureErrors <= 8', '++cannonbalrogSmokeCaptureErrors <= 9',
        'capture closed capacity and bounded errors'),
    @('capture-sequence-wrap', 4, 'if (capture.sequence == 0) capture.sequence = 1;', ';',
        'capture nonzero sequence wrap'),
    @('capture-frame-reuse', 4, 'if (capture.frame == null)', 'if (true)',
        'capture frame and buffer reuse'),
    @('capture-release', 4, 'capture.sampler = null;', ';', 'capture tombstone ends and releases'),
    @('capture-release-actor', 4, 'capture.actor = null;', ';', 'capture tombstone ends and releases'),
    @('capture-end-once', 4, ("if (capture.closed) return;`n            try"), 'try',
        'capture end once no resurrection'),
    @('capture-stop', 4, 'if (routine != null) host.Stop(routine);', ';',
        'capture clear stops owned coroutine'),
    @('capture-generation', 4, (' ' * 12 + 'cannonbalrogSmokeGeneration = new object();'),
        (' ' * 12 + 'cannonbalrogSmokeGeneration = null;'),
        'capture generation token never null across clears'),
    @('capture-finally', 4, 'if (object.ReferenceEquals(generation, cannonbalrogSmokeGeneration))', 'if (true)',
        'capture old finally cannot erase new coroutine'),
    @('wire-magic', 11, 'Get32(data, 0) != WireProtocol.Magic', 'false', 'smoke wire malformed header 0'),
    @('wire-message', 11, 'data[4] != Message', 'false', 'smoke wire malformed header 1'),
    @('wire-revision', 11, 'data[5] != revision', 'false', 'smoke wire malformed header 2'),
    @('wire-flags', 11, 'data[6] > 1', 'false', 'smoke wire malformed header 3'),
    @('wire-reserved7', 11, 'data[7] != 0', 'false', 'smoke wire malformed header 4'),
    @('wire-reserved18', 11, 'data[18] != 0', 'false', 'smoke wire malformed header 5'),
    @('wire-reserved19', 11, 'data[19] != 0', 'false', 'smoke wire malformed header 6'),
    @('wire-sequence', 11, 'sequence == 0', 'false', 'smoke wire malformed header 7'),
    @('wire-canonical-count', 11, 'chunks != (length + ChunkBytes - 1) / ChunkBytes', 'false',
        'smoke wire malformed header 13'),
    @('wire-datagram-length', 11, 'data.Length != HeaderSize + Math.Min(ChunkBytes, (int)length - chunk * ChunkBytes)',
        'false', 'smoke wire excess datagram bytes'),
    @('wire-end-length', 11, 'data[6] == 1 && length > CannonbalrogSmokeCodec.HeaderSize + CannonbalrogSmokeCodec.PrefixSize',
        'false', 'smoke wire malformed header 14'),
    @('wire-copy-offset', 11, 'Buffer.BlockCopy(Bytes, offset, data, HeaderSize, count);',
        'Buffer.BlockCopy(Bytes, 0, data, HeaderSize, count);', 'smoke wire lossless full body'),
    @('wire-identity', 11, 'Put16(data, 12, Header.EnemyId);', 'Put16(data, 12, 0);',
        'smoke replay reverse full exact'),
    @('wire-sequence-bits', 11, 'Put32(data, 8, Header.Sequence);', 'Put32(data, 8, Header.Sequence & 0xffff);',
        'smoke replay reverse full exact'),
    @('wire-shared-length', 11, 'a.Length == b.Length', 'true', 'smoke replay conflicting length'),
    @('replay-shared-digest', 12, '!CannonbalrogSmokeWire.DigestEquals(pending.Digest, data, 24)', 'false',
        'smoke replay conflicting digest'),
    @('replay-digest', 12, 'CannonbalrogSmokeWire.DigestEquals(digest, expected, offset)', 'true',
        'smoke replay corrupt body or identity 0'),
    @('replay-body-owner', 12, 'decoded.EnemyId == header.EnemyId', 'true',
        'smoke replay corrupt body or identity 3'),
    @('replay-body-sequence', 12, 'decoded.Sequence == header.Sequence', 'true',
        'smoke replay corrupt body or identity 4'),
    @('replay-body-end', 12, 'decoded.Ended == header.Ended', 'true',
        'smoke replay body end binding'),
    @('replay-old-sequence', 12, 'unchecked((int)(header.Sequence - entry.Latest)) <= 0', 'false',
        'smoke replay superseded incomplete cannot replace newer'),
    @('replay-half-range', 12, 'unchecked((int)(header.Sequence - entry.Latest)) <= 0',
        'unchecked((int)(header.Sequence - entry.Latest)) < 0 && header.Sequence - entry.Latest != 0x80000000U',
        'smoke replay half range rejected'),
    @('replay-wrap', 12, 'unchecked((int)(header.Sequence - entry.Latest)) <= 0',
        'header.Sequence <= entry.Latest', 'smoke replay sequence wrap and reset clock'),
    @('replay-duplicate-part', 12, '|| pending.Seen[header.Chunk]', '',
        'smoke replay duplicate pending no allocation'),
    @('replay-complete-count', 12, '++pending.Received != header.Chunks', '++pending.Received < header.Chunks - 1',
        'smoke replay reverse full exact'),
    @('replay-copy-offset', 12, 'header.Chunk * CannonbalrogSmokeWire.ChunkBytes', '0',
        'smoke replay reverse full exact'),
    @('replay-pending-expiry', 12, 'now - entry.Pending.Started >= PendingSeconds', 'false',
        'smoke replay fixed expiry releases keeps ordering'),
    @('replay-visible-expiry', 12, 'now - entry.Received >= StaleSeconds', 'false',
        'smoke replay schedules newer deadline'),
    @('replay-renew-pending', 12, 'Pending pending = entry.Pending;',
        'Pending pending = entry.Pending; if (pending != null) pending.Started = now;',
        'smoke replay fixed expiry releases keeps ordering'),
    @('replay-finite-clock', 12, '!CannonbalrogSmokeWire.Finite(now)', 'false',
        'smoke replay rejects invalid clock NaN'),
    @('replay-monotonic-clock', 12, 'now < clock', 'false',
        'smoke replay rejects invalid clock 1.3'),
    @('replay-schedule', 12, 'if (at < nextExpiry) nextExpiry = at;', ';',
        'smoke replay fixed expiry releases keeps ordering'),
    @('replay-clear-clock', 12, 'clock = 0f;', ';', 'smoke replay sequence wrap and reset clock'),
    @('replay-closed', 12, 'if (entry.Closed) return false;', ';', 'smoke replay retirement before packets'),
    @('replay-pending-limit', 12, 'pendingCount >= MaxPending', 'false', 'smoke replay pending capacity'),
    @('replay-owner-limit', 12,
        ("            if (!entries.TryGetValue(header.EnemyId, out entry))`n            {`n                if (entries.Count >= MaxTracked) return false;"),
        ("            if (!entries.TryGetValue(header.EnemyId, out entry))`n            {`n                if (false) return false;"),
        'smoke replay tracked capacity includes closed'),
    @('replay-byte-limit', 12, 'MaxFrameBytes > MaxBytes - bytes', 'false',
        'smoke replay memory includes decoded publications'),
    @('replay-pending-byte-limit', 12, 'charge > MaxBytes - bytes', 'false',
        'smoke replay pending budget before allocation'),
    @('replay-pending-charge', 12, 'bytes += charge;', ';',
        'smoke replay pending and published charged'),
    @('replay-published-charge', 12, 'bytes += frameCharge;', ';',
        'smoke replay full publication charged'),
    @('replay-particle-charge', 12, 'charge += value.Count * CannonbalrogSmokeCodec.ParticleSize;', ';',
        'smoke replay full publication charged'),
    @('replay-particle-copy', 12, 'Array.Copy(value.Particles, copy.Particles, value.Count);', ';',
        'smoke replay reverse full exact'),
    @('replay-owned-publication', 12, 'complete = Copy(decoded, out frameCharge);',
        'complete = decoded; frameCharge = MaxFrameBytes;',
        'smoke replay published arrays independent of decoder'),
    @('replay-pose', 12, 'Position = value.Position', 'Position = new UnityEngine.Vector3()',
        'smoke replay reverse full exact'),
    @('replay-clear-bytes', 12, 'bytes = DecoderBytes; pendingCount = 0;', 'pendingCount = 0;',
        'smoke replay clear accounting')
)
$script:k2PartialResults = New-Object System.Collections.Generic.List[object]
$results = foreach ($mutant in $mutants) {
    $index = [int]$mutant[1]
    $frozenEntry = $script:k2Frozen | Where-Object { $_.source -eq $inputs[$index].source } | Select-Object -First 1
    if (-not $frozenEntry) { throw "Frozen mutation source missing: $($mutant[0])" }
    $text = Get-Content -LiteralPath $frozenEntry.frozen -Raw
    $k2FrozenTextId = 'frozen-text:sha256:' + (Get-K2TextSha $text)
    $hits = ([regex]::Matches($text, [regex]::Escape($mutant[2]))).Count
    if ($hits -ne 1) { throw "Mutation target hit count $hits != 1: $($mutant[0])" }
    $path = Join-Path $out ($mutant[0] + '.cs')
    $text = $text.Replace($mutant[2], $mutant[3])
    if ($mutant[0] -eq 'unrepresented-system') {
        $guard = 'if (candidate != systems[0] && candidate != systems[1] && candidate != systems[2])'
        if (!$text.Contains($guard)) { throw 'Redundant system membership guard absent' }
        $text = $text.Replace($guard, 'if (false)')
    }
    if ($mutant[0] -eq 'sender-infinite-clock') {
        $guard = '!CannonbalrogSmokeWire.Finite(capturedAt)'
        if (!$text.Contains($guard)) { throw 'Redundant captured clock guard absent' }
        $text = $text.Replace($guard, 'float.IsNaN(capturedAt)')
    }
    # The pristine identity is the frozen file this mutant was actually read from,
    # not the live case source path and not the (absent) destination pre-state.
    $k2Pristine = [string]$frozenEntry.frozen
    $k2PristineId = 'pristine:' + [IO.Path]::GetFullPath($k2Pristine) + '=sha256:' + (Get-FileHash -LiteralPath $k2Pristine -Algorithm SHA256).Hash
    Set-K2Text $path $text 'fence-verification-text' ($k2PristineId + ' ' + $k2FrozenTextId + ' producer: mutant-generation in case ' + $script:k2CaseName)
    # Mutants are anchored on the pristine product text and then compiled in the
    # same deterministic clock domain as the baseline case.
    $clockHits.Add((Sync-ClockProviderFile -Path $path -Label $mutant[0]))
    $sources = @($caseSources)
    $sources[[array]::IndexOf($caseIndices, $index)] = $path
    $result = Invoke-Case $mutant[0] $sources
    if ($result.exit -ne 1 -or $result.checks -ne $baseline.checks -or
        $result.failures -le 0 -or $result.text.Contains('UNEXPECTED') -or
        !$result.text.Contains('FAIL ' + $mutant[4])) {
        throw "Mutation not caught completely: $($mutant[0])`n$($result.text)"
    }
    Write-Host "MUTATION-CAUGHT $($mutant[0])"
    $k2Partial = $result | Select-Object name, exit, checks, failures
    $script:k2PartialResults.Add($k2Partial)
    $k2Partial
}
Set-K2Text (Join-Path $out 'clock-provider.json') ($clockHits | ConvertTo-Json -Depth 4) 'clock-provider-conversion' 'Sync-ClockProviderFile'
foreach ($input in $apiInputs) {
    if ((Get-FileHash -LiteralPath $input.source).Hash -ne $input.sha256) {
        throw "Smoke API assembly changed during verification: $($input.source)"
    }
}
$k2Ledger = $manifest
$receipt = Invoke-K2Fence 'PASS' '' $k2Ledger $k2OrigField $k2OrigHash $k2DerivedField $k2DerivedHash
if ($null -eq $receipt) { throw 'Final fence did not write its receipt' }
if (-not $receipt.receiptWritten) { Write-Host ('K2 RECEIPT-REFUSED ' + ((@($receipt.problems)) -join '; ')); throw 'Final fence receipt was refused' }
if (@($receipt.problems).Count -ne 0) { throw ('FINAL FENCE problems: ' + (@($receipt.problems) -join '; ')) }
if (@($receipt.drift).Count -ne 0) { throw ('FINAL FENCE drift: ' + (@($receipt.drift) -join '; ')) }
if (@($receipt.liveProcesses).Count -ne 0) { throw ('FINAL FENCE live processes: ' + (@($receipt.liveProcesses) -join ',')) }
if (-not $receipt.cleanup -or $receipt.cleanup.status -ne 'DONE') { throw ('FINAL FENCE cleanup missing or not DONE: ' + [string]$receipt.cleanup.status + ' ' + [string]$receipt.cleanup.reason) }
if (@(@($receipt.artifacts) | Where-Object { $_.stage -notin @('completed', 'leftover', 'partial', 'superseded') -or -not $_.genId -or $_.completedBy -cne $_.genId }).Count -ne 0) { throw 'FINAL FENCE generation credentials incomplete (intent/unknown/mismatched)' }
$k2Status = 'PASS'
Set-K2Text (Join-Path $out 'result.json') ([pscustomobject]@{ status='PASS'; checks=$baseline.checks; mutants=@($results);
    integrationChecks=$integrationChecks;
    realApiCompile=$true; nativeUnityExecution=$false; productBuilt=$false;
    formalPluginDeployed=$false } | ConvertTo-Json -Depth 5) 'result-json' 'case-transform'
"CANNONBALROG-SMOKE-EVIDENCE $out"
