param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$BaselineSourceRoot,
    [Parameter(Mandatory = $true)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$baselineRoot = if ($BaselineSourceRoot) { (Resolve-Path -LiteralPath $BaselineSourceRoot).Path } else { $null }
$build = Join-Path $root 'build'
$output = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
if ([IO.Path]::GetDirectoryName($output.TrimEnd('\', '/')) -ine $build) { throw 'OUT_MUST_BE_A_UNIQUE_BUILD_SUBDIRECTORY' }
if (Test-Path -LiteralPath $output) { throw 'OUT_ALREADY_EXISTS' }
# This runner owns only the new output directory, never local/ or product files.
$owner = $null
function Assert-OutputOwnership {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ($null -ne $owner -or (Test-Path -LiteralPath $ancestor)) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output ancestor is a reparse point: $ancestor"
            }
        }
    }
    if ($null -ne $owner -and (Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
}
Assert-OutputOwnership
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$runs = [Collections.Generic.List[object]]::new()
$retired = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = 771; sourceRoot = $root; baselineSourceRoot = $baselineRoot; output = $output
    fixture = (Join-Path $PSScriptRoot 'LanAddressFamilyTests.cs')
    status = 'blocked'; error = $null; runs = $runs; retiredGeneratedFiles = $retired
    suiteStatus = $null; cleanup = [ordered]@{ status = 'pending'; error = $null }
    extractedMembers = @('ParseConnectTarget', 'BeginClientConnection', 'UseUdpTransport', 'SteamJoinTarget', 'SteamJoinTargets')
    nativeExecuted = $false; windowUsed = $false
    limits = @('CLR slices execute real parser, client entry, transport selector and Steam classifier.',
        'UDP handles, recovery, clearing, logging, configuration and menu text selection are boundary stubs.',
        'No sockets are opened; native UI, game state, Steam networking and connection timing are not tested.',
        'Baseline is optional and uses this same fixture; only the previous bilingual address error is allowed.',
        'The no-family negative control changes only the in-memory parser slice; product sources stay unchanged.')
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'FRAMEWORK_CSC_MISSING' }
    $fixture = [IO.File]::ReadAllText($result.fixture)

    function Member([string]$source, [string]$kind, [string]$name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq $kind -and $_.Identifier.ValueText -ceq $name
        })
        if ($found.Count -ne 1) { throw ('PRODUCT_MEMBER_NOT_UNIQUE_' + $name) }
        return $found[0]
    }

    $variants = @(
        [pscustomobject]@{ name = 'candidate'; root = $root; regression = $false },
        [pscustomobject]@{ name = 'no-family'; root = $root; regression = $true }
    )
    if ($baselineRoot) { $variants += [pscustomobject]@{ name = 'baseline'; root = $baselineRoot; regression = $true } }
    foreach ($variant in $variants) {
        $modPath = Join-Path $variant.root 'src/EtgMultiplayerMod.cs'
        $menuPath = Join-Path $variant.root 'src/EtgMultiplayerMenu.cs'
        $steamPath = Join-Path $variant.root 'src/EtgMultiplayerSteamLobby.cs'
        $modSource = [IO.File]::ReadAllText($modPath)
        $menuSource = [IO.File]::ReadAllText($menuPath)
        $steamSource = [IO.File]::ReadAllText($steamPath)
        $parser = (Member $modSource 'MethodDeclarationSyntax' 'ParseConnectTarget').ToString()
        $begin = (Member $menuSource 'MethodDeclarationSyntax' 'BeginClientConnection').ToString()
        $selector = Member $modSource 'MethodDeclarationSyntax' 'UseUdpTransport'
        # Retain the actual declaration and body, including its void/bool return
        # type. The fixture never supplies a conflicting selector signature.
        $selectorType = $selector.ReturnType.ToString()
        if ($selectorType -cne 'void' -and $selectorType -cne 'bool') { throw 'UNSUPPORTED_UDP_SELECTOR_RETURN_TYPE' }
        $classifier = (Member $steamSource 'ClassDeclarationSyntax' 'SteamJoinTargets').ToString()
        $targetEnum = (Member $steamSource 'EnumDeclarationSyntax' 'SteamJoinTarget').ToString()
        if ($variant.name -eq 'no-family') {
            $family = [regex]::new('\s*\|\|\s*address\.AddressFamily\s*!=\s*AddressFamily\.InterNetwork')
            if ($family.Matches($parser).Count -ne 1) { throw 'FAMILY_NEGATIVE_CONTROL_TARGET_MISSING' }
            $parser = $family.Replace($parser, '')
        }
        $prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            $parser + "`n" + $begin + "`n" + $selector.ToString() + "`n} `n" + $targetEnum + "`n" + $classifier + "`n}`n"
        $sourcePath = Join-Path $output ($variant.name + '.generated.cs')
        $exePath = Join-Path $output ($variant.name + '.exe')
        $compileLog = Join-Path $output ($variant.name + '.compile.log')
        $testLog = Join-Path $output ($variant.name + '.test.log')
        $generated.Add($sourcePath)
        $generated.Add($exePath)
        [IO.File]::WriteAllText($sourcePath, $prepared, [Text.UTF8Encoding]::new($false))
        $compileArgs = @('/nologo', '/noconfig', '/target:exe',
            ('/reference:' + (Join-Path ([IO.Path]::GetDirectoryName($compiler)) 'System.dll')),
            ('/out:' + $exePath), $sourcePath)
        $receipt = [ordered]@{
            variant = $variant.name; sourceRoot = $variant.root; productFiles = @($modPath, $menuPath, $steamPath)
            selectorReturnType = $selectorType; expectedRegression = $variant.regression
            compileCommand = @($compiler) + $compileArgs
            compileExitCode = $null; testCommand = $null; testExitCode = $null
            compileLog = $compileLog; testLog = $testLog; checks = @(); failures = @(); accepted = $false
        }
        $runs.Add($receipt)
        $compileLines = @(& $compiler @compileArgs 2>&1)
        $receipt.compileExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($compileLog, (($compileLines | ForEach-Object { $_.ToString() }) -join "`n"))
        if ($receipt.compileExitCode -ne 0) { throw ('COMPILE_FAILED_' + $variant.name) }
        # The if expression unwraps its single output; retain an array so
        # native argument splatting cannot split the legacy flag into characters.
        [string[]]$testArgs = if ($variant.name -eq 'baseline') { @('--allow-legacy-message') } else { @() }
        $receipt.testCommand = @($exePath) + $testArgs
        $testLines = @(& $exePath @testArgs 2>&1)
        $receipt.testExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($testLog, (($testLines | ForEach-Object { $_.ToString() }) -join "`n"))
        $rows = @($testLines | ForEach-Object {
            if ($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$') {
                [pscustomobject]@{ name = $Matches[1]; status = $Matches[2] }
            }
        })
        $receipt.checks = $rows
        $receipt.failures = @($rows | Where-Object { $_.status -ceq 'FAIL' } | ForEach-Object { $_.name })
        $complete = $rows.Count -eq 60 -and @($testLines | Where-Object { $_.ToString() -cmatch '^SUMMARY\|60\|\d+$' }).Count -eq 1
        if ($variant.regression) {
            $required = @('family.0.parse', 'family.0.entry', 'family.1.parse', 'family.1.entry', 'family.2.parse', 'family.2.entry')
            $missing = @($required | Where-Object { $_ -cnotin $receipt.failures })
            $unrelated = @($receipt.failures | Where-Object { $_ -cnotmatch '^family\.[0-5]\.(parse|entry)$' })
            $receipt.accepted = $complete -and $receipt.testExitCode -eq 1 -and $missing.Count -eq 0 -and $unrelated.Count -eq 0
        } else {
            $receipt.accepted = $complete -and $receipt.testExitCode -eq 0 -and $receipt.failures.Count -eq 0
        }
        Write-Output ('LAN_ADDRESS_FAMILY ' + $variant.name + ' checks=' + $rows.Count +
            ' failed=' + $receipt.failures.Count + ' exit=' + $receipt.testExitCode)
    }
    $result.status = if (@($runs | Where-Object { -not $_.accepted }).Count -eq 0) { 'passed' } else { 'failed' }
} catch {
    $result.error = $_.Exception.Message
    $result.status = if (@($runs | Where-Object { $null -ne $_.compileExitCode -and $_.compileExitCode -ne 0 }).Count) { 'failed' } else { 'blocked' }
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    # Synchronous compiler/test processes have exited; still check for other
    # consumers and validate every generated file before deleting any of them.
    try {
        Assert-OutputOwnership
        $outputOwned = $true
        $temporary = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName($path) -ine $output) { throw "Generated file is outside output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner/path changed: $path" }
                $temporary.Add($path)
            }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'An output consumer is still active.' }
        foreach ($path in $temporary) {
            Remove-Item -LiteralPath $path -Force -Confirm:$false
            $retired.Add([IO.Path]::GetFileName($path))
        }
        $result.cleanup.status = 'completed'
    } catch {
        $result.cleanup.status = 'blocked'
        $result.cleanup.error = $_.Exception.Message
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
        Write-Output ('LAN_ADDRESS_FAMILY cleanup blocked: ' + $result.cleanup.error)
    }
    $resultJson = $result | ConvertTo-Json -Depth 8
    if ($outputOwned) {
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), $resultJson, [Text.UTF8Encoding]::new($false))
    } else {
        # Do not write through a changed output path; retain the result on stdout.
        Write-Output $resultJson
    }
}
Write-Output ('LAN_ADDRESS_FAMILY ' + $result.status + ' output=' + $output)
if ($result.status -ne 'passed') { exit 1 }
