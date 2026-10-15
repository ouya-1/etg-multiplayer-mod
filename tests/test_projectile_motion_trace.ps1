#requires -Version 7.0
# g182 focused regression for tests/RealPlayProjectileMotion.cs.
#
# What runs: the real buffered-collection, limit, failure, row-export and status members are
# extracted verbatim from the source by syntax tree and compiled (C#5) in memory against this
# fixture's explicit stand-ins.  The suite then drives the real source with source objects and
# checks four things: rows are collected and frozen at their sampling instant even after the
# source values move, the trace file is written only at the end path, the published column
# contract is unchanged, and a disabled trace collects and writes nothing.
#
# What this is not: Unity, Harmony execution, the native probe, a frame-time measurement or a
# network run.  The published column contract is a fixed 41-column list carried by the fixture,
# so a renamed or reordered column fails here without depending on any working-tree baseline.
# Type contracts are read from the product sources by syntax tree, not by text scanning.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')).TrimEnd('\') + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh build child.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Reparse output ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$source = Join-Path $PSScriptRoot 'RealPlayProjectileMotion.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileMotionTraceTests.cs'
$worldSource = Join-Path $project 'src/EtgMultiplayerProjectiles.cs'
$shotSource = Join-Path $project 'src/EtgMultiplayerPlayerShots.cs'
$pluginSource = Join-Path $project 'src/EtgMultiplayerMod.cs'
$parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parser $_ }
$paths = @($source, $fixture, $PSCommandPath, (Get-Process -Id $PID).Path, $worldSource, $shotSource,
    $pluginSource) + $parsers
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_; bytes=(Get-Item -LiteralPath $_).Length; sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$null = New-Item -ItemType Directory -Path $Out
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE'; checks=0; failures=@(); passed=@(); testExit=$null
    boundary='实际 Motion 源（缓冲采集/上限/失败/导出/状态成员）在 PS7 普通 CLR 内存执行；Unity、Harmony、原生探针与帧耗时均为替身或未覆盖。'
    powerShell=$PSVersionTable.PSVersion.ToString(); inputsUnchanged=$false
}
$exit = 2

# Field declarations of one named class or struct, as name -> declared type text, read from the
# syntax tree.  Grouped declarators and generic types are the parser's business, not a
# hand-written brace or comma match.
function Get-DeclaredFields {
    param([Microsoft.CodeAnalysis.SyntaxTree]$Tree, [string]$Name)
    $declarations = @($Tree.GetRoot().DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and
        $_.Identifier.ValueText -ceq $Name
    })
    if ($declarations.Count -ne 1) {
        throw "Expected one declaration for $Name, found $($declarations.Count)."
    }
    $fields = [ordered]@{}
    foreach ($field in $declarations[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) {
        $type = $field.Declaration.Type.ToString()
        foreach ($variable in $field.Declaration.Variables) {
            $fields[$variable.Identifier.ValueText] = $type
        }
    }
    return $fields
}

function Add-Check([string]$label, [bool]$ok) {
    $script:result.checks = $script:result.checks + 1
    if ($ok) { $script:result.passed = $script:result.passed + @($label) }
    else { $script:result.failures = $script:result.failures + @($label) }
}

try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($source)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'RealPlayProbe'
    })
    if ($classes.Count -ne 1) { throw 'Expected one RealPlayProbe declaration.' }
    $fields = @('MotionMaximumRows', 'MotionMaximumStates', 'MotionMaximumSeconds',
        'MotionWorldChannel', 'MotionLocalChannel', 'MotionTeammateChannel',
        'MotionWorldPacketPhase', 'MotionPlayerPacketPhase', 'MotionFramePhase',
        'MotionPhases', 'MotionChannels', 'MotionColumns',
        'MotionRow', 'MotionStateHandles', 'MotionShotHandles', 'ProjectileMotionStatus',
        'projectileMotionRows', 'projectileMotionCount', 'projectileMotionOmitted',
        'projectileMotionStart', 'projectileMotionStatusAt', 'projectileMotionStop',
        'projectileMotionError', 'projectileMotionExportError', 'projectileMotionExportRows',
        'projectileMotionExportComplete',
        'motionFields', 'motionStateHandles', 'motionShotHandles', 'motionQueueDelay', 'motionLine')
    $methods = @('ResolveMotionField', 'MotionField', 'MotionStateFor', 'MotionShotFor',
        'MotionPhaseIndex', 'MotionReady', 'MotionLimit', 'MotionNoteError', 'MotionFailure',
        'ObserveProjectileMotionStage', 'ObserveProjectileMotionFrame', 'ObserveProjectileMotionMap',
        'RecordProjectileMotion', 'MotionValue', 'WriteProjectileMotionRow',
        'ExportProjectileMotionTrace', 'WriteProjectileMotionStatus', 'CloseProjectileMotionTrace')
    $inspectOnly = @('InstallProjectileMotionTrace')
    $spans = [Collections.Generic.List[object]]::new()
    $members = [Collections.Generic.List[string]]::new()
    # Case-sensitive: MotionStateHandles (the class) and motionStateHandles (the field) are
    # different members, and a case-insensitive lookup would confuse the two.
    $inspected = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in @($fields + $methods + $inspectOnly)) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -gt 0
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one actual Motion member: $name" }
        $node = $nodes[0]
        $member = $text.Substring($node.Span.Start, $node.Span.Length)
        $inspected[$name] = $member
        if (-not $seen.Add($node.Span.Start)) { continue }
        $spans.Add([ordered]@{member=$name; start=$node.Span.Start; length=$node.Span.Length
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        if ($inspectOnly -contains $name) { continue }
        $members.Add($member)
    }
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM

    # Requirement 1: the trace is one bounded value-type buffer allocated when the trace is
    # enabled, and the observed call formats nothing, builds no line and writes no file.
    Add-Check 'install-preallocates-bounded-row-buffer' `
        ($inspected['InstallProjectileMotionTrace'] -match 'new\s+MotionRow\[MotionMaximumRows\]')
    $record = $inspected['RecordProjectileMotion']
    Add-Check 'observed-call-freezes-into-buffer' `
        ($record -match 'projectileMotionRows\[projectileMotionCount\+\+\]\s*=\s*row;')
    $forbidden = @('MotionValue(', 'WriteLine(', 'StringBuilder', 'new object[', 'motionLine')
    $hit = @($forbidden | Where-Object { $record.Contains($_) })
    Add-Check "observed-call-has-no-formatting-or-file-work-$($hit.Count)" ($hit.Count -eq 0)
    if ($hit.Count -ne 0) { $result.forbiddenInObservedCall = $hit }

    # Requirement 2: the row's own declarations keep the product's field types, so the exported
    # digits cannot drift through a widened or narrowed type.
    $worldTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($worldSource))
    $shotTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($shotSource))
    $wire = Get-DeclaredFields $worldTree 'NetworkProjectile'
    $shotWire = Get-DeclaredFields $shotTree 'PlayerShot'
    foreach ($name in @('id', 'projectile', 'owner', 'kind', 'template', 'module', 'variant', 'flags',
        'position', 'velocity', 'sequence', 'lastPacket', 'receivedAt')) {
        if (-not $wire.Contains($name)) { throw "Product field not found: NetworkProjectile.$name" }
    }
    foreach ($name in @('frame', 'visual', 'replayUntil')) {
        if (-not $shotWire.Contains($name)) { throw "Product field not found: PlayerShot.$name" }
    }
    $pluginText = [IO.File]::ReadAllText($pluginSource)
    $delay = [regex]::Match($pluginText, 'private\s+([\w<>\[\].,]+)\s+currentDatagramQueueDelay\s*;')
    if (-not $delay.Success) { throw 'Product field not found: currentDatagramQueueDelay' }
    $expectedRow = [ordered]@{
        phase='int'; channel='int'; frame='int'; floor='int'; objectId='int'; active='int'
        enabled='int'; rigidbodyEnabled='int'; id=$wire['id']; owner=$wire['owner']; kind=$wire['kind']
        template=$wire['template']; module=$wire['module']; variant=$wire['variant']
        flags=$wire['flags']; sequence=$wire['sequence']; lastPacket=$wire['lastPacket']
        receivedAt=$wire['receivedAt']; replayUntil=$shotWire['replayUntil']
        queueDelay=$delay.Groups[1].Value
        tick='long'; frequency='long'
        unityTime='float'; unscaledTime='float'; deltaTime='float'; unscaledDeltaTime='float'
        braveDeltaTime='float'
        px='float'; py='float'; pz='float'; vx='float'; vy='float'; ax='float'; ay='float'
        az='float'; rvx='float'; rvy='float'; sx='float'; sy='float'; sz='float'
    }
    $actualRow = Get-DeclaredFields (
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)) 'MotionRow'
    $mismatch = [Collections.Generic.List[string]]::new()
    foreach ($name in $expectedRow.Keys) {
        if (-not $actualRow.Contains($name)) { $mismatch.Add("$name=missing(want $($expectedRow[$name]))"); continue }
        if ($actualRow[$name] -cne $expectedRow[$name]) {
            $mismatch.Add("$name=$($actualRow[$name])(want $($expectedRow[$name]))")
        }
    }
    foreach ($name in $actualRow.Keys) { if (-not $expectedRow.Contains($name)) { $mismatch.Add("$name=extra") } }
    Add-Check "row-struct-types-match-product-declarations-$($mismatch.Count)" ($mismatch.Count -eq 0)
    if ($mismatch.Count -ne 0) { $result.rowTypeMismatch = @($mismatch) }
    $result.rowTypes = $actualRow

    # Requirement: the fixture's world and teammate stand-ins declare the product's own types.
    $fixtureText = [IO.File]::ReadAllText($fixture)
    $fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixtureText)
    $fixtureWire = Get-DeclaredFields $fixtureTree 'NetworkProjectile'
    $fixtureShot = Get-DeclaredFields $fixtureTree 'PlayerShot'
    $fixturePlugin = Get-DeclaredFields $fixtureTree 'EtgMultiplayerPlugin'
    $standIn = [Collections.Generic.List[string]]::new()
    foreach ($name in @('id', 'projectile', 'owner', 'kind', 'template', 'module', 'variant', 'flags',
        'position', 'velocity', 'sequence', 'lastPacket', 'receivedAt')) {
        if (-not $fixtureWire.Contains($name)) { $standIn.Add("world.$name=missing"); continue }
        if ($fixtureWire[$name] -cne $wire[$name]) { $standIn.Add("world.$name=$($fixtureWire[$name])(want $($wire[$name]))") }
    }
    foreach ($name in @('frame', 'visual', 'replayUntil')) {
        if (-not $fixtureShot.Contains($name)) { $standIn.Add("teammate.$name=missing"); continue }
        if ($fixtureShot[$name] -cne $shotWire[$name]) { $standIn.Add("teammate.$name=$($fixtureShot[$name])(want $($shotWire[$name]))") }
    }
    if ($fixturePlugin['currentDatagramQueueDelay'] -cne $delay.Groups[1].Value) {
        $standIn.Add("plugin.currentDatagramQueueDelay=$($fixturePlugin['currentDatagramQueueDelay'])(want $($delay.Groups[1].Value))")
    }
    Add-Check "fixture-stand-in-types-match-product-$($standIn.Count)" ($standIn.Count -eq 0)
    if ($standIn.Count -ne 0) { $result.standInMismatch = @($standIn) }
    $result.productTypes = [ordered]@{world=$wire; teammate=$shotWire
        queueDelay=$delay.Groups[1].Value; fixtureWorld=$fixtureWire; fixtureTeammate=$fixtureShot}

    # Published header: the source's own column list must equal the fixed 41-column contract the
    # fixture freezes, name for name and in order.  The contract is carried by the test itself,
    # not read from a working-tree baseline, so it still holds after this change is committed.
    $columnBlock = [regex]::Match($text, '(?s)private static readonly string\[\] MotionColumns = \{(.*?)\};')
    if (-not $columnBlock.Success) { throw 'MotionColumns block not found in the source.' }
    $sourceHeader = [string]::Join("`t", @(
        [regex]::Matches($columnBlock.Groups[1].Value, '"([^"]*)"') | ForEach-Object { $_.Groups[1].Value }))
    $frozen = [regex]::Match($fixtureText, '(?s)private const string PublishedHeader =(.*?);')
    if (-not $frozen.Success) { throw 'PublishedHeader copy not found in the fixture.' }
    $fixtureHeader = [string]::Join('', @(
        [regex]::Matches($frozen.Groups[1].Value, '"([^"]*)"') |
            ForEach-Object { $_.Groups[1].Value })).Replace('\t', "`t")
    $result.headers = [ordered]@{columns=@($sourceHeader.Split("`t")).Count
        sourceEqualsFixture=($sourceHeader -ceq $fixtureHeader)}
    Add-Check 'published-header-equals-frozen-contract' ($sourceHeader -ceq $fixtureHeader)
    Add-Check 'published-header-has-41-columns' (@($fixtureHeader.Split("`t")).Count -eq 41)

    $marker = '/* SOURCE_MEMBERS */'
    if ($fixtureText.IndexOf($marker, [StringComparison]::Ordinal) -lt 0 -or
        $fixtureText.IndexOf($marker, [StringComparison]::Ordinal) -ne
            $fixtureText.LastIndexOf($marker, [StringComparison]::Ordinal)) {
        throw 'Expected one fixture insertion point.'
    }
    $generated = $fixtureText.Replace($marker, [string]::Join("`n", $members))
    $result.extractedSha256 = [Convert]::ToHexString(
        [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($generated)))
    Add-Type -TypeDefinition $generated -CompilerOptions @('/langversion:5', '/warn:0')
    $fixtureRoot = Join-Path $Out 'fixture'
    $null = New-Item -ItemType Directory -Path $fixtureRoot
    $actual = [ProjectileMotionTraceFixture.RealPlayProbe]::Run($fixtureRoot)
    Add-Check 'fixture-suite-executed' ($actual.checks -ge 1)
    $result.checks = $result.checks + $actual.checks
    $result.failures = $result.failures + @($actual.failures)
    $result.passed = $result.passed + @($actual.passed)
    $result.evidence = @($actual.evidence)

    # Published status: collection, ending and an incomplete export are told apart, and the row
    # count in the status is the row count in the file.
    $cases = [ordered]@{
        world = [ordered]@{before='world/status-before-export.json'; after='world/projectile-motion-status.json'
            tsv='world/projectile-motion.tsv'; rows=51; omitted=12; stop='probe-finished'; data=51}
        teammate = [ordered]@{before=$null; after='teammate/projectile-motion-status.json'
            tsv='teammate/projectile-motion.tsv'; rows=4; omitted=0; stop='probe-finished'; data=4}
        rows = [ordered]@{before=$null; after='limit-rows/projectile-motion-status.json'
            tsv='limit-rows/projectile-motion.tsv'; rows=4; omitted=0; stop='row-limit'; data=4}
        time = [ordered]@{before=$null; after='limit-time/projectile-motion-status.json'
            tsv='limit-time/projectile-motion.tsv'; rows=0; omitted=0; stop='time-limit'; data=0}
    }
    $statuses = [ordered]@{}
    foreach ($case in $cases.Keys) {
        $spec = $cases[$case]
        $status = Get-Content -LiteralPath (Join-Path $fixtureRoot $spec.after) -Raw | ConvertFrom-Json
        $statuses[$case] = $status
        Add-Check "$case-status-rows" ($status.rows -eq $spec.rows -and $status.exportRows -eq $spec.rows)
        Add-Check "$case-status-omitted-states" ($status.omittedStates -eq $spec.omitted)
        Add-Check "$case-status-stop" ($status.stop -ceq $spec.stop)
        Add-Check "$case-status-export-complete" ($status.exportComplete -eq $true -and $status.failed -eq $false)
        Add-Check "$case-status-limits" ($status.maximumRows -eq 100000 -and $status.maximumStatesPerStage -eq 24 -and
            $status.maximumSeconds -eq 90)
        $data = @(Get-Content -LiteralPath (Join-Path $fixtureRoot $spec.tsv)).Count - 1
        Add-Check "$case-file-row-count" ($data -eq $spec.data -and $data -eq $status.rows)
        Add-Check "$case-no-error-file" (-not (Test-Path -LiteralPath (Join-Path $fixtureRoot "$($spec.after -replace 'projectile-motion-status.json$','projectile-motion-error.txt')")))
    }
    $collecting = Get-Content -LiteralPath (Join-Path $fixtureRoot $cases.world.before) -Raw | ConvertFrom-Json
    $statuses['world-before-export'] = $collecting
    Add-Check 'collecting-status-is-not-a-finished-export' ($collecting.exportComplete -eq $false -and
        $collecting.exportRows -eq 0 -and $collecting.stop -ceq 'recording' -and $collecting.failed -eq $false)
    Add-Check 'collecting-status-rows-are-this-run-rows' ($collecting.rows -eq 51)
    $result.statuses = $statuses
    Add-Check 'disabled-case-wrote-no-artifacts' `
        (-not (Test-Path -LiteralPath (Join-Path $fixtureRoot 'disabled/projectile-motion.tsv')))
    if ($result.failures.Count -eq 0) { $exit = 0 }
    $result.testExit = $exit
    $result.status = if ($exit -eq 0) { 'PASS_OFFLINE' } else { 'FAIL_REGRESSION' }
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.ToString()
    $exit = 2
} finally {
    try {
        foreach ($input in $inputs) {
            if ((Get-Item -LiteralPath $input.path).Length -ne $input.bytes -or
                (Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw "Input drift: $($input.path)" }
        }
        $result.inputsUnchanged = $true
    } catch {
        $result.status = 'FAIL_INPUT_DRIFT'
        $result.error = $_.Exception.Message
        $exit = 2
    }
    $bytes = [long]((Get-ChildItem -LiteralPath $Out -Recurse -File | Measure-Object Length -Sum).Sum)
    $result.cleanup = [ordered]@{
        status='NO_DISPOSABLE_OUTPUTS'; beforeBytes=$bytes; afterBytes=$bytes; removed=@()
        retained='输入身份(JSON)、AST跨度、实际导出 TSV 与状态 JSON、本结果回执；执行代码仅在内存，无CS/EXE副本。字节数不含本回执。'
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
exit $exit
