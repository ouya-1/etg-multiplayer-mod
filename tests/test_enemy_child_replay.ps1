#requires -Version 7.0
<#
.SYNOPSIS
    #369 离线：主机采样里的「重播 → 代次递增」判定（单帧剪辑不得每帧递增）。

.DESCRIPTION
    判定代码是 6 行，内嵌在 `SampleEnemyChild`（依赖整个插件类），无法直接调用。这里从产品源码
    `src/EtgMultiplayerEnemyChildAnimator.cs` 按精确文本切片（记录源码路径与切片偏移，不生成哈希回执），配最小桩编译执行。
    桩只复现判定用到的形状：`record.clipHash/frame/flags`、`slot.observedClipHash/observedFrame/
    observedPlaying/observedGeneration/animator.CurrentClip`、`tk2dSpriteAnimationClip.frames/wrapMode`。

    正向：多帧 Once 剪辑帧号回退 → 递增；多帧剪辑由 playing 变 stopped 再 playing → 递增。
    负向（本轮实机缺陷）：1 帧 Once 剪辑每帧 playing 0/1 翻转 → **不得**递增（native-369j 实测 1034 次）。
    负控：把 `!singleFrame` 去掉（退回旧行为），单帧用例必须失败。
#>
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $project ('build/enemy-child-replay-' + $stamp) }
New-Item -ItemType Directory -Path $run | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$source = Join-Path $project 'src/EtgMultiplayerEnemyChildAnimator.cs'
$text = [IO.File]::ReadAllText($source)
$startMarker = '                bool playing = (record.flags & EnemyChildAnimatorWire.Playing) != 0;'
$start = $text.IndexOf($startMarker, [StringComparison]::Ordinal)
if ($start -lt 0) { throw 'replay-detection start marker not found' }
# 切片必须包含「读完之后把这一帧的事实写回 slot」的三行，否则 Playing/帧号永远不变，
# 测试就根本没在模拟采样循环（第一版就漏了这三行，负控因此杀不掉）。
$endMarker = '                record.generation = slot.observedGeneration;'
$end = $text.IndexOf($endMarker, $start, [StringComparison]::Ordinal)
if ($end -lt 0) { throw 'replay-detection end marker not found' }
$slice = $text.Substring($start, $end - $start)

$stubs = @'
using System;
namespace EtgMultiplayer
{
    public static class EnemyChildAnimatorWire
    {
        public const byte Playing = 1;
    }
    public sealed class EnemyChildSlotStub
    {
        public StubAnimator animator;
        public uint observedClipHash;
        public byte observedFrame;
        public bool observedPlaying;
        public byte observedGeneration;
    }
    public sealed class StubRecord
    {
        public uint clipHash;
        public byte frame;
        public byte flags;
        public byte generation;
    }
    public sealed class StubClip
    {
        // 切片写的是 `tk2dSpriteAnimationClip.WrapMode.Once`，所以桩要有同名的嵌套枚举。
        public enum WrapMode { Once, Loop }
        public bool[] frames;
        public WrapMode wrapMode;
    }
    public sealed class StubAnimator
    {
        public StubClip CurrentClip;
    }
    namespace Internal
    {
        // 切片只用这些类型名；把产品的 tk2d 类型别名成本桩。
        using tk2dSpriteAnimationClip = EtgMultiplayer.StubClip;
        using tk2dSpriteAnimator = EtgMultiplayer.StubAnimator;
        public static class ReplayDetection
        {
            public static void Sample(EnemyChildSlotStub slot, StubRecord record)
            {
'@

$body = @'
            }
        }
    }
}

public static class Program
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }

    private static EtgMultiplayer.StubClip Clip(int frames, EtgMultiplayer.StubClip.WrapMode wrap)
    {
        var clip = new EtgMultiplayer.StubClip { frames = new bool[frames], wrapMode = wrap };
        return clip;
    }

    private static EtgMultiplayer.EnemyChildSlotStub Slot(EtgMultiplayer.StubClip clip, byte gen = 0,
        bool playing = true, byte frame = 0, uint hash = 7u)
    {
        return new EtgMultiplayer.EnemyChildSlotStub
        {
            animator = new EtgMultiplayer.StubAnimator { CurrentClip = clip },
            observedGeneration = gen, observedPlaying = playing, observedFrame = frame, observedClipHash = hash
        };
    }

    private static void Step(EtgMultiplayer.EnemyChildSlotStub slot, bool playing, byte frame, uint hash = 7u)
    {
        var record = new EtgMultiplayer.StubRecord { clipHash = hash, frame = frame };
        if (playing) record.flags |= EtgMultiplayer.EnemyChildAnimatorWire.Playing;
        EtgMultiplayer.Internal.ReplayDetection.Sample(slot, record);
    }

    public static int Main()
    {
        // 单帧 Once 剪辑：每帧 playing 在 0/1 之间翻转（native-369j 的 GunNut_Chain blank）。
        var single = Slot(Clip(1, EtgMultiplayer.StubClip.WrapMode.Once), gen: 10, playing: true, frame: 0);
        for (int i = 0; i < 20; i++) Step(single, i % 2 == 0, 0);
        Check(single.observedGeneration == 10, "single-frame Once never bumps the generation");

        // 多帧 Once：帧号回退 = 真重播，必须递增。
        var once = Slot(Clip(8, EtgMultiplayer.StubClip.WrapMode.Once), gen: 3, playing: true, frame: 7);
        Step(once, true, 0);
        Check(once.observedGeneration == 4, "multi-frame Once frame regression bumps once");

        // 多帧 Once：playing 由停转起 = 重播，仍必须递增（旧语义不许放宽）。
        var resumed = Slot(Clip(8, EtgMultiplayer.StubClip.WrapMode.Once), gen: 3, playing: false, frame: 2);
        Step(resumed, true, 2);
        Check(resumed.observedGeneration == 4, "playing resume still bumps on a multi-frame clip");

        // 多帧 Loop：帧号回退不算重播（循环本来就会回绕）。注意这里只测帧回绕——
        // multi-frame 剪辑上的 playing 0→1 仍然算重播（singleFrame 为 false，判据未被放宽）。
        var loop = Slot(Clip(8, EtgMultiplayer.StubClip.WrapMode.Loop), gen: 5, playing: true, frame: 7);
        Step(loop, true, 0);
        Check(loop.observedGeneration == 5, "loop wrap is not a restart");

        Console.WriteLine("ENEMY_CHILD_REPLAY: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
'@

$generated = Join-Path $run 'EnemyChildReplayTests.cs'
[IO.File]::WriteAllText($generated, $stubs + "`n" + $slice + "`n" + $body, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $run 'EnemyChildReplayTests.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/out:" + $exe) $generated
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(EnemyChildReplay)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(EnemyChildReplay)' }

# 负控：去掉 `!singleFrame`（退回旧行为），单帧用例必须失败。
$mutant = $slice -replace '&& !singleFrame', ''
if ($mutant -ceq $slice) { throw 'MUTATION_TARGET_NOT_FOUND' }
$mutantFile = Join-Path $run 'MutantReplay.cs'
[IO.File]::WriteAllText($mutantFile, $stubs + "`n" + $mutant + "`n" + $body, [Text.UTF8Encoding]::new($false))
$mutantExe = Join-Path $run 'MutantReplay.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/out:" + $mutantExe) $mutantFile | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(mutant)' }
& $mutantExe | Out-Null
if ($LASTEXITCODE -ne 1) { throw ('MUTATION_SURVIVED exit=' + $LASTEXITCODE) }
Write-Output 'MUTATION_KILLED single-frame-generation-bump'

$receipt = [ordered]@{ schema = 1; source = $source
    sliceStart = $start; sliceLength = $slice.Length; outputDirectory = $run }
$receipt | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
Write-Output ('ENEMY_CHILD_REPLAY_OK ' + $run)
exit 0
