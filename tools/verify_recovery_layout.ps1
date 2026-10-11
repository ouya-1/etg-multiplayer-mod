# Recovery-handshake layout gate (ASCII only on purpose: a .ps1 without a BOM is decoded as
# ANSI by Windows PowerShell 5.1, which silently mangled a previous guard script that carried
# CJK text - see docs/next-round-implementation-plan-2026-09-13.md section 11.105).
#
# Why this exists: protocol 64 grew the full vitals record from 56 to 104 bytes (equipment-id
# text) while the recovery handshake stayed a 108-byte fixed packet whose vitals region starts
# at offset 40.  The host therefore threw IndexOutOfRangeException while building the ack for a
# client handshake and never replied, so a surviving client could never clear its resume-required
# state (measured 2026-09-19, runs 20260919-012144-173 / 20260919-012639-664).  The product now
# checks the layout at recovery init; this gate checks the *built* DLL's constants, so the same
# class of edit is caught before a four-process run.
param([string]$Product = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $Product) { $Product = Join-Path $project 'build\EtgMultiplayerMod.dll' }
$cecil = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
if (-not (Test-Path -LiteralPath $cecil)) { throw "Mono.Cecil not found: $cecil" }
Add-Type -Path $cecil
$module = [Mono.Cecil.ModuleDefinition]::ReadModule($Product)
$plugin = $module.Types | Where-Object { $_.FullName -eq 'EtgMultiplayer.EtgMultiplayerPlugin' }
if ($plugin -eq $null) { throw "EtgMultiplayerPlugin not found in $Product" }
function Read-Const([string]$name) {
    $field = $plugin.Fields | Where-Object { $_.Name -eq $name } | Select-Object -First 1
    if ($field -eq $null) { throw "constant not found: $name" }
    return [int]$field.Constant
}
$size = Read-Const 'RecoveryHandshakeSize'
$offset = Read-Const 'RecoveryHandshakeVitalsOffset'
$core = Read-Const 'VitalsCoreSize'
$tail = Read-Const 'RecoveryHandshakeTailOffset'
$full = Read-Const 'VitalsRecordSize'
$summary = "handshake size=" + $size + " vitalsOffset=" + $offset + " coreRecord=" + $core +
    " fullRecord=" + $full + " tail=" + $tail
Write-Host $summary
# Rule 1: the core record must fit in the region in front of the handshake's own trailing fields.
# Rule 2: the trailing fields plus their 12 bytes must fit in the packet.
# Rule 3: the full (equipment-carrying) record must NOT be claimed by the handshake layout; if it
# ever fits, this gate should be revisited together with the reader/writer that use it.
if ($env:ETGM_LAYOUT_NEGATIVE_CONTROL -eq '1') { $size = 100 }   # negative control: must fail
$failures = 0
if ($offset + $core -gt $tail) { Write-Host "FAIL handshake vitals region overlaps the handshake tail"; $failures++ }
if ($tail + 12 -gt $size) { Write-Host "FAIL handshake tail fields do not fit"; $failures++ }
if ($offset + $core -le 0) { Write-Host "FAIL handshake vitals region is empty"; $failures++ }
if ($failures -eq 0) { Write-Host 'RECOVERY-LAYOUT-OK' } else { Write-Host ("RECOVERY-LAYOUT-FAILURES " + $failures) }
if ($failures -ne 0) { exit 1 }
