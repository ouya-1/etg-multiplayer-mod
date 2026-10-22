#requires -Version 7.0
# #262 lane 262-b1: offline red/green gate for the N4 ON_ACTIVE_ITEM fixture mount defect.
#
# It executes the REAL ON_ACTIVE_ITEM block extracted from a fixture source against a minimal
# model of the game's own branch semantics:
#   decompiled/PlayerItem.cs:505-581         PlayerItem.Pickup: clone branch when no DebrisObject
#                                            and ForceAsExtant == false; mounts the input instance
#                                            only when DebrisObject != null || ForceAsExtant.
#   decompiled/PlayerController.cs:5368-5399 GetEquippedWith: activeItems.Add(item) only when the
#                                            id is absent; duplicate ids go to the stack/destroy branch.
#   decompiled/PickupObject.cs:172-175       ShouldBeDestroyedOnExistence is constant false.
#
# Red arm  : fixture at -LegacyRev (default f4686f2^ = adc39c4) must fail with the historical
#            "Native active item Pickup did not mount the input item." error (exit 1).
# Green arm: current fixture source must mount the exact input instance (exit 0, mountedInput=True).
# Mutants  : semantic-red M1/M2 (ForceAsExtant removed / moved after Pickup) must fail the probe;
#            static-red M3/M5 (SetActive removed / mount Require removed) must fail the static
#            contract. These are reported as semantic vs static, never faked as semantic red.
# Static   : the current accepted-fix shape is asserted (ForceAsExtant before Pickup, component
#            null check, SetActive, mount Require prefix, UseItem/IsActive-Uncovered retained).
#
# Offline only (csc + model stubs, no Unity, no game). Green does NOT prove native runtime
# behavior; native mounting remains UNCOVERED(needs-native). productAcceptance=false.
# Explore basis: build/lane-262-b1/explore-report.md sha256 4ab05297654213ccf530e7b862525b30b6606b8f13c4c63be2c37b619156c089.
[CmdletBinding()]
param(
    [ValidateSet('Red','Green','Both')][string]$Mode = 'Both',
    [string]$FixturePath,
    [string]$LegacyRev = 'adc39c4ba4a1de56962e051f5601e748c58d0d07',
    [string]$OutDirectory,
    [switch]$KeepGenerated
)

$ErrorActionPreference = 'Stop'
$OutputEncoding = [Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$nl = [Environment]::NewLine

$project = Split-Path -Parent $PSScriptRoot
$marker = 'else if (controller.Trigger == HoveringGunSynergyProcessor.TriggerStyle.ON_ACTIVE_ITEM)'
$runStamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = if ($OutDirectory) { [IO.Path]::GetFullPath($OutDirectory) } else { Join-Path $project ('build/lane-262-b1/offline-' + $runStamp) }
if (Test-Path -LiteralPath $out) { throw "OutDirectory must be fresh: $out" }
$null = New-Item -ItemType Directory -Path $out
$generated = Join-Path $out 'generated'
$null = New-Item -ItemType Directory -Path $generated

$fixtureRel = 'tests/GunSyncFixtureActions.cs'
if (-not $FixturePath) { $FixturePath = Join-Path $project $fixtureRel }

function Get-FixtureText([string]$Rev, [string]$Path) {
    if ($Rev) {
        $raw = @(& git -C $project show ($Rev + ':' + $fixtureRel) 2>&1)
        if ($LASTEXITCODE -ne 0) { throw ('git show failed for ' + $Rev + ': ' + ($raw -join ' ')) }
        return ($raw -join $nl)
    }
    if (-not (Test-Path -LiteralPath $Path)) { throw ('fixture source not found: ' + $Path) }
    return Get-Content -LiteralPath $Path -Raw
}

function Get-MountBlock([string]$Text) {
    $at = $Text.IndexOf($marker, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw 'ON_ACTIVE_ITEM marker not found in fixture source.' }
    $open = $Text.IndexOf('{', $at)
    if ($open -lt 0) { throw 'ON_ACTIVE_ITEM block open brace not found.' }
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        $ch = $Text[$i]
        if ($ch -eq '{') { $depth++ }
        elseif ($ch -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($open + 1, $i - $open - 1) }
        }
    }
    throw 'ON_ACTIVE_ITEM block is unbalanced.'
}

function Test-MountBlock([string]$Block) {
    $checks = [ordered]@{}
    $checks.instantiate_call_present = $Block.Contains('Instantiate(')
    $checks.getcomponent_playeritem = $Block.Contains('GetComponent<PlayerItem>()')
    $checks.require_component_nonnull = $Block.Contains('Require(activeItem != null')
    $checks.setactive_true = $Block.Contains('SetActive(true)')
    $forceAt = $Block.IndexOf('ForceAsExtant = true', [StringComparison]::Ordinal)
    $pickupAt = $Block.IndexOf('activeItem.Pickup(player)', [StringComparison]::Ordinal)
    $checks.force_before_pickup = ($forceAt -ge 0 -and $pickupAt -ge 0 -and $forceAt -lt $pickupAt)
    $checks.require_contains_prefix = $Block.Contains('Require(player.activeItems.Contains(activeItem), "Native active item Pickup did not mount the input item.')
    $checks.useitem_uncovered = ($Block.Contains('Invoke(player, "UseItem")') -and $Block.Contains('Uncovered("Native active item did not enter its active interval'))
    return $checks
}

function Test-AllChecks($Checks) {
    foreach ($value in $Checks.Values) { if (-not $value) { return $false } }
    return $true
}

function Get-FailedChecks($Checks) {
    return @($Checks.Keys | Where-Object { -not $Checks[$_] })
}

function New-MutantBlock([string]$Block, [string]$Name) {
    switch ($Name) {
        'M1_remove_force' {
            $mutated = [regex]::Replace($Block, '(?m)^[ \t]*activeItem\.ForceAsExtant = true;[ \t]*\r?\n', '')
            if ($mutated -ceq $Block) { throw 'M1 mutation did not change the block.' }
            return $mutated
        }
        'M2_force_after_pickup' {
            $mutated = [regex]::Replace($Block, '(?m)^[ \t]*activeItem\.ForceAsExtant = true;[ \t]*\r?\n', '')
            $needle = 'activeItem.Pickup(player);'
            if (-not $mutated.Contains($needle)) { throw 'M2 mutation lost the Pickup call.' }
            return $mutated.Replace($needle, $needle + $nl + '            activeItem.ForceAsExtant = true;')
        }
        'M3_remove_setactive' {
            $mutated = [regex]::Replace($Block, '(?m)^[ \t]*activeItem\.gameObject\.SetActive\(true\);[ \t]*\r?\n', '')
            if ($mutated -ceq $Block) { throw 'M3 mutation did not change the block.' }
            return $mutated
        }
        'M5_remove_require' {
            $mutated = [regex]::Replace($Block, '(?m)^[ \t]*Require\(player\.activeItems\.Contains\(activeItem\),[^\r\n]*\r?\n', '')
            if ($mutated -ceq $Block) { throw 'M5 mutation did not change the block.' }
            return $mutated
        }
        default { throw ('unknown mutant: ' + $Name) }
    }
}

$stub = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace UnityEngine {
  public class Object {
    public static GameObject Instantiate(GameObject original) {
      GameObject go = new GameObject();
      PlayerItem item = new PlayerItem();
      item.gameObject = go; go.item = item;
      if (original != null) {
        item.PickupObjectId = original.item != null ? original.item.PickupObjectId : 0;
        item.name = original.item != null ? original.item.name : "clone";
        if (original.item != null && original.item.debris != null) {
          DebrisObject d = new DebrisObject(); d.gameObject = go; go.debris = d; item.debris = d;
        }
      }
      return go;
    }
    public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation) { return Instantiate(original); }
    public static PlayerItem Instantiate(PlayerItem original) {
      GameObject go = Instantiate(original.gameObject);
      return go.GetComponent<PlayerItem>();
    }
    public static void Destroy(GameObject go) { if (go != null) go.destroyed = true; }
  }
  public class Vector3 { }
  public class Quaternion { public static Quaternion identity = new Quaternion(); }
  public class Transform { public Vector3 position; }
  public class Renderer { public bool enabled = true; }
  public class GameObject : Object {
    public PlayerItem item; public DebrisObject debris; public bool activeSelf = true; public bool destroyed;
    public Transform transform = new Transform(); public Renderer renderer = new Renderer();
    public T GetComponent<T>() where T : class {
      if (typeof(T) == typeof(PlayerItem)) return item as T;
      if (typeof(T) == typeof(DebrisObject)) return debris as T;
      return null;
    }
    public void SetActive(bool value) { activeSelf = value; }
  }
}

public class PickupObject { public int PickupObjectId; public string name; }
public class DebrisObject { public UnityEngine.GameObject gameObject; }
public class PlayerItem : PickupObject {
  public bool ForceAsExtant; public bool m_pickedUp; public bool m_pickedUpThisRun;
  public int numberOfUses = 1; public bool canStack; public bool activeInterval;
  public UnityEngine.GameObject gameObject; public DebrisObject debris;
  public bool IsActive { get { return m_pickedUp && activeInterval; } }
  public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
  public void ClearCooldowns() { }
  // Mirrors decompiled/PlayerItem.cs:505-581.
  public void Pickup(PlayerController p) {
    if (m_pickedUp) return;
    if (debris != null || ForceAsExtant) {
      m_pickedUp = true; m_pickedUpThisRun = true; p.GetEquippedWith(this);
    } else {
      UnityEngine.GameObject cloneGo = UnityEngine.Object.Instantiate(gameObject);
      PlayerItem clone = cloneGo.GetComponent<PlayerItem>();
      clone.m_pickedUp = true; clone.m_pickedUpThisRun = true; p.GetEquippedWith(clone);
    }
  }
}
public class PlayerController {
  public List<PlayerItem> activeItems = new List<PlayerItem>();
  public int m_selectedItemIndex; public UnityEngine.Vector3 CenterPosition = new UnityEngine.Vector3();
  // Mirrors decompiled/PlayerController.cs:5368-5399.
  public void GetEquippedWith(PlayerItem item) {
    int num = -1;
    for (int i = 0; i < activeItems.Count; i++) { if (activeItems[i].PickupObjectId == item.PickupObjectId) { num = i; break; } }
    if (num == -1) { activeItems.Add(item); }
    else { if (item.canStack) activeItems[num].numberOfUses += item.numberOfUses; else UnityEngine.Object.Destroy(item.gameObject); }
  }
}
public static class StringTableManager { public static string CurrentLanguage = "CHINESE"; }
public static class MountBlock {
  public static PlayerController Player; public static string Role = "B"; public static PlayerItem Prefab;
  public static IEnumerator Run() {
    PlayerController player = Player;
    string role = Role;
    List<UnityEngine.GameObject> ownedObjects = new List<UnityEngine.GameObject>();
    PlayerItem activeItem = null;
__BLOCK__
  }
  public static PlayerItem ResolveGunFriendshipPotion() { return Prefab; }
  public static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
  public static void Note(string kind, string detail) { }
  public static object Read(object target, string field) {
    if (field == "m_pickedUp") return ((PlayerItem)target).m_pickedUp;
    if (field == "m_selectedItemIndex") return Player.m_selectedItemIndex;
    return null;
  }
  public static void SetActionField(object target, string field, object value) { if (field == "m_selectedItemIndex") Player.m_selectedItemIndex = (int)value; }
  public static void Invoke(object target, string method) { if (method == "UseItem") { foreach (PlayerItem item in Player.activeItems) item.activeInterval = true; } }
  public static void Uncovered(string message) { Console.WriteLine("UNCOVERED " + message); }
}
public static class Program {
  static PlayerItem MakeItem(int id) {
    UnityEngine.GameObject go = new UnityEngine.GameObject();
    PlayerItem it = new PlayerItem(); it.gameObject = go; it.PickupObjectId = id; it.name = "PotionOfGunFriendship"; go.item = it;
    return it;
  }
  public static int Main() {
    PlayerController player = new PlayerController();
    MountBlock.Player = player; MountBlock.Role = "B"; MountBlock.Prefab = MakeItem(174);
    IEnumerator e = MountBlock.Run();
    try { while (e.MoveNext()) { } }
    catch (Exception ex) { Console.WriteLine("MOUNT_RED " + ex.GetType().Name + ": " + ex.Message); return 1; }
    bool mountedInput = player.activeItems.Count == 1 && player.activeItems[0] != null
      && player.activeItems[0].PickupObjectId == 174 && player.activeItems[0].m_pickedUp
      && player.activeItems[0].ForceAsExtant;
    Console.WriteLine("MOUNT_GREEN activeItems=" + player.activeItems.Count + " mountedInput=" + mountedInput);
    return mountedInput ? 0 : 2;
  }
}
'@

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw ('csc.exe not found: ' + $csc) }
$framework = Split-Path -Parent $csc
$references = @('mscorlib.dll','System.dll','System.Core.dll') | ForEach-Object { Join-Path $framework $_ }

function Invoke-Probe([string]$Name, [string]$Block) {
    $dir = Join-Path $generated $Name
    $null = New-Item -ItemType Directory -Path $dir -Force
    $source = Join-Path $dir 'probe.cs'
    [IO.File]::WriteAllText($source, $stub.Replace('__BLOCK__', $Block), [Text.UTF8Encoding]::new($false))
    $exe = Join-Path $dir 'probe.exe'
    $compileArgs = @('-nologo','-noconfig','-nostdlib+','-langversion:5','-codepage:65001','-target:exe',('-out:' + $exe))
    $compileArgs += $references | ForEach-Object { '-r:' + $_ }
    $compileArgs += $source
    $compileLog = @(& $csc @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $dir 'compile.log'), (($compileLog | ForEach-Object { [string]$_ }) -join $nl), [Text.UTF8Encoding]::new($false))
    if ($compileExit -ne 0) {
        return [pscustomobject]@{ name=$Name; compileExit=$compileExit; runExit=$null; stdout=''; dir=$dir }
    }
    $runLog = @(& $exe 2>&1)
    $runExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $dir 'run.log'), (($runLog | ForEach-Object { [string]$_ }) -join $nl), [Text.UTF8Encoding]::new($false))
    return [pscustomobject]@{ name=$Name; compileExit=$compileExit; runExit=$runExit; stdout=(($runLog | ForEach-Object { [string]$_ }) -join $nl); dir=$dir }
}

function Get-TextSha256([string]$Text) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
    return ([BitConverter]::ToString([Security.Cryptography.SHA256]::HashData($bytes))).Replace('-','').ToLowerInvariant()
}

$result = [ordered]@{
    schema = 1
    lane = '262-b1'
    ticket = 262
    status = 'NOT_STARTED'
    mode = $Mode
    generatedAt = (Get-Date).ToString('o')
    baseline = [ordered]@{ mainHead='b34549d71cea80a5476cae764c00f247d3aea402'; epoch=3; productHash='54EB31AA'; wireRevision=139 }
    fixture = [ordered]@{ currentPath=$FixturePath; currentSha256=(Get-FileHash -LiteralPath $FixturePath -Algorithm SHA256).Hash.ToLowerInvariant(); legacyRev=$LegacyRev }
    red = $null
    green = $null
    mutants = [ordered]@{}
    productAcceptance = $false
    nativeUnityExecution = $false
    limits = @('model-based offline execution of the real fixture block; not Unity runtime',
               'Owner A arm, other guns/variants, IsActive window and duplicate/capacity edges remain UNCOVERED')
}
$failures = [Collections.Generic.List[string]]::new()

$currentText = Get-FixtureText '' $FixturePath
$currentBlock = Get-MountBlock $currentText
$currentChecks = Test-MountBlock $currentBlock
$result.fixture['currentBlockLines'] = ($currentBlock -split $nl).Count

if ($Mode -in @('Green','Both')) {
    $probe = Invoke-Probe 'green-current' $currentBlock
    $staticOk = Test-AllChecks $currentChecks
    $greenOk = ($probe.compileExit -eq 0 -and $probe.runExit -eq 0 -and $staticOk -and $probe.stdout.Contains('mountedInput=True'))
    $result.green = [ordered]@{
        compileExit=$probe.compileExit; runExit=$probe.runExit; stdout=$probe.stdout;
        staticChecks=$currentChecks; staticOk=$staticOk; passed=$greenOk; evidence=$probe.dir
    }
    if (-not $greenOk) { $failures.Add('green-current') }
    Write-Host ('GREEN_ARM passed=' + $greenOk + ' compile=' + $probe.compileExit + ' run=' + $probe.runExit + ' static=' + $staticOk)
}

if ($Mode -in @('Red','Both')) {
    $legacyText = Get-FixtureText $LegacyRev ''
    $legacyBlock = Get-MountBlock $legacyText
    $legacyChecks = Test-MountBlock $legacyBlock
    $probe = Invoke-Probe 'red-legacy' $legacyBlock
    $messageHit = $probe.stdout.Contains('Native active item Pickup did not mount the input item.')
    $redOk = ($probe.compileExit -eq 0 -and $probe.runExit -eq 1 -and $messageHit)
    $result.red = [ordered]@{
        legacyRev=$LegacyRev; legacySha256=(Get-TextSha256 $legacyText); compileExit=$probe.compileExit;
        runExit=$probe.runExit; stdout=$probe.stdout; messageHit=$messageHit;
        staticChecks=$legacyChecks; staticExpectedToFail=(-not (Test-AllChecks $legacyChecks));
        passed=$redOk; evidence=$probe.dir
    }
    if (-not $redOk) { $failures.Add('red-legacy') }
    Write-Host ('RED_ARM passed=' + $redOk + ' compile=' + $probe.compileExit + ' run=' + $probe.runExit + ' messageHit=' + $messageHit)
}

if ($Mode -ne 'Red') {
    $mutants = [ordered]@{
        M1_remove_force = 'semantic-red'
        M2_force_after_pickup = 'semantic-red'
        M3_remove_setactive = 'static-red'
        M5_remove_require = 'static-red'
    }
    foreach ($name in $mutants.Keys) {
        $mutantBlock = New-MutantBlock $currentBlock $name
        $checks = Test-MountBlock $mutantBlock
        $staticOk = Test-AllChecks $checks
        $entry = [ordered]@{ expectation=$mutants[$name]; staticOk=$staticOk; staticFailed=(Get-FailedChecks $checks) }
        if ($mutants[$name] -eq 'semantic-red') {
            $probe = Invoke-Probe $name $mutantBlock
            $entry.compileExit = $probe.compileExit
            $entry.runExit = $probe.runExit
            $entry.stdout = $probe.stdout
            $entry.passed = ($probe.compileExit -eq 0 -and $probe.runExit -eq 1)
        } else {
            $entry.passed = (-not $staticOk)
        }
        $result.mutants[$name] = $entry
        if (-not $entry.passed) { $failures.Add($name) }
        Write-Host ('MUTANT ' + $name + ' expected=' + $entry.expectation + ' passed=' + $entry.passed)
    }
}

$result.status = if ($failures.Count -eq 0) { 'OFFLINE_RED_GREEN_GATE_PASSED' } else { 'OFFLINE_RED_GREEN_GATE_FAILED' }
$result.failures = @($failures.ToArray())
[IO.File]::WriteAllText((Join-Path $out 'result.json'), ($result | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
Write-Host ('GATE ' + $result.status + ' out=' + $out)
if ($failures.Count -gt 0) { exit 1 }
exit 0
