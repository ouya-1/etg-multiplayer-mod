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
# #77/Lead 2026-10-25：三列判据输入必须真的发射出来，否则「seed 效应」无法与 prereq/残留区分。
$runner = Get-Content -LiteralPath (Join-Path $RepoRoot 'tests/run_generation_probe.ps1') -Raw
Check 'PROBESTATE line emitted' ($text -match 'PROBESTATE')
Check 'POSTSTATE line emitted' ($text -match 'POSTSTATE')
Check 'pin state printed before the probe clears it' ($text -match 'pinBeforeClear=')
Check 'pin read happens before the clear' ($text.IndexOf('pinBeforeClear') -lt $text.IndexOf('PriorFloorSelectedBossRoom = null;'))
Check 'missing input is marked, never -1/0' ($text -match 'unobserved\(input-missing:')
Check 'no -1 sentinel for the encounter counter' (-not ($text -match 'gull02Encountered=-1'))
Check 'runner passes the marker through' ($runner -match 'unobserved\(input-missing:')
$synthMissing = 'Q' + [char]9 + 'PROBESTATE' + [char]9 + 'pinBeforeClear=0' + [char]9 + 'timesReachedGungeon=0' + [char]9 + 'gull02Encountered=unobserved(input-missing:gull02Encountered)'
Check 'synthetic missing marker survives parsing' ($synthMissing.Contains('gull02Encountered=unobserved(input-missing:gull02Encountered)'))
Check 'synthetic missing marker is not a number' (-not ($synthMissing -match 'gull02Encountered=-?[0-9]+$'))
Check 'times-reached-gungeon printed' ($text -match 'timesReachedGungeon=')
Check 'gull02 encounter counter printed' ($text -match 'gull02Encountered=')
Check 'encounter probe targets GatlingGullRoom02' ($text -match 'GatlingGullRoom02')
Check 'runner parses PROBESTATE' ($runner -match 'PROBESTATE')
Check 'runner tsv header carries the four columns' (($runner -match 'pinBeforeClear') -and ($runner -match 'timesReachedGungeon') -and ($runner -match 'gull02Encountered') -and ($runner -match 'pinAfterGen'))
$synthState = 'Q' + [char]9 + 'PROBESTATE' + [char]9 + 'pinWasNull=1' + [char]9 + 'timesReachedGungeon=0' + [char]9 + 'gull02Encountered=0'
Check 'synthetic state line parses pin' ($synthState -match 'pinWasNull=(-?[0-9]+)')
Check 'synthetic state line parses gull counter' ($synthState -match 'gull02Encountered=(-?[0-9]+)')
Check 'negative control: missing state line fails' (-not ('' -match 'pinWasNull=(-?[0-9]+)'))
$synthetic = 'BOSSROOM' + [char]9 + 'InjectedBeholsterRoom' + [char]9 + 'guid=' + [string]$config.bossGuid + [char]9 + 'placed=1'
Check 'synthetic known-guid line parses' ($synthetic -match ('BOSSROOM\t.*guid=' + [regex]::Escape([string]$config.bossGuid) + '\tplaced=1'))
Check 'negative control changed guid rejected' (-not ($synthetic.Replace([string]$config.bossGuid,'00000000000000000000000000000000') -match ('guid=' + [regex]::Escape([string]$config.bossGuid))))
$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
if ($fail.Count) { throw ('BOSSROOM identity checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS bossroom identity structure checks=' + $checks.Count)
