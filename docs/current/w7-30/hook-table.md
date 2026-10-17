# W7 驱动第五处登记：共享 RealPlayProbe.cs 的三行钩子
#
# 已逐驱动核对方法名（不是猜的）：每个驱动都声明
#   private void Install<X>Diagnostics(Harmony)
#   private void Observe<X>Frame()
#   private bool <X>Mode { get; }
#   private IEnumerator <X>Checks()
# 但驱动是 partial class，不会被自动调用。必须在 tests/RealPlayProbe.cs 里接三处：
#   :~137  Install<X>Diagnostics(observation);
#   :~236  if (<X>Mode) Observe<X>Frame();
#   :~865  else if (<X>Mode) yield return <X>Checks();
# 缺第三处最阴：编译过、白名单过、竞技场过，跑起来一条判定都不产生（checks 协程从没被 yield）。

| 票 | worktree | 驱动 | Mode 属性 | Install 方法 | Observe 方法 | Checks 方法 |
|---:|---|---|---|---|---|---|
| #58 | w06 | GatlingGullRocketInstance | GatlingGullRocketMode | InstallGatlingGullRocketDiagnostics | ObserveGatlingGullRocketFrame | GatlingGullRocketChecks |
| #68 | w09 | MetalGearRatLaserInstance | MetalGearRatLaserMode | InstallMetalGearRatLaserDiagnostics | ObserveMetalGearRatLaserFrame | MetalGearRatLaserChecks |
| #70 | w11 | HelicopterLightningInstance | HelicopterLightningMode | InstallHelicopterLightningDiagnostics | ObserveHelicopterLightningFrame | HelicopterLightningChecks |
| #72 | w13 | CircleBurstChallengeInstance | CircleBurstMode | InstallCircleBurstDiagnostics | ObserveCircleBurstFrame | CircleBurstChecks |
| #77 | w16 | BossIntroBulletKingInstance | BossIntroBulletKingMode | InstallBossIntroBulletKingDiagnostics | ObserveBossIntroFrame | BossIntroBulletKingChecks |
| #78 | w17 | BossIntroOldKingInstance | BossIntroOldKingMode | InstallBossIntroOldKingDiagnostics | ObserveBossIntroOldKingFrame | BossIntroOldKingChecks |
| #80 | w19 | BossIntroGatlingGullInstance | BossIntroGatlingGullMode | InstallBossIntroGatlingGullDiagnostics | ObserveBossIntroGatlingGullFrame | BossIntroGatlingGullChecks |
| #82 | w21 | BossIntroBeholsterInstance | BossIntroBeholsterMode | InstallBossIntroBeholsterDiagnostics | ObserveBossIntroBeholsterFrame | BossIntroBeholsterChecks |

注：#77 的 Observe 是 `ObserveBossIntroFrame`（不带 BulletKing），#78/#80/#82 各带自己的前缀；
#78/#80/#82 另有 `ObserveBossIntro<X>ClientChildren` 等由 Frame 内部调用，不需要单独接。
以扫描脚本 `_hpcheck/scan-w7-hooks.ps1` 的实测输出为准。
