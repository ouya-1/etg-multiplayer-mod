#Requires -Version 7.0
param([string]$RepoRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$probe = Join-Path $RepoRoot 'tests/GenerationProbe.cs'
$fixture = Join-Path $RepoRoot 'tests/fixtures/boss-presentation-beholster-room/fixture.json'
$text = Get-Content -LiteralPath $probe -Raw
$config = Get-Content -LiteralPath $fixture -Raw | ConvertFrom-Json
$checks = [Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Ok) { $checks.Add([pscustomobject]@{name=$Name;ok=$Ok}) }
Check 'BOSSROOM emits guid=' ($text -match 'BOSSROOM\\t.*guid=')
Check 'BOSSROOM emits placed=' ($text -match 'BOSSROOM\\t.*placed=')
Check 'prototype placedObjects is read' ($text -match 'enemyBehaviourGuid')
Check 'injected selftest present' ($text -match 'etgm-gen-self-test')
Check 'wrong-guid negative selftest present' ($text -match 'etgm-gen-self-test-wrong')
Check 'injected known guid matches fixture' ($text.Contains([string]$config.bossGuid))
$synthetic = 'BOSSROOM' + [char]9 + 'InjectedBeholsterRoom' + [char]9 + 'guid=' + [string]$config.bossGuid + [char]9 + 'placed=1'
Check 'synthetic known-guid line parses' ($synthetic -match ('BOSSROOM\t.*guid=' + [regex]::Escape([string]$config.bossGuid) + '\tplaced=1'))
Check 'negative control changed guid rejected' (-not ($synthetic.Replace([string]$config.bossGuid,'00000000000000000000000000000000') -match ('guid=' + [regex]::Escape([string]$config.bossGuid))))
$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
if ($fail.Count) { throw ('BOSSROOM identity checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS bossroom identity structure checks=' + $checks.Count)
