#requires -Version 7.0
using namespace System.Management.Automation.Language
using namespace System.Collections.Generic

# #2459: inspect builds as data; exercise only the pure path resolver and index. No build or fixture files.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$source = Join-Path $project 'src'
$symbol = 'ETGM_DIFFICULTY_OFFLINE_TEST'

function New-SourceSet([string]$label, [string[]]$paths) {
    $set = [HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $leaves = [Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($path in $paths) {
        if (!$set.Add($path)) { throw "BUILD_SOURCE_DUPLICATE $label $path" }
        $leaf = [IO.Path]::GetFileName($path)
        if (!$leaves.TryAdd($leaf, $path)) {
            throw "BUILD_SOURCE_NAME_COLLISION $label $($leaves[$leaf]) vs $path"
        }
    }
    return ,$set
}

function Assert-Discovery([string]$label, [string[]]$expected, [string[]]$found) {
    $want = New-SourceSet 'reference' $expected
    $have = New-SourceSet $label $found
    if (!$want.Count -or !$want.SetEquals($have)) {
        $missing = @($want | Where-Object { !$have.Contains($_) }) -join ','
        $extra = @($have | Where-Object { !$want.Contains($_) }) -join ','
        throw "BUILD_SOURCE_DISCOVERY_GAP $label missing=[$missing] extra=[$extra]"
    }
    for ($i = 0; $i -lt $expected.Count; $i++) {
        if (![StringComparer]::Ordinal.Equals($expected[$i], $found[$i])) {
            throw "BUILD_SOURCE_ORDER $label at $i expected=$($expected[$i]) got=$($found[$i])"
        }
    }
}

# Use the same gate as the real tree. Never create the simulated subdirectory in src.
$virtual = @('Root.cs', 'Moved/New.cs')
$flat = @($virtual | Where-Object { $_ -notmatch '/' })
$cases = @(
    @{ Want=$virtual; Got=$flat; Error='BUILD_SOURCE_DISCOVERY_GAP flat missing=[Moved/New.cs] extra=[]' }
    @{ Want=$flat; Got=@('Root.cs','ROOT.cs'); Error='BUILD_SOURCE_DUPLICATE flat ROOT.cs' }
    @{ Want=@('Root.cs','Moved/root.cs'); Got=$flat; Error='BUILD_SOURCE_NAME_COLLISION reference Root.cs vs Moved/root.cs' }
    @{ Want=@('Moved/New.cs','Root.cs'); Got=$virtual; Error='BUILD_SOURCE_ORDER flat at 0 expected=Moved/New.cs got=Root.cs' }
)
foreach ($case in $cases) {
    $message = ''
    try { Assert-Discovery flat $case.Want $case.Got } catch { $message = $_.Exception.Message }
    if ($message -cne $case.Error) { throw "Negative control failed: expected '$($case.Error)', got '$message'" }
    "NEGATIVE PASS $message"
}

# Classify each enumeration, not each script: a recursive audit can coexist with a flat build.
$toolDir = Join-Path $project 'tools'
$tools = @(Get-ChildItem -LiteralPath $toolDir -File -Filter '*.ps1' -Recurse -Force | Sort-Object FullName)
$direct = @($tools | Where-Object DirectoryName -eq $toolDir).Count
if (!$direct) { throw 'No tools/*.ps1 to inspect' }
$entry = 'build_and_run.ps1'
$index = 'tools/test_input_index.ps1'
$lobby = 'tools/new_lobby_candidate.ps1'
$audit = 'tools/audit_special_modes_20261205.ps1'
$migration = 'tools/test_track_d_migration.ps1'
$flow = @{ $entry = @('$src', '$compileArgs'); $index = @('$SourceFiles', '$inputs'); $lobby = @('$sourceFiles', '$files') }
# Require all nine specific consumers, not just a recursive command somewhere in each file.
# Match the input root and projection as well as the containing assignment, loop or checkpoint field.
$projectSrc = 'Get-EtgmSourceFile (Join-Path $project ''src'')'
$required = @{
    $entry = @{ '$src' = 'Get-EtgmSourceFile (Join-Path $PSScriptRoot ''src'') | ForEach-Object FullName' }
    $index = @{ '$SourceFiles' = 'Get-EtgmSourceFile $SourceDirectory | ForEach-Object FullName' }
    'tools/build_review_candidate.ps1' = @{ '$sourceFiles' = 'Get-EtgmSourceFile $roots.src | ForEach-Object FullName' }
    $lobby = @{ '$sourceFiles' = $projectSrc }
    $audit = @{ byLeaf = $projectSrc }
    $migration = @{ '$current' = $projectSrc }
    'tools/protect_r1_inputs.ps1' = @{ loop = $projectSrc }
    'tools/sync_implementation.ps1' = @{
        loop = 'Get-EtgmSourceFile $sourceRoot'
        currentSources = $projectSrc + ' | ForEach-Object { Identity $_.FullName }'
        '$sources' = 'Get-EtgmSourceFile $Source | ForEach-Object FullName'
    }
}
# Check the entire source array and its use as a direct operand of the compiler argument list.
# Counting a variable reference alone also accepts a single indexed element.
function Assert-CompileSources([AssignmentStatementAst]$select, [AssignmentStatementAst]$compile) {
    $expected = '@(' + $requiredSelector + ')'
    if (($select.Right.Extent.Text -replace '\s+', ' ') -cne $expected) { throw 'BUILD_SOURCE_SELECTOR_TRUNCATED' }
    $refs = @($compile.Right.FindAll({ param($n) $n -is [VariableExpressionAst] -and $n.Extent.Text -eq '$src' }, $true))
    if ($refs.Count -ne 1) { throw 'BUILD_SOURCE_ARGUMENT_TRUNCATED' }
    $node = $refs[0]
    while ($node.Parent -is [BinaryExpressionAst] -and $node.Parent.Operator -eq [TokenKind]::Plus) {
        $node = $node.Parent
    }
    if ($node -ne $compile.Right.Expression) { throw 'BUILD_SOURCE_ARGUMENT_TRUNCATED' }
}
$requiredSelector = $required[$entry]['$src']
foreach ($control in @(
    @{ Pipe=' | Sort-Object Name -Top 1'; Arg='$src'; Error='BUILD_SOURCE_SELECTOR_TRUNCATED' }
    @{ Pipe=''; Arg='$src[0]'; Error='BUILD_SOURCE_ARGUMENT_TRUNCATED' }
)) {
    $snippet = '$src = @(' + $requiredSelector + $control.Pipe + '); $compileArgs = @("flags") + ' + $control.Arg
    $errors = $null
    $negative = [Parser]::ParseInput($snippet, [ref]$null, [ref]$errors).EndBlock.Statements
    if ($errors.Count) { throw "Invalid source control: $snippet" }
    $message = ''
    try { Assert-CompileSources $negative[0] $negative[1] } catch { $message = $_.Exception.Message }
    if ($message -cne $control.Error) { throw "Negative control failed: $snippet got '$message'" }
    "NEGATIVE PASS $message $snippet"
}

$sites = [ordered]@{ TOP=@(); RECURSIVE=@(); FORWARD=@(); CONSUMERS=@(); VALIDATORS=@() }
foreach ($file in @((Get-Item -LiteralPath (Join-Path $project $entry))) + $tools) {
    $name = [IO.Path]::GetRelativePath($project,$file.FullName).Replace('\','/')
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point in script: $name" }
    $tokens = $errors = $null
    $ast = [Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "Cannot inspect $name at $($errors[0].Extent.StartLineNumber): $($errors[0].Message)" }
    $commands = $ast.FindAll({ param($n) $n -is [CommandAst] }, $true)
    if ($required.ContainsKey($name) -and $name -ne $index) {
        $module = if ($name -eq $entry) { 'tools\test_input_index.ps1' } else { 'test_input_index.ps1' }
        $load = @($commands | Where-Object { $_.InvocationOperator -eq [TokenKind]::Dot -and $_.Extent.Text.Contains($module) })
        if ($load.Count -ne 1) { throw "Missing shared source selector import: $name" }
    }
    foreach ($cmd in $commands) {
        $site = '{0}:{1}' -f $name,$cmd.Extent.StartLineNumber
        if ($cmd.InvocationOperator -eq [TokenKind]::Ampersand -and $cmd.Extent.Text -match '\bbuild_and_run\.ps1\b') {
            $sites.FORWARD += $site
        }
        if ($cmd.GetCommandName() -eq 'Get-EtgmSourceFile') {
            $pipe = $cmd.Parent
            if ($pipe.Parent -is [ForEachStatementAst] -and $name -eq $audit) {
                # This audit indexes nested paths by unique basename; it does not archive files.
                $target = 'byLeaf'
                $map = @($ast.EndBlock.Statements | Where-Object { $_ -is [AssignmentStatementAst] -and $_.Left.Extent.Text -eq '$byLeaf' })
                if ($map.Count -ne 1 -or $map[0].Right.Extent.Text -cne '[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)' -or
                    $pipe.Parent.Variable.Extent.Text -cne '$item' -or
                    ($pipe.Parent.Body.Extent.Text -replace '\s+', ' ') -cne '{ $byLeaf.Add($item.Name, $item.FullName) }') {
                    throw "Audit must map each unique source name to its full path: $site"
                }
            } elseif ($pipe.Parent -is [ForEachStatementAst]) {
                $target = 'loop'
                $body = $pipe.Parent.Body.Extent.Text -replace '\s+', ' '
                $relative = if ($name -eq 'tools/protect_r1_inputs.ps1') {
                    $body.Contains('Archive-Input $file.FullName ([IO.Path]::GetRelativePath($project, $file.FullName))')
                } else {
                    $body.Contains('$target = Join-Path $snapshot ([IO.Path]::GetRelativePath($sourceRoot, $file.FullName))') -and
                    $body.Contains('Copy-Item -LiteralPath $file.FullName -Destination $target')
                }
                if (!$relative) {
                    throw "Source archive must keep subdirectories: $site"
                }
            } else {
                $array = $pipe.Parent.Parent
                $owner = $array.Parent.Parent
                if ($array -isnot [ArrayExpressionAst]) { throw "Expected source array: $site" }
                if ($owner -is [PipelineAst] -and $owner.Parent -is [HashtableAst]) {
                    $target = ($owner.Parent.KeyValuePairs | Where-Object { $_.Item2 -eq $owner }).Item1.Value
                } elseif ($owner -is [AssignmentStatementAst]) {
                    $target = $owner.Left.Extent.Text
                } else { throw "Unsupported source consumer: $site" }
            }
            if (!$required.ContainsKey($name) -or $required[$name][$target] -cne ($pipe.Extent.Text -replace '\s+', ' ')) {
                throw "Unexpected source selector: $site $target"
            }
            $required[$name].Remove($target)
            if ($name -eq $migration) { $sites.VALIDATORS += $site }
            else { $sites.CONSUMERS += $site }
            continue
        }
        if ($cmd.GetCommandName() -notin 'Get-ChildItem','gci','dir','ls','Get-Item','gi') { continue }
        # Generic audit loops can include src without using a literal *.cs glob.
        if ($cmd.Extent.Text -notmatch '\*\.cs\b') {
            $loop = $cmd.Parent
            while ($loop -and !($loop -is [ForEachStatementAst] -and $loop.Condition.Extent.Text -match '\bsrc\b')) {
                $loop = $loop.Parent
            }
            if (!$loop -or !$cmd.Extent.Text.Contains($loop.Variable.Extent.Text)) { continue }
        }
        $flags = @($cmd.CommandElements | Where-Object { $_ -is [CommandParameterAst] -and !$_.Argument } | ForEach-Object ParameterName)
        $deep = $flags -contains 'Recurse'
        if ($name -eq $index -and ($cmd.Parent.PipelineElements.Count -ne 1 -or
            $flags -notcontains 'File' -or $flags -notcontains 'Force' -or
            $cmd.Extent.Text -notmatch '-LiteralPath\s+\$dir\.FullName\b' -or
            $cmd.Extent.Text -notmatch '-Filter\s+[''"]\*\.cs[''"]' -or $cmd.Extent.Text -match '-(Depth|FollowSymlink)\b')) {
            throw "Unsupported recursive source selector: $site"
        }
        $kind = if ($deep) { 'RECURSIVE' } else { 'TOP' }
        if ($cmd.Parent.Extent.Text -match '\|\s*Where-Object\b') { $site += '(filtered)' }
        $sites[$kind] += $site
    }
    if ($flow.ContainsKey($name)) {
        $list, $consumer = $flow[$name]
        $assign = @($ast.FindAll({ param($n) $n -is [AssignmentStatementAst] -and $n.Left.Extent.Text -eq $list }, $true))
        $use = @($ast.FindAll({ param($n) $n -is [AssignmentStatementAst] -and $n.Left.Extent.Text -eq $consumer }, $true))
        if ($assign.Count -ne 1 -or $use.Count -ne 1 -or
            @($use[0].Right.FindAll({ param($n) $n -is [VariableExpressionAst] -and $n.Extent.Text -eq $list }, $true)).Count -ne 1) {
            throw "Broken source flow in $name from $list to $consumer"
        }
        if ($name -eq $entry) { Assert-CompileSources $assign[0] $use[0] }
        if ($name -eq $lobby) {
            if ($assign[0].Right.Extent.Text -cne ('@(' + $projectSrc + ')') -or
                $use[0].Right.Expression.SubExpression.Statements[0].Extent.Text -cne '$sourceFiles') {
                throw 'Lobby must reuse the complete recursive list'
            }
            # Only run the filename resolver, never the candidate's DLL checks, hashing or output.
            $resolver = @($ast.EndBlock.Statements | Where-Object { $_ -is [FunctionDefinitionAst] -and $_.Name -eq 'Resolve-LobbySource' })
            if ($resolver.Count -ne 1) { throw 'Missing unique lobby source resolver' }
            $resolve = $resolver[0].Body.GetScriptBlock()
            $moved = @([IO.FileInfo]::new((Join-Path $source 'Net/EtgMultiplayerProtocol.cs'))
                       [IO.FileInfo]::new((Join-Path $source 'Session/EtgMultiplayerRecoveryState.cs')))
            foreach ($field in 'protocolText','recoveryText') {
                $inputFile = if ($field -eq 'protocolText') { $moved[0] } else { $moved[1] }
                $leaf = $inputFile.Name
                $read = @($ast.EndBlock.Statements | Where-Object { $_ -is [AssignmentStatementAst] -and $_.Left.Extent.Text -eq ('$' + $field) })
                $expect = 'Get-Content -LiteralPath (Resolve-LobbySource $sourceFiles ''' + $leaf + ''') -Raw'
                if ($read.Count -ne 1 -or $read[0].Right.Extent.Text -cne $expect -or
                    (& $resolve $moved $leaf) -cne $inputFile.FullName) { throw "Lobby nested source lost: $leaf" }
                foreach ($count in 0,2) {
                    $probe = if ($count) { $moved + [IO.FileInfo]::new((Join-Path $source $leaf)) }
                             else { $moved | Where-Object Name -ne $leaf }
                    $message = ''
                    try { $null = & $resolve $probe $leaf } catch { $message = $_.Exception.Message }
                    if ($message -cne "Expected one $leaf in src, found $count") { throw "Lobby ambiguity control failed: $leaf count=$count" }
                }
                "NEGATIVE PASS lobby moved=$leaf missing+duplicate rejected"
            }
        }
    }
}
foreach ($name in $required.Keys) {
    if ($required[$name].Count) { throw "Missing source consumers in $name - $($required[$name].Keys -join ',')" }
}
if ($sites.TOP.Count) { throw "Flat source selector: $($sites.TOP -join ' ')" }
if (@($sites.RECURSIVE | Where-Object { $_.StartsWith($index + ':') }).Count -ne 1) { throw 'Missing recursive index selector' }
foreach ($wrapper in 'tools/build_and_run.ps1','tools/build_and_verify.ps1') {
    if (!$sites.FORWARD.Where({ $_.StartsWith($wrapper + ':') }).Count) { throw "Missing build forwarder $wrapper" }
}
"AST root=1 tools/*.ps1=$direct nested=$($tools.Count - $direct)"
foreach ($kind in $sites.Keys) { "$kind $($sites[$kind] -join ' ')" }

# Independent .NET walk, including hidden sources and excluding reparse points.
function Get-Reference([string]$dir) {
    $options = [IO.EnumerationOptions]::new()
    $options.RecurseSubdirectories = $true
    $options.AttributesToSkip = [IO.FileAttributes]::ReparsePoint
    $options.IgnoreInaccessible = $false
    $options.MatchCasing = [IO.MatchCasing]::CaseInsensitive
    [string[]]$paths = @(foreach ($path in [IO.Directory]::EnumerateFiles($dir, '*.cs', $options)) {
        [IO.Path]::GetRelativePath($dir, $path).Replace('\','/')
    })
    Get-ReferenceOrder $paths
}

# Independent component-based keys, with the original physical paths as values.
function Get-ReferenceOrder([string[]]$paths) {
    [string[]]$keys = @(foreach ($path in $paths) {
        $parts = $path.Split('/')
        if ($parts.Count -eq 4 -and $parts[0] -ceq 'Gameplay' -and $parts[1] -ceq 'ItemsAndOther') {
            'Gameplay/ItemsAndOther/' + $parts[3]
        } else { $path }
    })
    [Array]::Sort($keys, $paths, [StringComparer]::Ordinal)
    $paths
}

. (Join-Path $project $index)
# Memory-only T3 fixtures. The physical theme order is deliberately opposite to the leaf order.
$items = 'Gameplay/ItemsAndOther'
$goop = "$items/EtgMultiplayerGoop.cs"
$themed = "$items/Goop/EtgMultiplayerGoop.cs"
$other = "$items/EtgMultiplayerNext.cs"
$before = @($goop, $other)
$after = @($themed, "$items/Ammo/EtgMultiplayerNext.cs")
foreach ($layout in @($before, $after)) {
    $sample = @([IO.FileInfo]::new((Join-Path $source $layout[1]))
                [IO.FileInfo]::new((Join-Path $source $layout[0])))
    $ordered = @(Sort-EtgmSourceFile $source $sample)
    $physical = @($ordered | ForEach-Object { [IO.Path]::GetRelativePath($source, $_.FullName).Replace('\','/') })
    Assert-Discovery T3 $layout $physical
    Assert-Discovery referenceT3 $layout @(Get-ReferenceOrder $physical)
}
$dup = [IO.FileInfo]::new((Join-Path $source "$items/Other/etgmultiplayergoop.cs"))
$message = ''
try { $null = Sort-EtgmSourceFile $source ($sample + $dup) } catch { $message = $_.Exception.Message }
if ($message -cne 'Duplicate source leaf: etgmultiplayergoop.cs') { throw "T3 duplicate control failed: $message" }
"NEGATIVE PASS T3 $message"
$message = ''
try { Assert-Discovery T3 $after @($after[1], $after[0]) } catch { $message = $_.Exception.Message }
if ($message -cne "BUILD_SOURCE_ORDER T3 at 0 expected=$themed got=$($after[1])") { throw "T3 order control failed: $message" }
"NEGATIVE PASS $message"
# Exercise the actual selector on the existing nested tools tree even when src is still flat.
# Read only file names here; never compile tools as product sources.
$probe = @(Get-EtgmSourceFile $toolDir | ForEach-Object { [IO.Path]::GetRelativePath($toolDir, $_.FullName).Replace('\','/') })
# The tool tree keeps its ordinary relative-path order.
if (![Linq.Enumerable]::SequenceEqual([string[]]$probe, [string[]]@(Get-Reference $toolDir), [StringComparer]::Ordinal)) {
    throw 'Nested source discovery or ordinal order failed on tools'
}
$files = @(Get-EtgmSourceFile $source | ForEach-Object FullName)
$all = @(Get-Reference $source)
$relative = @($files | ForEach-Object { [IO.Path]::GetRelativePath($source, $_).Replace('\','/') })
Assert-Discovery build $all $relative
$nested = @($all -match '/').Count
"PATHS top=$($all.Count - $nested) recursive=$($all.Count) missing=0 extra=0 duplicates=0 basenameConflicts=0"
"ORDER ordinal nested=$nested probeNested=$(@($probe -match '/').Count) T3=logical physicalPaths=true"

# Roslyn parses the build's exact list and independently indexes the source directory with the offline symbol.
# Empty conditional trees still count as inputs. New-TestInputIndex rejects syntax errors before returning.
function Get-ParsedInputs([hashtable]$spec) {
    $model = New-TestInputIndex @spec
    $empty = 0
    $paths = foreach ($tree in $model.Compilation.SyntaxTrees) {
        if ($tree.Options.LanguageVersion -ne [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5 -or
            ($tree.Options.PreprocessorSymbolNames -join ',') -cne ($spec.Defines -join ',')) {
            throw "Incorrect C# parse settings: $($tree.FilePath)"
        }
        if (!$tree.GetCompilationUnitRoot([Threading.CancellationToken]::None).Members.Count) { $empty++ }
        [IO.Path]::GetRelativePath($source,$tree.FilePath).Replace('\','/')
    }
    [pscustomobject]@{ Paths=@($paths); Empty=$empty }
}
$normal = Get-ParsedInputs @{ SourceFiles=$files; Defines=@() }
$offline = Get-ParsedInputs @{ SourceDirectory=$source; Defines=@($symbol) }
Assert-Discovery normal $all $normal.Paths
Assert-Discovery $symbol $normal.Paths $offline.Paths
"C#5_PARSE normal=$($normal.Paths.Count) $symbol=$($offline.Paths.Count) samePaths=true emptyTrees=$($normal.Empty)/$($offline.Empty)"
'STAGE6_16_BUILD_SOURCE_DISCOVERY PASS static-only build=NOT_RUN'
