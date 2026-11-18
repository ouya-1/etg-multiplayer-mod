param(
    [string]$MainProject = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod',
    [string]$OutputDirectory = '',
    [switch]$Baseline,
    [switch]$MimicBaseline,
    [ValidateSet('', 'logical-angle', 'flip-y-as-input', 'guess-side', 'omit-pending', 'omit-encode', 'omit-decode', 'omit-follow', 'omit-depth')]
    [string]$Mutation = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $env:TEMP ('etgm-gun963-tests-' + [guid]::NewGuid().ToString('N')) }
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')) { throw 'Output must be a direct TEMP child.' }
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$ancestor = Get-Item -LiteralPath (Split-Path -Parent $run)
while ($ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
Write-Output "ENEMY-GUN-POSE output=$run baseline=$Baseline nativeUnityExecution=False"
$generated = @((Join-Path $run 'Slice.cs'), (Join-Path $run 'Tests.exe'))
$result = [ordered]@{ baseline = [bool]$Baseline; mimicBaseline = [bool]$MimicBaseline; mutation = $Mutation; passed = $false; nativeUnityExecution = $false; cleanup = 'pending' }
$exitCode = 1
function Block([string]$text, [string]$header) {
    $at = $text.IndexOf($header, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing $header" }
    $open = $text.IndexOf('{', $at); $depth = 0
    for ($index = $open; $index -lt $text.Length; $index++) {
        if ($text[$index] -eq '{') { $depth++ }
        elseif ($text[$index] -eq '}') { $depth--; if ($depth -eq 0) { return $text.Substring($at, $index - $at + 1) } }
    }
    throw "Unbalanced $header"
}
function Between([string]$text, [string]$start, [string]$end) {
    $at = $text.IndexOf($start, [StringComparison]::Ordinal)
    $to = $text.IndexOf($end, $at, [StringComparison]::Ordinal)
    if ($at -lt 0 -or $to -lt 0) { throw "Missing range $start" }
    $text.Substring($at, $to - $at)
}
try {
    $mod = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerMod.cs') -Raw
    $world = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerWorld.cs') -Raw
    $visuals = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerEnemyVisuals.cs') -Raw
    if ($Baseline) {
        $mod = (git -C $project show 'f35a0571:src/EtgMultiplayerMod.cs') -join "`n"
        $world = (git -C $project show 'f35a0571:src/EtgMultiplayerWorld.cs') -join "`n"
        $visuals = (git -C $project show 'f35a0571:src/EtgMultiplayerEnemyVisuals.cs') -join "`n"
    }
    $gun = Get-Content -LiteralPath (Join-Path $MainProject 'decompiled/Gun.cs') -Raw
    if ($MimicBaseline) {
        $mod = (git -C $project show 'ecb075b8:src/EtgMultiplayerMod.cs') -join "`n"
        $visuals = (git -C $project show 'ecb075b8:src/EtgMultiplayerEnemyVisuals.cs') -join "`n"
    }
    $controller = Get-Content -LiteralPath (Join-Path $MainProject 'decompiled/GunHandController.cs') -Raw
    $nativeController = (Between $controller 'public void Update()' 'if (m_isFiring)') + '}'
    $shooter = Get-Content -LiteralPath (Join-Path $MainProject 'decompiled/AIShooter.cs') -Raw
    $hand = Get-Content -LiteralPath (Join-Path $MainProject 'decompiled/PlayerHandController.cs') -Raw
    $parts = @()
    foreach ($name in @('EnemyState','EnemySample')) { $parts += Block $mod "private sealed class $name" }
    $parts += Block $world 'private sealed class PendingEnemyPose'
    $parts += Between $mod 'private const byte EnemySnapFlagFlip = 1;' 'private const byte MsgEnemyRemove'
    $parts += Between $mod 'private const int EnemySnapshotRecordSize' 'private const int WindowId'
    foreach ($header in @('private void BroadcastEnemySnapshotChunk(', 'private void HandleEnemySnap(', 'private EnemySample GetEnemySample(', 'private static bool IsEnemySampleNewer(')) {
        $parts += Block $mod $header
    }
    $parts += Block $visuals 'private sealed class ReplicaHand'
    $parts += Block $visuals 'private sealed class ReplicaGunHandStack'
    $parts += Block $visuals 'private void ApplyReplicaGunHandControllers('
    if ($Baseline) {
        $parts += 'private static void SampleAuthorityWeaponRenderBits(AIActor actor,out bool gun,out bool hand) { gun=hand=true; }'
    } elseif ($MimicBaseline) {
        $parts += Block $visuals 'private static void SampleAuthorityWeaponRenderBits('
    } else { $parts += Block $visuals 'private static EnemyGunPose SampleAuthorityWeaponRenderBits(' }
    $parts += Block $visuals 'private static List<PlayerHandController> AttachedReplicaHands('
    $parts += 'private static readonly System.Reflection.FieldInfo AiShooterHandsField = AccessTools.Field(typeof(AIShooter), "m_attachedHands");'
    $parts += 'private static readonly tk2dSprite[] NoOutlineSprites = new tk2dSprite[0];'
    $template = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'EnemyGunPoseTests.cs') -Raw
    $nativeAim = Between $gun 'public float HandleAimRotation(' 'if (ShouldDoLaserSight())'
    $nativeAim += 'return num2; }'
    $nativeFlip = Block $gun 'public void HandleSpriteFlip('
    $nativeFlip = $nativeFlip.Insert($nativeFlip.IndexOf('{') + 1, "`n EtgMultiplayer.EtgMultiplayerPlugin.EnemyGunFlipPrefix(this, flipped);")
    $nativeShooter = (Block $shooter 'public void AimAtPoint(').Replace('limitAimSpeed: true, AimTimeScale', 'true, AimTimeScale')
    $nativeShooter += Block $shooter 'private void HandleGunFlipping('
    $nativeCache = Between $shooter 'Bounds untrimmedBounds = base.sprite.GetUntrimmedBounds();' 'if (handObject != null)'
    $nativeFlat = Block (Block $gun 'public void Initialize(GameActor owner)') 'if (forceFlat)'
    $nativeHand = Block $hand 'private void LateUpdate('
    $nativeHand = $nativeHand.Replace('private void LateUpdate', 'public void LateUpdate')
    $adopt = Block $mod 'if (pendingEnemyPoses.TryGetValue(id, out pose))'
    $complete = Between $mod 'case MsgEnemySnap:' 'case MsgEnemyRemove:'
    $posePath = Join-Path $project 'src/EtgMultiplayerEnemyGunPose.cs'
    $pose = if (-not $Baseline -and (Test-Path -LiteralPath $posePath)) { Get-Content -LiteralPath $posePath -Raw } else { '' }
    if ($MimicBaseline) { $pose = (git -C $project show 'ecb075b8:src/EtgMultiplayerEnemyGunPose.cs') -join "`n" }
    if ($pose) {
        if ($mod -notmatch 'h.Patch\(AccessTools.Method\(typeof\(Gun\), "HandleSpriteFlip"\),\s*prefix: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\).GetMethod\("EnemyGunFlipPrefix"\)\)\)') { throw 'Missing native flip hook registration.' }
        $tick = Block $visuals 'private void TickReplicaStackBody('
        if ([regex]::Matches($tick, 'ApplyReplicaEnemyGunPose\(view, st, handVisible\);').Count -ne 2) { throw 'Gun pose must run in stable and changed visibility paths.' }
        $tickSyntax = [regex]::Match($tick, 'if \(view.primed && view.stackVisible == visible[\s\S]+?continue;')
        if (-not $tickSyntax.Success -or -not $tickSyntax.Value.Contains('ApplyReplicaEnemyGunPose(view, st, handVisible);')) { throw 'Stable visibility path skips gun/hand follow.' }
    }
    if (-not $pose) {
        $parts = $parts -replace 'private sealed class ReplicaHand\s*\{', 'private sealed class ReplicaHand { public PlayerHandController controller; public Vector3 restPosition;'
        $parts += 'public static void EnemyGunFlipPrefix(Gun gun, bool flipped) { }'
        $parts += 'private void ApplyReplicaEnemyGunPose(ReplicaStackView view, EnemyState state, bool handVisible) { }'
    }
    $source = $template.Replace('/* PRODUCT */', ($parts -join "`n")).Replace('/* NATIVE AIM */', $nativeAim).
        Replace('/* NATIVE CONTROLLER */', $nativeController).
        Replace('/* NATIVE FLIP */', $nativeFlip).Replace('/* NATIVE SHOOTER */', $nativeShooter).
        Replace('/* NATIVE CACHE */', $nativeCache).Replace('/* NATIVE HAND */', $nativeHand).Replace('/* NATIVE FLAT */', $nativeFlat).
        Replace('/* ADOPT */', $adopt).Replace('/* COMPLETE */', $complete)
    if ($pose) { $source += $pose -replace '(?m)^using [^;]+;\r?\n', '' }
    $changes = @{
        'logical-angle' = @('Mathf.DeltaAngle(0f, gun.transform.parent.localEulerAngles.z)', 'shooter.GunAngle')
        'flip-y-as-input' = @('gun.HandleSpriteFlip((pose.flags & EnemyGunPose.FlipInput) != 0);', 'gun.HandleSpriteFlip((pose.flags & EnemyGunPose.FlipY) != 0);')
        'guess-side' = @('(shooter.gunAttachPoint.localPosition == cache.alternate && cache.alternate != cache.normal ? EnemyGunPose.Alternate : 0)', '(Mathf.Abs(shooter.GunAngle) < 75f ? EnemyGunPose.Alternate : 0)')
        'omit-pending' = @('pose.gunPose = s.gunPose;', '')
        'omit-encode' = @('weaponPose.Write(pkt, off);', '')
        'omit-decode' = @('if (!EnemyGunPose.Read(data, off, out s.gunPose, out undefined))', 'undefined = false; if (false)')
        'omit-follow' = @('controller.transform.position = BraveUtility.QuantizeVector(controller.attachPoint.position, 16f);', 'controller.transform.position = controller.transform.position;')
        'omit-depth' = @('controller.sprite.UpdateZDepth();', '')
    }
    if ($Mutation) {
        $change = $changes[$Mutation]
        if ([regex]::Matches($source, [regex]::Escape($change[0])).Count -ne 1) { throw "Mutation anchor mismatch: $Mutation" }
        $source = $source.Replace($change[0], $change[1])
    }
    [IO.File]::WriteAllText($generated[0], $source)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $writer = Join-Path $project 'src/EtgMultiplayerEnemyGunPoseWire.cs'
    if ($MimicBaseline) {
        $writer = Join-Path $run 'BaselineWire.cs'
        $generated += $writer
        [IO.File]::WriteAllText($writer, ((git -C $project show 'ecb075b8:src/EtgMultiplayerEnemyGunPoseWire.cs') -join "`n"))
    }
    $define = if ($Baseline -or $MimicBaseline) { '/define:OLD_HANDS' } else { '/define:PAIR_HANDS' }
    $compile = & $csc -nologo -utf8output -codepage:65001 -langversion:5 $define "-out:$($generated[1])" $generated[0] $writer (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs') 2>&1 | Out-String
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $run 'compile.log')
    if ($result.compileExit -ne 0) { throw "Compile failed: $compile" }
    $output = & $generated[1] 2>&1 | Out-String
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run 'test.log')
    Write-Output $output
    if ($result.testExit -ne 0) { throw 'Behavioral assertions failed.' }
    $result.passed = $true
    $exitCode = 0
} catch {
    $result.error = $_.Exception.Message
    Write-Output $result.error
} finally {
    $ancestor = Get-Item -LiteralPath $run
    while ($ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor at cleanup.' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Owner changed.' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
        ($_.CommandLine -and $_.CommandLine.Contains($run + '\'))) })
    if ($consumers.Count) { throw 'Active output consumer.' }
    foreach ($path in $generated) {
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ne $run -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unsafe generated path.' }
            if ((Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'Generated file owner changed.' }
            Remove-Item -LiteralPath $item.FullName
        }
    }
    $result.cleanup = 'Removed generated CLR slice and executable; retained compile.log/test.log/result.json.'
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json')
}
exit $exitCode
