<#
.SYNOPSIS
    Private-candidate build review using the current project compile rules (issue #414).

.DESCRIPTION
    Reuses the authoritative BuildOnly rules declared by build_and_run.ps1 - the compiler path,
    the compile flags, the references and the PNG resource rule - but resolves them through
    the PowerShell AST of the entry (real assignments and the real csc invocation), not through
    a text search. Every output - response file, candidate, logs - goes into a fresh GUID
    directory under %TEMP%, optionally named by -OutputDirectory. The shared build output,
    the shared response file, BepInEx\plugins,
    saves and configuration are never written.

    A successful compile is a build qualification only: not native acceptance, not a runtime
    test, not a deployment.

.PARAMETER PlanOnly
    Validate build inputs and AST compile rules only; never invoke the compiler.

.PARAMETER RetainCandidate
    Retain the successfully compiled DLL beside result.json in the private output directory
    after safe compile-directory cleanup. Refused with -PlanOnly.

.PARAMETER OutputDirectory
    An exclusively owned directory under %TEMP% that must not already exist. The default is
    a fresh GUID directory. Compile scratch files are removed; the report remains here.

.PARAMETER SourceDirectory
    Optional source directory, such as another review worktree's src. All .cs files are
    enumerated once here; entry rules, resources and game references remain project-owned.

.PARAMETER Target
    Product uses the product entry. Probe builds the base RealPlayProbe.dll from the native
    runner's compile declaration, without named Boss fixtures, helper executables or a launch.
    FailureDump, DesktopCapture and EarlyIsolation build the runner's respective support
    artifacts without executing them. WindowLayout compiles the existing PowerShell
    TypeDefinition as a private Framework helper library; it never loads that library.
    MonoGc compiles the tests-only native collector observer with MSVC x64 and Windows SDK.
    DragunIntroTests compiles the existing transport test source set to a private executable;
    it does not execute the test or the legacy hash-recording script.
    NetworkProxy compiles the existing fault scheduler and UDP proxy to a private library;
    it does not bind sockets or load the library.

.PARAMETER ProductPath
    Existing private product DLL referenced by Target Probe; never overwritten or deployed.

.PARAMETER CompileTimeoutSeconds
    Bounded wait for the compiler; on expiry the child is terminated and the run fails.
#>
param(
    [switch]$PlanOnly,
    [switch]$RetainCandidate,
    [string]$OutputDirectory,
    [string]$SourceDirectory,
    [ValidateSet('Product', 'Probe', 'FailureDump', 'DesktopCapture', 'EarlyIsolation', 'WindowLayout', 'MonoGc', 'DragunIntroTests', 'NetworkProxy')][string]$Target = 'Product',
    [string]$ProductPath,
    [int]$CompileTimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
if ($PlanOnly -and $RetainCandidate) { throw 'CONFLICTING_MODES: -PlanOnly and -RetainCandidate' }
if ($Target -ne 'Product' -and $SourceDirectory) { throw 'PROBE_SOURCE_DIRECTORY_UNSUPPORTED: sources come from the runner' }
if ($Target -eq 'Probe' -and -not $ProductPath) { throw 'PROBE_PRODUCT_REQUIRED' }
if ($Target -ne 'Probe' -and $ProductPath) { throw 'PRODUCT_PATH_REQUIRES_PROBE' }

$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')

$fixture = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else { Join-Path $tempRoot ('issue4-candidate-build-' + [guid]::NewGuid().ToString('N')) }
$compileDir = Join-Path $fixture 'compile'
$outputName = switch ($Target) {
    'Product' { 'EtgMultiplayerMod.dll' }
    'Probe' { 'RealPlayProbe.dll' }
    'FailureDump' { 'ProbeFailureDump.exe' }
    'DesktopCapture' { 'ProbeDesktopCapture.exe' }
    'EarlyIsolation' { 'ProbeEarlyIsolation.dll' }
    'WindowLayout' { 'ProbeWindowNative.dll' }
    'MonoGc' { 'etgm_gc_observer.dll' }
    'DragunIntroTests' { 'DragunIntroTransportTests.exe' }
    'NetworkProxy' { 'EtgmNetworkProxy.dll' }
}
$privateOut = Join-Path $fixture $outputName
$roots = [ordered]@{
    src = $(if ($Target -ne 'Product') { Join-Path $project 'etg-test-lab\probes' } elseif ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' })
    assets = Join-Path $project 'docs\lobby-v1\assets'
    managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
    bepinex = Join-Path (Split-Path -Parent $project) 'BepInEx\core'
    entry = Join-Path $project $(if ($Target -ne 'Product') { 'etg-test-lab\probes\run_real_play_probe.ps1' } else { 'build_and_run.ps1' })
}

$state = @{ ok = $false; failure = $null; stage = 'init'; cleanup = 'NOT_ATTEMPTED' }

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

$probeSourceNames = @()
$guardText = $null
$guardPath = Join-Path $compileDir 'TestDesktopGuard.cs'
$windowSourceText = $null
$windowSourcePath = Join-Path $compileDir 'ProbeWindowNative.cs'
$windowSourceWritten = $false
if ($Target -eq 'NetworkProxy') {
    $roots.entry = Join-Path $project 'tools\R1UdpFaultProxy.cs'
    $probeSourceNames = @('etg-test-lab\probes\R1FaultEngine.cs', 'tools\R1UdpFaultProxy.cs')
    $rules = [ordered]@{
        csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        flags = @('-nologo', '-nostdlib+', '-codepage:65001', '-langversion:5', '-target:library')
        out = '-out:$out'; referenceKeys = @('framework:mscorlib.dll', 'framework:System.dll', 'framework:System.Core.dll'); spriteFolders = @()
        invocation = 'Compile the existing R1 fault scheduler and UDP proxy; no socket binding or library loading'
    }
    $commandLineFlags = @('-noconfig')
    $resolvedBy = 'Existing etg-test-lab/probes/R1FaultEngine.cs and tools/R1UdpFaultProxy.cs; private Framework library, no game references'
} elseif ($Target -eq 'DragunIntroTests') {
    $roots.entry = Join-Path $project 'etg-test-lab\support\test_dragun_intro_transport.ps1'
    $tokens = $null; $parseErrors = $null
    $testAst = [System.Management.Automation.Language.Parser]::ParseFile($roots.entry, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count) { throw ('DRAGUN_TEST_ENTRY_PARSE_ERROR: ' + $parseErrors[0].Message) }
    $sourceAssignments = @($testAst.FindAll({ param($node)
        $node -is [System.Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$paths'
    }, $true))
    if ($sourceAssignments.Count -ne 1) { throw 'DRAGUN_TEST_SOURCE_LIST_NOT_UNIQUE' }
    $probeSourceNames = @($sourceAssignments[0].Right.FindAll({ param($node)
        $node -is [System.Management.Automation.Language.StringConstantExpressionAst]
    }, $true) | ForEach-Object Value)
    $rules = [ordered]@{
        csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        flags = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe')
        out = '-out:$out'; referenceKeys = @(); spriteFolders = @()
        invocation = 'Compile the existing DragunIntro transport/capture test source set; no test execution'
    }
    $commandLineFlags = @()
    $resolvedBy = 'PowerShell AST: existing DragunIntro test $paths declaration; private Framework executable, no game references'
} elseif ($Target -eq 'MonoGc') {
    $msvc = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Tools\MSVC\14.44.35207'
    $sdk = 'C:\Program Files (x86)\Windows Kits\10'
    $sdkVersion = '10.0.26100.0'
    $nativeArguments = @('/nologo', '/LD', '/O2', '/W4', '/GS-', '/TC', '/DWIN32', '/D_WIN64',
        ('/I"' + $msvc + '\include"'), ('/I"' + $sdk + '\Include\' + $sdkVersion + '\ucrt"'),
        ('/I"' + $sdk + '\Include\' + $sdkVersion + '\shared"'), ('/I"' + $sdk + '\Include\' + $sdkVersion + '\um"'))
    $rules = [ordered]@{ csc = (Join-Path $msvc 'bin\Hostx64\x64\cl.exe'); flags = $nativeArguments;
        out = '/Fe:"$out"'; referenceKeys = @(); spriteFolders = @(); invocation = 'cl /LD etg-test-lab/probes/NativeGcObserver.c /link kernel32.lib' }
    $nativeLinkArguments = @('/link', '/MACHINE:X64', ('/LIBPATH:"' + $msvc + '\lib\x64"'),
        ('/LIBPATH:"' + $sdk + '\Lib\' + $sdkVersion + '\ucrt\x64"'),
        ('/LIBPATH:"' + $sdk + '\Lib\' + $sdkVersion + '\um\x64"'), 'kernel32.lib')
    $commandLineFlags = @()
    $resolvedBy = 'MSVC x64 compiler and Windows SDK; tests-only Mono collector observer; private TEMP output'
} elseif ($Target -ne 'Product') {
    if ($Target -eq 'Probe') { $ProductPath = [IO.Path]::GetFullPath($ProductPath) }
    $outputArgument = switch ($Target) {
        'Probe' { '"-out:$fixture"' }
        'FailureDump' { '"-out:$dumpTool"' }
        'DesktopCapture' { '"-out:$captureTool"' }
        'EarlyIsolation' { '"-out:$isolationPatcher"' }
        'WindowLayout' { '"-out:$dumpTool"' }
    }
    $tokens = $null; $parseErrors = $null
    $probeAst = [System.Management.Automation.Language.Parser]::ParseFile($roots.entry, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count -gt 0) { throw ('PROBE_ENTRY_PARSE_ERROR: ' + $parseErrors[0].Message) }
    $probeCommands = @($probeAst.FindAll({ param($node)
        $node -is [System.Management.Automation.Language.CommandAst] -and
        @($node.CommandElements | Where-Object { $_.Extent.Text -eq $outputArgument }).Count -gt 0
    }, $true))
    if ($probeCommands.Count -ne 1) { throw 'PROBE_COMPILE_DECLARATION_NOT_UNIQUE' }
    $probeCommand = $probeCommands[0]
    $probeSourceNames = @($probeCommand.FindAll({ param($node)
        $node -is [System.Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Join-Path'
    }, $true) | ForEach-Object { $_.CommandElements[2].Value } | Where-Object { $_ -ne 'RealPlayNamedBossFixture.cs' })
    $flags = @($probeCommand.CommandElements | Where-Object {
        $_ -is [System.Management.Automation.Language.CommandParameterAst] -and $_.ParameterName -notin @('noconfig', 'r')
    } | ForEach-Object { $_.Extent.Text })
    $commandLineFlags = @($probeCommand.CommandElements | Where-Object {
        $_ -is [System.Management.Automation.Language.CommandParameterAst] -and $_.ParameterName -eq 'noconfig'
    } | ForEach-Object { $_.Extent.Text })
    $referenceKeys = @()
    if ($Target -eq 'Probe') {
        $referenceAssignments = @($probeAst.FindAll({ param($node)
            $node -is [System.Management.Automation.Language.AssignmentStatementAst] -and
            $node.Left.Extent.Text -eq '$refs' -and $node.Extent.EndOffset -lt $probeCommand.Extent.StartOffset
        }, $true))
        $referenceStart = ($referenceAssignments | Where-Object Operator -eq 'Equals' | Select-Object -Last 1).Extent.StartOffset
        foreach ($assignment in ($referenceAssignments | Where-Object { $_.Extent.StartOffset -ge $referenceStart })) {
            foreach ($literal in $assignment.Right.FindAll({ param($node)
                $node -is [System.Management.Automation.Language.StringConstantExpressionAst] -or
                $node -is [System.Management.Automation.Language.ExpandableStringExpressionAst]
            }, $true)) {
                $value = $literal.Value
                if ($value -match '^[A-Za-z0-9_.-]+\.dll$') { $referenceKeys += 'managed:' + $value }
                elseif ($value.StartsWith('-r:$game\BepInEx\core\')) { $referenceKeys += 'bepinex:' + [IO.Path]::GetFileName($value) }
                elseif ($value -eq '-r:$product') { $referenceKeys += 'product:' }
            }
        }
        $guardText = [IO.File]::ReadAllText((Join-Path $roots.src 'TestDesktopGuard.cs'))
        $scenarioMarker = $guardText.IndexOf('public sealed partial class FourPlayerScenario')
        if ($scenarioMarker -lt 0) { throw 'PROBE_GUARD_SPLIT_MISSING' }
        $guardText = $guardText.Substring(0, $scenarioMarker)
    } else {
        foreach ($element in $probeCommand.CommandElements) {
            if ($element -is [System.Management.Automation.Language.CommandParameterAst] -and $element.ParameterName -eq 'r') {
                $referenceKeys += 'framework:' + $element.Argument.Value
            } elseif ($element -is [System.Management.Automation.Language.ExpandableStringExpressionAst]) {
                if ($element.Value.StartsWith('-r:$managed\')) { $referenceKeys += 'managed:' + [IO.Path]::GetFileName($element.Value) }
                elseif ($element.Value.StartsWith('-r:$game\BepInEx\core\')) { $referenceKeys += 'bepinex:' + [IO.Path]::GetFileName($element.Value) }
            }
        }
    }
    $rules = [ordered]@{
        csc = $probeCommand.CommandElements[0].Value.Replace('$env:WINDIR', $env:WINDIR)
        flags = $flags; out = '-out:$out'; referenceKeys = $referenceKeys; spriteFolders = @()
        invocation = $probeCommand.Extent.Text
    }
    $resolvedBy = 'PowerShell AST: native runner compile declaration for ' + $Target + '; Probe uses its preceding $refs assignments'
    if ($Target -eq 'WindowLayout') {
        $roots.entry = Join-Path $project 'etg-test-lab\probes\ProbeWindowLayout.ps1'
        $windowAst = [System.Management.Automation.Language.Parser]::ParseFile($roots.entry, [ref]$tokens, [ref]$parseErrors)
        if ($parseErrors.Count -gt 0) { throw ('WINDOW_LAYOUT_PARSE_ERROR: ' + $parseErrors[0].Message) }
        $definitions = @($windowAst.FindAll({ param($node)
            $node -is [System.Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Add-Type' -and
            @($node.CommandElements | Where-Object { $_ -is [System.Management.Automation.Language.CommandParameterAst] -and $_.ParameterName -eq 'TypeDefinition' }).Count -gt 0
        }, $true))
        if ($definitions.Count -ne 1) { throw 'WINDOW_LAYOUT_DEFINITION_NOT_UNIQUE' }
        $windowSourceText = $definitions[0].CommandElements[2].Value
        $probeSourceNames = @()
        $commandLineFlags = @('-noconfig')
        $rules.flags = @('-nologo', '-nostdlib+', '-codepage:65001', '-langversion:5', '-target:library')
        $rules.referenceKeys = @('framework:mscorlib.dll', 'framework:System.dll')
        $rules.invocation = $definitions[0].Extent.Text
        $resolvedBy = 'PowerShell AST: WindowLayout TypeDefinition source; Framework compiler from native FailureDump declaration, explicit library flags/references; not Roslyn Add-Type flag parity'
    }
} else {
    $commandLineFlags = @('-noconfig')
    $rules = Get-EntryRules $roots.entry
    $requiredFlags = @('-nologo', '-utf8output', '-codepage:65001', '-nostdlib+', '-target:library', '-langversion:5', '-optimize+')
    foreach ($flag in $requiredFlags) {
        if ($rules.flags -notcontains $flag) { throw ("PARITY_MISMATCH: AST-resolved compile flags lack " + $flag) }
    }
    if (@(Compare-Object ($rules.spriteFolders | Sort-Object) (@('sprites', 'browser-sprites') | Sort-Object)).Count -ne 0) {
        throw 'PARITY_MISMATCH: AST-resolved sprite folders differ from the expected rule'
    }
    $resolvedBy = 'PowerShell AST: $csc / $compileArgs / $references / $spriteResources assignments plus the single $csc invocation'
}

$cases = New-Object System.Collections.ArrayList
$cleanupStat = [ordered]@{ residual = @(); state = 'NOT_ATTEMPTED' }
$compileChild = $null
$diagnostics = @(); $retained = $null
$sourceFiles = @(); $resources = @(); $references = @()
$warningCount = 0

if (Test-Path -LiteralPath $fixture) { throw "FIXTURE_ROOT_NOT_FRESH: $fixture" }
$fixture = Assert-Under $fixture $tempRoot 'fixture'
Assert-NoReparseAncestors $fixture
$null = Assert-Under $compileDir $fixture 'compile'
$null = Assert-Under $privateOut $fixture 'candidate'

try {
    $state.stage = 'inputs'
    New-Item -ItemType Directory -Path $fixture | Out-Null
    if ($Target -in @('DragunIntroTests', 'NetworkProxy')) {
        $sourceFiles = @($probeSourceNames | ForEach-Object { (Get-Item -LiteralPath (Join-Path $project $_)).FullName })
    } elseif ($Target -eq 'MonoGc') {
        $sourceFiles = @((Get-Item -LiteralPath (Join-Path $roots.src 'NativeGcObserver.c')).FullName)
    } elseif ($Target -ne 'Product') {
        $sourceFiles = @($probeSourceNames | ForEach-Object { (Get-Item -LiteralPath (Join-Path $roots.src $_)).FullName })
        if ($Target -eq 'Probe') { $sourceFiles += $guardPath }
        if ($Target -eq 'WindowLayout') { $sourceFiles = @($windowSourcePath) }
    } else {
        . (Join-Path $PSScriptRoot 'test_input_index.ps1')
        $sourceFiles = @(Get-EtgmSourceFile $roots.src | ForEach-Object FullName)
    }
    if ($sourceFiles.Count -eq 0) { throw 'NO_SOURCES: the source scan found no .cs files' }
    foreach ($folder in $rules.spriteFolders) {
        foreach ($file in @(Get-ChildItem -LiteralPath (Join-Path $roots.assets $folder) -Filter '*.png' -File | Sort-Object Name)) {
            $resources += [ordered]@{ path = $file.FullName; logical = 'EtgmSprites.' + $folder + '.' + $file.Name }
        }
    }
    if ($Target -eq 'Product' -and $resources.Count -eq 0) { throw 'NO_RESOURCES: the resource scan found no .png files' }
    foreach ($key in $rules.referenceKeys) {
        if ($key -eq 'product:') { $reference = $ProductPath }
        else {
            $name = $key.Substring($key.IndexOf(':') + 1)
            $directory = if ($key.StartsWith('managed:')) { $roots.managed } elseif ($key.StartsWith('framework:')) { [IO.Path]::GetDirectoryName($rules.csc) } else { $roots.bepinex }
            $reference = Join-Path $directory $name
        }
        if (-not (Test-Path -LiteralPath $reference -PathType Leaf)) { throw ('REFERENCE_MISSING: ' + $reference) }
        $references += $reference
    }
    if (-not (Test-Path -LiteralPath $rules.csc -PathType Leaf)) { throw ('COMPILER_MISSING: ' + $rules.csc) }

    if ($PlanOnly) {
        [void]$cases.Add([ordered]@{ name = 'plan-only'; ran = $false; note = 'inputs + AST compile rules only; the compiler was not invoked' })
        $state.stage = 'plan-only'
        $state.ok = $true
    } else {
        $state.stage = 'compile'
        New-Item -ItemType Directory -Path $compileDir | Out-Null
        if ($Target -eq 'Probe') { [IO.File]::WriteAllText($guardPath, $guardText, [Text.UTF8Encoding]::new($false)) }
        if ($Target -eq 'WindowLayout') {
            [IO.File]::WriteAllText($windowSourcePath, $windowSourceText, [Text.UTF8Encoding]::new($false))
            $windowSourceWritten = $true
        }
        $response = Join-Path $compileDir 'product-compile.rsp'
        $compileArgs = @($rules.flags) + @($rules.out.Replace('$out', $privateOut))
        foreach ($file in $sourceFiles) { $compileArgs += $(if ($Target -eq 'MonoGc') { '"' + $file + '"' } else { $file }) }
        foreach ($reference in $references) { $compileArgs += '-r:' + $reference }
        foreach ($resource in $resources) { $compileArgs += '-resource:' + $resource.path + ',' + $resource.logical }
        if ($Target -eq 'MonoGc') {
            [IO.File]::WriteAllLines($response, $compileArgs, [Text.UTF8Encoding]::new($false))
        } else {
            [IO.File]::WriteAllLines($response, @($compileArgs | ForEach-Object { '"' + $_ + '"' }), [Text.UTF8Encoding]::new($true))
        }
        $compileOut = Join-Path $compileDir 'compile.out'; $compileErr = Join-Path $compileDir 'compile.err'
        $launchArguments = ($commandLineFlags -join ' ') + ' "@' + $response + '"'
        if ($Target -eq 'MonoGc') { $launchArguments += ' ' + ($nativeLinkArguments -join ' ') + ' /IMPLIB:"' + (Join-Path $compileDir 'etgm_gc_observer.lib') + '"' }
        $compileChild = Start-Process -FilePath $rules.csc -ArgumentList $launchArguments -WindowStyle Hidden -PassThru `
            -WorkingDirectory $compileDir -RedirectStandardOutput $compileOut -RedirectStandardError $compileErr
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
            if ($Target -eq 'MonoGc') { [IO.File]::WriteAllText((Join-Path $fixture 'native-compile.txt'), $compileLog) }
        } catch {
            $drained = $false
            $state.childReadError = $_.Exception.Message
        }
        foreach ($match in [regex]::Matches($compileLog, '([^\r\n]*error CS\d+:[^\r\n]+)')) { $diagnostics += $match.Groups[1].Value.Trim() }
        if ($Target -eq 'MonoGc') {
            foreach ($match in [regex]::Matches($compileLog, '([^\r\n]*(?:error C\d+|error LNK\d+|fatal error)[^\r\n]+)')) { $diagnostics += $match.Value.Trim() }
            $warningCount = [regex]::Matches($compileLog, 'warning C\d+:').Count
        } else { $warningCount = [regex]::Matches($compileLog, 'warning CS\d+:').Count }
        $exitCode = -1
        if ($terminal -eq 'EXITED') { try { $exitCode = $compileChild.ExitCode } catch { $exitCode = -1 } }
        [void]$cases.Add([ordered]@{ name = ('full-' + $Target.ToLowerInvariant() + '-compile'); ran = $true; pid = $compileChild.Id; started = $childIdentity
            waited = $waited; terminal = $terminal; exit = $exitCode; drained = $drained; diagnostics = $diagnostics.Count })
        $state.childPid = $compileChild.Id
        $state.childTerminal = $terminal
        $state.childDrained = $drained
        if ($terminal -eq 'UNTERMINATED' -or $terminal -eq 'UNKNOWN') { $state.childUnterminated = $true; throw ('COMPILE_CHILD_NOT_TERMINAL: ' + $terminal) }
        if (-not $drained) { $state.childUndrained = $true; throw 'COMPILE_OUTPUT_NOT_DRAINED' }
        if (-not $waited) { throw ('COMPILE_TIMEOUT: pid=' + $compileChild.Id + ' exceeded ' + $CompileTimeoutSeconds + 's terminal=' + $terminal) }
        if ($terminal -ne 'EXITED' -and $terminal -ne 'TERMINATED_TIMEOUT') { throw ('COMPILE_CHILD_NOT_TERMINAL: ' + $terminal) }
        if ($exitCode -ne 0) {
            $failurePrefix = if ($Target -ne 'Product') { $Target.ToUpperInvariant() + '_COMPILE_FAILED' } else { 'PRODUCT_COMPILE_FAILED' }
            throw ($failurePrefix + ": exit=" + $exitCode + " diagnostics=" + $diagnostics.Count + " first=" + $(if ($diagnostics.Count -gt 0) { $diagnostics[0] } else { 'none' }))
        }
        if (-not (Test-Path -LiteralPath $privateOut)) { throw 'COMPILE_OK_BUT_NO_OUTPUT' }
        $state.stage = 'compiled'
        $state.ok = $true
    }
} catch {
    $state.failure = $_.Exception.Message
} finally {
    try {
        $state.phase = 'cleanup'
        Assert-Under $fixture $tempRoot 'cleanup'
        Assert-NoReparseAncestors $fixture
        Assert-TreeNoReparse $fixture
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
            if (Test-Path -LiteralPath $compileDir) {
                Remove-Item -LiteralPath $compileDir -Recurse -Force
                if (Test-Path -LiteralPath $compileDir) { $cleanupStat.state = 'BLOCKED_RESIDUAL'; $state.ok = $false } else { $cleanupStat.state = 'DELETED' }
            } else {
                $cleanupStat.state = 'DELETED'
            }
        }
        $state.cleanup = $cleanupStat.state
        if ($cleanupStat.state -eq 'DELETED' -and (-not $RetainCandidate -or -not $state.ok) -and (Test-Path -LiteralPath $privateOut)) {
            Remove-Item -LiteralPath $privateOut -Force
        }
        if ($RetainCandidate) {
            $retained = if ($state.ok) { [ordered]@{ state = 'RETAINED'; path = $privateOut } }
                else { [ordered]@{ state = 'REFUSED'; reason = $state.failure } }
        }
    } catch {
        $cleanupStat.state = 'BLOCKED_SAFETY'
        $state.cleanup = 'BLOCKED_SAFETY'
        $state.ok = $false
        if (-not $state.failure) { $state.failure = 'CLEANUP_ERROR: ' + $_.Exception.Message }
    }
}

$report = [ordered]@{
    task = $(if ($Target -ne 'Product') { 'issue695-private-probe-build' } else { 'issue414-private-candidate-build' })
    command = 'pwsh -NoProfile -File tools/build_review_candidate.ps1'
    mode = $(if ($PlanOnly) { 'PlanOnly' } else { 'PrivateCompile' })
    target = $Target
    baseline = [ordered]@{ toolHead = (& git -C $project rev-parse HEAD); sourceHead = (& git -C $roots.src rev-parse HEAD) }
    inputs = [ordered]@{ sourceDirectory = $roots.src; sources = $sourceFiles.Count; resources = $resources.Count; references = $references.Count
        productPath = $ProductPath; probeSources = $(if ($Target -ne 'Product') { @($sourceFiles | ForEach-Object { [IO.Path]::GetFileName($_) }) } else { @() })
        extractedSource = $(if ($Target -eq 'WindowLayout') { [ordered]@{ origin = $roots.entry; kind = 'PowerShell TypeDefinition AST'; parsed = $true; scratchWritten = $windowSourceWritten } } else { $null }) }
    authority = [ordered]@{
        entry = $roots.entry
        resolvedBy = $resolvedBy
        flags = $rules.flags
        commandLineFlags = $commandLineFlags
        outTemplate = $rules.out
        referenceKeys = $rules.referenceKeys
        spriteFolders = $rules.spriteFolders
        invocation = $rules.invocation
        neverWritten = @('local', 'build/EtgMultiplayerMod.dll', 'build/product-compile.rsp', 'BepInEx/plugins', 'saves', 'configuration')
    }
    cases = $cases
    retained = $retained
    diagnostics = $diagnostics
    warnings = $warningCount
    fixture = [ordered]@{ root = $fixture; cleanup = $cleanupStat }
    stage = $state.stage
    ok = $state.ok
    failure = $state.failure
    evidenceLimits = @(
        'A successful compile qualifies only the reported target and source set. It is not native acceptance, a runtime test or a deployment.',
        'No Unity native method body, no EtG process and no game assembly execution happens here; the compiler reads the game assemblies as references.'
    )
}
$resultWritten = $false
try {
    $stream = [IO.File]::Open((Join-Path $fixture 'result.json'), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    $writer = New-Object IO.StreamWriter($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.Write(($report | ConvertTo-Json -Depth 8)) } finally { $writer.Dispose(); $stream.Dispose() }
    $resultWritten = $true
} catch {
    Write-Host ("FAIL result-write: " + $_.Exception.Message)
    $state.ok = $false
    if (-not $state.failure) { $state.failure = 'RESULT_WRITE_FAILED: ' + $_.Exception.Message }
}

if (-not $state.ok) {
    Write-Host ("FAIL stage=" + $state.stage + " cleanup=" + $state.cleanup + " written=" + $resultWritten + " retained=" + $(if ($retained) { $retained.state } else { 'none' }) + " reason=" + $state.failure + " result=" + (Join-Path $fixture 'result.json'))
    throw ("ISSUE4_CANDIDATE_FAILED: " + $state.failure)
}
Write-Host ("PASS stage=" + $state.stage + " sources=" + $sourceFiles.Count + " png=" + $resources.Count + " refs=" + $references.Count + " warnings=" + $warningCount + " retained=" + $(if ($retained -and $retained.path) { 'yes' } else { 'no' }) + " cleanup=" + $cleanupStat.state + " result=" + (Join-Path $fixture 'result.json'))
