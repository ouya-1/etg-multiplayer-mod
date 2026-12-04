#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('All','None','SkipAtlasSync','AllowPitWhenRecorded','AllowPitInScan','SkipFallbackFalse','ReintroduceDefaultFontOverride')]
    [string]$NegativeControl = 'All'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')

$controls = if ($NegativeControl -eq 'All') {
    @('None','SkipAtlasSync','AllowPitWhenRecorded','AllowPitInScan','SkipFallbackFalse','ReintroduceDefaultFontOverride')
} else {
    @($NegativeControl)
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$run = New-OfflineFixture $OutputDirectory 'etgm-batch3-2142-2143-'
$results = [Collections.Generic.List[object]]::new()

try {
    foreach ($control in $controls) {
        $caseDir = Join-Path $run.Scratch $control
        $caseSrc = Join-Path $caseDir 'src'
        $null = New-Item -ItemType Directory -Path $caseSrc -Force

        $files = @(
            'EtgMultiplayerLabelFont.cs',
            'EtgMultiplayerGroundDropPosition.cs',
            'EtgMultiplayerMinigameAuthority.cs',
            'EtgMultiplayerMenu.cs',
            'EtgMultiplayerPersonalPause.cs',
            'EtgMultiplayerMidRunJoin.cs',
            'EtgMultiplayerNpcOxSources.cs',
            'EtgMultiplayerNpcGunslingTaskRecovery.cs'
        )
        foreach ($file in $files) {
            Copy-Item -LiteralPath (Join-Path $SourceDirectory $file) -Destination (Join-Path $caseSrc $file) -Force
        }

        $expectedFail = $null
        switch ($control) {
            'SkipAtlasSync' {
                $target = Join-Path $caseSrc 'EtgMultiplayerLabelFont.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (bitmap != null) label.Atlas = bitmap.Atlas;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'if (false) label.Atlas = bitmap.Atlas;'))
                $expectedFail = 'FAIL label_font_syncs_bitmap_atlas'
            }
            'AllowPitWhenRecorded' {
                $target = Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (recorded && cell.type == CellType.FLOOR) return true;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'if (recorded && cell.type != CellType.WALL) return true;'))
                $expectedFail = 'FAIL drop_pit_and_covered_pit_relocate_to_nearest_floor'
            }
            'AllowPitInScan' {
                $target = Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (cell.type != CellType.FLOOR || cell.isOccupied || cell.containsTrap'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'if (cell.type == CellType.WALL || cell.isOccupied || cell.containsTrap'))
                $expectedFail = 'FAIL drop_pit_and_covered_pit_relocate_to_nearest_floor'
            }
            'SkipFallbackFalse' {
                $target = Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'return found;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'return true;'))
                $expectedFail = 'FAIL drop_no_valid_floor_falls_back_false'
            }
            'ReintroduceDefaultFontOverride' {
                $target = Join-Path $caseSrc 'EtgMultiplayerMinigameAuthority.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'label.name = "EtgmPunchoutResult";'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, $old + "`n            label.Font = manager.DefaultFont;"))
                $expectedFail = 'FAIL punchout_hud_no_default_font_override'
            }
        }

        $exePath = Join-Path $caseDir 'ThreePlayerBatch3Tests.exe'
        $compile = Invoke-OfflineFixtureProcess $run $compiler @(
            '/nologo',
            '/langversion:5',
            "/out:$exePath",
            (Join-Path $caseSrc 'EtgMultiplayerLabelFont.cs'),
            (Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'),
            (Join-Path $PSScriptRoot 'ThreePlayerBatch3Tests.cs')
        ) ("compile_$control")
        if ($compile.ExitCode -ne 0) { throw "COMPILE_FAILED ($control):`n$($compile.Text)" }

        $test = Invoke-OfflineFixtureProcess $run $exePath @($caseSrc) ("test_$control")
        Write-Host "=== CONTROL: $control ==="
        Write-Host $test.Text.TrimEnd()

        if ($control -eq 'None') {
            if ($test.ExitCode -ne 0) { throw "POSITIVE_CONTROL_FAILED:`n$($test.Text)" }
        } else {
            if ($test.ExitCode -ne 1 -or !$test.Text.Contains($expectedFail)) {
                throw "NEGATIVE_CONTROL_NOT_REJECTED ($control): expected '$expectedFail', exit=$($test.ExitCode)`n$($test.Text)"
            }
        }
        $results.Add([ordered]@{
            control = $control
            compileExit = $compile.ExitCode
            testExit = $test.ExitCode
            expectedFail = $expectedFail
            status = 'PASS'
        })
    }

    [ordered]@{
        issues = @('#2142', '#2143')
        status = 'PASS'
        controls = $results
        nativeUnityExecution = $false
        window = 'NOT_USED'
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
    Write-Host "ALL_BATCH3_CONTROLS_PASSED count=$($results.Count)"
} finally {
    Remove-OfflineFixtureScratch $run
}
