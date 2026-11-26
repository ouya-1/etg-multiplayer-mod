# 黑洞表现离线夹具

从仓库根目录使用 PowerShell 7、`-NoProfile` 运行。`-SourceDirectory` 指向待测产品源码，`-ResourceFile` 必须显式传入本轮新生成的资源 JSON。提取器只读游戏资源包；通过 Unity `PPtr` 解析数据库对象，并核对生成对象根上的组件绑定。

重新提取资源快照：

```powershell
$resource = Join-Path $env:TEMP ('blackhole-resources-' + [guid]::NewGuid().ToString('N') + '.json')
python -B tests/BlackHoleResources.py --game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' --unitypy-path 'C:/path/to/UnityPy' --output $resource
```

提取器读取 `EtG_Data/StreamingAssets/Assets/brave_resources_001`、`shared_auto_001`、`shared_auto_002`，并按 path ID `6081573529375381590` 找到实际 `PickupObjectDatabase`。它核对枪 169 的实际充能模块 projectile 绑定、道具 155 的实际 `objectToSpawn` 根绑定、两者的 `BlackHoleDoer` 组件及资源序列化的材质参数。输出文件采用独占新建；请提供此前不存在的路径。不重新提取 bundle、只校验已提供快照时，可运行 `python -B tests/BlackHoleResources.py <snapshot.json>`。

使用相同的冻结源码与本轮快照，执行正控及各负控：

```powershell
$source = 'C:/path/to/product/src'
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation PrefabStrength
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation NoEnd
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation FrozenCenter
pwsh -NoProfile -File tests/test_black_hole_presentation.ps1 -SourceDirectory $source -ResourceFile $resource -Mutation ForgetOnPoseFloor
```

夹具以 CLR 编译并执行完整三文件候选、正式 wire codec、产品协议 Magic 和已安装的 Harmony hooks。Unity 对象、材质、相机、Pixelator、转发端点和 gameplay 副作用计数均为夹具替代物。夹具从本地反编译输入提取并执行所选原版 `BlackHoleDoer` 方法，不执行核心引力、吞弹或伤害物理。测试覆盖枪 169 与道具 155 的真实序列化资源参数从材质采集、编码、uplink 边界、host 转发、接收至视觉实例的流程；实例独立、接收端本地视口每次 render 重算、原版淡出读取当前材质、销毁 End 与丢包租期、旧/重排状态、落后的 peer floor 与 End 竞态、源停用/复用，以及 peer、binding、floor、session、recovery 和 loading 清理。枪 169 的九秒原版 `BlackHoleDoer.LateUpdate` 路径会调用夹具替代的 `Projectile.DieInAir`；projectile 创建/池化的原版 Gun 路径并未执行，也不据此声称真实 `OnDisable` 回调。

定稿作者正控结果为 `237 checks / 0 failures`。`PrefabStrength`、`NoEnd`、`FrozenCenter`、`ForgetOnPoseFloor` 四项负控均编译成功、命中各自的行为断言并以 `negative-control-rejected` 返回；负控的行为断言失败是预期结果。runner 使用 `tests/steam-evidence/OfflineFixture.ps1` 创建独立 TEMP 输出，核验并删除其自有 scratch，仅保留编译/测试日志和结果摘要。CLR 夹具通过不等于运行游戏、Unity、Wwise、真实 shader 像素、Steam、网络或时序验收，也不代表双端或产品整体验收。没有调用 gameplay replay；未使用 `WINDOW` 配对。
