#requires -Version 7.0
using namespace System.Management.Automation.Language
using namespace System.Collections.Generic

# #2459: inspect scripts as data only. No dot-sourcing, compiler, fixture files or build outputs.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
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
}

# Use the same gate as the real tree. Never create the simulated subdirectory in src.
$virtual = @('Root.cs', 'Moved/New.cs')
$flat = @($virtual | Where-Object { $_ -notmatch '/' })
$cases = @(
    @{ Want=$virtual; Got=$flat; Error='BUILD_SOURCE_DISCOVERY_GAP flat missing=[Moved/New.cs] extra=[]' }
    @{ Want=$flat; Got=@('Root.cs','ROOT.cs'); Error='BUILD_SOURCE_DUPLICATE flat ROOT.cs' }
    @{ Want=@('Root.cs','Moved/root.cs'); Got=$flat; Error='BUILD_SOURCE_NAME_COLLISION reference Root.cs vs Moved/root.cs' }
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
$flow = @{ $entry = @('$src', '$compileArgs'); $index = @('$SourceFiles', '$inputs') }
$recurse = @{}
$sites = [ordered]@{ TOP=@(); RECURSIVE=@(); FORWARD=@() }
foreach ($file in @((Get-Item -LiteralPath (Join-Path $project $entry))) + $tools) {
    $name = [IO.Path]::GetRelativePath($project,$file.FullName).Replace('\','/')
    $tokens = $errors = $null
    $ast = [Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "Cannot inspect $name at $($errors[0].Extent.StartLineNumber): $($errors[0].Message)" }
    $commands = $ast.FindAll({ param($n) $n -is [CommandAst] }, $true)
    foreach ($cmd in $commands) {
        $site = '{0}:{1}' -f $name,$cmd.Extent.StartLineNumber
        if ($cmd.InvocationOperator -eq [TokenKind]::Ampersand -and $cmd.Extent.Text -match '\bbuild_and_run\.ps1\b') {
            $sites.FORWARD += $site
        }
        if ($cmd.GetCommandName() -notin 'Get-ChildItem','gci','dir','ls','Get-Item','gi') { continue }
        # protect_r1_inputs and sync_implementation also traverse a list of roots including src.
        if ($cmd.Extent.Text -notmatch '\*\.cs\b') {
            $loop = $cmd.Parent
            while ($loop -and !($loop -is [ForEachStatementAst] -and $loop.Condition.Extent.Text -match '\bsrc\b')) {
                $loop = $loop.Parent
            }
            if (!$loop -or !$cmd.Extent.Text.Contains($loop.Variable.Extent.Text)) { continue }
        }
        $flags = @($cmd.CommandElements | Where-Object { $_ -is [CommandParameterAst] } | ForEach-Object ParameterName)
        $deep = $flags -contains 'Recurse'
        $kind = if ($deep) { 'RECURSIVE' } else { 'TOP' }
        if ($cmd.Parent.Extent.Text -match '\|\s*Where-Object\b') { $site += '(filtered)' }
        $sites[$kind] += $site

        # Only model plain directory -> sorted full paths -> compile arguments / index inputs.
        # Reject a changed selector instead of silently comparing two copies of our own glob.
        if (!$flow.ContainsKey($name)) { continue }
        $list, $consumer = $flow[$name]
        $assign = @($ast.FindAll({ param($n) $n -is [AssignmentStatementAst] -and $n.Left.Extent.Text -eq $list }, $true))
        $use = @($ast.FindAll({ param($n) $n -is [AssignmentStatementAst] -and $n.Left.Extent.Text -eq $consumer }, $true))
        $pathPattern = if ($name -eq $entry) { '\(Join-Path\s+\$PSScriptRoot\s+[''"]src[''"]\)' } else { '\$dir\.FullName\b' }
        $pipe = $cmd.Parent.PipelineElements
        if ($recurse.ContainsKey($name) -or $assign.Count -ne 1 -or $use.Count -ne 1 -or
            !$assign[0].Right.Extent.Text.Contains($cmd.Extent.Text) -or
            @($use[0].Right.FindAll({ param($n) $n -is [VariableExpressionAst] -and $n.Extent.Text -eq $list }, $true)).Count -ne 1 -or
            $cmd.Extent.Text -notmatch $pathPattern -or $cmd.Extent.Text -notmatch '-Filter\s+[''"]\*\.cs[''"]' -or
            $flags -notcontains 'File' -or @($flags | Where-Object { $_ -notin 'LiteralPath','Filter','File','Recurse','ErrorAction' }).Count -or
            $pipe.Count -ne 3 -or $pipe[1].GetCommandName() -ne 'Sort-Object' -or
            $pipe[2].Extent.Text -notmatch '^ForEach-Object\s+(FullName|\{\s*\$_\.FullName\s*\})$') {
            throw "Unsupported source selector: $site"
        }
        $recurse[$name] = $deep
    }
}
if (!$recurse.ContainsKey($entry) -or !$recurse.ContainsKey($index)) { throw 'Missing build or source-index selector' }
"AST root=1 tools/*.ps1=$direct nested=$($tools.Count - $direct)"
foreach ($kind in $sites.Keys) { "$kind $($sites[$kind] -join ' ')" }

# Include hidden files in the independent reference so an omitted .cs cannot silently pass.
$all = @(Get-ChildItem -LiteralPath $source -File -Filter '*.cs' -Recurse -Force | ForEach-Object {
    [IO.Path]::GetRelativePath($source,$_.FullName).Replace('\','/')
})
$top = @(Get-ChildItem -LiteralPath $source -File -Filter '*.cs' | ForEach-Object Name)
Assert-Discovery top $all $top
"PATHS top=$($top.Count) recursive=$($all.Count) missing=0 extra=0 duplicates=0 basenameConflicts=0"

# Full-directory C# 5 syntax trees, not the smaller explicit file lists of individual test runners.
# A file under #if can have no active declarations and must still be an input in both modes.
foreach ($dll in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $dll)
}
function Get-ParsedInputs([bool]$deep, [string[]]$defines) {
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols($defines)
    $cancel = [Threading.CancellationToken]::None
    $empty = 0
    $paths = foreach ($file in Get-ChildItem -LiteralPath $source -File -Filter '*.cs' -Recurse:$deep | Sort-Object Name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($file.FullName), $options, $file.FullName, $null, $cancel)
        foreach ($diagnostic in $tree.GetDiagnostics($cancel)) {
            if ($diagnostic.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error) {
                throw "C# 5 syntax error [$defines]: $diagnostic"
            }
        }
        if (!$tree.GetCompilationUnitRoot($cancel).Members.Count) { $empty++ }
        [IO.Path]::GetRelativePath($source,$tree.FilePath).Replace('\','/')
    }
    [pscustomobject]@{ Paths=@($paths); Empty=$empty }
}
$normal = Get-ParsedInputs $recurse[$entry] @()
$offline = Get-ParsedInputs $recurse[$index] @($symbol)
Assert-Discovery build $all $normal.Paths
Assert-Discovery $symbol $normal.Paths $offline.Paths
"C#5_PARSE normal=$($normal.Paths.Count) $symbol=$($offline.Paths.Count) samePaths=true emptyTrees=$($normal.Empty)/$($offline.Empty)"
'STAGE6_16_BUILD_SOURCE_DISCOVERY PASS static-only build=NOT_RUN'
