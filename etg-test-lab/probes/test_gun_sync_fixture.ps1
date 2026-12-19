#requires -Version 7.0
[CmdletBinding()]
param([switch]$SkipCompile)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$passed = [Collections.Generic.List[string]]::new()
function Check([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "FAIL $Name" }
    $passed.Add($Name)
}
function Reject([scriptblock]$Action, [string]$Name) {
    $rejected = $false
    try { $null = & $Action } catch { $rejected = $true }
    Check $rejected $Name
}

# #226：kind4 悬浮召唤枪线格式的形状断言。产品 wire 真源（Unity-free）与产品发送/接收共用同一份代码；
# 这里用冻结 csc 编一次探针、在临时目录里跑完即删，断常量/合法 12B 载荷/负控/旧 kind 正控/容量上界。
# 失败直接 throw（离线门红），不用“未覆盖”掩盖闸门缺陷。
$probeSource = @'
using System;
using EtgMultiplayer;

internal static class HoverWireShapeProbe
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        if (!condition) { Console.WriteLine("HOVERWIRE FAIL " + name); Environment.Exit(1); }
        checks++;
        Console.WriteLine("HOVERWIRE PASS " + name);
    }

    private static void Reject(bool shape, string name) { Check(!shape, name); }

    private static byte[] Hover(byte[] extraFlags = null, bool[] withDefinition = null,
        int[] definitionLengths = null, int[] gunIds = null, byte[] creatorKinds = null,
        int[] clips = null, int[] frames = null, int[] angles = null)
    {
        return CompanionsForTest.BuildHoverStateForTest(1, 136, new uint[] { 77u },
            gunIds != null ? gunIds : new int[] { 16 }, new int[] { 3 }, new float[] { 90f },
            new float[] { 1.5f }, new float[] { -2.25f }, new byte[] { 1 },
            creatorKinds != null ? creatorKinds : new byte[] { 0 },
            clips != null ? clips : new int[] { 0 }, frames != null ? frames : new int[] { 0 },
            angles != null ? angles : new int[] { 0 },
            extraFlags != null ? extraFlags : new byte[] { 0 },
            withDefinition != null ? withDefinition : new bool[] { true },
            definitionLengths != null ? definitionLengths : new int[] { 12 });
    }

    private static void Main()
    {
        // 1) 常量与布局：与产品共用同一份定义，不复制数字。
        Check(CompanionsWire.KindHover == 4, "const-kind-hover");
        Check(CompanionsWire.HoverPoseLength == 12, "const-pose-length");
        Check(CompanionsWire.FlagHoverYFlip == 16, "const-yflip-flag");
        Check(CompanionsWire.FlagDefinition == 1, "const-definition-flag");
#if LEGACY_ZERO_HOVER_SENTINEL
        Check(CompanionsWire.StateHeader == 22 && CompanionsWire.RecordHeaderSize == 10
            && CompanionsWire.MaxRecords == 20, "const-state-layout");
        Check(CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize
            + CompanionsWire.HoverPoseLength == 44, "const-record-layout");
#else
        Check(CompanionsWire.StateHeader == 26 && CompanionsWire.RecordHeaderSize == 18
            && CompanionsWire.MaxRecords == 32, "const-state-layout");
        Check(CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize
            + CompanionsWire.HoverPoseLength == 56, "const-record-layout");
#endif

        // 2) 合法 kind4：12B 姿态载荷写在 definition 里，随全量表每拍重发。
        byte[] good = Hover(null, null, null, null, null, null, null, null);
        Check(CompanionsWire.IsStateShape(good, 136), "valid-shape");
        int key, defOffset, defLength, next;
        byte flags, kind;
        int clip, frame, angle;
        Check(CompanionsWire.TryReadRecord(good, CompanionsWire.StateHeader, out key, out flags,
            out kind, out clip, out frame, out angle, out defOffset, out defLength, out next),
            "valid-read");
        Check(unchecked((uint)key) == 77u && kind == CompanionsWire.KindHover
            && flags == CompanionsWire.FlagDefinition && clip == 0 && frame == 0 && angle == 0,
            "valid-header");
        Check(defOffset == CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize
            && defLength == CompanionsWire.HoverPoseLength
            && next == defOffset + CompanionsWire.HoverPoseLength, "valid-layout");
        int gunId, spriteId;
        float aim, relX, relY;
        byte creatorIndex, creatorKind;
        Check(CompanionsWire.HoverPose(good, defOffset, defLength, out gunId, out spriteId,
            out aim, out relX, out relY, out creatorIndex, out creatorKind), "valid-pose-read");
        Check(gunId == 16 && spriteId == 3 && Math.Abs(aim - 90f) <= 0.01f
            && Math.Abs(relX - 1.5f) <= 0.01f && Math.Abs(relY + 2.25f) <= 0.01f
            && creatorIndex == 1 && creatorKind == 0, "valid-pose-values");
        uint entryKey;
        byte entryFlags;
        int entryGunId, entrySpriteId;
        float entryAim, entryRelX, entryRelY;
        byte entryCreatorIndex, entryCreatorKind;
        Check(CompanionsForTest.HoverStateEntry(good, 0, out entryKey, out entryFlags,
            out entryGunId, out entrySpriteId, out entryAim, out entryRelX, out entryRelY,
            out entryCreatorIndex, out entryCreatorKind) && entryKey == 77u
            && entryGunId == 16, "valid-entry");
        uint stateKey;
        byte stateKind;
        int stateClip, stateFrame, stateAngle, itemId;
        string guid;
        Check(CompanionsForTest.StateEntry(good, 0, out stateKey, out stateKind, out stateClip,
            out stateFrame, out stateAngle, out guid, out itemId)
            && stateKind == CompanionsWire.KindHover && guid == "", "valid-entry-no-ascii");
        byte[] yflip = Hover(new byte[] { CompanionsWire.FlagHoverYFlip }, null, null, null,
            null, null, null, null);
        Check(CompanionsWire.IsStateShape(yflip, 136), "valid-yflip-accepted");

        // 3) 负控：任何一条都必须被闸门拒绝（不是夹具自己截断）。
        Reject(CompanionsWire.IsStateShape(Hover(null, null, new int[] { 11 }), 136), "reject-def-11");
        Reject(CompanionsWire.IsStateShape(Hover(null, null, new int[] { 13 }), 136), "reject-def-13");
        Reject(CompanionsWire.IsStateShape(Hover(null, new bool[] { false }, null), 136),
            "reject-no-definition");
        Reject(CompanionsWire.IsStateShape(Hover(null, null, null, null, null,
            new int[] { 1 }, null, null), 136), "reject-clip");
        Reject(CompanionsWire.IsStateShape(Hover(null, null, null, null, null,
            null, new int[] { 1 }, null), 136), "reject-frame");
        Reject(CompanionsWire.IsStateShape(Hover(null, null, null, null, null,
            null, null, new int[] { 1 }), 136), "reject-angle");
#if LEGACY_ZERO_HOVER_SENTINEL
        Reject(CompanionsWire.IsStateShape(Hover(null, null, null, new int[] { 0 }), 136),
            "reject-gun-zero");
#else
        Check(CompanionsWire.IsStateShape(Hover(null, null, null, new int[] { 0 }), 136),
            "accept-gun-zero");
        Reject(CompanionsWire.IsStateShape(Hover(null, null, null, new int[] { ushort.MaxValue }), 136),
            "reject-gun-invalid-sentinel");
#endif
        Reject(CompanionsWire.IsStateShape(Hover(null, null, null, null,
            new byte[] { 2 }), 136), "reject-creator-kind");
        Reject(CompanionsWire.IsStateShape(Hover(new byte[] { 2 }, null, null, null, null,
            null, null, null), 136), "reject-bit1");
        Reject(CompanionsWire.IsStateShape(Hover(new byte[] { 4 }, null, null, null, null,
            null, null, null), 136), "reject-bit2");
        byte[] truncated = new byte[good.Length - 1];
        Array.Copy(good, truncated, truncated.Length);
        Reject(CompanionsWire.IsStateShape(truncated, 136), "reject-truncated");
        Reject(CompanionsWire.IsStateShape(good, 135), "reject-old-revision");

        // 4) 旧 kind1..3 正控仍在，且 bit4 只对 kind4 开放。
        byte[] actor = CompanionsForTest.BuildStateForTest(1, 136, 1, new uint[] { 7u },
            new byte[] { CompanionsWire.KindActor }, new byte[] { 0 }, new byte[] { 1 },
            new byte[] { 0 }, new bool[] { true },
            new string[] { "0123456789abcdef0123456789abcdef" }, new int[] { 0 });
        Check(CompanionsWire.IsStateShape(actor, 136), "kind1-valid");
        actor[CompanionsWire.StateHeader + 4] =
            (byte)(actor[CompanionsWire.StateHeader + 4] | CompanionsWire.FlagHoverYFlip);
        Reject(CompanionsWire.IsStateShape(actor, 136), "kind1-bit4-rejected");
        byte[] orbital = CompanionsForTest.BuildStateForTest(1, 136, 1, new uint[] { 8u },
            new byte[] { CompanionsWire.KindOrbital }, new byte[] { 0 }, new byte[] { 1 },
            new byte[] { 0 }, new bool[] { true }, null, new int[] { 60 });
        Check(CompanionsWire.IsStateShape(orbital, 136), "kind2-valid");
        orbital[CompanionsWire.StateHeader + 4] =
            (byte)(orbital[CompanionsWire.StateHeader + 4] | CompanionsWire.FlagHoverYFlip);
        Reject(CompanionsWire.IsStateShape(orbital, 136), "kind2-bit4-rejected");
        byte[] upgrade = CompanionsForTest.BuildStateForTest(1, 136, 1, new uint[] { 9u },
            new byte[] { CompanionsWire.KindOrbitalUpgrade }, new byte[] { 0 }, new byte[] { 1 },
            new byte[] { 0 }, new bool[] { true }, null, new int[] { 60 });
        Check(CompanionsWire.IsStateShape(upgrade, 136), "kind3-valid");
        upgrade[CompanionsWire.StateHeader + 4] =
            (byte)(upgrade[CompanionsWire.StateHeader + 4] | CompanionsWire.FlagHoverYFlip);
        Reject(CompanionsWire.IsStateShape(upgrade, 136), "kind3-bit4-rejected");
        // 旧 kind 的定义仍是可选的（kind1..3 不强制 Definition），这是既有形状语义，
        // 不能被 kind4 的“定义必带”顺手改掉；空定义样本必须继续通过。
        Check(CompanionsWire.IsStateShape(CompanionsForTest.BuildStateForTest(1, 136, 1,
            new uint[] { 8u }, new byte[] { CompanionsWire.KindOrbital }, new byte[] { 0 },
            new byte[] { 1 }, new byte[] { 0 }, new bool[] { false }, null, new int[] { 60 }), 136),
            "kind2-optional-definition");
        Reject(CompanionsWire.IsStateShape(CompanionsForTest.BuildStateForTest(1, 136, 1,
            new uint[] { 8u }, new byte[] { CompanionsWire.KindOrbital }, new byte[] { 0 },
            new byte[] { 1 }, new byte[] { 0 }, new bool[] { true }, null, new int[] { 0 }), 136),
            "kind2-id-zero");

        const int capacity = CompanionsWire.MaxRecords;
        uint[] keys = new uint[capacity];
        int[] gunIds = new int[capacity], spriteIds = new int[capacity], zeros = new int[capacity];
        float[] aims = new float[capacity], relXs = new float[capacity], relYs = new float[capacity];
        byte[] creatorIndexes = new byte[capacity], creatorKinds = new byte[capacity], extraFlags = new byte[capacity];
        bool[] withDefinition = new bool[capacity];
        int[] definitionLengths = new int[capacity];
        for (int i = 0; i < capacity; i++)
        {
            keys[i] = (uint)(100 + i); gunIds[i] = 16; spriteIds[i] = 3;
            withDefinition[i] = true; definitionLengths[i] = CompanionsWire.HoverPoseLength;
        }
        byte[] full = CompanionsForTest.BuildHoverStateForTest(1, 136, keys, gunIds, spriteIds,
            aims, relXs, relYs, creatorIndexes, creatorKinds, zeros, zeros, zeros, extraFlags,
            withDefinition, definitionLengths);
        Check(full.Length == CompanionsWire.StateHeader + CompanionsWire.MaxRecords *
            (CompanionsWire.RecordHeaderSize + CompanionsWire.HoverPoseLength), "capacity-layout");
#if !LEGACY_ZERO_HOVER_SENTINEL
        Check(full.Length == 986, "capacity-32-records-986-bytes");
#endif
        Check(full.Length <= 1164, "capacity-inner-budget");
        Check(CompanionsWire.IsStateShape(full, 136), "capacity-valid");

        // 6) 双方向对称 + 包头 origin binding 回归：host 自持（slot=0）与 client 自持（slot=1）
        //    的 kind4 全量表必须同形可解；包头 binding==0 必须被拒。
        //    2026-10-21 native226b 实测：主机侧裸字段 localOriginBinding 恒 0 → 对端
        //    IsStateShape 的 binding==0 闸门整包丢弃 → host→client receiver 永不可见；
        //    client 方向非 0 所以正常。这里把“非 0 才能上线”固化成离线回归闸门。
        int[] hGuns = new int[] { 16 };
        int[] hSprites = new int[] { 3 };
        float[] hAims = new float[] { 90f };
        float[] hRelX = new float[] { 1.5f };
        float[] hRelY = new float[] { -2.25f };
        byte[] hIndexes = new byte[] { 1 };
        byte[] hCreatorKinds = new byte[] { 0 };
        int[] hZero = new int[] { 0 };
        bool[] hWithDefinition = new bool[] { true };
        int[] hDefinitionLengths = new int[] { 12 };
        byte[] hExtraFlags = new byte[] { 0 };
        byte[] fromHost = CompanionsForTest.BuildHoverStateForTest(0, 136, new uint[] { 77u }, hGuns,
            hSprites, hAims, hRelX, hRelY, hIndexes, hCreatorKinds, hZero, hZero, hZero, hExtraFlags,
            hWithDefinition, hDefinitionLengths);
        byte[] fromClient = CompanionsForTest.BuildHoverStateForTest(1, 136, new uint[] { 77u }, hGuns,
            hSprites, hAims, hRelX, hRelY, hIndexes, hCreatorKinds, hZero, hZero, hZero, hExtraFlags,
            hWithDefinition, hDefinitionLengths);
        Check(CompanionsWire.IsStateShape(fromHost, 136) && CompanionsWire.IsStateShape(fromClient, 136),
            "bidirectional-state-shape");
        Check(fromHost[5] == 0 && fromClient[5] == 1, "bidirectional-slot-preserved");
        Check(BitConverter.ToUInt32(fromHost, 16) != 0 && BitConverter.ToUInt32(fromClient, 16) != 0,
            "bidirectional-binding-nonzero");
        int bhKeyRaw, bcKeyRaw;
        byte bhFlags, bhKind, bcFlags, bcKind;
        int bhClip, bhFrame, bhAngle, bcClip, bcFrame, bcAngle, bhDefOffset, bhDefLength, bcDefOffset, bcDefLength;
        int bhNext, bcNext;
        bool hostRead = CompanionsWire.TryReadRecord(fromHost, CompanionsWire.StateHeader, out bhKeyRaw,
            out bhFlags, out bhKind, out bhClip, out bhFrame, out bhAngle, out bhDefOffset, out bhDefLength,
            out bhNext);
        bool clientRead = CompanionsWire.TryReadRecord(fromClient, CompanionsWire.StateHeader, out bcKeyRaw,
            out bcFlags, out bcKind, out bcClip, out bcFrame, out bcAngle, out bcDefOffset, out bcDefLength,
            out bcNext);
        Check(hostRead && clientRead, "bidirectional-record-read");
        Check(unchecked((uint)bhKeyRaw) == unchecked((uint)bcKeyRaw) && bhKind == bcKind && bhFlags == bcFlags
            && bhClip == bcClip && bhFrame == bcFrame && bhAngle == bcAngle && bhDefLength == bcDefLength
            && bhNext == bcNext, "bidirectional-record-headers-equal");
        int bhGun, bhSprite, bcGun, bcSprite;
        float bhAim, bhRelX, bhRelY, bcAim, bcRelX, bcRelY;
        byte bhCreatorIndex, bhCreatorKind, bcCreatorIndex, bcCreatorKind;
        bool hostPose = CompanionsWire.HoverPose(fromHost, bhDefOffset, bhDefLength, out bhGun, out bhSprite,
            out bhAim, out bhRelX, out bhRelY, out bhCreatorIndex, out bhCreatorKind);
        bool clientPose = CompanionsWire.HoverPose(fromClient, bcDefOffset, bcDefLength, out bcGun, out bcSprite,
            out bcAim, out bcRelX, out bcRelY, out bcCreatorIndex, out bcCreatorKind);
        Check(hostPose && clientPose, "bidirectional-pose-read");
        Check(bhGun == bcGun && bhGun == 16 && bhSprite == bcSprite && bhSprite == 3
            && Math.Abs(bhAim - bcAim) <= 0.01f && Math.Abs(bhRelX - bcRelX) <= 0.01f
            && Math.Abs(bhRelY - bcRelY) <= 0.01f && bhCreatorIndex == bcCreatorIndex
            && bhCreatorKind == bcCreatorKind, "bidirectional-pose-values-equal");
        byte[] hostNoBinding = (byte[])fromHost.Clone();
        byte[] clientNoBinding = (byte[])fromClient.Clone();
        for (int b = 16; b < 20; b++) { hostNoBinding[b] = 0; clientNoBinding[b] = 0; }
        Reject(CompanionsWire.IsStateShape(hostNoBinding, 136), "reject-binding-zero-host");
        Reject(CompanionsWire.IsStateShape(clientNoBinding, 136), "reject-binding-zero-client");
        byte[] endsHost = CompanionsForTest.BuildEndsForTest(0, 136, new uint[] { 77u });
        byte[] endsClient = CompanionsForTest.BuildEndsForTest(1, 136, new uint[] { 77u });
        Check(CompanionsWire.IsEndsShape(endsHost, 136) && CompanionsWire.IsEndsShape(endsClient, 136),
            "bidirectional-ends-shape");
        byte[] endsNoBinding = (byte[])endsHost.Clone();
        for (int b = 16; b < 20; b++) endsNoBinding[b] = 0;
        Reject(CompanionsWire.IsEndsShape(endsNoBinding, 136), "reject-binding-zero-ends");

        Console.WriteLine("HOVERWIRE OK");
    }
}
'@

function Invoke-GunHoverWireShapeProbe {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $framework = Split-Path -Parent $compiler
    $work = Join-Path $project ('build\gun-hover-wire-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $work
    try {
        $wireCopy = Join-Path $work 'EtgMultiplayerCompanionsWire.cs'
        Copy-Item -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerCompanionsWire.cs') -Destination $wireCopy
        $probePath = Join-Path $work 'HoverWireShapeProbe.cs'
        [IO.File]::WriteAllText($probePath, $probeSource, [Text.UTF8Encoding]::new($false))
        $exe = Join-Path $work 'hover-wire-shape.exe'
        $compileArgs = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',
            "-out:$exe", "-r:$framework\System.dll", "-r:$framework\System.Core.dll",
            $probePath, $wireCopy, (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerPacketSlice.cs'),
            (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileWire.cs'))
        $compileLog = @(& $compiler @compileArgs 2>&1)
        if ($LASTEXITCODE -ne 0) { throw ('kind4 wire probe compile failed: ' + ($compileLog -join ' ')) }
        $probeLog = @(& $exe 2>&1)
        if ($LASTEXITCODE -ne 0) { throw ('kind4 wire probe failed: ' + ($probeLog -join ' ')) }
        $names = [Collections.Generic.List[string]]::new()
        foreach ($line in $probeLog) {
            $text = [string]$line
            if ($text -ceq 'HOVERWIRE OK') { continue }
            if ($text -match '^HOVERWIRE PASS ([a-z0-9-]+)$') { $names.Add($Matches[1]); continue }
            throw ('unexpected kind4 wire probe output: ' + $text)
        }
        if ($names.Count -lt 20) { throw ('kind4 wire probe ran too few checks: ' + $names.Count) }
        foreach ($name in $names) { Check $true ('kind4 wire ' + $name) }
    } finally {
        if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
    }
}
$runner = Join-Path $PSScriptRoot '../offline/Gameplay/run_gun_sync_fixture.ps1'
$analysis = Join-Path $PSScriptRoot '../offline/Gameplay/analyze_gun_sync_fixture.ps1'
$catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../fixtures/gun-sync/cases.json') -Raw | ConvertFrom-Json -Depth 40
$spec = Get-Content -LiteralPath (Join-Path $project 'docs\current\gun-sync-discovery-20261017\audit-spec.json') -Raw |
    ConvertFrom-Json -Depth 40
$auditIds = @($spec.issues | ForEach-Object cases | ForEach-Object id | Sort-Object)
# T-7/R3：extension 缺失/JSON 损坏即 throw，不得当成空 extension 让 exact-set 通过。
$extensionPath = Join-Path $PSScriptRoot '../fixtures/gun-sync/cases-extension-250.json'
if (-not (Test-Path -LiteralPath $extensionPath)) { throw 'Missing extension catalog: etg-test-lab/fixtures/gun-sync/cases-extension-250.json' }
$ext = $null
try { $ext = Get-Content -LiteralPath $extensionPath -Raw | ConvertFrom-Json -Depth 40 }
catch { throw ('Extension catalog is not valid JSON: ' + $_) }
Check ($null -ne $ext -and $ext.schema -eq 1) 'extension schema'
# H2/null-safe：cases 缺失时 @($null).Count=1 会假真，必须先要求 [array]。
Check ($ext.cases -is [array] -and @($ext.cases).Count -ge 1) 'extension cases non-empty'
$extIds = @($ext.cases | ForEach-Object id)
Check (@($extIds | Where-Object { [string]::IsNullOrWhiteSpace([string]$_) }).Count -eq 0) 'extension ids present'
Check (@($extIds | Sort-Object -Unique).Count -eq $extIds.Count) 'extension ids unique'
Check (@($extIds | Where-Object { -not ([string]$_).StartsWith('gun-sync/') }).Count -eq 0) 'extension id namespace'
Check (@($ext.cases | Where-Object { -not ($_.issue -is [ValueType]) -or [int]$_.issue -ne 250 }).Count -eq 0) 'extension issue 250 integer'
# H1：重定义检查用 audit 集（$expected 此时尚未定义/合并）。
Check (@($extIds | Where-Object { $auditIds -contains $_ }).Count -eq 0) 'extension does not redefine audit ids'
Check ($extIds.Count -eq 1) 'extension case count 1'
$expected = @($auditIds + $extIds | Sort-Object -Unique)
$actual = @($catalog.cases | ForEach-Object id | Sort-Object)
Check ($catalog.schema -eq 1 -and $actual.Count -eq 42) 'catalog schema and 42 named cases (audit 41 + extension 1)'
Check (@(Compare-Object $expected $actual).Count -eq 0) 'no discovered named case omitted or invented'
Check (@($actual | Sort-Object -Unique).Count -eq $actual.Count) 'unique case ids'
Check (@($catalog.cases.issue | Sort-Object -Unique).Count -eq 22) '22 independent issue bindings'
$cards = Get-Content -LiteralPath (Join-Path $project 'docs\current\gun-discovery-20261016-resources.json') -Raw |
    ConvertFrom-Json -Depth 100
$known = [Collections.Generic.HashSet[int]]::new()
foreach ($card in $cards.cards) { $null = $known.Add([int]$card.id) }
$admissions = 0
foreach ($case in $catalog.cases) {
    Check ((($case.issue -ge 215 -and $case.issue -le 235) -or (($extIds -contains $case.id) -and $case.issue -eq 250)) -and $case.gunIds.Count -gt 0) "issue and guns $($case.id)"
    Check ('default' -cin $case.variants) "default action $($case.id)"
    Check (@($case.variants | Sort-Object -Unique).Count -eq $case.variants.Count) "unique variants $($case.id)"
    foreach ($id in $case.gunIds) {
        Check ($known.Contains([int]$id)) "resource exists $($case.id)/$id"
        $result = & $runner -CaseId $case.id -GunId $id -Owner $case.ownerRoles[0] -ValidateOnly
        Check ($result.status -ceq 'INPUT_VALIDATED_NOT_RUN' -and -not $result.nativeUnityExecution) "admit $($case.id)/$id"
        $admissions++
    }
    foreach ($binding in $case.variantBindings) {
        $owner = $case.ownerRoles[-1]
        $result = & $runner -CaseId $case.id -GunId $binding.gunId -Variant $binding.variant -Owner $owner -ValidateOnly
        Check ($result.variant -ceq $binding.variant -and $result.owner -ceq $owner) "variant $($case.id)/$($binding.gunId)/$($binding.variant)"
        $admissions++
    }
    $bindingKeys = @($case.variantBindings | ForEach-Object { "$($_.gunId)/$($_.variant)" })
    Check (@($bindingKeys | Sort-Object -Unique).Count -eq $bindingKeys.Count) "unique gun/variant bindings $($case.id)"
}
Reject { & $runner -CaseId 'gun-sync/not-a-case' -ValidateOnly } 'reject unknown case'
Reject { & $runner -GunId -1 -ValidateOnly } 'reject unknown gun'
Reject { & $runner -Variant 'not-a-variant' -ValidateOnly } 'reject unknown variant'
Reject { & $runner -GunId 734 -CaseId 'gun-sync/cycle-magazine' -ValidateOnly } 'reject unrelated gun'
Reject { & $runner -ValidateOnly -LaunchGame } 'reject mixed modes'
Reject { & $runner -LaunchGame } 'reject native run without candidate identity'
Reject { & $runner -CompileOnly -OutputDirectory $project } 'reject output outside build'
Reject { & $runner -EnemyGuid '../not-a-guid' -ValidateOnly } 'reject malformed enemy input'
Reject { & $runner -EnemyGuid '01972dee89fc4404a5c408d50007dad5' -ValidateOnly } 'reject enemy selector on player case'
Reject { & $runner -CaseId 'gun-sync/atlas-synergy' -GunId 8 -Variant 'to-649' -ValidateOnly } 'reject variant belonging to another gun'
$enemyCase = @($catalog.cases | Where-Object id -CEQ 'gun-sync/enemy-gun-events')[0]
Reject { & $runner -CaseId $enemyCase.id -GunId $enemyCase.gunIds[0] -Owner B -ValidateOnly } 'reject client-owned enemy authority'

. $analysis -FunctionsOnly
Check ($null -eq (Get-GunFixturePercentiles @())) 'empty timings stay missing'
$q = Get-GunFixturePercentiles @(1,2,3,4,5,6,7,8,9,10)
Check ($q.samples -eq 10 -and $q.p50 -eq 5 -and $q.p95 -eq 10 -and $q.max -eq 10) 'nearest-rank percentiles'
Reject { Get-GunFixturePercentiles @([double]::NaN) } 'reject NaN timing'
Reject { Get-GunFixturePercentiles @([double]::PositiveInfinity) } 'reject infinite timing'
Reject { Get-GunFixturePercentiles @(-1) } 'reject negative timing'
Reject { Convert-GunFixtureNumber 'missing' } 'reject malformed timing'
$request = [pscustomobject]@{runId='synthetic-control'; caseId='gun-sync/cycle-magazine'; issue=215;
    gunId=38; variant='default'; ownerRole='A'; candidateSha256=('A'*64); fixtureSha256=('B'*64)}
function New-ControlReceipt([string]$Role) {
    $row = [ordered]@{}
    foreach ($property in $request.PSObject.Properties) { $row[$property.Name] = $property.Value }
    $row.role=$Role; $row.nativeUnityExecution=$true; $row.status='OBSERVED_REVIEW_REQUIRED'
    $row.frameRows=10; $row.sampleSeconds=1; $row.observationDrops=0; $row.inputRestored=$true
    $row.productAcceptance=$false
    return [pscustomobject]$row
}
$a = New-ControlReceipt A
$b = New-ControlReceipt B
Check (@(Get-GunFixtureReceiptErrors $request @($a,$b)).Count -eq 0) 'matching synthetic receipt control (not native evidence)'
Check (@(Get-GunFixtureReceiptErrors $request @($a)).Count -gt 0) 'missing peer is incomplete'
$b.frameRows = 0
Check ('ZERO_SAMPLE_B' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'zero sample is incomplete'
$b = New-ControlReceipt B
$b.runId='different-run'
Check ('IDENTITY_B_runId' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'cross-run receipt rejected'
$b = New-ControlReceipt B
$b.nativeUnityExecution=$false
Check ('NOT_NATIVE_B' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'offline receipt is not native'
$b = New-ControlReceipt B
$b.productAcceptance=$true
Check ('UNSUPPORTED_PASS_CLAIM_B' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'fixture cannot claim product acceptance'
$source = @([pscustomobject]@{stage='send';packetHash='a';utcTicks=1000000},
    [pscustomobject]@{stage='send';packetHash='b';utcTicks=2000000})
$receiver = @([pscustomobject]@{stage='receive';packetHash='a';utcTicks=1200000},
    [pscustomobject]@{stage='receive';packetHash='a';utcTicks=1300000},
    [pscustomobject]@{stage='receive';packetHash='b';utcTicks=2400000},
    [pscustomobject]@{stage='receive';packetHash='unrelated';utcTicks=2400000})
$delay = Get-GunFixtureWireDelay $source $receiver
Check ($delay.samples -eq 2 -and $delay.p50 -eq 20 -and $delay.max -eq 40) 'wire delay matches identity and deduplicates'
Check ($null -eq (Get-GunFixtureWireDelay $source @())) 'missing packet pairs do not become zero delay'

# #261：HOVER_RECEIVER_SFX_WINDOW 判据的合成回归（只调用 Get-GunFixtureHoverReport，旧 analyzer 也可执行）。
# C1/C7 是误报场景（generic/ambient 只在窗口内 ⇒ 新判据 errors=[]；旧判据必报），C2/C3/C4/C6/C8/C9
# 是负控（hover-attributable 或 unknown 行必须仍报既有 error），C5 是既有 receiver native-hover 硬错误。
# 合成输入不是原生证据：分析器固定 productAcceptance=false，本块只做判据回归。
function Invoke-GunFixtureHoverVerdictControls {
    $t0 = [long]639000000000000000
    $t1 = $t0 + 10000000          # owner hover span = 1000 ms
    $inWindow = $t0 + 2000000
    $inBaseline = $t0 - 5000000   # baseline = [t0 - 1000 ms, t0)
    function New-HoverControlRow([hashtable]$Fields) { return [pscustomobject]$Fields }
    function New-HoverControlFixture([string]$Owner, [object[]]$ReceiverEvents, [object[]]$OwnerEventsExtra) {
        $receiver = if ($Owner -ceq 'A') { 'B' } else { 'A' }
        $ownerHover = @(
            (New-HoverControlRow @{utcTicks=$t0; side='owner-hover-0'; gunId=16; visible='True'; key=1;
                collection='WeaponCollection'; angle=0.0; rootX=0.0; rootY=0.0; additionalHands='spriteValid=True'}),
            (New-HoverControlRow @{utcTicks=$t1; side='owner-hover-0'; gunId=16; visible='True'; key=1;
                collection='WeaponCollection'; angle=0.0; rootX=0.0; rootY=0.0; additionalHands='spriteValid=True'}))
        $receiverHover = @(
            (New-HoverControlRow @{utcTicks=$t0 + 5000000; side='receiver-hover-0'; gunId=16; visible='True'; key=1;
                collection='WeaponCollection'; angle=0.0; rootX=0.0; rootY=0.0; additionalHands='spriteValid=True'}))
        $hover = @{}
        $hover[$Owner] = $ownerHover
        $hover[$receiver] = $receiverHover
        $ownerEvents = [Collections.Generic.List[object]]::new()
        $ownerEvents.Add((New-HoverControlRow @{utcTicks=$t0; kind='native-hover-init';
            detail='controller=HoveringGun(Clone)#-1 targetGunId=16'}))
        $ownerEvents.Add((New-HoverControlRow @{utcTicks=$t0 + 3000000; kind='native-hover-fire';
            detail='controller=HoveringGun(Clone)#-1 targetGunId=16 creator=fire'}))
        $ownerEvents.Add((New-HoverControlRow @{utcTicks=$t1; kind='native-hover-retire';
            detail='controller=HoveringGun(Clone)#-1 targetGunId=16 creator=retire'}))
        foreach ($row in @($OwnerEventsExtra)) { if ($null -ne $row) { $ownerEvents.Add($row) } }
        $events = @{}
        $events[$Owner] = @($ownerEvents.ToArray())
        $events[$receiver] = @($ReceiverEvents)
        $request = [pscustomobject]@{runId='synthetic-261-control'; issue=226;
            caseId='gun-sync/hover-constant'; gunId=16; variant='default'; ownerRole=$Owner}
        # 合成 receipt/外层字段不参与 hover 判据；Get-GunFixtureHoverReport 只读 Request/Hover/Events。
        return [pscustomobject]@{Request=$request; Hover=$hover; Events=$events}
    }
    function New-HoverControlCase([string]$Id, [string[]]$ExpectedErrors, $Fixture) {
        $report = Get-GunFixtureHoverReport -Request $Fixture.Request -Hover $Fixture.Hover -Events $Fixture.Events -Cases $null
        $actual = @($report.errors | ForEach-Object { [string]$_ })
        return [pscustomobject][ordered]@{
            id = $Id; errors = $actual; expectedErrors = $ExpectedErrors;
            windowAttributed = $report.receiverSfxWindowAttributedRows;
            windowUnknown = $report.receiverSfxWindowUnknownRows;
            windowGeneric = $report.receiverSfxWindowGenericRows;
            baselineAttributed = $report.receiverSfxBaselineAttributedRows;
            ownerPositiveControl = $report.ownerSfxPositiveControl;
            tokens = @($report.hoverIdentityTokens);
            pass = ((($actual -join ',') -ceq ($ExpectedErrors -join ',')))
        }
    }
    $genericWindow = @(
        (New-HoverControlRow @{utcTicks=$inWindow; kind='wwise-post';
            detail='event=Play_CHR_metalBullet_step_01 emitter=EtgmAudio_1_4#-11 playingId=1; API return'}),
        (New-HoverControlRow @{utcTicks=$inWindow + 100000; kind='wwise-post';
            detail='event=Play_WPN_gun_shot_01 emitter=EtgmAudioUp_1_2#-12 playingId=2; API return'}))
    $attributedWwise = @((New-HoverControlRow @{utcTicks=$inWindow; kind='wwise-post';
        detail='event=Play_WPN_looper_shot_01 emitter=HoveringGun(Clone)#-1 playingId=3; API return'}))
    $controls = [Collections.Generic.List[object]]::new()
    $controls.Add((New-HoverControlCase 'C1-generic-only-window' @() (New-HoverControlFixture 'A' $genericWindow @())))
    $controls.Add((New-HoverControlCase 'C2-attributed-wwise' @('HOVER_RECEIVER_SFX_WINDOW') (New-HoverControlFixture 'A' $attributedWwise @())))
    $controls.Add((New-HoverControlCase 'C3-attributed-vfx-attach' @('HOVER_RECEIVER_SFX_WINDOW') (New-HoverControlFixture 'A' @(
        (New-HoverControlRow @{utcTicks=$inWindow; kind='native-vfx-pool';
            detail='SpawnAtPosition pool=VFX_Synergy_Poof_001 args=(1.0, 2.0, 3.0);0;EtgmHoverGun_1_7;(0.0, 0.0);(0.0, 0.0);-0.05;True;;;False exception=none'})) @())))
    $controls.Add((New-HoverControlCase 'C4-attributed-vfx-poof' @('HOVER_RECEIVER_SFX_WINDOW') (New-HoverControlFixture 'A' @(
        (New-HoverControlRow @{utcTicks=$inWindow; kind='native-vfx-pool';
            detail='SpawnAtPosition pool=Global VFX/VFX_Synergy_Poof_001 args=(1.0, 2.0, 3.0);0;UnknownAttach#-9;(0.0, 0.0);(0.0, 0.0);-0.05;True;;;False exception=none'})) @())))
    $controls.Add((New-HoverControlCase 'C5-receiver-native-hover' @('HOVER_RECEIVER_NATIVE_EVENTS') (New-HoverControlFixture 'A' @(
        (New-HoverControlRow @{utcTicks=$inWindow; kind='native-hover-init'; detail='controller=HoveringGun(Clone)#-9 targetGunId=16'})) @())))
    $controls.Add((New-HoverControlCase 'C6-owner-b-mirror-wwise' @('HOVER_RECEIVER_SFX_WINDOW') (New-HoverControlFixture 'B' $attributedWwise @())))
    $controls.Add((New-HoverControlCase 'C7-generic-receiver-owner-attributed' @() (New-HoverControlFixture 'A' $genericWindow @(
        (New-HoverControlRow @{utcTicks=$inWindow; kind='wwise-post';
            detail='event=Play_WPN_looper_shot_01 emitter=HoveringGun(Clone)#-1 playingId=4; API return'}),
        (New-HoverControlRow @{utcTicks=$t0 + 4000000; kind='native-hover-input';
            detail='controller=0/identity=CAB-00000000000000000000000000000000:123/fireType=ON_RELOAD/count=1/duration=-1'})))))
    $controls.Add((New-HoverControlCase 'C8-unknown-single-side' @('HOVER_RECEIVER_SFX_WINDOW') (New-HoverControlFixture 'A' @(
        (New-HoverControlRow @{utcTicks=$inWindow; kind='wwise-post';
            detail='event=Play_WPN_looper_shot_01 emitter=UnknownGun(Clone)#-7 playingId=5; API return'}),
        (New-HoverControlRow @{utcTicks=$inWindow + 100000; kind='native-vfx-pool';
            detail='SpawnAtPosition pool=WeirdPool_01 args=(1.0, 2.0, 3.0);0;EtgmRemoteGunMuzzle#-3;(0.0, 0.0);(0.0, 0.0);-0.05;True;;;False exception=none'})) @())))
    $controls.Add((New-HoverControlCase 'C9-window-and-baseline-attributed' @('HOVER_RECEIVER_SFX_WINDOW') (New-HoverControlFixture 'A' @(
        (New-HoverControlRow @{utcTicks=$inWindow; kind='wwise-post';
            detail='event=Play_WPN_looper_shot_01 emitter=HoveringGun(Clone)#-1 playingId=6; API return'}),
        (New-HoverControlRow @{utcTicks=$inBaseline; kind='wwise-post';
            detail='event=Play_WPN_looper_shot_01 emitter=HoveringGun(Clone)#-1 playingId=7; API return'})) @())))
    return @($controls.ToArray())
}
$hoverControls = @(Invoke-GunFixtureHoverVerdictControls)
Check ($hoverControls.Count -eq 9) 'hover verdict controls count'
foreach ($control in $hoverControls) {
    Check ((@($control.errors | Sort-Object) -join ',') -ceq (@($control.expectedErrors | Sort-Object) -join ',')) ('hover verdict ' + $control.id)
    Check ($control.pass) ('hover verdict ' + $control.id + ' pass flag')
}
$hoverC1 = @($hoverControls | Where-Object id -CEQ 'C1-generic-only-window')[0]
Check ($hoverC1.windowAttributed -eq 0 -and $hoverC1.windowUnknown -eq 0 -and $hoverC1.windowGeneric -eq 2) 'hover verdict C1 generic-only counts'
$hoverC5 = @($hoverControls | Where-Object id -CEQ 'C5-receiver-native-hover')[0]
Check ($hoverC5.windowAttributed -eq 0 -and $hoverC5.windowUnknown -eq 0) 'hover verdict C5 native-hover stays native error'
$hoverC7 = @($hoverControls | Where-Object id -CEQ 'C7-generic-receiver-owner-attributed')[0]
Check ($hoverC7.ownerPositiveControl -ceq 'observed') 'hover verdict C7 owner token positive control observed'
Check (@($hoverC7.tokens) -contains 'HoveringGun(Clone)') 'hover verdict C7 dynamic controller token'
Check (@($hoverC7.tokens | Where-Object { [string]$_ -match 'identity=|fireType=|controller=|^0$' }).Count -eq 0) 'hover verdict C7 no sampler junk tokens'
$hoverC8 = @($hoverControls | Where-Object id -CEQ 'C8-unknown-single-side')[0]
Check ($hoverC8.windowUnknown -eq 2 -and $hoverC8.windowAttributed -eq 0) 'hover verdict C8 unknown fail-closed'
$hoverC9 = @($hoverControls | Where-Object id -CEQ 'C9-window-and-baseline-attributed')[0]
Check ($hoverC9.windowAttributed -eq 1 -and $hoverC9.baselineAttributed -eq 1) 'hover verdict C9 zero-window differential hole'
$parseErrors = @()
foreach ($file in @($runner,$analysis,$PSCommandPath)) {
    $tokens = $null
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile($file,[ref]$tokens,[ref]$errors)
    $parseErrors += $errors
}
Check ($parseErrors.Count -eq 0) 'PowerShell 7 syntax'
$compileRun = $null
if (-not $SkipCompile) {
    $compileRun = Join-Path $project ('build\gun-sync-check-' + [guid]::NewGuid().ToString('N'))
    & $runner -CompileOnly -OutputDirectory $compileRun
    $result = Get-Content -LiteralPath (Join-Path $compileRun 'run-result.json') -Raw | ConvertFrom-Json
    $cleanup = Get-Content -LiteralPath (Join-Path $compileRun 'cleanup.json') -Raw | ConvertFrom-Json
    Check ($result.status -ceq 'COMPILED_NOT_RUN' -and -not $result.nativeUnityExecution) 'C# 5 native-reference compile only'
    Check ($cleanup.status -ceq 'CLEANED' -and -not (Test-Path -LiteralPath (Join-Path $compileRun 'compiled'))) 'immediate generated binary cleanup'
    # #226：kind4 线格式的离线形状断言（同一份 wire 真源，一次性探针，临时目录结束即删）。
    Invoke-GunHoverWireShapeProbe
}
[pscustomobject]@{status='OFFLINE_FIXTURE_CHECKS_PASSED'; checks=$passed.Count; admissions=$admissions;
    compileRun=$compileRun; nativeUnityExecution=$false; productAcceptance=$false; checksRun=@($passed.ToArray())} |
    ConvertTo-Json -Depth 5
