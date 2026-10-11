<#
Offline opcode-reachability gate.  No build, no deploy, no game launch: it reads src/*.cs as text.

Every opcode declared as `const byte Msg*` is a message type that must be dispatched by one of the three
packet chains:

  * src/EtgMultiplayerMod.cs     -> HandleWorldPacket(byte[], PeerHandle)          (host side)
  * src/EtgMultiplayerWorld.cs   -> HandleClientWorldPacket(byte[], PeerHandle)    (client side)
  * src/EtgMultiplayerSession.cs -> control domain (hello / roster / slot / floor / heartbeat)

A type that clears the two inbound gates (IsCompletePacket's shape check and IsWorldPayload's allow-list)
but matches no branch in those chains falls off the end of the `else if` chain and is dropped silently:
the feature looks wired and is dead end to end.  That is the defect shape this gate catches - it is the
complement of tests/test_r2_contracts.ps1's scope-drift gate, which only checks run/floor consistency and
therefore cannot tell "registered but never routed" from "registered and routed".

Two fidelity rules, both load bearing:

  * Declarations are normalised BY VALUE.  `const byte Alias = SomeWire.MsgReal;` (18 such declarations
    today) is resolved transitively to `MsgReal`'s value, so a chain that dispatches the alias counts as
    coverage for the underlying value - while a chain that dispatches a *different* class's message with
    the same simple name does not mask it (`MsgState` is declared four times with four distinct values:
    0x91 JammedRules, 0x93 LordOfTheJammedRules, 0x97 ShrineRules, 0x9E CompanionsWire).
  * Comments and string literals are blanked before matching, so a type name mentioned only in a comment
    is not mistaken for a dispatch.

Exit code is non-zero if and only if at least one declared opcode is unreachable (or a domain token cannot
be resolved to a declaration at all, which means the gate lost the ability to judge, not that the tree is
clean).  -SelfTest additionally mutates a temporary copy under %TEMP% and asserts the gate turns red: the
repository tree itself is never written to.

Since P1.3 this gate also guards src/EtgMultiplayerTransportPolicy.cs - the opcode -> channel/delivery/lane
table that P3 will send from (plan 9.2/9.3).  That file is pure data until P3, so the gate is what keeps it
attached to reality: the live classification must equal the pre-migration sets value for value, each live
row's trailing `// Msg*` name must be declared with the same value, each table row must name a real declared
opcode (unique, never the world envelope), lane count/weights and the channel->lane map must match the plan,
the delivery kind must respect the plan's rules, and the set of rows that deliberately target a different
channel than the live classification must equal the pinned audit list.  Any of those failing prints
OPCODE_REACHABILITY_POLICY_FAIL and makes the gate red; the same mutation self-test covers it.

  powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1 -Detailed
  powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1 -SelfTest -Detailed
#>
param(
    [string]$SourceDirectory = '',
    [switch]$Detailed,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0

# verbatim string | regular/interpolated string | char literal | line comment | block comment
# Alternation order matters: a leftmost match starting at the opening quote or `//` swallows the rest,
# so a `//` inside a string is not read as a comment and a `"` inside a comment is not read as a string.
$Script:BlankPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?s)@"(?:[^"]|"")*"' +
    '|\$?"(?:[^"\\\n]|\\.)*"' +
    "|'(?:[^'\\\n]|\\.)*'" +
    '|//[^\n]*' +
    '|/\*.*?\*/')

$Script:DeclPattern = [System.Text.RegularExpressions.Regex]::new(
    'const byte ([A-Za-z_][A-Za-z0-9_]*)\s*=\s*([^;\n]+);')

# `== Name` | `== Cls.Name` | `case Name:` | `case Cls.Name:`
$Script:TokenPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?:==\s*|\bcase\s+)(?:([A-Za-z_][A-Za-z0-9_]*)\.)?(Msg[A-Za-z0-9_]*|Message)\b')

# dispatch by literal value (`case 0x96:`) is a legitimate branch too
$Script:HexTokenPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?:==\s*|\bcase\s+)0[xX]([0-9A-Fa-f]{1,2})\b')

$Script:ClassPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?:class|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)')

function Get-BlankedText {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return '' }
    $evaluator = [System.Text.RegularExpressions.MatchEvaluator] {
        param($match)
        return ($match.Value -replace '[^\n]', ' ')
    }
    return $Script:BlankPattern.Replace($Text, $evaluator)
}

function Get-LineStarts {
    param([string]$Text)
    $starts = New-Object 'System.Collections.Generic.List[int]'
    $starts.Add(0)
    foreach ($m in $Script:LineFeedPattern.Matches($Text)) { $starts.Add($m.Index + 1) }
    return ,$starts
}

function Get-LineNumber {
    param($LineStarts, [int]$Offset)
    $lo = 0
    $hi = $LineStarts.Count - 1
    while ($lo -lt $hi) {
        # [int] casts round-half-to-even, which can leave $mid == $hi and spin forever; floor explicitly.
        $mid = [int][Math]::Floor(($lo + $hi) / 2)
        if ($LineStarts[$mid + 1] -le $Offset) { $lo = $mid + 1 } else { $hi = $mid }
    }
    return $lo + 1
}

function Get-BraceIndex {
    param([string]$Text)
    $opens = New-Object 'System.Collections.Generic.List[int]'
    $closes = @{}
    $stack = New-Object 'System.Collections.Generic.Stack[int]'
    foreach ($m in $Script:BracePattern.Matches($Text)) {
        if ($m.Value -eq '{') { $stack.Push($m.Index); $opens.Add($m.Index) }
        elseif ($stack.Count -gt 0) { $closes[$stack.Pop()] = $m.Index }
    }
    return [pscustomobject]@{ opens = $opens; closes = $closes }
}

function Get-ClassRanges {
    param([string]$Text, $BraceIndex)
    $ranges = New-Object 'System.Collections.Generic.List[object]'
    foreach ($m in $Script:ClassPattern.Matches($Text)) {
        $open = -1
        foreach ($p in $BraceIndex.opens) { if ($p -gt $m.Index) { $open = $p; break } }
        if ($open -lt 0 -or -not $BraceIndex.closes.ContainsKey($open)) { continue }
        $ranges.Add([pscustomobject]@{
            name = $m.Groups[1].Value
            start = [int]$open
            end = [int]$BraceIndex.closes[$open]
        })
    }
    return ,$ranges
}

function Get-EnclosingClass {
    param($Ranges, [int]$Offset, [string]$Fallback)
    $best = $null
    foreach ($r in $Ranges) {
        if ($r.start -lt $Offset -and $Offset -lt $r.end) {
            if ($null -eq $best -or ($r.start -ge $best.start -and $r.end -le $best.end)) { $best = $r }
        }
    }
    if ($null -ne $best) { return $best.name }
    return $Fallback
}

function Get-OpcodeSymbolKey {
    param($Symbols, [string]$ContextClass, [string]$Reference)
    if ([string]::IsNullOrEmpty($Reference)) { return $null }
    if ($Reference.Contains('.')) {
        if ($Symbols.ContainsKey($Reference)) { return $Reference }
        return $null
    }
    $scoped = $ContextClass + '.' + $Reference
    if ($Symbols.ContainsKey($scoped)) { return $scoped }
    $hits = @($Symbols.Keys | Where-Object { $_.EndsWith('.' + $Reference, [StringComparison]::Ordinal) })
    if ($hits.Count -eq 1) { return [string]$hits[0] }
    return $null
}

function Resolve-OpcodeReference {
    param($Symbols, [string]$ContextClass, [string]$Reference)
    $key = Get-OpcodeSymbolKey -Symbols $Symbols -ContextClass $ContextClass -Reference $Reference
    if ($null -eq $key) { return $null }
    return [int]$Symbols[$key].value
}

function Invoke-OpcodeReachabilityCheck {
    param([string]$Root)

    $domainSpecs = @(
        [pscustomobject]@{ file = 'EtgMultiplayerMod.cs';     signature = 'private\s+void\s+HandleWorldPacket\s*\(\s*byte\[\]\s+data\s*,\s*PeerHandle\s+from\s*\)'; label = 'HandleWorldPacket' }
        [pscustomobject]@{ file = 'EtgMultiplayerWorld.cs';   signature = 'private\s+void\s+HandleClientWorldPacket\s*\(\s*byte\[\]\s+packet\s*,\s*PeerHandle\s+source\s*\)'; label = 'HandleClientWorldPacket' }
        [pscustomobject]@{ file = 'EtgMultiplayerSession.cs'; signature = ''; label = 'control-domain (whole file)' }
    )

    $docs = @{}
    foreach ($path in @(Get-ChildItem -LiteralPath $Root -Filter '*.cs' -File | Sort-Object Name)) {
        $raw = [IO.File]::ReadAllText($path.FullName)
        if ($raw.Length -gt 0 -and $raw[0] -eq [char]0xFEFF) { $raw = $raw.Substring(1) }
        $isDomain = @($domainSpecs | Where-Object { $_.file -eq $path.Name }).Count -gt 0
        if (-not $isDomain -and $raw -notmatch 'const byte (?:Msg|Message\s*=)') { continue }
        $clean = Get-BlankedText $raw
        $doc = [pscustomobject]@{
            name = $path.Name
            clean = $clean
            lines = (Get-LineStarts $raw)
            braces = (Get-BraceIndex $clean)
            ranges = $null
            defaultClass = $path.BaseName
        }
        $doc.ranges = Get-ClassRanges $clean $doc.braces
        if ($doc.ranges.Count -gt 0) { $doc.defaultClass = $doc.ranges[0].name }
        $docs[$path.Name] = $doc
    }

    # ---- declarations, including the alias form `= SomeWire.MsgReal` -------------------------------
    $declarations = New-Object 'System.Collections.Generic.List[object]'
    foreach ($key in @($docs.Keys | Sort-Object)) {
        $doc = $docs[$key]
        foreach ($m in $Script:DeclPattern.Matches($doc.clean)) {
            $symbol = $m.Groups[1].Value
            if (-not $symbol.StartsWith('Msg') -and $symbol -ne 'Message') { continue }
            $rhs = $m.Groups[2].Value.Trim()
            $value = $null
            $base = ''
            if ($rhs -match '^0[xX]([0-9A-Fa-f]{1,4})$') { $value = [Convert]::ToInt32($Matches[1], 16) }
            elseif ($rhs -match '^([0-9]{1,3})$') { $value = [int]$Matches[1] }
            elseif ($rhs -match '^(?:([A-Za-z_][A-Za-z0-9_]*)\.)?(Msg[A-Za-z0-9_]*|Message)$') {
                $base = if ($Matches[1]) { $Matches[1] + '.' + $Matches[2] } else { $Matches[2] }
            }
            else {
                throw ("unrecognised opcode initializer: " + $doc.name + ":" + (Get-LineNumber $doc.lines $m.Index) + " " + $symbol + " = " + $rhs)
            }
            $declarations.Add([pscustomobject]@{
                file = $doc.name
                line = (Get-LineNumber $doc.lines $m.Index)
                name = $symbol
                className = (Get-EnclosingClass $doc.ranges $m.Index $doc.defaultClass)
                value = $value
                aliasBase = $base
            })
        }
    }
    if ($declarations.Count -eq 0) { throw "no 'const byte Msg*' declarations found under $Root" }

    # ---- value symbol table: literals first, then alias closure ------------------------------------
    $symbols = @{}
    foreach ($d in $declarations) {
        if ($null -eq $d.value) { continue }
        $symbols[$d.className + '.' + $d.name] = [pscustomobject]@{ value = [int]$d.value; kind = 'literal' }
    }
    $pending = New-Object 'System.Collections.Generic.List[object]'
    foreach ($d in $declarations) { if ($null -eq $d.value) { $pending.Add($d) } }
    for ($pass = 0; $pass -lt 8 -and $pending.Count -gt 0; $pass++) {
        $next = New-Object 'System.Collections.Generic.List[object]'
        foreach ($d in $pending) {
            $resolved = Resolve-OpcodeReference -Symbols $symbols -ContextClass $d.className -Reference $d.aliasBase
            if ($null -eq $resolved) { $next.Add($d); continue }
            $d.value = [int]$resolved
            $symbols[$d.className + '.' + $d.name] = [pscustomobject]@{ value = [int]$resolved; kind = ('alias->' + $d.aliasBase) }
        }
        if ($next.Count -eq $pending.Count) { break }
        $pending = $next
    }
    $unresolvedAliases = New-Object 'System.Collections.Generic.List[object]'
    foreach ($d in $pending) { $unresolvedAliases.Add($d) }

    # ---- reachable domain: the three chain bodies --------------------------------------------------
    $domains = New-Object 'System.Collections.Generic.List[object]'
    foreach ($spec in $domainSpecs) {
        if (-not $docs.ContainsKey($spec.file)) { throw ("dispatch chain file not found under " + $Root + ": " + $spec.file) }
        $doc = $docs[$spec.file]
        $start = 0
        $end = $doc.clean.Length - 1
        if ($spec.signature) {
            $m = [regex]::Match($doc.clean, $spec.signature)
            if (-not $m.Success) { throw ("dispatch chain signature not found in " + $spec.file + ": " + $spec.signature) }
            $open = -1
            foreach ($p in $doc.braces.opens) { if ($p -gt $m.Index) { $open = $p; break } }
            if ($open -lt 0 -or -not $doc.braces.closes.ContainsKey($open)) { throw ("unbalanced dispatch body in " + $spec.file) }
            $start = [int]$open
            $end = [int]$doc.braces.closes[$open]
        }
        $domains.Add([pscustomobject]@{
            file = $spec.file
            label = $spec.label
            start = $start
            end = $end
            startLine = (Get-LineNumber $doc.lines $start)
            endLine = (Get-LineNumber $doc.lines $end)
        })
    }

    $evidence = @{}
    $unresolvedTokens = New-Object 'System.Collections.Generic.List[object]'
    $tokenCount = 0
    foreach ($domain in $domains) {
        $doc = $docs[$domain.file]
        $text = $doc.clean.Substring($domain.start, $domain.end - $domain.start + 1)
        foreach ($m in $Script:TokenPattern.Matches($text)) {
            $tokenCount++
            $absolute = $domain.start + $m.Index
            $reference = if ($m.Groups[1].Value) { $m.Groups[1].Value + '.' + $m.Groups[2].Value } else { $m.Groups[2].Value }
            $contextClass = Get-EnclosingClass $doc.ranges $absolute $doc.defaultClass
            $key = Get-OpcodeSymbolKey -Symbols $symbols -ContextClass $contextClass -Reference $reference
            $isAlias = ($null -ne $key) -and ($symbols[$key].kind -ne 'literal')
            $site = [pscustomobject]@{
                file = $domain.file
                line = (Get-LineNumber $doc.lines $absolute)
                symbol = $m.Groups[2].Value
                reference = $reference
                isAlias = $isAlias
            }
            if ($null -eq $key) { $unresolvedTokens.Add($site); continue }
            $value = [int]$symbols[$key].value
            if (-not $evidence.ContainsKey([int]$value)) { $evidence[[int]$value] = New-Object 'System.Collections.Generic.List[object]' }
            $evidence[[int]$value].Add($site)
        }
        foreach ($m in $Script:HexTokenPattern.Matches($text)) {
            $tokenCount++
            $value = [Convert]::ToInt32($m.Groups[1].Value, 16)
            if (-not $evidence.ContainsKey($value)) { $evidence[$value] = New-Object 'System.Collections.Generic.List[object]' }
            $evidence[$value].Add([pscustomobject]@{
                file = $domain.file
                line = (Get-LineNumber $doc.lines ($domain.start + $m.Index))
                symbol = ('0x' + $m.Groups[1].Value)
                reference = ('0x' + $m.Groups[1].Value)
                isAlias = $false
            })
        }
    }

    # ---- declared values vs reachable values -------------------------------------------------------
    $declaredValues = @{}
    foreach ($d in $declarations) {
        if ($null -eq $d.value) { continue }
        $v = [int]$d.value
        if (-not $declaredValues.ContainsKey($v)) { $declaredValues[$v] = New-Object 'System.Collections.Generic.List[object]' }
        $declaredValues[$v].Add($d)
    }
    $unreachable = New-Object 'System.Collections.Generic.List[object]'
    foreach ($v in @($declaredValues.Keys | Sort-Object)) {
        if ($evidence.ContainsKey([int]$v)) { continue }
        $unreachable.Add([pscustomobject]@{ value = [int]$v; declarations = $declaredValues[[int]$v] })
    }

    return [pscustomobject]@{
        root = $Root
        domains = $domains
        declarations = $declarations
        declaredValues = $declaredValues
        evidence = $evidence
        unreachable = $unreachable
        unresolvedAliases = $unresolvedAliases
        unresolvedTokens = $unresolvedTokens
        tokenCount = $tokenCount
    }
}

function Write-OpcodeReachabilityReport {
    param($Result, [switch]$Detailed)

    Write-Output 'OPCODE_REACHABILITY_DOMAINS'
    foreach ($d in $Result.domains) {
        Write-Output ('  ' + $d.label.PadRight(34) + ' ' + $d.file + ':' + $d.startLine + '-' + $d.endLine)
    }
    $pairs = $Result.declarations.Count
    $aliasCount = @($Result.declarations | Where-Object { $_.aliasBase }).Count
    $values = $Result.declaredValues.Count
    Write-Output ('OPCODE_REACHABILITY_DECLARED pairs=' + $pairs + ' values=' + $values + ' aliases=' + $aliasCount + ' domainTokens=' + $Result.tokenCount)

    foreach ($a in $Result.unresolvedAliases) {
        Write-Output ('OPCODE_REACHABILITY_ALIAS_UNRESOLVED ' + $a.file + ':' + $a.line + ' ' + $a.name + ' = ' + $a.aliasBase)
    }
    foreach ($t in $Result.unresolvedTokens) {
        Write-Output ('OPCODE_REACHABILITY_TOKEN_UNRESOLVED ' + $t.file + ':' + $t.line + ' ' + $t.reference)
    }
    foreach ($u in $Result.unreachable) {
        $names = @($u.declarations | ForEach-Object { $_.className + '.' + $_.name + ' (' + $_.file + ':' + $_.line + ')' }) -join ', '
        Write-Output ('OPCODE_REACHABILITY_UNREACHABLE 0x' + ([int]$u.value).ToString('x2') + ' ' + $names)
    }
    if ($Detailed) {
        foreach ($v in @($Result.declaredValues.Keys | Sort-Object)) {
            $v = [int]$v
            $names = @($Result.declaredValues[$v] | ForEach-Object {
                $text = $_.className + '.' + $_.name
                if ($_.aliasBase) { $text += ' = ' + $_.aliasBase }
                $text + ' @' + $_.file + ':' + $_.line
            }) -join ' ; '
            $sites = $Result.evidence[$v]
            if ($null -eq $sites) { $sites = @() }
            if ($sites.Count -eq 0) {
                Write-Output ('  0x' + $v.ToString('x2') + ' UNREACHABLE ' + $names)
                continue
            }
            $hit = @($sites | ForEach-Object { $_.reference + ' @' + $_.file + ':' + $_.line }) -join ' , '
            Write-Output ('  0x' + $v.ToString('x2') + ' reachable ' + $names + ' <- ' + $hit + ' (sites=' + $sites.Count + ')')
        }
    }
    Write-Output ('OPCODE_REACHABILITY declared=' + $pairs + ' values=' + $values + ' reachable=' + ($values - $Result.unreachable.Count) + ' unreachable=' + $Result.unreachable.Count + ' domains=' + $Result.domains.Count)
}

# --------------------------------------------------------------------------------------------------
# Transport policy table (plan 9.2/9.3).  src/EtgMultiplayerTransportPolicy.cs is the one table that
# P3 will send from, and right now it is data with no runtime consumer: exactly the shape that rots.
# This section keeps it honest while it waits:
#
#   * the live table (`LiveChannelFor`) must stay the pre-migration classification, value for value, so
#     P1.3 cannot change which channel a message travels on by accident; every live row carries the
#     message name in a trailing comment, and that name must be declared as `const byte Msg*` with a
#     value equal to the row's literal - so the table cannot drift away from the code it describes;
#   * every table row must name a real declared opcode value, values must be unique, no row may exist
#     for the world envelope (the envelope is stripped before classification), lane count/weights and
#     the channel->lane map must match the plan's numbers, the delivery kind must respect the plan's
#     rules (Bulk keeps buffered Reliable, Control never takes plain Reliable, State stays
#     UnreliableNoDelay, bare Unreliable is not used at all), and the rows that deliberately target a
#     different channel than the live classification must be exactly the pinned list - that list is the
#     P3 audit checklist, so changing it has to be a deliberate edit here.
$Script:PolicyLiveRowPattern = [System.Text.RegularExpressions.Regex]::new(
    'innerType\s*==\s*0[xX]([0-9A-Fa-f]{1,2})\s*\)?\s*//\s*(Msg[A-Za-z0-9_]*)')

$Script:PolicyReturnPattern = [System.Text.RegularExpressions.Regex]::new(
    'return\s+ChannelId\.([A-Za-z]+)\s*;')

$Script:PolicyRowPattern = [System.Text.RegularExpressions.Regex]::new(
    '^\s*Row\(0[xX]([0-9A-Fa-f]{1,2}),\s*ChannelId\.([A-Za-z]+),\s*DeliveryKind\.([A-Za-z]+),\s*TransportPolicySource\.([A-Za-z]+)\)\s*,\s*//\s*(Msg[A-Za-z0-9_]*|[A-Za-z_][A-Za-z0-9_]*\.Message)')

$Script:PolicyLaneCasePattern = [System.Text.RegularExpressions.Regex]::new(
    'case\s+ChannelId\.([A-Za-z]+)\s*:\s*return\s+TransportLane\.([A-Za-z]+)\s*;')

$Script:PolicyLaneWeightsPattern = [System.Text.RegularExpressions.Regex]::new(
    'LaneWeights\s*=\s*new\s+ushort\[\]\s*\{\s*([0-9]+)\s*,\s*([0-9]+)\s*,\s*([0-9]+)\s*,\s*([0-9]+)\s*\}')

$Script:PolicyLaneCountPattern = [System.Text.RegularExpressions.Regex]::new(
    'LaneCount\s*=\s*([0-9]+)\s*;')

function Invoke-TransportPolicyCheck {
    param([string]$Root, $Reachability)

    $reasons = New-Object 'System.Collections.Generic.List[string]'
    $rows = New-Object 'System.Collections.Generic.List[object]'
    $liveRows = New-Object 'System.Collections.Generic.List[object]'
    $deltas = New-Object 'System.Collections.Generic.List[object]'
    $planned = New-Object 'System.Collections.Generic.List[object]'
    $declaredCount = 0
    if ($null -ne $Reachability -and $null -ne $Reachability.declaredValues) { $declaredCount = $Reachability.declaredValues.Count }
    $empty = [pscustomobject]@{
        rows = $rows; liveRows = $liveRows; deltas = $deltas; planned = $planned
        auditedCount = 0; declaredCount = $declaredCount; reasons = $reasons
    }

    $path = Join-Path $Root 'EtgMultiplayerTransportPolicy.cs'
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        $reasons.Add('policy-file-missing ' + $path)
        return $empty
    }
    $raw = [IO.File]::ReadAllText($path)
    if ($raw.Length -gt 0 -and $raw[0] -eq [char]0xFEFF) { $raw = $raw.Substring(1) }
    $lines = [IO.File]::ReadAllLines($path)

    # ---- live classification: group the `innerType == 0xNN // Msg*` rows by the `return` that ends them
    $liveStart = -1
    $liveEnd = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($liveStart -lt 0 -and $lines[$i].Contains('LiveChannelFor(byte innerType)')) { $liveStart = $i; continue }
        if ($liveStart -ge 0 -and $lines[$i] -match '^\s*return\s+ChannelId\.Event\s*;') { $liveEnd = $i; break }
    }
    if ($liveStart -lt 0 -or $liveEnd -lt 0) {
        $reasons.Add('policy-live-body-missing LiveChannelFor(byte innerType) .. return ChannelId.Event;')
    }
    else {
        $pending = New-Object 'System.Collections.Generic.List[object]'
        for ($i = $liveStart; $i -le $liveEnd; $i++) {
            $line = $lines[$i]
            if ($line -match '^\s*//') { continue }
            $rowMatch = $Script:PolicyLiveRowPattern.Match($line)
            if ($rowMatch.Success) {
                $pending.Add([pscustomobject]@{
                    line = ($i + 1)
                    value = [Convert]::ToInt32($rowMatch.Groups[1].Value, 16)
                    name = $rowMatch.Groups[2].Value
                })
                continue
            }
            if ($line -match 'innerType\s*==') {
                # A live row without its name comment: the drift check below cannot judge it, so say so.
                $reasons.Add('policy-live-row ' + 'EtgMultiplayerTransportPolicy.cs:' + ($i + 1) + ' has no "// Msg*" comment: ' + $line.Trim())
            }
            $setMatch = $Script:PolicyReturnPattern.Match($line)
            if ($setMatch.Success) {
                foreach ($p in $pending) {
                    $liveRows.Add([pscustomobject]@{
                        set = $setMatch.Groups[1].Value; value = $p.value; name = $p.name; line = $p.line
                    })
                }
                $pending.Clear()
            }
        }
        foreach ($p in $pending) {
            $reasons.Add('policy-live-row-unassigned 0x' + $p.value.ToString('x2') + ' ' + $p.name + ' at line ' + $p.line)
        }
    }

    # Pinned live classification: the pre-migration sets, exactly as src/EtgMultiplayerMod.cs had them.
    $expectedLive = @{
        State = @(0x01, 0x10, 0x30, 0x35, 0x79)
        Bulk = @(0x0E, 0x4D, 0x4E, 0x4F)
        Control = @(0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0xA5, 0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xAB)
    }
    foreach ($duplicate in @($liveRows | Group-Object value | Where-Object { $_.Count -gt 1 })) {
        $reasons.Add('policy-live-duplicate 0x' + ([int]$duplicate.Name).ToString('x2') + ' classified ' + $duplicate.Count + ' times')
    }
    foreach ($set in @('State', 'Bulk', 'Control')) {
        $actual = @($liveRows | Where-Object { $_.set -eq $set } | ForEach-Object { [int]$_.value } | Sort-Object -Unique)
        $want = @($expectedLive[$set] | Sort-Object -Unique)
        if (($actual -join ',') -ne ($want -join ',')) {
            $actualText = (($actual | ForEach-Object { '0x' + $_.ToString('x2') }) -join ',')
            $wantText = (($want | ForEach-Object { '0x' + $_.ToString('x2') }) -join ',')
            $reasons.Add('policy-live-set ' + $set + ' is ' + $actualText + ' but the pre-migration classification was ' + $wantText)
        }
    }

    $declaredByName = @{}
    foreach ($d in $Reachability.declarations) {
        if ($null -eq $d.value) { continue }
        if (-not $declaredByName.ContainsKey($d.name)) { $declaredByName[$d.name] = New-Object 'System.Collections.Generic.List[int]' }
        $declaredByName[$d.name].Add([int]$d.value)
    }
    foreach ($row in $liveRows) {
        if (-not $declaredByName.ContainsKey($row.name)) {
            $reasons.Add('policy-live-name ' + $row.name + ' (line ' + $row.line + ') is not declared as a const byte Msg* under src')
            continue
        }
        $values = @($declaredByName[$row.name])
        if (-not ($values -contains [int]$row.value)) {
            $declaredText = (@($values | ForEach-Object { $_.ToString('x2') }) -join '/')
            $reasons.Add('policy-live-drift 0x' + ([int]$row.value).ToString('x2') + ' // ' + $row.name + ' but ' + $row.name + ' is declared 0x' + $declaredText)
        }
    }

    # ---- the target table rows -------------------------------------------------------------------
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $m = $Script:PolicyRowPattern.Match($lines[$i])
        if ($m.Success) {
            $rows.Add([pscustomobject]@{
                line = ($i + 1)
                value = [Convert]::ToInt32($m.Groups[1].Value, 16)
                channel = $m.Groups[2].Value
                delivery = $m.Groups[3].Value
                source = $m.Groups[4].Value
                name = $m.Groups[5].Value
            })
            continue
        }
        if ($lines[$i] -match '^\s*Row\(0[xX]') {
            $reasons.Add('policy-row-shape EtgMultiplayerTransportPolicy.cs:' + ($i + 1) + ' ' + $lines[$i].Trim())
        }
    }
    if ($rows.Count -eq 0) { $reasons.Add('policy-table-empty no Row(0xNN, ...) entries found') }

    $envelopeValues = @()
    if ($declaredByName.ContainsKey('MsgWorldEnvelope')) { $envelopeValues = @($declaredByName['MsgWorldEnvelope']) }
    $seen = @{}
    foreach ($row in $rows) {
        $value = [int]$row.value
        if (-not $Reachability.declaredValues.ContainsKey($value)) {
            $reasons.Add('policy-ghost 0x' + $value.ToString('x2') + ' ' + $row.name + ' is not a declared opcode value')
        }
        if ($seen.ContainsKey($value)) {
            $reasons.Add('policy-duplicate 0x' + $value.ToString('x2') + ' at line ' + $row.line + ' and line ' + $seen[$value].line)
        }
        else { $seen[$value] = $row }
        if ($envelopeValues -contains $value) {
            $reasons.Add('policy-envelope-row 0x' + $value.ToString('x2') + ' ' + $row.name + ' classifies the envelope, which is stripped before InnerTypeOf')
        }
        if ($row.delivery -eq 'Unreliable') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' uses bare Unreliable; plan 9.5 lists it as unused')
        }
        if ($row.channel -eq 'Bulk' -and $row.delivery -ne 'Reliable') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is Bulk/' + $row.delivery + '; bulk transactions keep buffered Reliable')
        }
        if ($row.channel -eq 'Control' -and $row.delivery -eq 'Reliable') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is Control/Reliable; control traffic must not wait on Nagle')
        }
        if ($row.channel -eq 'State' -and $row.delivery -ne 'UnreliableNoDelay') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is State/' + $row.delivery + '; state snapshots stay UnreliableNoDelay')
        }
        # B5 is an expiring visual observation with application redundancy and deduplication,
        # not a transaction. Keep this exception bound to its declared wire symbol.
        $expiringVisual = $value -eq 0xB5 -and $row.name -eq 'EnemyExplosionWire.Message' -and
            @($Reachability.declarations | Where-Object {
                $_.className -eq 'EnemyExplosionWire' -and $_.name -eq 'Message' -and $_.value -eq $value
            }).Count -eq 1 -and
            $row.delivery -eq 'UnreliableNoDelay' -and $row.source -eq 'Audited'
        if ($row.channel -eq 'Event' -and ($row.delivery -eq 'Unreliable' -or $row.delivery -eq 'UnreliableNoDelay') -and -not $expiringVisual) {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is Event/' + $row.delivery + '; events carry application transactions')
        }
        if (@('Audited', 'Planned') -notcontains $row.source) {
            $reasons.Add('policy-source 0x' + $value.ToString('x2') + ' has source ' + $row.source)
        }
    }

    # ---- P3 coverage: every declared opcode except the envelope needs a row ------------------------
    # The envelope is the one value that must NOT be classified (it is stripped before InnerTypeOf), so
    # 130 declared values leave exactly 129 rows.  While the table was still growing this was an
    # informational count; P3 closes it, and a declared opcode without a policy is now a hard failure -
    # the send boundary would have to reject real traffic it cannot classify.
    $covered = @{}
    foreach ($row in $rows) { $covered[[int]$row.value] = $true }
    $missingRows = New-Object 'System.Collections.Generic.List[string]'
    foreach ($key in @($Reachability.declaredValues.Keys | Sort-Object)) {
        if ($envelopeValues -contains $key) { continue }
        if (-not $covered.ContainsKey([int]$key)) { $missingRows.Add('0x' + ([int]$key).ToString('x2')) }
    }
    if ($missingRows.Count -gt 0) {
        $reasons.Add('policy-coverage ' + $missingRows.Count + ' declared opcodes have no row: ' +
            ($missingRows -join ','))
    }

    foreach ($lane in @(
        [pscustomobject]@{ channel = 'State'; lane = 'State' }
        [pscustomobject]@{ channel = 'Control'; lane = 'Control' }
        [pscustomobject]@{ channel = 'Event'; lane = 'Event' }
        [pscustomobject]@{ channel = 'Bulk'; lane = 'Bulk' }
    )) {
        $caseMatch = $null
        foreach ($m in $Script:PolicyLaneCasePattern.Matches($raw)) {
            if ($m.Groups[1].Value -ne $lane.channel) { continue }
            $caseMatch = $m
            break
        }
        if ($null -eq $caseMatch) {
            $reasons.Add('policy-lane-map-missing ' + $lane.channel + ' has no case in LaneOf')
            continue
        }
        if ($caseMatch.Groups[2].Value -ne $lane.lane) {
            $reasons.Add('policy-lane-map ' + $lane.channel + ' -> ' + $caseMatch.Groups[2].Value + ' but the plan gives it ' + $lane.lane)
        }
    }
    $weights = $Script:PolicyLaneWeightsPattern.Match($raw)
    if (-not $weights.Success) { $reasons.Add('policy-lane-weights-missing LaneWeights literal not found') }
    elseif (($weights.Groups[1].Value + ',' + $weights.Groups[2].Value + ',' + $weights.Groups[3].Value + ',' + $weights.Groups[4].Value) -ne '4,8,4,1') {
        $reasons.Add('policy-lane-weights changed: ' + $weights.Value.Trim())
    }
    $laneCount = $Script:PolicyLaneCountPattern.Match($raw)
    if (-not $laneCount.Success -or $laneCount.Groups[1].Value -ne '4') {
        $reasons.Add('policy-lane-count changed: ' + $laneCount.Value.Trim())
    }

    # ---- live vs target: the pinned P3 audit list ------------------------------------------------
    $liveByValue = @{}
    foreach ($row in $liveRows) { $liveByValue[[int]$row.value] = $row.set }
    foreach ($row in @($rows | Sort-Object value)) {
        $live = 'Event'
        if ($liveByValue.ContainsKey([int]$row.value)) { $live = [string]$liveByValue[[int]$row.value] }
        if ($live -ne $row.channel) {
            $deltas.Add([pscustomobject]@{
                value = [int]$row.value; live = $live; target = $row.channel; source = $row.source; name = $row.name
            })
        }
    }
    $expectedDeltas = @{
        0x0B = 'Control'; 0x0C = 'Control'; 0x0D = 'Control'; 0x14 = 'Control'; 0x16 = 'Control'
        0x19 = 'Control'; 0x49 = 'Control'; 0x7E = 'Control'; 0x83 = 'Control'; 0x86 = 'Control'
        0xAE = 'Control'; 0x17 = 'Bulk'; 0x4B = 'Bulk'; 0x4C = 'Bulk'; 0x7B = 'State'
        # Existing revisions 84/86/87 author complete replaceable enemy warning snapshots.
        0xB0 = 'State'; 0xB1 = 'State'; 0xB2 = 'State'
        # Protocol 94: bounded, retryable NPC journal fragments share the existing Bulk lane.
        0xB3 = 'Bulk'; 0xB4 = 'Bulk'
        # Protocol 97: complete, replaceable native intro-eye observations.
        0xB6 = 'State'
        # Protocol 107: complete, replaceable native Gull corpse/crow observations.
        0xB7 = 'State'
        # R87: periodic replaceable room lighting and atomic visual snapshots.
        # Incomplete chunks never draw; newer sequences replace lost snapshots.
        0xB8 = 'State'; 0xB9 = 'State'; 0xBA = 'State'; 0xBB = 'State'; 0xBC = 'State'
        # Cannonbalrog smoke is an atomic, expiring visual snapshot, not a transaction.
        0xBD = 'State'
        0xBE = 'State'
        # P3 审计定版（§9.3 覆盖面补齐，2026-09-28）：下面 37 条是 61 个"迁移前靠 Event 兜底"的 opcode 里
        # 审计后**故意**改到别的 lane 的那些（其余 24 个维持 Event）。判据逐条记在
        # docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md：改到 State 的必须有周期/变化重发或
        # revision 门控（丢了由下一份覆盖），改到 Control 的是请求/裁决/权威发布（可靠 + 高优先级）。
        0x12 = 'Control'; 0x15 = 'Control'; 0x46 = 'Control'; 0x47 = 'Control'; 0x50 = 'Control'
        0x54 = 'Control'; 0x62 = 'Control'; 0x63 = 'Control'; 0x8C = 'Control'; 0x98 = 'Control'
        0x99 = 'Control'; 0x9A = 'Control'; 0x9B = 'Control'; 0xA0 = 'Control'; 0xA1 = 'Control'
        0xA2 = 'Control'; 0xA3 = 'Control'
        0x22 = 'State'; 0x34 = 'State'; 0x45 = 'State'; 0x60 = 'State'; 0x70 = 'State'
        0x71 = 'State'; 0x74 = 'State'; 0x7D = 'State'; 0x81 = 'State'; 0x82 = 'State'
        0x87 = 'State'; 0x8B = 'State'; 0x8D = 'State'; 0x8E = 'State'; 0x91 = 'State'
        0x93 = 'State'; 0x95 = 'State'; 0x9E = 'State'; 0xAC = 'State'; 0xAD = 'State'; 0xAF = 'State'
    }
    foreach ($value in @($expectedDeltas.Keys | Sort-Object)) {
        $hit = @($deltas | Where-Object { [int]$_.value -eq [int]$value })
        if ($hit.Count -eq 0) {
            $reasons.Add('policy-delta-list 0x' + ([int]$value).ToString('x2') + ' no longer switches to ' + $expectedDeltas[$value] + ' under the target table')
            continue
        }
        if ($hit[0].target -ne $expectedDeltas[$value]) {
            $reasons.Add('policy-delta-list 0x' + ([int]$value).ToString('x2') + ' targets ' + $hit[0].target + ' but the audit list says ' + $expectedDeltas[$value])
        }
    }
    foreach ($delta in $deltas) {
        if (-not $expectedDeltas.ContainsKey([int]$delta.value)) {
            $reasons.Add('policy-delta-list 0x' + ([int]$delta.value).ToString('x2') + ' moved from ' + $delta.live + ' to ' + $delta.target + ' without being added to the audit list')
        }
    }
    foreach ($row in $rows) { if ($row.source -eq 'Planned') { $planned.Add($row) } }

    return [pscustomobject]@{
        rows = $rows
        liveRows = $liveRows
        deltas = $deltas
        planned = $planned
        auditedCount = ($rows.Count - $planned.Count)
        declaredCount = $declaredCount
        reasons = $reasons
    }
}

function Write-TransportPolicyReport {
    param($Result, [switch]$Detailed)

    $bySet = @{ State = 0; Control = 0; Event = 0; Bulk = 0 }
    foreach ($row in $Result.liveRows) { $bySet[[string]$row.set] = $bySet[[string]$row.set] + 1 }
    # Event has no explicit live rows: it is the fallback of the pre-migration chain, so it is counted as 0
    # here and the total is what matters.
    $liveText = 'Control:' + $bySet['Control'] + '/State:' + $bySet['State'] + '/Bulk:' + $bySet['Bulk'] + '/Event:fallback'
    $summary = 'OPCODE_REACHABILITY_POLICY rows=' + $Result.rows.Count + ' audited=' + $Result.auditedCount +
        ' planned=' + $Result.planned.Count + ' deltas=' + $Result.deltas.Count + ' live=' + $liveText +
        ' liveRows=' + $Result.liveRows.Count + ' reasons=' + $Result.reasons.Count
    Write-Output $summary
    # Informational: how much of the declared opcode space still has no target policy.  Not a failure -
    # P3 shrinks this number row by row - but it must never grow unnoticed.
    $coverage = 'OPCODE_REACHABILITY_POLICY_COVERAGE declared=' + $Result.declaredCount + ' classified=' + $Result.rows.Count +
        ' unclassified=' + ($Result.declaredCount - $Result.rows.Count)
    Write-Output $coverage
    if ($Detailed) {
        foreach ($row in @($Result.rows | Sort-Object value)) {
            $rowText = '  0x' + ([int]$row.value).ToString('x2') + ' ' + ([string]$row.channel).PadRight(8) +
                ([string]$row.delivery).PadRight(18) + ([string]$row.source).PadRight(8) + $row.name +
                ' @EtgMultiplayerTransportPolicy.cs:' + $row.line
            Write-Output $rowText
        }
    }
    foreach ($delta in @($Result.deltas | Sort-Object value)) {
        $deltaText = 'OPCODE_REACHABILITY_POLICY_DELTA 0x' + ([int]$delta.value).ToString('x2') + ' live=' + $delta.live +
            ' target=' + $delta.target + ' source=' + $delta.source + ' ' + $delta.name
        Write-Output $deltaText
    }
    foreach ($row in @($Result.planned | Sort-Object value)) {
        $plannedText = 'OPCODE_REACHABILITY_POLICY_PLANNED 0x' + ([int]$row.value).ToString('x2') + ' target=' + $row.channel +
            '/' + $row.delivery + ' ' + $row.name + ' (needs the P3 opcode audit)'
        Write-Output $plannedText
    }
    foreach ($reason in $Result.reasons) {
        Write-Output ('OPCODE_REACHABILITY_POLICY_FAIL ' + $reason)
    }
}

# --------------------------------------------------------------------------------------------------
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$srcRoot = [IO.Path]::GetFullPath($SourceDirectory)
if (-not (Test-Path -LiteralPath $srcRoot -PathType Container)) { throw "source directory not found: $srcRoot" }

$Script:LineFeedPattern = [System.Text.RegularExpressions.Regex]::new("`n")
$Script:BracePattern = [System.Text.RegularExpressions.Regex]::new('[{}]')

$baseline = Invoke-OpcodeReachabilityCheck -Root $srcRoot
Write-OpcodeReachabilityReport -Result $baseline -Detailed:$Detailed

$policy = Invoke-TransportPolicyCheck -Root $srcRoot -Reachability $baseline
Write-TransportPolicyReport -Result $policy -Detailed:$Detailed

$failures = $baseline.unreachable.Count + $baseline.unresolvedAliases.Count + $baseline.unresolvedTokens.Count + $policy.reasons.Count

if ($SelfTest) {
    # Mutation control: a temporary copy under %TEMP% loses one dispatch branch, and the gate must go red
    # for exactly that opcode.  The repository tree is never written to.
    $tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('opcode-reachability-selftest-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $null = New-Item -ItemType Directory -Path $tempRoot
    try {
        Get-ChildItem -LiteralPath $srcRoot -Filter '*.cs' -File | Copy-Item -Destination $tempRoot
        $target = $null
        $targetSite = $null
        foreach ($v in @($baseline.evidence.Keys | Sort-Object)) {
            $sites = $baseline.evidence[$v]
            if ($null -eq $sites) { continue }
            if ($sites.Count -ne 1) { continue }
            $site = $sites[0]
            if (-not $site.isAlias) { continue }   # prefer an alias-only branch: it also proves value normalisation
            $lineText = ([IO.File]::ReadAllLines((Join-Path $tempRoot $site.file)))[$site.line - 1]
            if ($Script:BracePattern.Matches($lineText).Count -gt 0) {
                $openCount = @($Script:BracePattern.Matches($lineText) | Where-Object { $_.Value -eq '{' }).Count
                $closeCount = @($Script:BracePattern.Matches($lineText) | Where-Object { $_.Value -eq '}' }).Count
                if ($openCount -ne $closeCount) { continue }
            }
            $target = [int]$v
            $targetSite = $site
            break
        }
        if ($null -eq $target) { throw 'self-test: no single-site alias branch available to remove' }

        $targetPath = Join-Path $tempRoot $targetSite.file
        $rawText = [IO.File]::ReadAllText($targetPath)
        $newline = if ($rawText.Contains("`r`n")) { "`r`n" } else { "`n" }
        $lines = New-Object 'System.Collections.Generic.List[string]'
        foreach ($line in [IO.File]::ReadAllLines($targetPath)) { $lines.Add($line) }
        $removed = $lines[$targetSite.line - 1]
        $lines.RemoveAt($targetSite.line - 1)
        [IO.File]::WriteAllText($targetPath, ($lines -join $newline) + $newline, (New-Object System.Text.UTF8Encoding($false)))

        $mutated = Invoke-OpcodeReachabilityCheck -Root $tempRoot
        Write-OpcodeReachabilityReport -Result $mutated -Detailed:$Detailed

        $mutatedUnreachable = @($mutated.unreachable | ForEach-Object { [int]$_.value })
        $mutatedExit = if ($mutatedUnreachable.Count -gt 0 -or $mutated.unresolvedAliases.Count -gt 0 -or $mutated.unresolvedTokens.Count -gt 0) { 1 } else { 0 }
        $caught = ($mutatedUnreachable.Count -eq 1 -and $mutatedUnreachable[0] -eq $target)
        $surgical = ($mutated.declarations.Count -eq $baseline.declarations.Count) -and ($mutated.tokenCount -eq ($baseline.tokenCount - 1))
        Write-Output ('OPCODE_REACHABILITY_MUTATION removed=' + $targetSite.file + ':' + $targetSite.line + ' 0x' + $target.ToString('x2') + ' "' + $removed.Trim() + '"')
        Write-Output ('OPCODE_REACHABILITY_SELFTEST baseline_unreachable=' + $baseline.unreachable.Count + ' baseline_exit=' + $(if ($failures -gt 0) { 1 } else { 0 }) + ' mutated_unreachable=' + $mutatedUnreachable.Count + ' mutated_exit=' + $mutatedExit + ' caught=' + $caught + ' surgical=' + $surgical)
        if (-not $caught -or -not $surgical) { $failures++ }

        # Policy mutation control: one live classification row gets an opcode value that no declaration
        # backs - the "table drifted away from the code it describes" defect.  The gate must name it.
        $policyPath = Join-Path $tempRoot 'EtgMultiplayerTransportPolicy.cs'
        $policyText = [IO.File]::ReadAllText($policyPath)
        $driftedText = $policyText -replace 'innerType == 0x79\)', 'innerType == 0x7A)'
        if ($driftedText -eq $policyText) { throw 'self-test: no live classification row available to drift' }
        [IO.File]::WriteAllText($policyPath, $driftedText, (New-Object System.Text.UTF8Encoding($false)))
        $policyMutated = Invoke-TransportPolicyCheck -Root $tempRoot -Reachability $mutated
        $driftCaught = @($policyMutated.reasons | Where-Object { $_ -like 'policy-live-drift*' }).Count -gt 0
        Write-Output ('OPCODE_REACHABILITY_POLICY_MUTATION baseline_reasons=' + $policy.reasons.Count + ' mutated_reasons=' + $policyMutated.reasons.Count + ' caught=' + $driftCaught)
        if (-not $driftCaught) { $failures++ }

        foreach ($mutation in @(
            @{ label = 'transaction-unreliable'; from = 'Row(0x7C, ChannelId.Event, DeliveryKind.ReliableNoNagle'; to = 'Row(0x7C, ChannelId.Event, DeliveryKind.UnreliableNoDelay' },
            @{ label = 'visual-bare-unreliable'; from = 'Row(0xB5, ChannelId.Event, DeliveryKind.UnreliableNoDelay'; to = 'Row(0xB5, ChannelId.Event, DeliveryKind.Unreliable' },
            @{ label = 'visual-wrong-symbol'; from = '// EnemyExplosionWire.Message:'; to = '// StatueEyeWire.Message:' }
        )) {
            $changed = $policyText.Replace($mutation.from, $mutation.to)
            if ($changed -eq $policyText) { throw ('self-test: missing mutation target ' + $mutation.label) }
            [IO.File]::WriteAllText($policyPath, $changed, (New-Object System.Text.UTF8Encoding($false)))
            $check = Invoke-TransportPolicyCheck -Root $tempRoot -Reachability $baseline
            $caughtDelivery = @($check.reasons | Where-Object { $_ -like 'policy-delivery*' }).Count -gt 0
            Write-Output ('OPCODE_REACHABILITY_POLICY_SELFTEST ' + $mutation.label + ' caught=' + $caughtDelivery)
            if (-not $caughtDelivery) { $failures++ }
        }
    }
    finally {
        $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
        $allowedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
        if ([IO.Path]::GetDirectoryName($resolvedTemp) -ne $allowedParent -or
            [IO.Path]::GetFileName($resolvedTemp) -notmatch '^opcode-reachability-selftest-[0-9a-f]{8}$') {
            throw ('self-test: refusing cleanup outside temporary workspace: ' + $resolvedTemp)
        }
        Remove-Item -LiteralPath $tempRoot -Recurse -Force
    }
}

if ($failures -gt 0) { exit 1 }
exit 0
