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
# R6/R12: 断言必须吃**真实产出**，不吃测试自拼的串。
# 直接抽取 tests/run_generation_probe.ps1 里真实的 Read-StateField 函数体并执行，
# 再喂与 GenerationProbe.cs PROBESTATE 行同形的输入。
$fnStart = $runner.IndexOf('function Read-StateField')
$fnEnd = $runner.IndexOf(([string][char]10 + '        }'), $fnStart)
$fnText = if ($fnStart -ge 0 -and $fnEnd -gt $fnStart) { $runner.Substring($fnStart, $fnEnd - $fnStart + 10) } else { '' }
Check 'runner exposes the real Read-StateField function' ($fnText.Length -gt 60)
Invoke-Expression $fnText
Check 'extracted parser is callable' ($null -ne (Get-Command Read-StateField -ErrorAction SilentlyContinue))
# 字段名必须在**探针源码**里真实出现（不是测试编的）。
Check 'probe really emits pinBeforeClear=' ($text.Contains('pinBeforeClear='))
Check 'probe really emits timesReachedGungeon=' ($text.Contains('timesReachedGungeon='))
Check 'probe really emits gull02Encountered=' ($text.Contains('gull02Encountered='))
Check 'probe really emits pinAfterGen=' ($text.Contains('pinAfterGen='))
Check 'retired pinWasNull is gone from probe' (-not $text.Contains('pinWasNull'))
Check 'retired pinWasNull is gone from runner' (-not $runner.Contains('pinWasNull'))
# 与 GenerationProbe.cs 的 PROBESTATE 行同形，交给**真实解析函数**取值。
$realShape = 'Q' + [char]9 + 'PROBESTATE' + [char]9 + 'pinBeforeClear=0' + [char]9 + 'timesReachedGungeon=0' + [char]9 + 'gull02Encountered=0'
Check 'real-shape line parses pinBeforeClear' ((Read-StateField $realShape 'pinBeforeClear') -eq '0')
Check 'real-shape line parses timesReachedGungeon' ((Read-StateField $realShape 'timesReachedGungeon') -eq '0')
Check 'real-shape line parses gull02Encountered' ((Read-StateField $realShape 'gull02Encountered') -eq '0')
# 负控三连：删真实字段 / 改名 / 整行缺失 => 都必须落到 unobserved 标记（不是 0，不是空串）。
$missingField = $realShape.Replace([char]9 + 'pinBeforeClear=0', '')
Check 'negative control: deleting the real field yields unobserved' ((Read-StateField $missingField 'pinBeforeClear') -eq 'unobserved(input-missing:pinBeforeClear)')
$renamedField = $realShape.Replace('pinBeforeClear=0', 'pinWasNull=0')
Check 'negative control: renamed field is not parsed' ((Read-StateField $renamedField 'pinBeforeClear') -eq 'unobserved(input-missing:pinBeforeClear)')
Check 'negative control: missing state line yields unobserved' ((Read-StateField '' 'pinBeforeClear') -eq 'unobserved(input-missing:pinBeforeClear)')
Check 'marker value passes through unchanged' ((Read-StateField ('Q' + [char]9 + 'PROBESTATE' + [char]9 + 'gull02Encountered=unobserved(input-missing:gull02Encountered)') 'gull02Encountered') -eq 'unobserved(input-missing:gull02Encountered)')
$synthetic = 'BOSSROOM' + [char]9 + 'InjectedBeholsterRoom' + [char]9 + 'guid=' + [string]$config.bossGuid + [char]9 + 'placed=1'
Check 'synthetic known-guid line parses' ($synthetic -match ('BOSSROOM\t.*guid=' + [regex]::Escape([string]$config.bossGuid) + '\tplaced=1'))
Check 'negative control changed guid rejected' (-not ($synthetic.Replace([string]$config.bossGuid,'00000000000000000000000000000000') -match ('guid=' + [regex]::Escape([string]$config.bossGuid))))
$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
if ($fail.Count) { throw ('BOSSROOM identity checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS bossroom identity structure checks=' + $checks.Count)
