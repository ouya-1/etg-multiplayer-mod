param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$root = Join-Path $project ('build/historical-entry-block-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $root
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$script:checks = 0; $script:failures = 0
$lines = [Collections.Generic.List[string]]::new()
function Check([bool]$Value, [string]$Name) {
    $script:checks++
    $lines.Add($(if ($Value) { 'PASS ' } else { 'FAIL ' }) + $Name)
    if (-not $Value) { $script:failures++ }
}
$ordinary = @(
    @{name='default';compile=$false;launch=$false;noLaunch=$false;blocked=$true},
    @{name='no-launch-still-deploys';compile=$false;launch=$false;noLaunch=$true;blocked=$true},
    @{name='compile-only';compile=$true;launch=$false;noLaunch=$false;blocked=$false},
    @{name='compile-no-launch';compile=$true;launch=$false;noLaunch=$true;blocked=$false}
)
$entries = @(
    @{file='build_and_run.ps1';boundary='root';cases=@(
        @{name='default-deploy-and-live';build=$false;deploy=$false;blocked=$true},
        @{name='deploy-only';build=$false;deploy=$true;blocked=$true},
        @{name='build-only';build=$true;deploy=$false;blocked=$false},
        @{name='conflicting-modes';build=$true;deploy=$true;blocked=$false;expected='Choose either -BuildOnly or -DeployOnly.'})},
    @{file='tools/run_r1_facility_suite.ps1';cases=@(
        @{name='live';launch=$true;blocked=$true},
        @{name='no-opt-in';launch=$false;blocked=$false;expected='This suite opens isolated game instances. Use -LaunchGame explicitly.'})},
    @{file='tests/run_r1_dungeon.ps1';cases=@(
        @{name='live';compile=$false;launch=$true;blocked=$true},
        @{name='no-opt-in';compile=$false;launch=$false;blocked=$false;expected='R1_LAUNCH_DISABLED:*'},
        @{name='compile-only';compile=$true;launch=$false;blocked=$false},
        @{name='compile-wins';compile=$true;launch=$true;blocked=$false})},
    @{file='tests/run_four_player.ps1';cases=@(
        @{name='implicit-live';compile=$false;launch=$false;blocked=$true},
        @{name='explicit-live';compile=$false;launch=$true;blocked=$true},
        @{name='compile-only';compile=$true;launch=$false;blocked=$false},
        @{name='compile-wins';compile=$true;launch=$true;blocked=$false})},
    @{file='tests/p527_visual_harness.ps1';cases=$ordinary},
    @{file='tests/dropinfo_visual_harness.ps1';cases=$ordinary},
    @{file='tests/p527_visual_launch.ps1';cases=@(@{name='live';compile=$false;launch=$false;blocked=$true})},
    @{file='tools/run_steam_probe.ps1';cases=@(@{name='live';compile=$false;launch=$false;blocked=$true})}
)
function Invoke-PrefixCase([string]$Prefix, [string]$FixtureTestsRoot, $Case) {
    $script:resources = 0
    $CompileOnly = [bool]$Case.compile; $LaunchGame = [bool]$Case.launch; $NoLaunch = [bool]$Case.noLaunch
    $BuildOnly = [bool]$Case.build; $DeployOnly = [bool]$Case.deploy
    $Set = 'core'; $EntrySet = 'all'
    function Get-Process { $script:resources++; throw 'UNIT_PROCESS_QUERY_REACHED' }
    function Start-Process { $script:resources++; throw 'UNIT_PROCESS_LAUNCH_REACHED' }
    function Copy-Item { $script:resources++; throw 'UNIT_COPY_REACHED' }
    function New-Item { $script:resources++; throw 'UNIT_WRITE_REACHED' }
    $code = [scriptblock]::Create('$PSScriptRoot = $FixtureTestsRoot' + [Environment]::NewLine + $Prefix)
    $errorText = ''
    try { $null = . $code } catch { $errorText = $_.Exception.Message }
    $ok = if ($Case.blocked) { $errorText -like 'NATIVE_STORAGE_ISOLATION_UNVERIFIED:*' }
        elseif ($Case.expected) { $errorText -like $Case.expected }
        else { $errorText -eq '' -or $errorText -like 'Use Windows PowerShell 5.1*' }
    [pscustomobject]@{ok=$ok;resources=$script:resources;error=$errorText}
}
$mutations = @(); $manifest = @()
foreach ($entry in $entries) {
    $path = Join-Path $project $entry.file
    $tokens = $null; $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "Historical runner parse failed: $path" }
    $boundaryName = if ($entry.boundary) { $entry.boundary } else { 'project' }
    $boundary = @($ast.EndBlock.Statements | Where-Object {
        ($_ -is [Management.Automation.Language.AssignmentStatementAst] -and
         $_.Left -is [Management.Automation.Language.VariableExpressionAst] -and
         $_.Left.VariablePath.UserPath -eq $boundaryName) -or
        ($entry.file -eq 'tests/run_four_player.ps1' -and $_.Extent.Text.StartsWith("if (`$Scenario -eq 'dungeon' -or `$Isolated -or `$CompileOnly) {"))
    })
    if ($boundary.Count -ne 1) { throw "Unique pre-resource boundary missing: $path" }
    $text = [IO.File]::ReadAllText($path)
    $start = $ast.ParamBlock.Extent.EndOffset
    $prefix = $text.Substring($start, $boundary[0].Extent.StartOffset - $start)
    $ownPass = $true
    foreach ($case in $entry.cases) {
        $observed = Invoke-PrefixCase $prefix (Split-Path $path -Parent) $case
        Check $observed.ok "$($entry.file) $($case.name) storage decision"
        Check ($observed.resources -eq 0) "$($entry.file) $($case.name) no resource reached"
        $ownPass = $ownPass -and $observed.ok -and $observed.resources -eq 0
    }
    $manifest += Get-FileHash -LiteralPath $path
    Copy-Item -LiteralPath $path -Destination $root
    if ($ownPass -and -not $SkipMutations) {
        $guard = [regex]::Matches($prefix, '(?m)^Assert-ProbeNativeStorageLaunch -LaunchRequested [^\r\n]+')
        if ($guard.Count -ne 1) { throw "Unique historical gate missing: $path" }
        # In-memory mutation of the ACTUAL prefix, not a recreated launch model.
        foreach ($kind in @('missing','unconditional')) {
            $replacement = if ($kind -eq 'missing') { '' } else { 'Assert-ProbeNativeStorageLaunch -LaunchRequested $true' }
            # Always-live scripts have no compile branch; a missing guard is the
            # useful negative control, an identical unconditional one is not.
            if ($kind -eq 'unconditional' -and @($entry.cases | Where-Object { -not $_.blocked }).Count -eq 0) { continue }
            $mutant = $prefix.Replace($guard[0].Value, $replacement)
            $rejected = $false
            foreach ($case in $entry.cases) {
                $observed = Invoke-PrefixCase $mutant (Split-Path $path -Parent) $case
                if (-not $observed.ok -or $observed.resources -ne 0) { $rejected = $true }
            }
            Check $rejected "$($entry.file) mutation $kind rejected"
            if ($rejected) { $mutations += $entry.file + ':' + $kind }
        }
    }
}
$manifest += Get-FileHash -LiteralPath $PSCommandPath,(Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'source-manifest.json') -Encoding utf8
Copy-Item -LiteralPath $PSCommandPath,(Join-Path $PSScriptRoot 'ProbeRunRules.ps1') -Destination $root
[ordered]@{checks=$script:checks;failures=$script:failures;entries=$entries.Count;mutationCount=$mutations.Count;mutations=$mutations;
    nativeUnityExecution=$false;steamExecution=$false;realFormalFileAccess=$false;nativeStorageIsolationVerified=$false;liveLaunchPermitted=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'summary.json') -Encoding utf8
$lines.Add("HISTORICAL-STORAGE-BLOCK checks=$script:checks failures=$script:failures nativeUnityExecution=false $root")
$lines | Tee-Object -FilePath (Join-Path $root 'result.log') | Write-Output
if ($script:failures) { exit 1 }; exit 0
