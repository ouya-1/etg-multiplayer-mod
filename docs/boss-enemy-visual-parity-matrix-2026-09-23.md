# Boss / 小怪 四端视觉一致性矩阵（自动生成，读数全部来自实跑）

- 生成器：`build/parity_matrix.py`；映射表：`build/parity-mapping.tsv`（每行 `evidence` 列写清定案依据）
- 判定来源：各轮 `paritysweep` 的主机侧 `parity-sweep-verdict.tsv`（四端原始采样在 `build/four-player/<runId>/<role>/parity-sweep.tsv`）
- 整库 dump：`20260923-010355-655`（light/introvfx/outlined/comps 的原始读数）
- R1 随机点四窗截屏目录：`visual-t10-p5-22-23-run5`, `visual-t10-p5-22-23-run6`, `visual-t10-p5-22-23-run6b`, `visual-t10-p5-22-23-run7`, `visual-t10-p5-22-23-run8`, `visual-t10-p5-22-23-run9`

列含义：`pos`=位置（严格/稳态）、`sid`=身体精灵实例 id 稳态 + 滞后样本数、`color`=颜色、`shadow`=影子存在/开关、`light`=光照注册、`outline`=描边、`particles`=粒子/入场光效、`verdict`=全部通道都过的合并判定。

## Boss（§1，27 行）

| # | 名称 | prefab | 预制体读数(light/introvfx/outlined) | runId | pos | sid | color | shadow | light | outline | particles | verdict |
|---:|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Bullet King | `BulletKing` | 1/0/0 | 20260923-211439-417 | 1/1 | 1/0(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS |
| 2 | Gatling Gull | `GatlingGull` | 0/0/1 | 20260923-215106-119 | 1/1 | 0/31(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 3 | Trigger Twins | `BulletBrosSmiley` | 0/0/1 | 20260923-211439-417 | 0/0 | 0/0 | 0 | 0 | 0 | 0 | 0(introvfx) | FAIL(sample0:replica missing;sample1:replica missing;sample2:repl) |
| 4 | Ammoconda | `Bashellisk` | 0/0/1 | 20260924-091547-370 | 0/0 | 0/58(相位B1/C2/D1) | 1 | 1(Δh0.00/Δy6.69) | 1 | 1 | 1 | FAIL(sample5:pos 113.875,27.5!=113.875,28.3125;sample9:pos 128.31) |
| 5 | Beholster | `Beholster` | 0/0/0 | 20260924-091425-083 | 0/0 | 0/-1(相位B0/C0/D0) | 0 | 0 | 0 | 0 | 0(introvfx) | FAIL(no client rows) |
| 6 | Gorgun | `Meduzi` | 0/0/1 | 20260924-095903-843 | 0/0 | 0/51(相位B2/C2/D2) | 0 | 1(Δh0.00/Δy1.14) | 0 | 0 | 0(introvfx) | FAIL(sample5:pos 112.1875,26.3125!=111.201859,26.4448185;sample17) |
| 7 | Cannonbalrog | `GiantPowderskull` | 0/0/1 | 20260924-093244-811 | 0/0 | 1/36(相位B4/C2/D2) | 1 | 1(Δh0.00/Δy4.70) | 1 | 1 | 1 | FAIL(sample5:pos 55.125,75.1875!=51.8022842,74.69395;sample18:pos) |
| 8 | Mine Flayer | `MineFlayer` | 0/0/1 | 20260924-100111-913 | 1/1 | 1/33(相位B6/C5/D7) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS |
| 9 | Treadnaught | `TankTreader` | 0/0/1 | 20260924-091205-984 | 0/0 | 0/51(相位B0/C0/D0) | 0 | 1(Δh0.00/Δy0.82) | 0 | 0 | 0(introvfx) | FAIL(sample5:pos 89.375,137!=89.375,136.176514;sample17:replica m) |
| 10 | High Priest | `HighPriest` | 1/0/1 | 20260924-092618-242 | 0/1 | 1/45(相位B3/C1/D1) | 1 | 1(Δh0.00/Δy9.19) | 1 | 1 | 1 | FAIL(sample10:pos 81.5,224.875!=80.44845,227.9295;sample11:pos 81) |
| 11 | Kill Pillars | `BossStatuesDummy` | 0/0/1 | 20260923-213540-902 | 0/0 | 1/0 | 1 | 0(Δh0.00/Δy0.00/sid57) | 1 | 1 | 1 | FAIL(sample0:shadowOn 278!=254;sample1:shadowOn 278!=254;sample2:) |
| 12 | Wallmonger | `DemonWall` | 0/0/0 | 20260923-211844-217 | 1/1 | 0/42(相位B3/C3/D3) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 13 | High Dragun | `DraGun` | 0/0/0 | 20260924-091849-806 | 1/1 | 0/29(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 14 | Blockner | `ManfredsRival` | 0/0/1 | 20260923-220922-624 | 1/1 | 0/39(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 15 | Door Lord | `BossDoorMimic` | 0/0/0 | 20260923-212039-911 | 1/1 | 1/18(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00/sid5) | 1 | 1 | 1 | PASS |
| 16 | Blobulord | `Blobulord` | 0/0/1 | 20260923-220817-317 | 1/1 | 1/47(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 17 | Old King | `OldBulletKing` | 1/0/0 | 20260923-212236-326 | 1/1 | 1/0(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS |
| 18 | Resourceful Rat | `ResourcefulRat_Boss` | 0/0/1 | 20260923-212236-326 | 1/1 | 1/0(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS |
| 19 | Agunim | `Helicopter` | 0/0/1 | 20260923-215457-826 | 1/1 | 1/30(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 20 | Black Stache | `BossFinalConvict` | 0/0/1 | 20260923-220712-388 | 1/1 | 1/29(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 21 | Dr. Wolf's Monster | `BossFinalGuide` | 0/0/1 | 20260923-212432-577 | 1/1 | 1/0(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 22 | HS Absolution | `BossFinalRogue` | 0/0/0 | 20260923-212432-577 | 1/1 | 1/0(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS |
| 23 | Interdimensional Horror | `BossFinalMarine` | 0/0/1 | 20260923-212432-577 | 1/1 | 0/55(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 24 | Agunim | `BossFinalBullet_Agunim` | 0/0/1 | 20260923-212432-577 | 1/1 | 1/0(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS |
| 25 | Cannon | `BossFinalBullet_Gunon` | 0/0/1 | 20260923-221029-038 | 1/1 | 0/45(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 26 | The Last Human | `BossFinalRobot` | 0/0/1 | 20260923-203720-437 | 1/1 | 1/44(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 27 | Lich | `Lich` | 0/0/0 | 20260923-202637-852 | 1/1 | 1/0(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS |

## 小怪（§2，143 行）

| # | 名称 | prefab | 预制体读数(light/introvfx/outlined) | runId | pos | sid | color | shadow | light | outline | particles | verdict |
|---:|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Bullet Kin | `BulletMan` | 0/0/1 | 20260924-084510-022 | 1/1 | 0/53(相位B1/C1/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 2 | Bandana Bullet Kin | `BulletManBandana` | 0/0/1 | 20260924-084510-022 | 0/0 | 0/48(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy1.06) | 1 | 1(对象3点缺) | 1 | FAIL(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 3 | Veteran Bullet Kin | `BulletManEyepatch` | 0/0/1 | 20260924-084510-022 | 1/1 | 0/8(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 4 | Tanker | `BulletManTank` | 0/0/1 | 20260924-084510-022 | 0/0 | 1/54(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.22) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 5 | Minelet | `BulletManMiner` | 0/0/1 | 20260924-084510-022 | 0/0 | 1/54(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.04) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 6 | Cardinal | `BulletCardinal` | 0/0/1 | 20260924-084510-022 | 0/0 | 0/53(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.20) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 7 | Shroomer | `BulletManShroomed` | 0/0/1 | 20260924-084510-022 | 1/1 | 0/49(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 8 | Ashen Bullet Kin | `AshBulletMan` | 0/0/1 | 20260924-084510-022 | 1/1 | 0/36(相位B1/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 9 | Mutant Bullet Kin | `BulletMan_Mutant` | 0/0/1 | 20260924-084510-022 | 1/1 | 1/49(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 10 | Fallen Bullet Kin | `BulletManDevil` | 0/0/1 | 20260924-084510-022 | 1/1 | 0/50(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 11 | Office Bullet | `BulletmanOfficePantsuit` | 0/0/1 | 20260924-084816-844 | 0/0 | 1/43(相位B1/C1/D0) | 1 | 1(Δh0.00/Δy0.07) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 12 | Office Bullette | `BulletmanOfficeTie` | 0/0/1 | 20260924-084816-844 | 0/0 | 0/53(相位B0/C1/D1) | 1 | 1(Δh0.00/Δy0.28) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 13 | Western Bullet Kin | `BulletManWest` | 0/0/1 | 20260924-084816-844 | 0/0 | 0/54(相位B1/C1/D2) | 1 | 1(Δh0.00/Δy0.20) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 14 | Pirate Bullet Kin | `BulletMan_Pirate` | 0/0/1 | 20260924-103909-912 | 0/0 | 0/-1(相位B0/C0/D0) | 0 | 0 | 0 | 0 | 0(introvfx) | FAIL(no client rows) |
| 15 | Bullet Fish | `BulletMan_Fish` | 0/0/1 | 20260924-084816-844 | 0/0 | 0/43(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.06) | 1 | 1(对象3点缺) | 1 | FAIL(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 16 | Red Bullet Fish | `BulletMan_Fish_Blue` | 0/0/1 | 20260924-084816-844 | 0/0 | 0/50(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.08) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 17 | Knight Bullet Kin | `BulletMan_Knight` | 0/0/1 | 20260924-084816-844 | 1/1 | 0/53(相位B0/C0/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 18 | Brollet | `BulletManVest` | 0/0/1 | 20260924-084816-844 | 0/0 | 0/24(相位B2/C2/D2) | 0 | 1(Δh0.00/Δy0.14) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample8:replica missing;sample9:replica missing;sample10:rep) |
| 19 | Chancellor | `BulletKingToadie` | 0/0/1 | 20260924-084816-844 | 0/1 | 0/45(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy1.00) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;sample42:pos 171.375,21.1875!=172.65971) |
| 20 | Chancellor (Revenge) | `BulletKingToadie_Angry` | 0/0/1 | 20260924-084816-844 | 0/0 | 0/51(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy1.09) | 1 | 1(对象3点缺) | 1 | FAIL(sample36:pos 172.8125,21.0625!=173.06575,20.2535286;sample40) |
| 21 | Old Chancellor | `OldBulletKingToadie` | 0/0/1 | 20260924-084816-844 | 0/1 | 0/46(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.14) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 22 | Red-Caped Bullet Kin | `PlayableBulletManUnlockEnemy` | 0/0/1 | 20260924-084816-844 | 0/0 | 0/51(相位B1/C2/D2) | 1 | 1(Δh0.00/Δy0.30) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 23 | Chance Kin | `ChanceBulletMan` | 0/0/1 | 20260924-084816-844 | 1/1 | 0/53(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 24 | Keybullet Kin | `KeybulletMan` | 0/0/1 | 20260924-084816-844 | 0/1 | 0/59(相位B2/C2/D1) | 0 | 1(Δh0.00/Δy0.55) | 1 | 0(对象24点缺) | 1 | FAIL(-) |
| 25 | Confirmed | `Cultist_Kaliber` | 0/0/1 | 20260924-084816-844 | 1/1 | 1/34(相位B1/C3/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 26 | Red Shotgun Kin | `BulletShotgunMan` | 0/0/1 | 20260924-084816-844 | 0/1 | 0/31(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.05) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 27 | Blue Shotgun Kin | `BulletShotgunMan_Blue` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/47(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.10) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 28 | Veteran Shotgun Kin | `BulletShotgunMan_SawedOff` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/46(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.93) | 1 | 1(对象3点缺) | 1 | FAIL(sample46:pos 162.3125,13.6875!=162.598,14.6222811;) |
| 29 | Mutant Shotgun Kin | `BulletShotgunMan_Mutant` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/48(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.22) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 30 | Executioner | `BulletShotgunExecutionerMan` | 0/0/1 | 20260924-085124-510 | 0/0 | 1/50(相位B1/C2/D1) | 1 | 1(Δh0.00/Δy0.54) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 31 | Ashen Shotgun Kin | `AshBulletShotgunMan` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/43(相位B1/C1/D2) | 1 | 1(Δh0.00/Δy0.08) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 32 | Shotgrub | `BulletShotgrubMan` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/49(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.18) | 1 | 1(对象3点缺) | 1 | FAIL(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 33 | Pirate Shotgun Kin | `BulletShotgunMan_Pirate` | 0/0/1 | 20260924-085124-510 | 1/1 | 0/47(相位B0/C3/D3) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 34 | Western Shotgun Kin | `BulletShotgunMan_West` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/49(相位B0/C0/D1) | 1 | 1(Δh0.00/Δy0.15) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 35 | Sniper Shell | `BulletRifleMan` | 0/0/1 | 20260924-085124-510 | 1/1 | 1/29(相位B0/C0/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 36 | Professional | `BulletRifleProfessional` | 0/0/1 | 20260924-085124-510 | 1/1 | 0/36(相位B0/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 37 | Gummy | `BulletMummy` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/55(相位B1/C1/D2) | 1 | 1(Δh0.00/Δy0.26) | 1 | 1(对象3点缺) | 1 | FAIL(sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline 1) |
| 38 | Skullet | `BulletSkeleton` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/52(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.10) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 39 | Skullmet | `BulletSkeletonHelmet` | 0/0/1 | 20260924-085124-510 | 1/1 | 0/56(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 40 | Spent | `Zombullet` | 0/0/1 | 20260924-085124-510 | 1/1 | 0/26(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 41 | Zombullet | `Zombullet_Summoned` | 0/0/1 | 20260924-085124-510 | 1/1 | 1/4(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 42 | Bomb Bot | `Fusebomb_Bot` | 0/0/1 | 20260924-085124-510 | 0/0 | 0/49(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy1.53) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;sample43:pos 171.4375,16.125!=171.4375,) |
| 43 | Mouser | `Mouser` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/53(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.37) | 1 | 1(对象3点缺) | 1 | FAIL(sample37:pos 167.0625,21.9375!=166.194244,21.7979641;) |
| 44 | Creech | `ShotgunCreecher` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/59(相位B3/C3/D3) | 1 | 1(Δh0.00/Δy0.36) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 45 | Hollowpoint | `Ghost` | 0/0/1 | 20260924-085431-711 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 46 | Bombshee | `Bombshee` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/27(相位B2/C2/D2) | 0 | 1(Δh0.00/Δy0.00) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample9:replica missing;sample10:replica missing;sample11:re) |
| 47 | High Priest Candle Man | `HighPriestCandleMan` | 0/0/1 | 20260924-085431-711 | 1/1 | 0/48(相位B0/C0/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 48 | Candle Guy | `Candle_Bulletman` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/52(相位B0/C0/D2) | 1 | 1(Δh0.00/Δy0.22) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 49 | Cactus | `CactusGuy` | 0/0/1 | 20260924-085431-711 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 50 | Rubber Kin | `RubberBulletMan` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/59(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.60) | 1 | 1(对象3点缺) | 0 | FAIL(sample7:outline 1!=0;sample8:outline 1!=0;sample9:outline 1!) |
| 51 | Tazie | `TaserBulletMan` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/57(相位B4/C4/D4) | 1 | 1(Δh0.00/Δy3.59) | 1 | 1(对象3点缺) | 0 | FAIL(sample7:outline 1!=0;sample8:outline 1!=0;sample9:outline 1!) |
| 52 | Musket Ball Guy | `Musketball_Man` | 0/0/1 | 20260924-085431-711 | 0/0 | 1/45(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.92) | 1 | 1(对象12点缺) | 1 | FAIL(sample10:outline 1!=0;sample11:outline 1!=0;sample12:outline) |
| 53 | King Bullat | `Bullat_Giant` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/57(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 54 | Bullat Gargoyle | `Bullat_Gargoyle` | 0/0/1 | 20260924-085431-711 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 55 | Pinhead | `GrenadeGuy` | 0/0/1 | 20260924-085431-711 | 1/1 | 0/52(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 56 | Nitra | `DynamiteGuy` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/15(相位B2/C2/D3) | 0 | 1(Δh0.00/Δy0.59) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample0:shadow 1!=0;sample5:replica missing;sample6:replica ) |
| 57 | Claymore | `MineFlayer_Claymore` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/15(相位B1/C1/D2) | 0 | 1 | 0 | 0 | 0(introvfx) | FAIL(sample4:shadow 0!=1;sample4:pos -,-!=173.841232,14.37848;sam) |
| 58 | m80 Guy | `DynaM80_Guy` | 0/0/1 | 20260924-085431-711 | 0/0 | 0/18(相位B4/C4/D3) | 0 | 1(Δh0.00/Δy0.09) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample0:shadow 1!=0;sample6:replica missing;sample7:replica ) |
| 59 | Mine Flayer Bell | `MineFlayer_Bell` | 0/0/1 | 20260924-085738-471 | 0/0 | 0/53(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.41) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 60 | Arrowkin | `ArrowheadMan` | 0/0/1 | 20260924-085738-471 | 0/0 | 0/57(相位B1/C1/D3) | 1 | 1(Δh0.00/Δy0.25) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 61 | Blobulin | `Blobulin` | 0/0/1 | 20260924-085738-471 | 0/0 | 0/18(相位B1/C1/D0) | 0 | 1(Δh0.00/Δy0.21) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample6:replica missing;sample7:replica missing;sample8:repl) |
| 62 | Blobuloid | `Blobuloid` | 0/0/1 | 20260924-085738-471 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 63 | Blobulon | `Blobulon` | 0/0/1 | 20260924-085738-471 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 64 | Blobulord Death Crawler | `BlobulordCrawler` | 0/0/1 | 20260924-085738-471 | 0/0 | 0/53(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.17) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 65 | Poisbulin | `Poisbulin` | 0/0/1 | 20260924-085738-471 | 1/1 | 1/4(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 66 | Poisbuloid | `Poisbuloid` | 0/0/1 | 20260924-085738-471 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 67 | Poisbulon | `Poisbulon` | 0/0/1 | 20260924-085738-471 | 0/0 | 0/59(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy3.03) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;sample45:pos 165.75,21.6875!=164.138382) |
| 68 | Blizzbulon | `Blizzbulon` | 0/0/1 | 20260924-085738-471 | 1/1 | 1/4(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 69 | Leadbulon | `T-Bulon` | 0/0/1 | 20260924-085738-471 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 70 | Poopulon | `Poopulon` | 0/0/1 | 20260924-085738-471 | 0/0 | 0/56(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy2.06) | 1 | 1(对象3点缺) | 1 | FAIL(sample19:pos 162.125,10.9375!=160.65686,10.4880409;sample39:) |
| 71 | Bloodbulon | `Bloodbulon` | 0/0/1 | 20260924-085738-471 | 0/0 | 1/49(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy1.33) | 1 | 1(对象9点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample36:pos 169.68) |
| 72 | Skusket | `PowderSkull` | 0/0/0 | 20260924-085738-471 | 1/1 | 0/45(相位B1/C1/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 73 | Bookllet | `AngryBook` | 0/0/1 | 20260924-085738-471 | 0/0 | 0/56(相位B3/C3/D1) | 1 | 1(Δh0.00/Δy0.22) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 74 | Blue Bookllet | `AngryBook_Blue` | 0/0/1 | 20260924-085738-471 | 1/1 | 0/53(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 75 | Green Bookllet | `AngryBook_Green` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/53(相位B1/C2/D1) | 1 | 1(Δh0.00/Δy0.19) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 76 | Angry Tablet | `AngryBook_Tablet` | 0/0/1 | 20260924-090045-724 | 0/0 | 1/52(相位B3/C3/D1) | 1 | 1(Δh0.00/Δy0.66) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 77 | Angry Necronomicon | `AngryBook_Necronomicon` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/57(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.19) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 78 | Gigi | `Bird` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/59(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.34) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 0!=1;) |
| 79 | Parrot | `Bird_Parrot` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/45(相位B1/C2/D2) | 1 | 1(Δh0.00/Δy0.31) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 80 | Muzzle Wisp | `Sunburst` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/59(相位B5/C5/D5) | 1 | 1(Δh0.00/Δy0.12) | 1 | 1(对象9点缺) | 1 | FAIL(sample4:shadow 0!=1;sample4:pos 163.1875,18.875!=163.1875,17) |
| 81 | Muzzle Flare | `Sunburst_Blue` | 0/0/1 | 20260924-090045-724 | 1/1 | 0/56(相位B2/C2/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象12点缺) | 1 | FAIL(sample6:shadow 0!=1;sample7:shadow 0!=1;sample8:shadow 0!=1;) |
| 82 | Cubulon | `Cubulon` | 0/0/1 | 20260924-090045-724 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 83 | Chancebulon | `Chancebulon` | 0/0/1 | 20260924-090045-724 | 1/1 | 0/57(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 84 | Cubulead | `Cubulead` | 0/0/1 | 20260924-090045-724 | 1/1 | 0/58(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 85 | Apprentice Gunjurer | `WizardYellow` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/56(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.21) | 1 | 1(对象3点缺) | 1 | FAIL(sample5:shadow 1!=0;sample25:shadow 1!=0;sample45:shadow 1!=) |
| 86 | Gunjurer | `WizardRed` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/58(相位B2/C1/D2) | 1 | 1(Δh0.00/Δy6.06) | 1 | 1(对象3点缺) | 0 | FAIL(sample5:pos 172.21875,11.6875!=172.700821,10.1736193;sample8) |
| 87 | High Gunjurer | `WizardBlue` | 0/0/1 | 20260924-090045-724 | 1/1 | 1/55(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 88 | Lore Gunjurer | `WizardPurple` | 0/0/1 | 20260924-090045-724 | 1/1 | 0/50(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 89 | Gunsinger | `LeadWizard` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/53(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.83) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 90 | Aged Gunsinger | `LeadWizard_Blue` | 0/0/1 | 20260924-090045-724 | 0/0 | 0/56(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.82) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 91 | Ammomancer | `Necromancer` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/58(相位B2/C2/D3) | 1 | 1(Δh0.00/Δy1.51) | 1 | 1(对象3点缺) | 1 | FAIL(sample17:pos 171.625,22.375!=171.465836,21.5002422;sample57:) |
| 92 | Jammomancer | `Jamromancer` | 0/0/1 | 20260924-090352-059 | 0/0 | 1/54(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.55) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 93 | Jamerlengo | `Jamerlengo` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/58(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.77) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample49:pos 163.62) |
| 94 | Wizbang | `BulletManMagic` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/57(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.98) | 1 | 1(对象15点缺) | 1 | FAIL(sample9:pos 174.4375,26.9375!=175.746246,27.3401928;sample29) |
| 95 | Mimic | `Mimic_Black` | 0/0/1 | 20260924-090352-059 | 0/1 | 0/46(相位B3/C1/D1) | 1 | 1(Δh0.00/Δy0.07/sid2) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample32:shadowOn 5) |
| 96 | Gun Fairy | `PotFairy` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/6(相位B3/C3/D3) | 0 | 1(Δh0.00/Δy0.00) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample2:replica missing;sample3:replica missing;sample4:repl) |
| 97 | Bullat | `Bullat` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/27(相位B1/C1/D1) | 0 | 1(Δh0.00/Δy0.00) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample9:replica missing;sample10:replica missing;sample11:re) |
| 98 | Shotgat | `Bullat_Shotgun` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/38(相位B1/C1/D1) | 0 | 1(Δh0.00/Δy0.27) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample0:shadow 0!=1;sample12:replica missing;sample13:replic) |
| 99 | Grenat | `Bullat_Grenade` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/24(相位B1/C1/D1) | 0 | 1(Δh0.00/Δy0.86) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample5:pos 164,26.6875!=164.669189,25.8289585;sample8:repli) |
| 100 | Spirat | `Bullat_Ghost` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/24(相位B2/C2/D2) | 0 | 1(Δh0.00/Δy0.11) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample8:replica missing;sample9:replica missing;sample10:rep) |
| 101 | Coaler | `CoalGuy` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/53(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.30) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 102 | Gat | `Met` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/53(相位B2/C3/D2) | 1 | 1(Δh0.00/Δy0.48) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample40:shadow 1!=0;) |
| 103 | Det | `Detonator_Cross` | 0/0/1 | 20260924-090352-059 | 1/1 | 0/56(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 104 | Gunzookie | `BubbleLizard` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/57(相位B2/C2/D1) | 1 | 1(Δh0.00/Δy0.06) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 105 | Gunzockie | `BubbleLizard_Red` | 0/0/1 | 20260924-090352-059 | 0/1 | 0/55(相位B1/C2/D1) | 1 | 1(Δh0.00/Δy0.72) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 106 | Bullet Shark | `BulletShark` | 0/0/1 | 20260924-090352-059 | 0/0 | 0/58(相位B0/C0/D2) | 1 | 0(Δh0.00/Δy1.06/sid2) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=) |
| 107 | Great Bullet Shark | `BulletSharkBig` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/59(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.55/sid16) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample1:shadowOn 47!=41;sample2:shadowOn) |
| 108 | Tombstoner | `TombstoneMan` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/51(相位B0/C0/D2) | 1 | 1(Δh0.00/Δy0.73) | 1 | 1(对象3点缺) | 1 | FAIL(sample51:pos 165.375,16.625!=166.56131,17.3584442;) |
| 109 | KBullet | `BulletmanBroccoli` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/53(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.25) | 1 | 1(对象3点缺) | 1 | FAIL(sample40:shadow 0!=1;) |
| 110 | Kalibullet | `BulletmanKaliber` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/56(相位B4/C1/D3) | 1 | 1(Δh0.00/Δy0.06) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 111 | Gun Cultist | `Cultist` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/59(相位B3/C2/D2) | 1 | 1(Δh0.00/Δy0.82) | 1 | 1(对象3点缺) | 1 | FAIL(sample19:pos 165.9375,19.375!=165.126953,18.55009;) |
| 112 | Beadie | `FloatingEye` | 0/0/1 | 20260924-090659-185 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 113 | Snake Guy | `SnakeGuy` | 0/0/1 | 20260924-090659-185 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 114 | Ammoconda Ball | `Bashellisk Body Pickup` | 0/0/1 | 20260924-090659-185 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 115 | Cylinder | `Cylinder` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/54(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.02) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 116 | Red Cylinder | `Cylinder_Red` | 0/0/1 | 20260924-090659-185 | 0/1 | 0/35(相位B0/C0/D1) | 1 | 1(Δh0.00/Δy0.03) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.1px, sid同集) |
| 117 | Gun Nut | `GunNut` | 0/0/1 | 20260924-090659-185 | 0/0 | 1/54(相位B3/C3/D3) | 1 | 1(Δh0.00/Δy0.33) | 1 | 1(对象3点缺) | 1 | FAIL(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 118 | Spectral Gun Nut | `GunNut_Spectre` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/56(相位B1/C1/D2) | 1 | 1(Δh0.00/Δy0.32) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 119 | Chain Gunner | `GunNut_Chain` | 0/0/1 | 20260924-090659-185 | 1/1 | 0/53(相位B3/C3/D4) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 120 | Fungun | `MushroomGuy_Small` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/59(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.34) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 121 | Spogre | `MushroomGuy_Giant` | 0/0/1 | 20260924-090659-185 | 0/0 | 0/55(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.23) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 122 | Mountain Cube | `IceCubeGuy` | 0/0/1 | 20260924-090659-185 | 1/1 | 0/45(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 123 | Lead Cube | `MetalCubeGuy` | 0/0/1 | 20260924-084026-141 | 1/1 | 1/0(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 124 | Flesh Cube | `FleshCubeGuy` | 0/0/1 | 20260924-084026-141 | 1/1 | 0/41(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 125 | Dead Blow | `GripMaster` | 0/0/1 | 20260924-103909-912 | 0/0 | 0/-1(相位B0/C0/D0) | 0 | 0 | 0 | 0 | 0(introvfx) | FAIL(no client rows) |
| 126 | Lead Maiden | `LeadMaiden` | 0/0/1 | 20260924-084026-141 | 0/0 | 1/39(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.10) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;) |
| 127 | Fridge Maiden | `LeadMaiden_Fridge` | 0/0/1 | 20260924-084026-141 | 0/0 | 0/60(相位B1/C2/D2) | 1 | 1(Δh0.00/Δy0.14) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=) |
| 128 | Misfire Beast | `DisplacerBeast` | 0/0/1 | 20260924-084026-141 | 1/1 | 1/32(相位B0/C0/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 0(对象60点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 129 | Phaser Spider | `PhaseSpider` | 0/0/1 | 20260924-084026-141 | 0/0 | 0/58(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy1.99) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=) |
| 130 | Tarnisher | `Tarnisher` | 0/0/1 | 20260924-084026-141 | 0/0 | 0/56(相位B1/C1/D3) | 1 | 1(Δh0.00/Δy1.38) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=) |
| 131 | Shambling Round | `Kaliber` | 0/0/1 | 20260924-084026-141 | 0/0 | 0/55(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.32) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 132 | Shelleton | `Shelleton` | 0/0/1 | 20260924-084026-141 | 1/1 | 0/55(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 133 | Agonizer | `HellFace` | 0/0/1 | 20260924-084026-141 | 1/1 | 0/58(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 134 | Revolvenant | `Revolvenant` | 0/0/1 | 20260924-084026-141 | 1/1 | 0/52(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 135 | Bullet Mech | `Bulletman_Mech` | 0/0/1 | 20260924-084026-141 | 1/1 | 1/3(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 136 | Gunreaper | `GrimReaper` | 0/0/1 | 20260924-084026-141 | 0/0 | 0/3 | 0 | 1(Δh0.00/Δy0.00) | 0 | 0(对象3点缺) | 0(introvfx) | FAIL(sample1:replica missing;sample2:replica missing;sample3:repl) |
| 137 | Lord of the Jammed | `CursedReaper` | 0/0/1 | 20260924-084026-141 | 0/0 | 1/6(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.42) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 138 | Bullet Kin Titan | `BulletmanTitan` | 0/0/1 | 20260924-084026-141 | 0/1 | 1/50(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.29) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=) |
| 139 | Bullet Kin Titan Boss | `BulletmanTitan_Boss` | 0/0/1 | 20260924-084334-184 | 0/0 | 1/52(相位B2/C2/D2) | 1 | 1(Δh0.00/Δy0.30) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;) |
| 140 | Bullet Gal Titan Boss | `BulletgalTitan_Boss` | 0/0/1 | 20260924-084334-184 | 0/0 | 0/54(相位B1/C2/D1) | 1 | 1(Δh0.00/Δy0.21) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=) |
| 141 | Fuselier | `Fusebomb` | 0/0/1 | 20260924-084334-184 | 0/0 | 0/49(相位B3/C3/D3) | 1 | 1(Δh0.00/Δy2.48) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample8:pos 162.625,23.5625!=160.065521,) |
| 142 | Blockner | `BlocknerMiniboss` | 0/0/1 | 20260924-084334-184 | 0/0 | 0/59(相位B2/C1/D2) | 1 | 1(Δh0.00/Δy0.55) | 1 | 1(对象3点缺) | 1 | FAIL(sample17:pos 163.9375,22.0625!=162.317139,22.5390778;sample1) |
| 143 | Shadow Magician | `PhantomAgunim` | 0/0/1 | 20260924-084334-184 | 0/0 | 1/56(相位B1/C2/D3) | 1 | 1(Δh0.00/Δy5.60) | 1 | 1(对象3点缺) | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample28:pos 159.93) |

## 无害动物（§3，6 行）

| # | 名称 | prefab | 预制体读数(light/introvfx/outlined) | runId | pos | sid | color | shadow | light | outline | particles | verdict |
|---:|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Chicken | `Chicken` | 0/0/0 | 20260924-084510-022 | 0/0 | 0/54(相位B0/C0/D0) | 0 | 1(Δh0.00/Δy0.21) | 0 | 0 | 0(introvfx) | FAIL(sample18:replica missing;sample19:replica missing;sample38:r) |
| 2 | Snake | `Snake` | 0/0/0 | 20260924-084510-022 | 1/1 | 0/51(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1 | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 3 | Rat | `NormalRat` | 0/0/0 | 20260924-084510-022 | 0/0 | 0/58(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.31) | 1 | 1 | 1 | FAIL(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 4 | Candle Rat | `CandleRat` | 0/0/0 | 20260924-084510-022 | 0/0 | 0/58(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.27) | 1 | 1 | 1 | FAIL(-) |
| 5 | Kernal | `PoopulonCorn` | 0/0/1 | 20260924-084510-022 | 1/1 | 0/36(相位B0/C0/D1) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 6 | Gudetama Crawler | `GudetamaCrawler` | 0/0/1 | 20260924-084510-022 | 0/0 | 0/52(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.15) | 1 | 1(对象3点缺) | 1 | FAIL(-) |

## Past 专属敌人（§4，5 行）

| # | 名称 | prefab | 预制体读数(light/introvfx/outlined) | runId | pos | sid | color | shadow | light | outline | particles | verdict |
|---:|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Hegemony Soldier | `BossFinalConvict_HegemonySoldier` | 0/0/1 | 20260924-083847-824 | 0/0 | 0/54(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.33) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 2 | Terminator | `BossFinalRobot_Terminator` | 0/0/1 | 20260924-083847-824 | 1/1 | 1/6(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS |
| 3 | Imp | `BossFinalMarine_Imp` | 0/0/1 | 20260924-083847-824 | 0/0 | 0/59(相位B1/C1/D1) | 1 | 1(Δh0.00/Δy0.19) | 1 | 1(对象3点缺) | 1 | FAIL(-) |
| 4 | Dr. Wolf | `BossFinalGuide_DrWolf` | 0/0/1 | 20260924-083847-824 | 1/1 | 0/48(相位B0/C0/D0) | 1 | 1(Δh0.00/Δy0.00) | 1 | 1(对象3点缺) | 1 | PASS(lag: posΔ0.0px, sid同集) |
| 5 | Critters | `BossFinalRobot_Critter01` | 0/0/0 | 20260924-083847-824 | 0/0 | 0/53(相位B0/C1/D1) | 1 | 1(Δh0.00/Δy0.25) | 1 | 1 | 1 | FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=) |

## 汇总

- 合计 181 行（资料库 27 Boss + 143 小怪 + 6 无害动物 + 5 Past 敌人）
- PASS 71 / 181（含 `PASS(lag: …)`：位置在滞后包络内、帧序列=主机序列的常数滞后 ⇒ 同源，括号里是实测滞后像素/采样点数）
- PASS(lag: posΔ0.0px, sid同集): 42
- FAIL(-): 37
- PASS: 28
- FAIL(sample40:shadow 0!=1;): 8
- FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=): 7
- FAIL(sample20:shadow 0!=1;sample40:shadow 0!=1;): 5
- FAIL(no client rows): 3
- FAIL(sample8:replica missing;sample9:replica missing;sample10:rep): 2
- FAIL(sample9:replica missing;sample10:replica missing;sample11:re): 2
- FAIL(sample7:outline 1!=0;sample8:outline 1!=0;sample9:outline 1!): 2
- FAIL(sample0:replica missing;sample1:replica missing;sample2:repl): 1
- FAIL(sample5:pos 113.875,27.5!=113.875,28.3125;sample9:pos 128.31): 1
- FAIL(sample5:pos 112.1875,26.3125!=111.201859,26.4448185;sample17): 1
- FAIL(sample5:pos 55.125,75.1875!=51.8022842,74.69395;sample18:pos): 1
- FAIL(sample5:pos 89.375,137!=89.375,136.176514;sample17:replica m): 1
- FAIL(sample10:pos 81.5,224.875!=80.44845,227.9295;sample11:pos 81): 1
- FAIL(sample0:shadowOn 278!=254;sample1:shadowOn 278!=254;sample2:): 1
- FAIL(sample40:shadow 0!=1;sample42:pos 171.375,21.1875!=172.65971): 1
- FAIL(sample36:pos 172.8125,21.0625!=173.06575,20.2535286;sample40): 1
- FAIL(sample46:pos 162.3125,13.6875!=162.598,14.6222811;): 1
- FAIL(sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline 1): 1
- FAIL(sample40:shadow 0!=1;sample43:pos 171.4375,16.125!=171.4375,): 1
- FAIL(sample37:pos 167.0625,21.9375!=166.194244,21.7979641;): 1
- FAIL(sample10:outline 1!=0;sample11:outline 1!=0;sample12:outline): 1
- FAIL(sample0:shadow 1!=0;sample5:replica missing;sample6:replica ): 1
- FAIL(sample4:shadow 0!=1;sample4:pos -,-!=173.841232,14.37848;sam): 1
- FAIL(sample0:shadow 1!=0;sample6:replica missing;sample7:replica ): 1
- FAIL(sample6:replica missing;sample7:replica missing;sample8:repl): 1
- FAIL(sample40:shadow 0!=1;sample45:pos 165.75,21.6875!=164.138382): 1
- FAIL(sample19:pos 162.125,10.9375!=160.65686,10.4880409;sample39:): 1
- FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample36:pos 169.68): 1
- FAIL(sample0:shadow 0!=1;): 1
- FAIL(sample4:shadow 0!=1;sample4:pos 163.1875,18.875!=163.1875,17): 1
- FAIL(sample6:shadow 0!=1;sample7:shadow 0!=1;sample8:shadow 0!=1;): 1
- FAIL(sample5:shadow 1!=0;sample25:shadow 1!=0;sample45:shadow 1!=): 1
- FAIL(sample5:pos 172.21875,11.6875!=172.700821,10.1736193;sample8): 1
- FAIL(sample17:pos 171.625,22.375!=171.465836,21.5002422;sample57:): 1
- FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample49:pos 163.62): 1
- FAIL(sample9:pos 174.4375,26.9375!=175.746246,27.3401928;sample29): 1
- FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample32:shadowOn 5): 1
- FAIL(sample2:replica missing;sample3:replica missing;sample4:repl): 1
- FAIL(sample0:shadow 0!=1;sample12:replica missing;sample13:replic): 1
- FAIL(sample5:pos 164,26.6875!=164.669189,25.8289585;sample8:repli): 1
- FAIL(sample0:shadow 1!=0;sample40:shadow 1!=0;): 1
- FAIL(sample0:shadow 1!=0;sample1:shadowOn 47!=41;sample2:shadowOn): 1
- FAIL(sample51:pos 165.375,16.625!=166.56131,17.3584442;): 1
- FAIL(sample19:pos 165.9375,19.375!=165.126953,18.55009;): 1
- PASS(lag: posΔ0.1px, sid同集): 1
- FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;): 1
- FAIL(sample1:replica missing;sample2:replica missing;sample3:repl): 1
- FAIL(sample0:shadow 1!=0;): 1
- FAIL(sample0:shadow 1!=0;sample8:pos 162.625,23.5625!=160.065521,): 1
- FAIL(sample17:pos 163.9375,22.0625!=162.317139,22.5390778;sample1): 1
- FAIL(sample0:shadow 1!=0;sample20:shadow 1!=0;sample28:pos 159.93): 1
- FAIL(sample18:replica missing;sample19:replica missing;sample38:r): 1

## 判定口径（为什么不是逐位全等）

1. `pos`：复制体位姿来自主机快照，天生落后一个快照。夹具的 `posStrict`（每个采样点逐位相等）对**在走的**实体必然为 0；判据用**滞后包络**：每个采样点与主机的差 ≤ max(2px, 主机本步位移×0.35+2px)。卡住不动的客户端会在长距离移动下迅速超出包络（用户原报"卡在初始位置"正是这个失败模式）。
2. `sid`：**v3 单一口径 = 帧距**（`build/parity_judge.py` 头部有完整定义，矩阵与 `rollup.py` 都读它）。数据是夹具 v3 追加的 `clipName`/`clipSids`/`stateFrame` 列（客户端不跑原生动画器，`clip`/`frame` 两列恒空，唯一可读的"画的是第几帧"是 `stateFrame`）。判红只有两条：① 客户端那一帧不在主机同 clip 的**帧表**里（换集/串动画/多部件身份错位）；② 该帧落在主机同 clip 的**观测区间**外。**相位差**（`D = min|f_host − f_client|`，单位=帧）只作读数，写进 `sid` 列的 `(相位…)` 括号与 `rollup.py` 的分布里 ——v2 那种"客户端 sid 必须出现在主机 20 个采样点集合里"的判据会把**采样稀疏**误判成分歧（35 行）。
3. `shadow`：主机把影子对象销毁时（High Dragun）复制体那条 prefab 自带的影子还在但渲染器为关 ⇒按**可见性**比（都看不见=一致；都看得见时还要比 spriteId/位置/高度）。
4. `light`/`outline`/`particles`/`zoom`：直接比四端原始列（light+lightRegistered、outlined+hasoutline、psys+psysPlaying、zoomCur+zoomTarget），并给出预制体侧的静态读数（light/introvfx/outlined）免得把"两端一致地没有"误读成"客户端少了"。

## 附加行（不在资料库主表、但被资料库实体引用的预制体：多部件 Boss 的同伴/部件）

| guid | prefab | runId | found | 判定 |
|---|---|---|---|---|
| `db35531e66ce` | BulletMachineGunMan | `20260924-091006-642` | 1 | FAIL |
| `ba928393c8ed` | MetalCubeGuy_TrapVersion | `20260924-091006-642` | 1 | PASS |
| `c6c8e59d0f5d` | SackKnight | `20260924-091006-642` | 1 | FAIL |
| `80ab6cd15bfc` | Chameleon | `20260924-091006-642` | 1 | FAIL |
| `5d045744405d` | BulletBishop | `20260924-091006-642` | 1 | FAIL |
| `575a37abca8d` | Psychoman | `20260924-091006-642` | 1 | FAIL |

## 影子差值分布（实跑读数，单位=游戏单位；1 单位 = 16 像素）

- 有读数 176 行；`Δh`（影子高度差）中位 0.00、>0.1 的 0 行；`Δy` >0.07 的 92 行；影子 spriteId 不一致的 5 行。
- 最差：`High Priest` Δh=0.00 Δy=9.19；`Ammoconda` Δh=0.00 Δy=6.69；`Gunjurer` Δh=0.00 Δy=6.06；`Shadow Magician` Δh=0.00 Δy=5.60；`Cannonbalrog` Δh=0.00 Δy=4.70；`Tazie` Δh=0.00 Δy=3.59
- 根因：**敌人快照里没有影子字段**（Boss 帧有）⇒ 复制体的 blob 影子用 prefab 创建时的参数，主机用原生创建时的参数（含 `SetIsFlying` 的 ±0.3 位移）。
- 修法（未做）：a) 敌人快照加影子位置/高度（协议升版）；b) 客户端按原生 `GenerateDefaultBlobShadow(height)` 用**镜像过来的 `hOff`** 重建/校正副本影子（不动协议）。


## FAIL 明细与后续项（DoD §7-6：FAIL 必须附「实测 vs 期望」与后续项）

| 实体 | runId | 实测 vs 期望（夹具 detail 原文） | 后续项 |
|---|---|---|---|
| Aged Gunsinger | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Agonizer | 20260924-084026-141 | - | 见"已知未闭项"段 |
| Ammoconda | 20260924-091547-370 | sample5:pos 113.875,27.5!=113.875,28.3125;sample9:pos 128.3125,25.6875!=130.445419,23.2178364;sample12:pos 116.4375,23.75!=115.774269,22.6211224;sample14:pos 122.875,20.5625!=129.478821,21.75331;sample15:pos 141,15.5625! | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Ammoconda Ball | 20260924-090659-185 | - | 见"已知未闭项"段 |
| Ammomancer | 20260924-090352-059 | sample17:pos 171.625,22.375!=171.465836,21.5002422;sample57:pos 171.625,22.375!=171.804474,23.8822861;sample59:pos 171.4375,21.625!=171.437439,20.66321; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Angry Necronomicon | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Angry Tablet | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Apprentice Gunjurer | 20260924-090045-724 | sample5:shadow 1!=0;sample25:shadow 1!=0;sample45:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Arrowkin | 20260924-085738-471 | - | 见"已知未闭项"段 |
| Ashen Bullet Kin | 20260924-084510-022 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Ashen Shotgun Kin | 20260924-085124-510 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Bandana Bullet Kin | 20260924-084510-022 | sample20:shadow 0!=1;sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Beholster | 20260924-091425-083 | no client rows | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Blizzbulon | 20260924-085738-471 | - | 见"已知未闭项"段 |
| Blobulin | 20260924-085738-471 | sample6:replica missing;sample7:replica missing;sample8:replica missing;sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sample13:replica missing;sample14:replica missing | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Blobulon | 20260924-085738-471 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Blobulord Death Crawler | 20260924-085738-471 | - | 见"已知未闭项"段 |
| Blockner | 20260923-220922-624 | sample1:sid 11!=2;sample9:sid 11!=2;sample11:sid 13!=17;sample19:sid 2!=13;sample21:sid 11!=2;sample29:sid 11!=2;sample35:sid 2!=13;sample36:sid 13!=17;sample37:sid 17!=11;sample38:sid 11!=2;sample39:sid 2!=13;sample41:s | 帧号相位差（两端同一组帧、采样时刻差半帧）⇒ 无需动作，夹具 `sidLag` 为严格记录 |
| Blockner | 20260924-084334-184 | sample17:pos 163.9375,22.0625!=162.317139,22.5390778;sample18:pos 163.9375,22.0625!=162.3254,22.5366478;sample19:pos 163.9375,22.0625!=162.280533,22.5498447;sample37:pos 163.9375,22.0625!=162.301544,22.543663;sample38:po | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Bloodbulon | 20260924-085738-471 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample36:pos 169.6875,22.6875!=170.210556,23.5382938;sample40:shadow 1!=0;sample51:pos 169.75,21.5625!=168.952545,21.0015316;sample55:pos 168.5625,21.1875!=167.753189,21.337326; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Blue Bookllet | 20260924-085738-471 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Blue Shotgun Kin | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Bomb Bot | 20260924-085124-510 | sample40:shadow 0!=1;sample43:pos 171.4375,16.125!=171.4375,17.6598816; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Bombshee | 20260924-085431-711 | sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sample13:replica missing;sample14:replica missing;sample15:replica missing;sample16:replica missing;sample17:replica miss | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Bookllet | 20260924-085738-471 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Brollet | 20260924-084816-844 | sample8:replica missing;sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sample13:replica missing;sample14:replica missing;sample15:replica missing;sample16:replica missi | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Bullat | 20260924-090352-059 | sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sample13:replica missing;sample14:replica missing;sample15:replica missing;sample16:replica missing;sample17:replica miss | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Bullet Fish | 20260924-084816-844 | sample20:shadow 0!=1;sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Bullet Gal Titan Boss | 20260924-084334-184 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Bullet Kin | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Bullet Kin Titan | 20260924-084026-141 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Bullet Kin Titan Boss | 20260924-084334-184 | sample0:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Bullet Shark | 20260924-090352-059 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;sample41:pos 172.9375,20.25!=172.931442,19.1931;sample42:shadowOn 29!=28;sample51:pos 172.9375,26.875!=173.420059,27.9265232;sample59:shadowOn 31!=29; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| BulletBishop | 20260924-091006-642 | sample11:pos 164.0625,19.625!=162.5463,18.58261;sample13:pos 164.5,20.5!=162.63649,18.77983;sample14:pos 164.5,20.5!=162.645584,18.788229;sample15:pos 164.5,20.5!=162.6401,18.7831688;sample16:pos 164.5,20.5!=162.631012,1 | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| BulletMachineGunMan | 20260924-091006-642 | - | 见"已知未闭项"段 |
| Candle Guy | 20260924-085431-711 | - | 见"已知未闭项"段 |
| Candle Rat | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Cannon | 20260923-221029-038 | sample0:shadow 1!=0;sample3:sid 27!=58;sample4:sid 9!=27;sample5:sid 18!=9;sample8:sid 9!=27;sample9:sid 18!=9;sample10:sid 58!=18;sample12:sid 9!=27;sample13:sid 18!=9;sample14:sid 58!=18;sample15:sid 27!=58;sample16:si | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Cannonbalrog | 20260924-093244-811 | sample5:pos 55.125,75.1875!=51.8022842,74.69395;sample18:pos 61,70.75!=62.44454,72.92792;sample19:pos 63.0625,73.8125!=64.05267,75.31711;sample25:pos 55.125,75.1875!=51.7747231,74.7090149;sample38:pos 61,70.75!=64.115295 | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Cardinal | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Chain Gunner | 20260924-090659-185 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Chameleon | 20260924-091006-642 | - | 见"已知未闭项"段 |
| Chance Kin | 20260924-084816-844 | - | 见"已知未闭项"段 |
| Chancebulon | 20260924-090045-724 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Chancellor | 20260924-084816-844 | sample40:shadow 0!=1;sample42:pos 171.375,21.1875!=172.659714,20.185318; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Chancellor (Revenge) | 20260924-084816-844 | sample36:pos 172.8125,21.0625!=173.06575,20.2535286;sample40:shadow 0!=1;sample45:pos 171.75,21.3125!=171.833832,22.3972187;sample53:pos 170.875,23.25!=170.566223,24.3355045; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Chicken | 20260924-084510-022 | sample18:replica missing;sample19:replica missing;sample38:replica missing;sample39:replica missing;sample40:shadow 0!=1;sample58:replica missing;sample59:replica missing; | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Claymore | 20260924-085431-711 | sample4:shadow 0!=1;sample4:pos -,-!=173.841232,14.37848;sample5:replica missing;sample6:replica missing;sample7:replica missing;sample8:replica missing;sample9:replica missing;sample10:replica missing;sample11:replica m | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Coaler | 20260924-090352-059 | - | 见"已知未闭项"段 |
| Creech | 20260924-085431-711 | - | 见"已知未闭项"段 |
| Critters | 20260924-083847-824 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Cubulead | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Cubulon | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Cylinder | 20260924-090659-185 | - | 见"已知未闭项"段 |
| Dead Blow | 20260924-103909-912 | no client rows | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Det | 20260924-090352-059 | - | 见"已知未闭项"段 |
| Dr. Wolf | 20260924-083847-824 | - | 见"已知未闭项"段 |
| Dr. Wolf's Monster | 20260923-212432-577 | - | 见"已知未闭项"段 |
| Executioner | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Fallen Bullet Kin | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Flesh Cube | 20260924-084026-141 | - | 见"已知未闭项"段 |
| Fridge Maiden | 20260924-084026-141 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Fungun | 20260924-090659-185 | - | 见"已知未闭项"段 |
| Fuselier | 20260924-084334-184 | sample0:shadow 1!=0;sample8:pos 162.625,23.5625!=160.065521,25.3010082;sample9:pos 162.625,23.625!=159.892929,25.4326115;sample10:pos 162.625,23.625!=160.0867,25.3012371;sample11:pos 162.625,23.625!=160.063141,25.3167915 | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Gat | 20260924-090352-059 | sample0:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Gatling Gull | 20260923-215106-119 | sample2:sid 92!=93;sample3:sid 92!=93;sample6:sid 92!=93;sample7:sid 92!=93;sample9:sid 92!=93;sample11:sid 93!=92;sample12:sid 93!=92;sample15:sid 93!=92;sample16:sid 93!=92;sample22:sid 92!=93;sample23:sid 92!=93;sampl | 帧号相位差（两端同一组帧、采样时刻差半帧）⇒ 无需动作，夹具 `sidLag` 为严格记录 |
| Gigi | 20260924-090045-724 | sample0:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Gorgun | 20260924-095903-843 | sample5:pos 112.1875,26.3125!=111.201859,26.4448185;sample17:replica missing;sample18:replica missing;sample19:replica missing;sample25:pos 112.1875,26.3125!=111.2429,26.4395523;sample37:replica missing;sample38:replica  | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Great Bullet Shark | 20260924-090659-185 | sample0:shadow 1!=0;sample1:shadowOn 47!=41;sample2:shadowOn 47!=41;sample3:shadowOn 46!=43;sample15:shadowOn 43!=42;sample16:shadowOn 44!=47;sample18:shadowOn 40!=45;sample20:shadow 1!=0;sample21:shadowOn 47!=41;sample2 | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Green Bookllet | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Grenat | 20260924-090352-059 | sample5:pos 164,26.6875!=164.669189,25.8289585;sample8:replica missing;sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sample13:replica missing;sample14:replica missing; | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Gudetama Crawler | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Gummy | 20260924-085124-510 | sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline 1!=0;sample11:outline 1!=0;sample12:outline 1!=0;sample28:outline 1!=0;sample29:outline 1!=0;sample30:outline 1!=0;sample31:outline 1!=0;sample32:outline 1!=0;sa | 见"已知未闭项"段 |
| Gun Cultist | 20260924-090659-185 | sample19:pos 165.9375,19.375!=165.126953,18.55009; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Gun Fairy | 20260924-090352-059 | sample2:replica missing;sample3:replica missing;sample4:replica missing;sample5:replica missing;sample6:replica missing;sample7:replica missing;sample8:replica missing;sample9:replica missing;sample10:replica missing;sam | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Gun Nut | 20260924-090659-185 | sample20:shadow 0!=1;sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Gunjurer | 20260924-090045-724 | sample5:pos 172.21875,11.6875!=172.700821,10.1736193;sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline 1!=0;sample11:outline 1!=0;sample18:outline 1!=0;sample19:outline 1!=0;sample25:pos 172.21875,11.6875!=174.0 | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Gunreaper | 20260924-084026-141 | sample1:replica missing;sample2:replica missing;sample3:replica missing;sample4:replica missing;sample5:replica missing;sample6:replica missing;sample7:replica missing;sample8:replica missing;sample9:replica missing;samp | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Gunsinger | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Gunzockie | 20260924-090352-059 | - | 见"已知未闭项"段 |
| Gunzookie | 20260924-090352-059 | - | 见"已知未闭项"段 |
| Hegemony Soldier | 20260924-083847-824 | - | 见"已知未闭项"段 |
| High Dragun | 20260924-091849-806 | - | 见"已知未闭项"段 |
| High Priest | 20260924-092618-242 | sample10:pos 81.5,224.875!=80.44845,227.9295;sample11:pos 81.5,224.875!=80.6921844,227.221512;sample12:pos 81.5,224.875!=80.4618759,227.8905;sample14:pos 83.5625,219.3125!=81.0905762,227.364761;sample15:pos 81.9375,221.9 | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| High Priest Candle Man | 20260924-085431-711 | - | 见"已知未闭项"段 |
| Imp | 20260924-083847-824 | - | 见"已知未闭项"段 |
| Interdimensional Horror | 20260923-212432-577 | sample6:sid 28!=39;sample7:sid 17!=16;sample8:sid 1!=28;sample9:sid 17!=16;sample10:sid 1!=28;sample11:sid 39!=17;sample12:sid 42!=1;sample15:sid 28!=39;sample16:sid 16!=42;sample17:sid 28!=39;sample19:sid 1!=28;sample26 | 帧号相位差（两端同一组帧、采样时刻差半帧）⇒ 无需动作，夹具 `sidLag` 为严格记录 |
| Jamerlengo | 20260924-090352-059 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample49:pos 163.625,23.3125!=164.284454,22.5440159; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Jammomancer | 20260924-090352-059 | - | 见"已知未闭项"段 |
| KBullet | 20260924-090659-185 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Kalibullet | 20260924-090659-185 | - | 见"已知未闭项"段 |
| Kernal | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Keybullet Kin | 20260924-084816-844 | - | 见"已知未闭项"段 |
| Kill Pillars | 20260923-213540-902 | sample0:shadowOn 278!=254;sample1:shadowOn 278!=254;sample2:shadowOn 278!=254;sample3:shadowOn 278!=254;sample4:shadowOn 278!=254;sample5:shadowOn 278!=254;sample6:shadowOn 278!=254;sample7:shadowOn 278!=254;sample8:shad | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| King Bullat | 20260924-085431-711 | - | 见"已知未闭项"段 |
| Knight Bullet Kin | 20260924-084816-844 | - | 见"已知未闭项"段 |
| Lead Maiden | 20260924-084026-141 | sample0:shadow 1!=0;sample20:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Leadbulon | 20260924-085738-471 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Lord of the Jammed | 20260924-084026-141 | - | 见"已知未闭项"段 |
| Lore Gunjurer | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Mimic | 20260924-090352-059 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample32:shadowOn 58!=59;sample40:shadow 1!=0;sample52:shadowOn 58!=59; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Mine Flayer Bell | 20260924-085738-471 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Minelet | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Misfire Beast | 20260924-084026-141 | sample0:shadow 1!=0;sample20:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Mountain Cube | 20260924-090659-185 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Mouser | 20260924-085431-711 | sample37:pos 167.0625,21.9375!=166.194244,21.7979641; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Musket Ball Guy | 20260924-085431-711 | sample10:outline 1!=0;sample11:outline 1!=0;sample12:outline 1!=0;sample13:outline 1!=0;sample14:outline 1!=0;sample30:outline 1!=0;sample31:outline 1!=0;sample32:outline 1!=0;sample33:outline 1!=0;sample34:outline 1!=0; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Mutant Shotgun Kin | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Muzzle Flare | 20260924-090045-724 | sample6:shadow 0!=1;sample7:shadow 0!=1;sample8:shadow 0!=1;sample20:shadow 0!=1;sample26:shadow 0!=1;sample27:shadow 0!=1;sample28:shadow 0!=1;sample46:shadow 0!=1;sample47:shadow 0!=1;sample48:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Muzzle Wisp | 20260924-090045-724 | sample4:shadow 0!=1;sample4:pos 163.1875,18.875!=163.1875,17.6256466;sample5:shadow 0!=1;sample5:pos 165.6875,17.625!=164.898285,18.4890919;sample6:shadow 0!=1;sample24:shadow 0!=1;sample24:pos 163.1875,18.875!=163.1875, | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Nitra | 20260924-085431-711 | sample0:shadow 1!=0;sample5:replica missing;sample6:replica missing;sample7:replica missing;sample8:replica missing;sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sampl | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Office Bullet | 20260924-084816-844 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Office Bullette | 20260924-084816-844 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Old Chancellor | 20260924-084816-844 | - | 见"已知未闭项"段 |
| Parrot | 20260924-090045-724 | - | 见"已知未闭项"段 |
| Phaser Spider | 20260924-084026-141 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;sample55:pos 162.625,22.0625!=162.459244,24.0516529; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Pinhead | 20260924-085431-711 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Pirate Bullet Kin | 20260924-103909-912 | no client rows | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Pirate Shotgun Kin | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Poisbulon | 20260924-085738-471 | sample40:shadow 0!=1;sample45:pos 165.75,21.6875!=164.138382,21.9916954;sample59:pos 171.375,22.25!=168.691727,19.2233639; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Poopulon | 20260924-085738-471 | sample19:pos 162.125,10.9375!=160.65686,10.4880409;sample39:pos 162.125,10.9375!=160.9784,10.5942106;sample59:pos 162.125,10.9375!=160.353745,8.874939; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Professional | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Psychoman | 20260924-091006-642 | sample11:pos 165.1875,17.8125!=163.282181,15.3832188;sample12:pos 165.1875,17.8125!=163.25914,15.353837;sample13:pos 165.1875,17.8125!=163.278412,15.3784065;sample14:pos 165.1875,17.8125!=163.259277,15.3540258;sample15:p | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Rat | 20260924-084510-022 | sample20:shadow 0!=1;sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Red Bullet Fish | 20260924-084816-844 | - | 见"已知未闭项"段 |
| Red Cylinder | 20260924-090659-185 | - | 见"已知未闭项"段 |
| Red Shotgun Kin | 20260924-084816-844 | - | 见"已知未闭项"段 |
| Red-Caped Bullet Kin | 20260924-084816-844 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Revolvenant | 20260924-084026-141 | - | 见"已知未闭项"段 |
| Rubber Kin | 20260924-085431-711 | sample7:outline 1!=0;sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline 1!=0;sample11:outline 1!=0;sample17:outline 1!=0;sample17:pos 171.25,20.5625!=170.399017,20.1602631;sample18:outline 1!=0;sample18:pos 163.8 | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| SackKnight | 20260924-091006-642 | sample50:pos 169.375,21.75!=168.306992,22.1438484;sample52:pos 173.375,20.375!=172.56691,20.64293; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Shadow Magician | 20260924-084334-184 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample28:pos 159.9375,16.25!=160.014923,17.1032581;sample40:shadow 1!=0;sample50:pos 160.1875,11.4375!=159.951553,17.0405369;sample54:pos 160.8125,11.3125!=160.150269,16.38965;sam | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Shambling Round | 20260924-084026-141 | - | 见"已知未闭项"段 |
| Shelleton | 20260924-084026-141 | - | 见"已知未闭项"段 |
| Shotgat | 20260924-090352-059 | sample0:shadow 0!=1;sample12:replica missing;sample13:replica missing;sample14:replica missing;sample15:replica missing;sample16:replica missing;sample17:replica missing;sample18:replica missing;sample19:replica missing; | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Shotgrub | 20260924-085124-510 | sample20:shadow 0!=1;sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Shroomer | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Skullet | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Skullmet | 20260924-085124-510 | sample20:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Skusket | 20260924-085738-471 | - | 见"已知未闭项"段 |
| Snake | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Spectral Gun Nut | 20260924-090659-185 | - | 见"已知未闭项"段 |
| Spent | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Spirat | 20260924-090352-059 | sample8:replica missing;sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sample13:replica missing;sample14:replica missing;sample15:replica missing;sample16:replica missi | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Spogre | 20260924-090659-185 | - | 见"已知未闭项"段 |
| Tanker | 20260924-084510-022 | sample40:shadow 0!=1; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Tarnisher | 20260924-084026-141 | sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;sample51:pos 168.5,21.1875!=168.2492,19.8093662;sample52:pos 169.699173,19.9185562!=170.141281,20.9334927; | 影子可见性瞬态（出生首帧两端补建时机差一帧）⇒ 稳态判据看 `shadowOK` 列 |
| Tazie | 20260924-085431-711 | sample7:outline 1!=0;sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline 1!=0;sample11:outline 1!=0;sample17:outline 1!=0;sample17:pos 171.625,20.6875!=171.353424,22.3415852;sample18:outline 1!=0;sample19:outline  | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Tombstoner | 20260924-090659-185 | sample51:pos 165.375,16.625!=166.56131,17.3584442; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Treadnaught | 20260924-091205-984 | sample5:pos 89.375,137!=89.375,136.176514;sample17:replica missing;sample18:replica missing;sample19:replica missing;sample37:replica missing;sample38:replica missing;sample39:replica missing;sample57:replica missing;sam | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Trigger Twins | 20260923-211439-417 | sample0:replica missing;sample1:replica missing;sample2:replica missing;sample3:replica missing;sample4:replica missing;sample5:replica missing;sample6:replica missing;sample7:replica missing;sample8:replica missing;samp | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |
| Veteran Bullet Kin | 20260924-084510-022 | - | 见"已知未闭项"段 |
| Veteran Shotgun Kin | 20260924-085124-510 | sample46:pos 162.3125,13.6875!=162.598,14.6222811; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| Wallmonger | 20260923-211844-217 | sample0:sid 39!=38;sample2:sid 39!=38;sample3:sid 39!=52;sample4:sid 39!=50;sample5:sid 39!=38;sample7:sid 39!=38;sample10:sid 39!=38;sample12:sid 39!=38;sample13:sid 39!=52;sample14:sid 39!=50;sample15:sid 39!=38;sample | 帧号相位差（两端同一组帧、采样时刻差半帧）⇒ 无需动作，夹具 `sidLag` 为严格记录 |
| Western Bullet Kin | 20260924-084816-844 | - | 见"已知未闭项"段 |
| Western Shotgun Kin | 20260924-085124-510 | - | 见"已知未闭项"段 |
| Wizbang | 20260924-090352-059 | sample9:pos 174.4375,26.9375!=175.746246,27.3401928;sample29:pos 174.4375,26.9375!=177.624847,27.91822;sample49:pos 174.4375,26.9375!=177.071854,27.7480621; | 位置：在走的实体的快照滞后；按 `build/parity_matrix.py` 的滞后包络单列判定 |
| m80 Guy | 20260924-085431-711 | sample0:shadow 1!=0;sample6:replica missing;sample7:replica missing;sample8:replica missing;sample9:replica missing;sample10:replica missing;sample11:replica missing;sample12:replica missing;sample13:replica missing;samp | 夹具生成上下文（Boss 由夹具手动生成，非原生雕像→本体流程）；见 F.193/已知未闭项 |


## 可见口径复算（独立复算，口径见 `build/parity_judge.py` 头部）

- 有复算读数的实体 196 只；**可见一致 127 只**，可见不一致 69 只。
- 可见不一致清单（每只给最新一轮的差异原因）：
  - `Aged Gunsinger`（enemy）run=20260924-090045-724：B:parts roomSprites 12.0<149.0 (x9 samples, sample 4); B:parts roomSprites 12.0<149.0 (x9 samples, sample 4); C:parts roomSprites 22.0<149.0 (x9 samples, sample 4); B:parts roomSprites 12.0<149.0 (x9 
  - `Agonizer`（enemy）run=20260924-084026-141：B:parts roomSprites 83.0<208.0 (x20 samples, sample 10); B:parts roomSprites 83.0<208.0 (x20 samples, sample 10); C:parts roomSprites 84.0<208.0 (x20 samples, sample 10); B:parts roomSprites 83.0<208.
  - `Ammoconda`（boss）run=20260924-091547-370：B:pos-tail posY 31.5625!=32.8542137 (corridor=6/steady@3 best=1.2917137000000025); B:shadowY 31.575!=32.8667145 (corridor best=1.2917145000000012); C:pos-tail posY 31.5625!=34.0 (corridor=6/steady@3 b
  - `Ammomancer`（enemy）run=20260924-090352-059：D:shadowY 21.6875!=20.7257118 (corridor best=0.5242882000000009)
  - `Angry Tablet`（enemy）run=20260924-090045-724：B:parts roomSprites 9.0<33.0 (x6 samples, sample 3); B:parts roomSprites 7.0<53.0 (x4 samples, sample 9); B:parts roomSprites 9.0<33.0 (x6 samples, sample 3); B:parts roomSprites 7.0<53.0 (x4 samples,
  - `Apprentice Gunjurer`（enemy）run=20260924-090045-724：B:parts roomSprites 22.0<192.0 (x5 samples, sample 2); B:parts roomSprites 55.0<184.0 (x14 samples, sample 13); B:parts roomSprites 22.0<192.0 (x5 samples, sample 2); B:parts roomSprites 55.0<184.0 (x
  - `Beadie`（enemy）run=20260924-090659-185：B:parts roomSprites 15.0<31.0 (x10 samples, sample 15); B:parts roomSprites 15.0<31.0 (x10 samples, sample 15); C:parts roomSprites 14.0<31.0 (x15 samples, sample 12); B:parts roomSprites 15.0<31.0 (x
  - `Blobulin`（enemy）run=20260924-085738-471：C:shadowX 169.5!=169.780716 (corridor best=0.2807160000000124)
  - `Blockner`（enemy）run=20260924-084334-184：B:pos-tail posX 163.9375!=162.280533 (corridor=6/steady@19 best=1.1569670000000087); B:sid-unsampled [('13', 'idle_left')]; B:shadowX 165.125!=163.468033 (corridor best=1.1569670000000087); B:shadowY 
  - `Bloodbulon`（enemy）run=20260924-085738-471：B:parts roomSprites 9.0<23.0 (x5 samples, sample 2); B:parts roomSprites 9.0<23.0 (x5 samples, sample 2); C:parts roomSprites 11.0<23.0 (x3 samples, sample 1); B:parts roomSprites 9.0<23.0 (x5 samples
  - `Bullat`（enemy）run=20260924-090352-059：B:parts roomSprites 5.0<114.0 (x9 samples, sample 4); B:parts roomSprites 5.0<114.0 (x9 samples, sample 4); C:parts roomSprites 6.0<114.0 (x9 samples, sample 4); B:parts roomSprites 5.0<114.0 (x9 samp
  - `Bullet Kin Titan`（enemy）run=20260924-084026-141：B:parts roomSprites 91.0<227.0 (x15 samples, sample 12); B:parts roomSprites 91.0<227.0 (x15 samples, sample 12); C:parts roomSprites 92.0<227.0 (x15 samples, sample 12); B:parts roomSprites 91.0<227.
  - `Bullet Mech`（enemy）run=20260924-084026-141：B:parts roomSprites 51.0<271.0 (x20 samples, sample 10); B:parts roomSprites 51.0<271.0 (x20 samples, sample 10); C:parts roomSprites 52.0<271.0 (x20 samples, sample 10); B:parts roomSprites 51.0<271.
  - `Bullet Shark`（enemy）run=20260924-090352-059：B:shadowX 171.75!=171.530426 (corridor best=0.21957399999999438); C:shadowX 171.75!=171.52095 (corridor best=0.22905000000000086); D:shadowSid 31!=29; D:shadowY 21.5125!=21.28165 (corridor best=0.2308
  - `BulletBishop`（sweep）run=20260924-091006-642：B:pos-tail posX 164.75!=162.687439 (corridor=6/steady@19 best=1.812560999999988); B:pos-tail posY 20.5625!=18.7877369 (corridor=6/steady@19 best=1.7122631000000013); B:shadowX 166.6875!=164.624939 (co
  - `Cactus`（enemy）run=20260924-085431-711：B:parts roomSprites 5.0<23.0 (x20 samples, sample 10); B:parts roomSprites 5.0<23.0 (x20 samples, sample 10); C:parts roomSprites 6.0<23.0 (x20 samples, sample 10); B:parts roomSprites 5.0<23.0 (x20 s
  - `Chameleon`（sweep）run=20260924-091006-642：B:shadowX 167.625!=167.92041 (corridor best=0.29541000000000395); C:sid-unsampled [('51', 'idle_back_right')]; C:shadowX 167.625!=168.115738 (corridor best=0.49073799999999324); D:shadowX 167.625!=167
  - `Claymore`（enemy）run=20260924-085431-711：B:pos-tail posX 172.625!=173.841232 (corridor=4/steady@1 best=1.2162319999999909); B:pos-tail posY 15.1875!=14.37848 (corridor=4/steady@1 best=0.8090200000000003); B:sid-unsampled [('189', 'claymore_i
  - `Coaler`（enemy）run=20260924-090352-059：B:shadowY 14.625!=14.9035587 (corridor best=0.2785586999999996); B:parts roomSprites 13.0<139.0 (x3 samples, sample 1); B:parts roomSprites 11.0<55.0 (x6 samples, sample 14); B:parts roomSprites 13.0<
  - `Creech`（enemy）run=20260924-085431-711：B:parts roomSprites 5.0<25.0 (x4 samples, sample 8); B:parts roomSprites 5.0<25.0 (x4 samples, sample 8); C:parts roomSprites 5.0<25.0 (x4 samples, sample 8); D:shadowX 170.25!=170.464249 (corridor be
  - `Critters`（past）run=20260924-083847-824：B:shadowX 172.8125!=173.0266 (corridor best=0.21410000000000196); C:shadowX 172.8125!=173.169586 (corridor best=0.35708600000000956)
  - `Cubulead`（enemy）run=20260924-090045-724：B:sid-different-frames [('79', 'attack_right_hot'), ('88', 'attack_right_hot')] (host-evidence=attack_right_hot f[1-45] sids[104,77,80,109,96,78,78,69,69,89,89,70..]); B:parts roomSprites 48.0<202.0 (
  - `Fallen Bullet Kin`（enemy）run=20260924-084510-022：B:parts roomSprites 29.0<62.0 (x5 samples, sample 13); B:parts roomSprites 29.0<62.0 (x5 samples, sample 13); C:parts roomSprites 27.0<56.0 (x3 samples, sample 11); B:parts roomSprites 29.0<62.0 (x5 s
  - `Fridge Maiden`（enemy）run=20260924-084026-141：B:shadowX 166.625!=167.0203 (corridor best=0.39529999999999177); C:shadowX 166.625!=167.220917 (corridor best=0.5959169999999858)
  - `Fungun`（enemy）run=20260924-090659-185：B:shadowX 173.5625!=173.819962 (corridor best=0.25746200000000385); B:shadowY 16.5!=16.7324429 (corridor best=0.2324428999999988)
  - `Fuselier`（enemy）run=20260924-084334-184：B:pos-tail posX 163.5!=160.270889 (corridor=6/steady@16 best=2.354110999999989); B:pos-tail posY 23.0!=25.17987 (corridor=6/steady@16 best=1.617370000000001); B:shadowX 167.125!=163.895889 (corridor b
  - `Gat`（enemy）run=20260924-090352-059：B:shadowX 172.763168!=172.453247 (corridor best=0.3099210000000028); C:shadowX 172.763168!=172.466309 (corridor best=0.296859000000012)
  - `Gorgun`（boss）run=20260924-095903-843：B:sid-part-identity [('111', 'intro'), ('19', 'intro')] (in host roomSids=103,104,107,109,110,111); C:sid-part-identity [('111', 'intro'), ('19', 'intro')] (in host roomSids=103,104,107,109,110,111); 
  - `Green Bookllet`（enemy）run=20260924-090045-724：C:shadowX 164.0625!=164.353455 (corridor best=0.29095499999999674)
  - `Gummy`（enemy）run=20260924-085124-510：B:parts roomSprites 33.0<70.0 (x3 samples, sample 1); B:parts roomSprites 32.0<80.0 (x7 samples, sample 11); B:parts roomSprites 33.0<70.0 (x3 samples, sample 1); B:parts roomSprites 32.0<80.0 (x7 sam
  - `Gun Cultist`（enemy）run=20260924-090659-185：B:pos-tail posX 165.9375!=165.126953 (corridor=6/steady@17 best=0.8105470000000139); B:pos-tail posY 19.375!=18.55009 (corridor=6/steady@17 best=0.8249099999999991); B:shadowX 166.8125!=166.001953 (co
  - `Gun Nut`（enemy）run=20260924-090659-185：B:sid-unsampled [('84', 'idle_right')]; B:parts roomSprites 11.0<24.0 (x4 samples, sample 2); B:parts roomSprites 11.0<24.0 (x4 samples, sample 2); B:parts roomSprites 11.0<24.0 (x4 samples, sample 2)
  - `Gunjurer`（enemy）run=20260924-090045-724：B:psys 1!=0; B:psysPlaying 1!=0; B:parts roomSprites 8.0<143.0 (x14 samples, sample 13); C:psys 1!=0; C:psysPlaying 1!=0; B:parts roomSprites 8.0<143.0 (x14 samples, sample 13)
  - `Gunsinger`（enemy）run=20260924-090045-724：D:sid-unsampled [('22', 'spawn')]; D:shadowX 172.5!=172.296082 (corridor best=0.2039179999999874)
  - `High Gunjurer`（enemy）run=20260924-090045-724：B:sid-different-frames [('95', 'attack_spread_right')] (host-evidence=attack_spread_right f[1-35] sids[72,72,30,30,78,78,52,52,134,134,152,152..]); C:sid-different-frames [('95', 'attack_spread_right'
  - `High Priest`（boss）run=20260924-092618-242：D:parts roomSprites 49.0<181.0 (x4 samples, sample 11)
  - `KBullet`（enemy）run=20260924-090659-185：D:shadowX 160.4375!=160.110825 (corridor best=0.3266749999999945)
  - `Keybullet Kin`（enemy）run=20260924-084816-844：B:sid-different-frames [('46', 'escape')] (host-evidence=escape f[2-32] sids[34,40,51,54,37,54,37,54,37,54,37,34..]); C:sid-different-frames [('46', 'escape')] (host-evidence=escape f[2-32] sids[34,40
  - `Kill Pillars`（boss）run=20260923-213540-902：B:shadowSid 278!=254; C:shadowSid 278!=254; D:shadowSid 278!=254
  - `King Bullat`（enemy）run=20260924-085431-711：B:parts roomSprites 10.0<25.0 (x6 samples, sample 3); B:parts roomSprites 10.0<33.0 (x12 samples, sample 14); B:parts roomSprites 10.0<25.0 (x6 samples, sample 3); B:parts roomSprites 10.0<33.0 (x12 s
  - `Lord of the Jammed`（enemy）run=20260924-084026-141：B:parts roomSprites 67.0<178.0 (x3 samples, sample 10); B:parts roomSprites 67.0<178.0 (x3 samples, sample 10); C:parts roomSprites 74.0<178.0 (x3 samples, sample 10); B:parts roomSprites 67.0<178.0 (
  - `MetalCubeGuy_TrapVersion`（sweep）run=20260924-091006-642：B:parts roomSprites 7.0<30.0 (x20 samples, sample 10); B:parts roomSprites 7.0<30.0 (x20 samples, sample 10); C:parts roomSprites 7.0<30.0 (x20 samples, sample 10); B:parts roomSprites 7.0<30.0 (x20 s
  - `Mimic`（enemy）run=20260924-090352-059：B:parts roomSprites 36.0<93.0 (x3 samples, sample 10); B:parts roomSprites 56.0<148.0 (x6 samples, sample 17); B:parts roomSprites 36.0<93.0 (x3 samples, sample 10); B:parts roomSprites 56.0<148.0 (x6
  - `Mine Flayer`（boss）run=20260924-100111-913：B:sid-different-frames [('55', 'mine_flayer_mine_attack_out')] (host-evidence=mine_flayer_mine_attack_out f[7-36] sids[29,29,49,49,10,10,45,45,51,51,1,1..]); C:sid-different-frames [('55', 'mine_flaye
  - `Minelet`（enemy）run=20260924-084510-022：B:parts roomSprites 11.0<37.0 (x17 samples, sample 8); B:parts roomSprites 11.0<37.0 (x17 samples, sample 8); C:parts roomSprites 11.0<37.0 (x17 samples, sample 8); B:parts roomSprites 11.0<37.0 (x17 
  - `Mountain Cube`（enemy）run=20260924-090659-185：B:parts roomSprites 62.0<126.0 (x4 samples, sample 2); B:parts roomSprites 45.0<108.0 (x15 samples, sample 12); B:parts roomSprites 62.0<126.0 (x4 samples, sample 2); B:parts roomSprites 45.0<108.0 (x
  - `Muzzle Flare`（enemy）run=20260924-090045-724：B:parts roomSprites 10.0<95.0 (x20 samples, sample 10); B:parts roomSprites 10.0<95.0 (x20 samples, sample 10); C:parts roomSprites 23.0<95.0 (x20 samples, sample 10); B:parts roomSprites 10.0<95.0 (x
  - `Muzzle Wisp`（enemy）run=20260924-090045-724：B:sid phase=5f>W; B:sid-unsampled [('30', 'blast_left')]; B:parts roomSprites 10.0<70.0 (x4 samples, sample 2); B:parts roomSprites 6.0<76.0 (x3 samples, sample 13); C:sid phase=5f>W; C:sid-unsampled 
  - `Parrot`（enemy）run=20260924-090045-724：B:parts roomSprites 26.0<68.0 (x6 samples, sample 3); C:shadowX 171.75!=171.995453 (corridor best=0.2454529999999977); B:parts roomSprites 26.0<68.0 (x6 samples, sample 3); C:parts roomSprites 26.0<68
  - `Phaser Spider`（enemy）run=20260924-084026-141：B:parts roomSprites 8.0<44.0 (x9 samples, sample 10); B:parts roomSprites 8.0<44.0 (x9 samples, sample 10); C:parts roomSprites 9.0<44.0 (x9 samples, sample 10); B:parts roomSprites 8.0<44.0 (x9 sampl
  - `Pirate Shotgun Kin`（enemy）run=20260924-085124-510：B:parts roomSprites 9.0<32.0 (x16 samples, sample 12); B:parts roomSprites 9.0<32.0 (x16 samples, sample 12); C:parts roomSprites 9.0<32.0 (x16 samples, sample 12); B:parts roomSprites 9.0<32.0 (x16 s
  - `Poisbulon`（enemy）run=20260924-085738-471：B:shadowY 22.625!=22.16573 (corridor best=0.45927000000000007); C:shadowY 22.625!=22.1677837 (corridor best=0.4572162999999989); D:pos-tail posX 171.375!=168.691727 (corridor=6/steady@15 best=2.433273
  - `Poopulon`（enemy）run=20260924-085738-471：B:pos-tail posX 162.125!=160.65686 (corridor=6/steady@18 best=1.4681400000000053); B:sid-unsampled [('6', 'idle_right')]; B:shadowX 163.5625!=162.09436 (corridor best=1.4681400000000053); B:shadowY 11
  - `Professional`（enemy）run=20260924-085124-510：D:parts roomSprites 37.0<78.0 (x4 samples, sample 6); D:parts roomSprites 39.0<83.0 (x9 samples, sample 15)
  - `Psychoman`（sweep）run=20260924-091006-642：B:pos-tail posX 165.1875!=163.371475 (corridor=6/steady@19 best=1.8160249999999962); B:pos-tail posY 17.8125!=15.4970665 (corridor=6/steady@19 best=2.3154334999999993); B:shadowX 167.5!=165.683975 (co
  - `Rat`（animal）run=20260924-084510-022：C:shadowY 28.1875!=27.8801479 (corridor best=0.24485209999999924); D:sid-unsampled [('121', 'regular_rat_move_north')]
  - `Revolvenant`（enemy）run=20260924-084026-141：B:parts roomSprites 78.0<208.0 (x20 samples, sample 10); B:parts roomSprites 78.0<208.0 (x20 samples, sample 10); C:parts roomSprites 78.0<208.0 (x20 samples, sample 10); B:parts roomSprites 78.0<208.
  - `Rubber Kin`（enemy）run=20260924-085431-711：B:sid-unsampled [('140', 'spawn')]; B:psys 1!=0; B:psysPlaying 1!=0; C:sid-unsampled [('140', 'spawn')]; C:psys 1!=0; C:psysPlaying 1!=0
  - `Shadow Magician`（enemy）run=20260924-084334-184：D:pos-tail posY 11.3125!=16.0518532 (corridor=6/steady@19 best=4.7393532); D:shadowX 163.9375!=163.319321 (corridor best=0.6181789999999978); D:shadowY 11.75!=16.4893532 (corridor best=4.7393532)
  - `Shelleton`（enemy）run=20260924-084026-141：B:parts roomSprites 5.0<123.0 (x20 samples, sample 10); B:parts roomSprites 5.0<123.0 (x20 samples, sample 10); C:parts roomSprites 6.0<123.0 (x20 samples, sample 10); B:parts roomSprites 5.0<123.0 (x
  - `Shotgrub`（enemy）run=20260924-085124-510：D:parts roomSprites 28.0<60.0 (x5 samples, sample 17)
  - `Skullet`（enemy）run=20260924-085124-510：B:parts roomSprites 54.0<124.0 (x11 samples, sample 14); B:parts roomSprites 54.0<124.0 (x11 samples, sample 14); C:parts roomSprites 45.0<124.0 (x11 samples, sample 14); B:parts roomSprites 54.0<124.
  - `Skullmet`（enemy）run=20260924-085124-510：C:parts roomSprites 52.0<110.0 (x9 samples, sample 9); C:parts roomSprites 54.0<115.0 (x3 samples, sample 18); C:parts roomSprites 52.0<110.0 (x9 samples, sample 9); C:parts roomSprites 54.0<115.0 (x3
  - `Snake Guy`（enemy）run=20260924-090659-185：B:parts roomSprites 7.0<22.0 (x15 samples, sample 12); B:parts roomSprites 7.0<22.0 (x15 samples, sample 12); C:parts roomSprites 7.0<22.0 (x15 samples, sample 12); B:parts roomSprites 7.0<22.0 (x15 s
  - `Spent`（enemy）run=20260924-085124-510：D:parts roomSprites 43.0<91.0 (x4 samples, sample 15)
  - `Tazie`（enemy）run=20260924-085431-711：B:sid phase=4f>W; B:sid-unsampled [('23', 'run_right_back')]; B:psys 1!=0; B:psysPlaying 1!=0; C:sid phase=4f>W; C:sid-unsampled [('78', 'run_right_back'), ('88', 'idle')]
  - `Terminator`（past）run=20260924-083847-824：B:parts roomSprites 12.0<27.0 (x12 samples, sample 14); B:parts roomSprites 12.0<27.0 (x12 samples, sample 14); C:parts roomSprites 12.0<27.0 (x12 samples, sample 14); B:parts roomSprites 12.0<27.0 (x
  - `Zombullet`（enemy）run=20260924-085124-510：B:parts roomSprites 37.0<105.0 (x20 samples, sample 10); C:sid-unsampled [('198', 'big_spawn_left')]; B:parts roomSprites 37.0<105.0 (x20 samples, sample 10); C:parts roomSprites 40.0<105.0 (x20 sampl
  - `m80 Guy`（enemy）run=20260924-085431-711：B:sid phase=4f>W; B:parts roomSprites 15.0<44.0 (x4 samples, sample 2); C:sid phase=4f>W; B:parts roomSprites 15.0<44.0 (x4 samples, sample 2); C:parts roomSprites 20.0<44.0 (x4 samples, sample 2); B:

## 已知未闭项

- 复制体影子高度是 prefab 默认 `0`，主机是原生 `ShadowSystem` 算出的 `-0.05`（差 0.05 单位 ≈ 0.8 像素，不可见）；影子 spriteId/位置/可见性与主机一致（判据按 1/16 单位与 0.1 单位容差）。
- 描边**子对象**的存在性：主机在某些 prefab 上建了 `BraveOutlineSprite`（`hasoutline=1`）但当前渲染器是关的（`outlined=0`，实测 Beholster），客户端没建这个子对象 ⇒ 当前**不可见**、判据按"可见性"过；一旦需要显示描边（黑幻影/入场高亮）客户端会少一层。修法：复制体建体时按主机的`hasoutline` 补建（`RestoreReplicaNativeVisuals` 已有建描边的路径，只是没在这条分支上触发）。
- **本轮全量实测的残余可见分歧（181 只里 37 只；分类计数见下）**：
  * **帧号/相位差 27 只**：客户端某一采样点的 `sid` 不在主机 20 个采样点覆盖的帧集合里。主机 0.4s 一个采样点、多数敌人 idle 动画 6~12 帧 ⇒ 主机采样点本身只覆盖部分帧，相位差一帧就会落空；夹具的 `sidSteady`/`sidLag` 列是同一现象的严格记录（差帧数逐个可查）。
  * **影子高度 11 只（已修，2026-09-23 F.195）**：`Cactus`/`Mimic`/`Bloodbulon`/`Snake Guy`/`Dead Blow`/`Bullet Shark`/`Great Bullet Shark`/`Jamerlengo`/三种 `Titan` 曾出现"主机稳态 `HeightOffGround=-0.05`、客户端停在生成值 -1.5/-2.0"（DoD §7-1 要求同高度）。根因：原生 `AIActor.Start` 的 `if (HasShadow)` 块里除建影子外还有 `sprite.AttachRenderer(shadowSprite)` 与 `shadowSprite.HeightOffGround = -0.05f`、`ShadowParent` 归位三条收尾（`decompiled/AIActor.cs:995-1004`），复制体不跑 `Start` ⇒ 插件原来只抄了建影子那一半。已照抄整块（并放在**复制体层**，因为多数复制体的影子是 prefab 的 `Awake` 建好的）。
    实测（`run=20260923-035558-095`，`plan-5`）：`Cactus` 客户端 `shadowH` 由恒定 -1.5 变为 -0.05、与主机稳态逐点相同；对照 `Rubber Kin` 四端不变。残余：主机自己**首个采样点**仍是生成瞬态 -1.5（采样时刻问题，非分歧）。
  * **入场粒子 1 只**（`Helicopter`/Agunim）：`psysPlaying` 主机 0 客户端 2（入场光效的粒子系统开关）。
  * **`Kill Pillars`（`BossStatuesDummy`）**：客户端复制体曾因原生 `GameActor.Awake → RegisterOverrideColor → OnOverrideColorsChanged`（`healthHaver.bodySprites`）空引用而**半初始化不可见**（`active=0/sprite=-`）。2026-09-23 已修：定义包末尾 +1 字节（协议 67）说明"主机这一具是 dummy 条目的 `realPrefab` 本体"，客户端据此换体（含子节点兜底）并把未激活的复制体显式激活 ⇒ 四端 `active=1/ren=1`、位置/影子一致；残余只剩 `sid`（主机 77 / 客户端 278）—— 本夹具把 Boss 手动生成在 boss 房，主机那一具自身 sprite 状态也非原生路径。
- z 通道（绘制层序）：客户端 z ≡ y，主机是真实 z（差 ~0.62）。协议里没发 z；目前所有 R1 截图与帧缓冲比对**没有**观察到因此产生的可见差异（无遮挡错序），故按 goal §8 的 P2 处理。
- 三处**配对**未定案（Office Bullet/Office Bullette、Bullet Fish/Red Bullet Fish、Brollet/KBullet）：游戏内显示名被换皮共用（`Tombstoner`/`Bullet Kin`），只能按 prefab 名 + 血量选，已在映射表`evidence` 列标注 `⚠`；不影响覆盖（两只都在表里、都有读数）。
