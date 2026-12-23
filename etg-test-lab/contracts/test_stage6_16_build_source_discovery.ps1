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

$toolDir = Join-Path $project 'tools'
$index = 'tools/test_input_index.ps1'
. (Join-Path $project $index)

# Inspect only the live compiler path. Execute the source, argument and response
# expressions in memory, never the build script, compiler, or response-file writer.
function Invoke-SourceProjection([Ast]$node, [hashtable]$values) {
    $unsafe = $node.FindAll({
        param($n)
        $n -is [AssignmentStatementAst] -or $n -is [InvokeMemberExpressionAst] -or
        $n -is [RedirectionAst] -or $n -is [TypeExpressionAst] -or
        ($n -is [CommandAst] -and ($n.InvocationOperator -ne [TokenKind]::Unknown -or
            $n.GetCommandName() -notin 'Get-EtgmSourceFile','Join-Path','ForEach-Object','Where-Object','Sort-Object','Select-Object'))
    }, $true)
    if ($unsafe.Count) { throw "Cannot safely project compiler inputs: $($unsafe[0].Extent.Text)" }
    foreach ($key in $values.Keys) { Set-Variable -Scope Local -Name $key -Value $values[$key] }
    $expression = $node.Extent.Text
    if ($values.ContainsKey('PSScriptRoot')) {
        $projectionRoot = $values['PSScriptRoot']
        $expression = $expression.Replace('$PSScriptRoot','$projectionRoot')
    }
    . ([scriptblock]::Create($expression))
}

# One discovery result must flow unchanged to compiler args, and one written
# response path must reach the compiler. Analyze intervening writes as AST data;
# never execute unrelated build statements or scriptblocks to derive that flow.
function Assert-UnchangedBuildBinding([Ast]$root, [Ast]$from, [Ast]$to, [string]$name, [string]$role) {
    if ($from.Extent.EndOffset -gt $to.Extent.StartOffset) { throw "BUILD_SOURCE_FLOW $role $name used before assignment" }
    $writes = $root.FindAll({
        param($n)
        if ($n.Extent.StartOffset -lt $from.Extent.EndOffset -or $n.Extent.EndOffset -gt $to.Extent.StartOffset) { return $false }
        $lvalue = if ($n -is [AssignmentStatementAst]) { $n.Left }
                  elseif ($n -is [UnaryExpressionAst] -and $n.TokenKind -in 'PlusPlus','MinusMinus','PostfixPlusPlus','PostfixMinusMinus') { $n.Child }
        if ($lvalue) {
            $variables = @($lvalue.FindAll({ param($v) $v -is [VariableExpressionAst] },$true))
            if ($variables | Where-Object { ($_.VariablePath.UserPath -replace '^(script|local|private):','') -eq $name }) { return $true }
        }
        if ($n -is [CommandAst] -and $n.GetCommandName() -in 'Set-Variable','New-Variable','Clear-Variable','Remove-Variable','sv','nv','clv','rv') {
            return @($n.CommandElements | Where-Object { $_ -is [StringConstantExpressionAst] -and $_.Value -eq $name }).Count -ne 0
        }
        return $false
    },$true)
    if ($writes.Count) { throw "BUILD_SOURCE_REASSIGNED $role variable=$name" }
}


function SourceAssignment($ast, [string]$variable) {
    $match = @($ast.EndBlock.Statements | Where-Object {
        $_ -is [AssignmentStatementAst] -and $_.Left -is [VariableExpressionAst] -and $_.Left.VariablePath.UserPath -eq $variable
    })
    if ($match.Count -ne 1) { throw "Missing or ambiguous compiler input variable: $variable" }
    $match[0]
}

$errors = $null
$build = [Parser]::ParseFile((Join-Path $project 'build_and_run.ps1'), [ref]$null, [ref]$errors)
if ($errors.Count) { throw "Cannot inspect the product build: $($errors[0].Message)" }
$selector = @($build.FindAll({ param($n) $n -is [CommandAst] -and $n.GetCommandName() -eq 'Get-EtgmSourceFile' }, $true))
if ($selector.Count -ne 1) { throw 'Missing or ambiguous product-build source selector' }
$select = $selector[0].Parent
while ($select -and $select -isnot [AssignmentStatementAst]) { $select = $select.Parent }
if ($select.Left -isnot [VariableExpressionAst]) { throw 'No compiler source array' }
$sourceVariable = $select.Left.VariablePath.UserPath

$writers = @($build.FindAll({
    param($n) $n -is [InvokeMemberExpressionAst] -and $n.Static -and $n.Member.Value -eq 'WriteAllLines' -and
        $n.Expression -is [TypeExpressionAst] -and $n.Expression.TypeName.FullName -in 'IO.File','System.IO.File'
}, $true))
if ($writers.Count -ne 1 -or $writers[0].Arguments[0] -isnot [VariableExpressionAst]) { throw 'Missing or ambiguous compiler response writer' }
$responseVariable = $writers[0].Arguments[0].VariablePath.UserPath
$compileResponseArgs = @($build.FindAll({
    param($n) $n -is [ExpandableStringExpressionAst] -and $n.Value.StartsWith('@') -and
        $n.Parent -is [CommandAst] -and $n.Parent.InvocationOperator -eq [TokenKind]::Ampersand -and
        $n.NestedExpressions.Count -eq 1 -and $n.NestedExpressions[0].VariablePath.UserPath -eq $responseVariable
}, $true))
if ($compileResponseArgs.Count -ne 1 -or $compileResponseArgs[0].Parent.Extent.StartOffset -le $writers[0].Extent.EndOffset) {
    throw 'Compiler must consume the written response file'
}
$response = $writers[0].Arguments[1]
$argVariables = @($response.FindAll({ param($n) $n -is [VariableExpressionAst] }, $true) |
    ForEach-Object { $_.VariablePath.UserPath } | Where-Object { $_ -notin '_','PSItem' } | Sort-Object -Unique)
if ($argVariables.Count -ne 1) { throw 'Missing compiler arguments in response writer' }
$argumentVariable = $argVariables[0]
$argumentAssignment = SourceAssignment $build $argumentVariable
if ($select.Parent -isnot [NamedBlockAst] -or $select.Parent -ne $argumentAssignment.Parent) {
    throw 'Compiler source discovery and argument construction must execute in the same script block'
}
Assert-UnchangedBuildBinding $build $select $argumentAssignment $sourceVariable discovery-to-arguments
Assert-UnchangedBuildBinding $build $argumentAssignment $writers[0] $argumentVariable arguments-to-response
Assert-UnchangedBuildBinding $build $writers[0] $compileResponseArgs[0].Parent $responseVariable response-to-compiler
$pathAssignment = SourceAssignment $build $responseVariable
Assert-UnchangedBuildBinding $build $pathAssignment $writers[0] $responseVariable assignment-to-writer
$writtenPath = Invoke-SourceProjection $pathAssignment.Right @{PSScriptRoot=$project}
if ($writtenPath -isnot [string] -or [string]::IsNullOrWhiteSpace($writtenPath)) { throw 'Missing compiler response path' }

function Assert-CompilerResponsePath([Ast]$arg, [string]$variable, [string]$path) {
    $actual = Invoke-SourceProjection $arg @{$variable=$path}
    if (![StringComparer]::Ordinal.Equals("@$path", $actual)) {
        throw "BUILD_RESPONSE_PATH_MISMATCH expected=@$path actual=$actual"
    }
}
Assert-CompilerResponsePath $compileResponseArgs[0] $responseVariable $writtenPath

# The same variable can expand to a different filename in the compiler argument.
$previous = [Parser]::ParseInput(('"@$' + $responseVariable + '.previous"'), [ref]$null, [ref]$null)
$message = ''
try { Assert-CompilerResponsePath $previous.EndBlock.Statements[0] $responseVariable $writtenPath } catch { $message = $_.Exception.Message }
if ($message -cne "BUILD_RESPONSE_PATH_MISMATCH expected=@$writtenPath actual=@$writtenPath.previous") {
    throw "Wrong response-path control failed: $message"
}
"NEGATIVE PASS $message"
$argument = $argumentAssignment.Right

# Exercise the exact source binding guard against the real build AST with one
# additional statement in memory; no product script or source file is changed.
$drop = [string][char]10 + '$' + $sourceVariable + ' = @($' + $sourceVariable + '[0])'
$mutant = [Parser]::ParseInput($build.Extent.Text.Insert($select.Extent.EndOffset,$drop),[ref]$null,[ref]$null)
$mutantSelect = @($mutant.EndBlock.Statements | Where-Object { $_.Extent.StartOffset -eq $select.Extent.StartOffset })
if ($mutantSelect.Count -ne 1) { throw 'Cannot locate discovery in reassignment control' }
$message = ''
try {
    Assert-UnchangedBuildBinding $mutant $mutantSelect[0] (SourceAssignment $mutant $argumentVariable) $sourceVariable discovery-to-arguments
} catch { $message = $_.Exception.Message }
if ($message -cne "BUILD_SOURCE_REASSIGNED discovery-to-arguments variable=$sourceVariable") {
    throw "Compiler-source reassignment control failed: $message"
}
"NEGATIVE PASS $message"

function Assert-CompilerSources([Ast]$arg, [string[]]$expected) {
    $bindings = @{}
    foreach ($v in $arg.FindAll({ param($n) $n -is [VariableExpressionAst] }, $true)) {
        $bindings[$v.VariablePath.UserPath] = @()
    }
    $bindings[$sourceVariable] = $expected
    $arguments = @(Invoke-SourceProjection $arg $bindings)
    $encoded = @(Invoke-SourceProjection $response @{$argumentVariable=$arguments})
    $actual = @($encoded | ForEach-Object { ([string]$_).Trim('"') } | Where-Object { $_ -like '*.cs' })
    Assert-Discovery compiler-arguments $expected $actual
    if ($encoded -notcontains '"-langversion:5"') { throw 'Compiler no longer requests C# 5' }
}

$samplePaths = @('Root.cs', 'Moved/New.cs')
$broken = [Parser]::ParseInput(('@("-langversion:5") + $' + $sourceVariable + '[0]'), [ref]$null, [ref]$null)
$message = ''
try { Assert-CompilerSources $broken.EndBlock.Statements[0] $samplePaths } catch { $message = $_.Exception.Message }
if ($message -cne 'BUILD_SOURCE_DISCOVERY_GAP compiler-arguments missing=[Moved/New.cs] extra=[]') {
    throw "Compiler argument truncation control failed: $message"
}
"NEGATIVE PASS $message"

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
$files = @(Invoke-SourceProjection $select.Right @{PSScriptRoot=$project})
$all = @(Get-Reference $source)
$relative = @($files | ForEach-Object { [IO.Path]::GetRelativePath($source, $_).Replace('\','/') })
Assert-Discovery build $all $relative
Assert-CompilerSources $argument $files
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
