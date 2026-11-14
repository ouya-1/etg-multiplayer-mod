param([string]$SourcePath = '')

# refs #960 / parent #928: offline discriminative mutations for the GunHand follow fix.
# Each mutation must make test_gunhand_outline_visibility.ps1 fail; a surviving mutation
# means the new assertions do not actually constrain the product.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourcePath) { $SourcePath = Join-Path $project 'src/EtgMultiplayerEnemyVisuals.cs' }
$source = (Get-Item -LiteralPath $SourcePath).FullName
$runner = Join-Path $PSScriptRoot 'test_gunhand_outline_visibility.ps1'
$text = ([IO.File]::ReadAllText($source)) -replace "`r`n", "`n"
$run = Join-Path ([IO.Path]::GetTempPath()) ('etg-960-gunhand-mutations-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
$pwshPath = (Get-Process -Id $PID).Path
Write-Output "GUNHAND-MUTATION-OUTPUT $run"

$unconditional = @'
                ApplyReplicaGunHandControllers(view, gunVisible, handVisible);
                if (view.primed && view.stackVisible == visible
                    && view.gunShown == gunVisible && view.handShown == handVisible)
                    continue;
'@
$gated = @'
                if (view.primed && view.stackVisible == visible
                    && view.gunShown == gunVisible && view.handShown == handVisible)
                {
                    ApplyReplicaGunHandControllers(view, gunVisible, handVisible);
                    continue;
                }
'@
$weaponStackHead = @'
        private void ApplyReplicaWeaponStack(ReplicaStackView view, bool gunVisible, bool handVisible)
        {
            AIShooter shooter = view.shooter;
'@
$weaponStackHeadWithApply = @'
        private void ApplyReplicaWeaponStack(ReplicaStackView view, bool gunVisible, bool handVisible)
        {
            ApplyReplicaGunHandControllers(view, gunVisible, handVisible);
            AIShooter shooter = view.shooter;
'@

$mutations = @(
    @{ Name = 'follow-writes-anchor-without-quantising'
       From = '                    stack.handTransform.position = BraveUtility.QuantizeVector(stack.handAnchor.position, 16f);'
       To   = '                    stack.handTransform.position = stack.handAnchor.position;' },
    @{ Name = 'follow-skipped-by-visibility-change-gate'
       Steps = @(
           @{ From = $unconditional; To = $gated },
           @{ From = $weaponStackHead; To = $weaponStackHeadWithApply }) },
    @{ Name = 'inactive-anchor-keeps-renderers-on'
       From = @'
                    for (int n = 0; n < stack.handDrawn.Length; n++)
                        if (stack.handDrawn[n] != null) stack.handDrawn[n].enabled = false;
'@
       To   = '' },
    @{ Name = 'inactive-anchor-hides-all-gunhand-hands'
       From = '                    if (stack.handDrawn[n] != null) stack.handDrawn[n].enabled = false;'
       To   = '                    if (stack.handDrawn[n] != null) { for (int m = 0; m < view.gunHandsHandDrawn.Length; m++) if (view.gunHandsHandDrawn[m] != null) view.gunHandsHandDrawn[m].enabled = false; }' },
    @{ Name = 'inactive-anchor-does-not-restore-start-position'
       From = '                    stack.handTransform.localPosition = stack.handRestPosition;'
       To   = '' },
    @{ Name = 'inactive-anchor-restores-world-position-not-local'
       From = '                    stack.handTransform.localPosition = stack.handRestPosition;'
       To   = '                    stack.handTransform.position = stack.handRestPosition;' },
    @{ Name = 'follow-skips-depth-refresh'
       From = '                if (stack.hand != null) stack.hand.UpdateZDepth();'
       To   = '' },
    @{ Name = 'follow-skipped-at-runtime-apply'
       From = '                ApplyReplicaGunHandControllers(view, gunVisible, handVisible);'
       To   = '' },
    # Pre-#960 Apply: renderer visibility only, no anchor follow at all.
    @{ Name = 'pre-960-apply-without-follow'
       From = @'
            if (view.gunHandStacks == null) return;
            // 原生 PlayerHandController.LateUpdate：手的脚本在副本上冻结，直接复用本端真实挂点。
            // 挂点存在且激活：每拍贴合 `QuantizeVector(attachPoint.position, 16f)`；
            // 挂点缺失/未激活：`ToggleRenderers(false)` 并回 cached start，与原生两条分支一致。
            for (int i = 0; i < view.gunHandStacks.Length; i++)
            {
                ReplicaGunHandStack stack = view.gunHandStacks[i];
                if (stack.handTransform == null) continue;
                if (stack.handAnchor != null && stack.handAnchor.gameObject.activeSelf)
                    stack.handTransform.position = BraveUtility.QuantizeVector(stack.handAnchor.position, 16f);
                else
                {
                    stack.handTransform.localPosition = stack.handRestPosition;
                    for (int n = 0; n < stack.handDrawn.Length; n++)
                        if (stack.handDrawn[n] != null) stack.handDrawn[n].enabled = false;
                }
                // 原生 `LateUpdate` 末句：两条分支之后都 `sprite.UpdateZDepth()`（`PlayerHandController.cs:88`）。
                if (stack.hand != null) stack.hand.UpdateZDepth();
            }
'@
       To   = '' }
)

$failures = 0
$captured = 0
foreach ($mutation in $mutations) {
    $mutated = $text
    $steps = if ($mutation.ContainsKey('Steps')) { $mutation.Steps } else { @(@{ From = $mutation.From; To = $mutation.To }) }
    $applied = $true
    foreach ($step in $steps) {
        $count = ([regex]::Matches($mutated, [regex]::Escape($step.From))).Count
        if ($count -ne 1) {
            Write-Output ("MUTATION-STALE " + $mutation.Name + " matches=" + $count)
            $applied = $false
            break
        }
        $mutated = $mutated.Replace($step.From, $step.To)
    }
    if (-not $applied) { $failures++; continue }
    $path = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($path, $mutated)
    # Run the runner in a child pwsh: it throws on a failed order/codec check, and that
    # non-zero exit must count as a captured mutation rather than abort this sweep.
    $output = & $pwshPath -NoLogo -NoProfile -File $runner -SourcePath $path 2>&1 | Out-String
    $exit = $LASTEXITCODE
    if ($exit -ne 0) {
        $captured++
        Write-Output ("MUTATION-CAPTURED " + $mutation.Name)
    } else {
        $failures++
        Write-Output ("MUTATION-SURVIVED " + $mutation.Name)
        Write-Output $output.TrimEnd()
    }
    [IO.File]::WriteAllText((Join-Path $run ($mutation.Name + '.log')), $output)
}
Write-Output ("GUNHAND-MUTATION mutations=" + $mutations.Count + " captured=" + $captured + " failures=" + $failures)
if ($failures -ne 0) { exit 1 }
exit 0
