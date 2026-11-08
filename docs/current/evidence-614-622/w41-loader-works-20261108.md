# w41：补加载生效——两个 collection 不再解析失败

日期：2026-11-08
候选：`6ef034c3`（含 collection 补加载）
窗口：`build/native-619-w41`，原生双端 A=37656 / B=5480

## 对照 w40（同一流程、同一夹具）

| 读数 | w40（无补加载） | w41（有补加载） |
|---|---|---|
| `PAST-SCENE texture unavailable: Boss_Final_Pilot_Collection` | **5** | **0** |
| `PAST-SCENE texture unavailable: Pilot_Ending_Collection` | **16** | **0** |
| 客机 `rogue-beam` 视图 | 有 | 有（4 条） |
| 主机 `beamNonNull` | 12088 | 5116 |

**补加载把两个 collection 都救回来了。** w40 里它们在客机内存中完全不存在，
w41 里全部解析成功（成功路径不打印，`unavailable=0` 即成功）。

## 两端光柱读数（w41）

```
客机 [76]rogue-beam/75/=on:1:v1:m1/0:g100/102:b5.0x50.0:L22:-1981987969:2:
       s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0:...:tatlas0:p(64,43,42)
主机     rogue-beam/75/=1:g100/102:b5.0x50.0:L22:-1981987969:2:
       s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0:on/a:tatlas0
```

几何（`g100/102`）、包围盒（`b5.0x50.0`）、层级（`L22`）、sorting
（`-1981987969:2`）、shader、发光强度（`e17.0`）**逐项相同**。

## 这一窗**没有**证明什么

`:t` 两端都是 `atlas0`，**无法区分取到的是哪一张**——303 张纹理同名。
所以「客机用的是主机那张图集」这一步在 w41 里仍未被读数证实。
w42 加了 `:ts<宽>x<高>` 诊断字段来回答它：
`Boss_Final_Pilot_Collection` 的图集是 1024×1024，全库仅 20 张同尺寸。

## 边界

- w41 仍是**中间证据**，不构成 #619 子项 3 的验收。
- 未取得本窗口的双端截图；结论只基于产品自己的 diag 读数。
- 死亡演出仍无双端读数。
