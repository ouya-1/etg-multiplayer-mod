param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path $PSScriptRoot -Parent
$root = Join-Path $project ('build/native-storage-launch-block-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $root
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$rules = Join-Path $PSScriptRoot 'ProbeRunRules.ps1'
$authorization = Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1'
. $rules
. $authorization
$script:checks = 0; $script:failures = 0
$lines = [Collections.Generic.List[string]]::new()
function Check([bool]$Value,[string]$Name) {
    $script:checks++
    $lines.Add($(if($Value){'PASS '}else{'FAIL '})+$Name)
    if(-not $Value){$script:failures++}
}
$text = [IO.File]::ReadAllText($runner)
$start = $text.IndexOf('    Write-Output "RUN $run"')
$end = $text.IndexOf('    foreach ($role in $roles) {', $start)
if($start -lt 0 -or $end -le $start){throw 'Actual prelaunch block not found'}
$prelaunch = [scriptblock]::Create($text.Substring($start, $end-$start))
$guard = Get-Command Assert-ProbeNativeStorageLaunch -ErrorAction SilentlyContinue
Check ($null -ne $guard) 'storage launch gate is explicit'
$script:resourceReached = 0
function New-Object { $script:resourceReached++; throw 'UNIT_RESOURCE_BOUNDARY_REACHED' }
foreach($requested in @($false,$true)) {
    $LaunchGame = $requested; $UserAuthorizedLive = $false; $SaveProtectionWaived = $false
    $RoleCount = 2; $run = 'unit-only-no-game'
    $script:resourceReached = 0; $errorText = ''
    try { $null = & $prelaunch } catch { $errorText = $_.Exception.Message }
    if($requested) {
        Check ($errorText -like 'NATIVE_STORAGE_ISOLATION_UNVERIFIED:*') 'real launch block refuses before resources'
        Check ($script:resourceReached -eq 0) 'no port or process preparation after blocked launch'
    } else {
        Check ($errorText -eq '' -and $script:resourceReached -eq 0) 'compile-only remains available without game resources'
    }
}
Remove-Item Function:New-Object
# Execute the actual role-save seeding loop against a temporary full audit tree.
# The whole-tree audit list must never become the gameplay input list.
$tokens=$null; $errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($runner,[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Runner parse failed'}
$loops=@($ast.FindAll({param($node)
    $node -is [Management.Automation.Language.ForEachStatementAst] -and
    $node.Variable.VariablePath.UserPath -eq 's' -and
    $node.Body.Extent.Text.Contains('$useProgression') -and
    $node.Body.Extent.Text.Contains('"$runtime\save"')
},$true))
if($loops.Count -ne 1){throw 'Unique actual save seeding loop missing'}
$seed=[scriptblock]::Create($loops[0].Extent.Text)
$formal=Join-Path $root 'formal-fixture'
$null=New-Item -ItemType Directory -Path $formal,(Join-Path $formal 'backups'),(Join-Path $formal 'Unity/Analytics')
foreach($name in @('SlotA.save','SlotA.options','SlotA.backup.1h','Active0.game','migration.dat',
    'backups/SlotA.save','Unity/Analytics/e','Unity/Analytics/g','Unity/Analytics/s')) {
    [IO.File]::WriteAllText((Join-Path $formal $name), 'unit-content-'+$name)
}
$saves=@(Get-ProbeSaveSnapshot -Directory $formal)
$saveInputs=@(Get-ChildItem -LiteralPath $formal -File -Filter 'Slot*' -Force | Get-FileHash)
foreach($FreshHost in @($false,$true)) {
    foreach($role in @('A','B')) {
        $runtime=Join-Path $root ("seed-$FreshHost-$role")
        $null=New-Item -ItemType Directory -Path (Join-Path $runtime 'save')
        & $seed
        $actual=@(Get-ChildItem -LiteralPath (Join-Path $runtime 'save') -File | Get-FileHash)
        $progression=if($FreshHost){$role -ne 'A'}else{$role -eq 'A'}
        $expected=@($saveInputs|Where-Object {$progression -or [IO.Path]::GetExtension($_.Path) -eq '.options'})
        Check ($actual.Count -eq $expected.Count) "seeding never flattens whole audit tree fresh=$FreshHost role=$role"
        foreach($file in $expected) {
            $matches=@($actual|Where-Object {[IO.Path]::GetFileName($_.Path) -ceq [IO.Path]::GetFileName($file.Path) -and $_.Hash -ceq $file.Hash})
            Check ($matches.Count -eq 1) "correct root input $([IO.Path]::GetFileName($file.Path)) fresh=$FreshHost role=$role"
        }
    }
}
$after=@(Get-ProbeSaveSnapshot -Directory $formal)
Check (($saves|ConvertTo-Json -Compress) -ceq ($after|ConvertTo-Json -Compress)) 'seeding and blocking leave formal fixture tree unchanged'
foreach($path in @($runner,$rules,$authorization,$PSCommandPath)){Copy-Item -LiteralPath $path -Destination $root}
@($runner,$rules,$authorization,$PSCommandPath)|ForEach-Object{Get-FileHash -LiteralPath $_}|ConvertTo-Json|
    Set-Content -LiteralPath (Join-Path $root 'source-manifest.json') -Encoding utf8
$rejected=@()
if($script:failures -eq 0 -and -not $SkipMutations) {
    $mutations=@(
        @{name='missing-launch-call';file='run_real_play_probe.ps1';
          before='    Assert-ProbeLaunchMode -LaunchRequested ([bool]$LaunchGame) -UserAuthorizedLive ([bool]$UserAuthorizedLive) -SaveProtectionWaived ([bool]$SaveProtectionWaived)';after='';
          expected='FAIL real launch block refuses before resources'},
        @{name='inverted-launch-block';file='ProbeRunRules.ps1';
          before='if ($LaunchRequested) {';after='if (-not $LaunchRequested) {';
          expected='FAIL compile-only remains available without game resources'},
        @{name='whole-tree-seeding';file='run_real_play_probe.ps1';
          before='        foreach ($s in $saveInputs) {';after='        foreach ($s in $saves) {';
          expected='FAIL seeding never flattens whole audit tree fresh=False role=A'}
    )
    foreach($mutation in $mutations) {
        $dir=Join-Path $root ($mutation.name+'/tests')
        $null=New-Item -ItemType Directory -Path $dir
        foreach($path in @($runner,$rules,$authorization,$PSCommandPath)){Copy-Item -LiteralPath $path -Destination $dir}
        $file=Join-Path $dir $mutation.file
        $body=[IO.File]::ReadAllText($file)
        if([regex]::Matches($body,[regex]::Escape($mutation.before)).Count -ne 1){throw 'Nonunique storage mutation target'}
        [IO.File]::WriteAllText($file,$body.Replace($mutation.before,$mutation.after),[Text.UTF8Encoding]::new($false))
        $log=Join-Path (Split-Path $dir -Parent) 'child.log'
        & (Get-Process -Id $PID).Path -NoLogo -NoProfile -NonInteractive -File (Join-Path $dir (Split-Path $PSCommandPath -Leaf)) -SkipMutations *> $log
        $code=$LASTEXITCODE; $output=[IO.File]::ReadAllText($log)
        if($code -ne 1 -or -not $output.Contains($mutation.expected) -or
            $output -notmatch 'NATIVE-STORAGE-BLOCK checks=17 failures=[1-9][0-9]* nativeUnityExecution=false') {
            throw "Storage mutation not rejected by completed behavior cases: $($mutation.name)"
        }
        $rejected+=$mutation.name
        $lines.Add('MUTATION-REJECTED '+$mutation.name)
    }
}
[ordered]@{checks=$script:checks;failures=$script:failures;mutationCount=$rejected.Count;mutations=$rejected;nativeUnityExecution=$false;launchedProcesses=0;realFormalSaveAccess=$false}|
    ConvertTo-Json|Set-Content -LiteralPath (Join-Path $root 'summary.json') -Encoding utf8
$lines.Add("NATIVE-STORAGE-BLOCK checks=$script:checks failures=$script:failures nativeUnityExecution=false $root")
$lines | Tee-Object -FilePath (Join-Path $root 'result.log') | Write-Output
if($script:failures){exit 1};exit 0
