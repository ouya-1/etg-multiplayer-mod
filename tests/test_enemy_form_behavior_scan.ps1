#requires -Version 7.0
<#
.SYNOPSIS
    #371 离线：`FindBehavior` 必须能进 `AttackBehaviorGroup` 里找行为（Miner/Met 的真实形状）。

.DESCRIPTION
    产品 `src/EtgMultiplayerEnemyForm.cs` 的 `FindBehavior`/`Scan`/`ScanGroup` 三个静态方法从
    源码里按精确文本切片（记录偏移与源 SHA256），配最小桩编译执行。桩只复现真实类型的形状：
    `BehaviorSpeculator` 的五个列表、`AttackBehaviorGroup.AttackBehaviors` 里放
    `AttackGroupItem`、真正的行为在 `item.Behavior` 上——与反编译源一致。

    正向：直接挂在 `AttackBehaviors` 上能找到；嵌在分组里也要能找到（原版在这里返回 null）。
    负控：分组里没有目标类型时必须是 null（不能把第一个元素顶上来）；speculator 为 null 也是 null。
#>
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$run = Join-Path $project ('build/enemy-form-scan-' + $stamp)
New-Item -ItemType Directory -Force -Path $run | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$source = Join-Path $project 'src/EtgMultiplayerEnemyForm.cs'
$text = [IO.File]::ReadAllText($source)
$start = $text.IndexOf('        private static T FindBehavior<T>(BehaviorSpeculator speculator)', [StringComparison]::Ordinal)
if ($start -lt 0) { throw 'FindBehavior marker not found' }
$endMarker = '            return null;
        }

        private static int IntOf('
$end = $text.IndexOf($endMarker, $start, [StringComparison]::Ordinal)
if ($end -lt 0) { throw 'FindBehavior end marker not found' }
$slice = $text.Substring($start, $end - $start) + '            return null;
        }'
$slice = $slice -replace 'private static T', 'internal static T'
$slice = $slice -replace 'private static Exception', 'internal static Exception'
$slice = $slice -replace 'private static bool BoolOf', 'internal static bool BoolOf'
$slice = $slice -replace 'private static bool go_', 'internal static bool go_'

$stubs = @'
using System;
using System.Collections;
using System.Collections.Generic;
public class BehaviorBase { }
public class OverrideBehaviorBase : BehaviorBase { }
public class TargetBehaviorBase : BehaviorBase { }
public class MovementBehaviorBase : BehaviorBase { }
public class AttackBehaviorBase : BehaviorBase { }
public class AttackBehaviorGroup : AttackBehaviorBase
{
    public class AttackGroupItem
    {
        public string NickName;
        public AttackBehaviorBase Behavior;
    }
    public List<AttackGroupItem> AttackBehaviors;
}
public class TransformBehavior : AttackBehaviorBase { private int m_state; }
public class KeybulletFleeBehavior : MovementBehaviorBase { private int m_state; }
public class ShootGunBehaviorStub : AttackBehaviorBase { }
public class BehaviorSpeculator
{
    public List<OverrideBehaviorBase> OverrideBehaviors;
    public List<TargetBehaviorBase> TargetBehaviors;
    public List<MovementBehaviorBase> MovementBehaviors;
    public List<AttackBehaviorBase> AttackBehaviors;
    public List<BehaviorBase> OtherBehaviors;
}
public class AIActor { }
public class TankTreaderController { }
public class GameObject { }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
'@

$body = @'

        public static TransformBehavior FindTransformForTest(BehaviorSpeculator speculator)
        { return FindBehavior<TransformBehavior>(speculator); }

        public static KeybulletFleeBehavior FindKeybulletForTest(BehaviorSpeculator speculator)
        { return FindBehavior<KeybulletFleeBehavior>(speculator); }
    }
}
public static class Program
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }

    public static int Main()
    {
        var direct = new BehaviorSpeculator { AttackBehaviors = new List<AttackBehaviorBase> { new TransformBehavior() } };
        Check(object.ReferenceEquals(EtgMultiplayer.EtgMultiplayerPlugin.FindTransformForTest(direct),
            direct.AttackBehaviors[0]), "direct attack behaviour found");

        var target = new TransformBehavior();
        var group = new AttackBehaviorGroup { AttackBehaviors = new List<AttackBehaviorGroup.AttackGroupItem> {
            new AttackBehaviorGroup.AttackGroupItem { Behavior = new ShootGunBehaviorStub() },
            new AttackBehaviorGroup.AttackGroupItem { Behavior = target } } };
        var grouped = new BehaviorSpeculator { AttackBehaviors = new List<AttackBehaviorBase> { group } };
        Check(object.ReferenceEquals(EtgMultiplayer.EtgMultiplayerPlugin.FindTransformForTest(grouped), target),
            "grouped attack behaviour found");

        var otherGroup = new AttackBehaviorGroup { AttackBehaviors = new List<AttackBehaviorGroup.AttackGroupItem> {
            new AttackBehaviorGroup.AttackGroupItem { Behavior = new ShootGunBehaviorStub() } } };
        var other = new BehaviorSpeculator { AttackBehaviors = new List<AttackBehaviorBase> { otherGroup } };
        Check(EtgMultiplayer.EtgMultiplayerPlugin.FindKeybulletForTest(other) == null,
            "missing grouped type stays null");
        Check(EtgMultiplayer.EtgMultiplayerPlugin.FindTransformForTest(null) == null,
            "null speculator stays null");

        Console.WriteLine("EnemyFormBehaviorScan: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
'@

$generated = Join-Path $run 'EnemyFormBehaviorScan.cs'
[IO.File]::WriteAllText($generated, $stubs + "`n" + $slice + "`n" + $body, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $run 'EnemyFormBehaviorScan.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/out:" + $exe) $generated
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(EnemyFormBehaviorScan)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(EnemyFormBehaviorScan)' }

# 负控：把 Scan 换回「只认第一层」的旧实现，分组用例必须失败（否则这条测试没在测东西）。
$mutant = $slice -replace '
                AttackBehaviorGroup group = list\[i\] as AttackBehaviorGroup;', "`n                AttackBehaviorGroup group = null;"
if ($mutant -ceq $slice) { throw 'MUTATION_TARGET_NOT_FOUND' }
$mutantFile = Join-Path $run 'MutantScan.cs'
[IO.File]::WriteAllText($mutantFile, $stubs + "`n" + $mutant + "`n" + $body, [Text.UTF8Encoding]::new($false))
$mutantExe = Join-Path $run 'MutantScan.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/out:" + $mutantExe) $mutantFile | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(mutant)' }
& $mutantExe | Out-Null
if ($LASTEXITCODE -ne 1) { throw ('MUTATION_SURVIVED exit=' + $LASTEXITCODE) }
Write-Output 'MUTATION_KILLED first-layer-only'

$receipt = [ordered]@{
    schema = 1; source = $source
    sourceSha256 = (Get-FileHash -LiteralPath $source).Hash
    sliceStart = $start; sliceLength = $slice.Length
    outputDirectory = $run
}
$receipt | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
Write-Output ('ENEMY_FORM_SCAN_OK ' + $run)
