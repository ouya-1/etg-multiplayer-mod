param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path $PSScriptRoot -Parent
$python = 'C:/Users/17559/AppData/Local/Programs/Python/Python313/python.exe'
if (-not (Test-Path -LiteralPath $python -PathType Leaf)) { throw 'Verified Python 3.13 runtime missing' }
$run = Join-Path $project ('build/comparison-controls-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$tools = Join-Path $project 'native/steamnet_bridge/tools'
$testNames = @('test_run_controls.py','test_response_comparison.py','test_combat_response_comparison.py',
    'test_native_graphics.py','test_desktop_capture.py','test_fullrun_capture.py')
$files = @(@(Get-ChildItem -LiteralPath $tools -File -Filter '*.py') +
    @($testNames | ForEach-Object { Get-Item -LiteralPath (Join-Path $PSScriptRoot ('steam-pair/' + $_)) }) +
    @(Get-Item -LiteralPath $PSCommandPath))
$manifest = @($files | Sort-Object FullName -Unique | ForEach-Object {
    $relative = [IO.Path]::GetRelativePath($project, $_.FullName)
    $snapshot = Join-Path $inputs $relative
    $null = New-Item -ItemType Directory -Path (Split-Path $snapshot -Parent) -Force
    Copy-Item -LiteralPath $_.FullName -Destination $snapshot
    [pscustomobject]@{source=$_.FullName;relative=$relative;snapshot=$snapshot;sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
})
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$loader = 'import sys,unittest;sys.path.insert(0,sys.argv[1]);suite=unittest.defaultTestLoader.loadTestsFromNames(sys.argv[2:]);r=unittest.TextTestRunner(verbosity=2).run(suite);sys.exit(0 if r.wasSuccessful() else 1)'
$modules = @($testNames | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) })
function Invoke-UnitSuite([string]$Root, [string]$Log) {
    & $python -B -c $loader (Join-Path $Root 'tests/steam-pair') @modules *> $Log
    $code = $LASTEXITCODE
    $text = [IO.File]::ReadAllText($Log)
    $match = [regex]::Match($text, '(?m)^Ran (\d+) tests? in [0-9.]+s\s*$')
    return [pscustomobject]@{exitCode=$code;checks=$(if($match.Success){[int]$match.Groups[1].Value}else{0});text=$text}
}
$baseline = Invoke-UnitSuite $inputs (Join-Path $run 'baseline.log')
if ($baseline.exitCode -ne 0 -or $baseline.checks -lt 1) { throw "Comparison controls baseline failed: $run" }
$mutations = @(
    @{Name='compare-ignores-camera';File='compare_response_runs.py';
      Before=" + CONTROL_KEYS + ('graphicsIdentity',)";After=" + tuple(k for k in CONTROL_KEYS if k != 'cameraView') + ('graphicsIdentity',)";
      Expected='FAIL: test_rendering_controls_cannot_be_mixed'},
    @{Name='compare-ignores-perf';File='compare_response_runs.py';
      Before=" + CONTROL_KEYS + ('graphicsIdentity',)";After=" + tuple(k for k in CONTROL_KEYS if k != 'perfCounters') + ('graphicsIdentity',)";
      Expected='FAIL: test_rendering_controls_cannot_be_mixed'},
    @{Name='compare-ignores-backend';File='compare_response_runs.py';
      Before=" + CONTROL_KEYS + ('graphicsIdentity',)";After=" + tuple(k for k in CONTROL_KEYS if k != 'graphicsBackend') + ('graphicsIdentity',)";
      Expected='FAIL: test_rendering_controls_cannot_be_mixed'},
    @{Name='perf-accepts-non-bool';File='audit_run_controls.py';
      Before="require(type(record.get('perfCounters')) is bool,";After="require('perfCounters' in record,";
      Expected='FAIL: test_identically_invalid_controls_do_not_form_a_valid_comparison'},
    @{Name='camera-accepts-unknown';File='audit_run_controls.py';
      Before='and record[key] in choices,';After="and (key == 'cameraView' or record[key] in choices),";
      Expected='FAIL: test_identically_invalid_controls_do_not_form_a_valid_comparison'},
    @{Name='missing-controls-defaulted';File='audit_run_controls.py';
      Before="def validate_values(record):`n";
      After="def validate_values(record):`n    record = dict({'cameraView': 'room', 'perfCounters': True, 'graphicsBackend': 'native'}, **record)`n";
      Expected='FAIL: test_values_missing_and_invalid_are_not_defaulted'},
    @{Name='perf-launch-not-checked';File='audit_run_controls.py';
      Before="require(lowered.count('-etgm-perf') == int(controls['perfCounters'])`n            and args.count('-etgm-perf') == int(controls['perfCounters']),";
      After='require(True,';Expected='FAIL: test_perf_flag_is_exactly_zero_or_one_not_truthy_metadata'},
    @{Name='only-host-control-audit';File='audit_run_controls.py';
      Before="for role in ('A', 'B'):";After="for role in ('A',):";
      Expected='FAIL: test_actual_audit_reads_both_roles_and_hashes_receipts'},
    @{Name='runtime-backend-ignored';File='audit_run_controls.py';
      Before="require(evidence.get('backendRequested') == controls['graphicsBackend'],";After='require(True,';
      Expected='FAIL: test_graphics_request_is_not_inferred_from_device_name'},
    @{Name='launch-receipts-ignored';File='audit_run_controls.py';
      Before="validate_launch(read_json(runtime / 'launch.json'), controls)";After='pass';
      Expected='FAIL: test_actual_audit_reads_both_roles_and_hashes_receipts'},
    @{Name='relay-drops-forwarded-arguments';File='run_game_relay.py';
      Before='comparison += control_arguments(run_controls)';After='control_arguments(run_controls)';
      Expected='FAIL: test_relay_actual_prefix_forwards_controls_before_any_resource_access'},
    @{Name='response-drops-controls';File='analyze_response_capture.py';
      Before='analysis.update(control_values(result), runControls=controls)';After='analysis.update(runControls=controls)';
      Expected='FAIL: test_response_analyzer_propagates_reaudited_controls_not_just_report_fields'},
    @{Name='snapshot-bool-int-alias';File='audit_run_controls.py';
      Before='        validate_values(snapshot)';After='        pass';
      Expected='FAIL: test_report_and_on_disk_result_must_match'},
    @{Name='disk-bool-int-alias';File='audit_run_controls.py';
      Before='    validate_values(current)';After='    pass';
      Expected='FAIL: test_report_and_on_disk_result_must_match'}
)
$rejected = @()
if (-not $SkipMutations) {
    foreach ($mutation in $mutations) {
        $variant = Join-Path $run $mutation.Name
        Copy-Item -LiteralPath $inputs -Destination $variant -Recurse
        $path = Join-Path $variant ('native/steamnet_bridge/tools/' + $mutation.File)
        $text = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
        if ([regex]::Matches($text, [regex]::Escape($mutation.Before)).Count -ne 1) {
            throw "Mutation target not unique: $($mutation.Name)"
        }
        [IO.File]::WriteAllText($path, $text.Replace($mutation.Before, $mutation.After), [Text.UTF8Encoding]::new($false))
        $result = Invoke-UnitSuite $variant (Join-Path $variant 'unittest.log')
        if ($result.exitCode -ne 1 -or $result.checks -ne $baseline.checks -or -not $result.text.Contains($mutation.Expected) -or
            $result.text -match '(?m)^ImportError:|^SyntaxError:|unittest.loader._FailedTest') {
            throw "Mutation not semantically rejected after complete suite: $($mutation.Name) $variant"
        }
        $rejected += $mutation.Name
        Write-Output "MUTATION-REJECTED $($mutation.Name)"
    }
}
foreach ($file in $manifest) {
    if ((Get-FileHash -LiteralPath $file.source).Hash -cne $file.sha256 -or
        (Get-FileHash -LiteralPath $file.snapshot).Hash -cne $file.sha256) { throw 'Control test input drift' }
}
$version = & $python -B -c 'import sys,PIL;print(sys.version);print("Pillow="+PIL.__version__)'
[ordered]@{checks=$baseline.checks;mutationCount=$rejected.Count;mutations=$rejected;passed=$true;
    sourceInputCount=$manifest.Count;python=$python;pythonSha256=(Get-FileHash -LiteralPath $python).Hash;
    runtimeVersion=@($version);nativeUnityExecution=$false;steamExecution=$false;formalSaveWrites=$false} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "COMPARISON-CONTROLS checks=$($baseline.checks) mutations=$($rejected.Count) nativeUnityExecution=false $run"
exit 0
