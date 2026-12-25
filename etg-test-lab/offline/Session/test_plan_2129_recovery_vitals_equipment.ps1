#requires -Version 7.0
# Offline: compile the real snapshot code in memory. Only Unity's Vector2 is stubbed.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'

function Get-MemberSource([string]$file, [string]$signature, [int]$indent = 8) {
    $source = [IO.File]::ReadAllText((Join-Path $src $file))
    $padding = [regex]::Escape(' ' * $indent)
    $pattern = '(?ms)^' + $padding + [regex]::Escape($signature) + '(?:[ \t]*\{[^\r\n]+\}[ \t]*\r?$|[^\r\n]*\r?\n.*?^' + $padding + '\}\r?$)'
    $found = [regex]::Matches($source, $pattern)
    if ($found.Count -ne 1) { throw "Expected one declaration: $signature" }
    $found[0].Value
}

$commit = 'Session/EtgMultiplayerModSessionFloorBridge.cs'
$code = @"
using System;
public static class RecoveryVitalsEquipment2129
{
    private struct Vector2 { public float x, y; }
    private static class VitalsEquipmentWire
    {
$(Get-MemberSource 'Networking/EtgMultiplayerVitalsEquipmentWire.cs' 'internal sealed class Page')
    }
$(Get-MemberSource 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs' 'private sealed class PlayerVitals')
    private static class RecoveryCommitPort
    {
$(Get-MemberSource $commit 'internal static PlayerVitals CopyVitals(PlayerVitals source)' 12)
$(Get-MemberSource $commit 'internal static bool VitalsSame(PlayerVitals left, PlayerVitals right)' 12)
    }
$(Get-MemberSource $commit 'private static PlayerVitals CopyRecoveryVitals(PlayerVitals source)')
$(Get-MemberSource $commit 'private static bool RecoveryVitalsSame(PlayerVitals left, PlayerVitals right)')

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
    }

    public static void Run()
    {
        PlayerVitals live = new PlayerVitals {
            sequence = 43, flags = 3, health = 3.5f, maximum = 5, armor = 2, minorBlankCount = 0,
            damageTaken = 1.5, armorLost = 1, deaths = 2, curse = 5, hasFiniteAmmoGun = true, roomRewardCurse = 5.25f, statusBits = 4,
            hitboxOffset = new Vector2 { x = 1, y = 2 }, hitboxSize = new Vector2 { x = 3, y = 4 },
            lastPacket = 7.5f, equipText = "12,45,101", equipmentRevision = 19, equipmentComplete = true,
            equipmentPage = new VitalsEquipmentWire.Page {
                revision = 19, length = 9, index = 1, text = "101", width = 6 }
        };
        PlayerVitals before = CopyRecoveryVitals(live);
        Check(!ReferenceEquals(live, before), "shared vitals");
        Check(RecoveryVitalsSame(live, before), "identical snapshot rejected");
        Check(before.equipmentRevision == 19 && before.equipmentComplete, "lost equipment metadata");
        VitalsEquipmentWire.Page page = before.equipmentPage;
        Check(page != null && !ReferenceEquals(page, live.equipmentPage), "lost or shared equipment page");
        Check(page.revision == 19 && page.length == 9 && page.index == 1
            && page.text == "101" && page.width == 6, "incomplete page copy");

        live.equipmentRevision++;
        Check(!RecoveryVitalsSame(live, before), "equipmentRevision ignored");
        live.equipmentRevision--;
        live.equipmentComplete = false;
        Check(!RecoveryVitalsSame(live, before), "equipmentComplete ignored");
        live.equipmentComplete = true;

        VitalsEquipmentWire.Page current = live.equipmentPage;
        current.revision++;
        Check(!RecoveryVitalsSame(live, before), "page revision ignored");
        current.revision--;
        current.length++;
        Check(!RecoveryVitalsSame(live, before), "page length ignored");
        current.length--;
        current.index--;
        Check(!RecoveryVitalsSame(live, before), "page index ignored");
        current.index++;
        current.width++;
        Check(!RecoveryVitalsSame(live, before), "page width ignored");
        current.width--;
        current.text = "102";
        Check(page.text == "101" && !RecoveryVitalsSame(live, before), "page text shared or ignored");
        current.text = "101";
        Check(RecoveryVitalsSame(live, before), "restored values rejected");

        live.equipmentPage = null;
        Check(!RecoveryVitalsSame(live, before) && !RecoveryVitalsSame(before, live), "missing page ignored");
        Check(RecoveryVitalsSame(live, CopyRecoveryVitals(live)), "two null pages rejected");
        Check(CopyRecoveryVitals(null) == null && RecoveryVitalsSame(null, null)
            && !RecoveryVitalsSame(live, null), "null vitals regression");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[RecoveryVitalsEquipment2129]::Run()
Write-Host 'PASS #2129: recovery vitals copy, independent pages, single-field changes and nulls'
