# #637 下井靴红残影来源与测试边界

- 原生 `DownwellBootsItem.Pickup`（315/Gunboots）创建并保存自己的 `downwellAfterimage`；翻滚协程只控制 `spawnShadows`。`AfterImageTrailController.LateUpdate` 使用原计时、位移与 `SpawnNewShadow`，后者从实际身体取图，在 `SpawnManager.Instance.VFX` 下生成或复用独立 sprite。Mod 只观察此 controller 的 active/inactive 列表及最终 sprite，不调用玩法方法，不重算轨迹、计时、淡出或 Z 深度。
- 回池是 `renderer.enabled=false`，非销毁。复用同一 sprite 增加 generation。`Drop`/道具销毁只销 controller，而其 `OnDestroy` 不处理现存 shadow；原生可能冻结残影直至场景清理。仍持实际引用直到 Unity 销毁，不伪造终点；断线、换层由共享会话路径清除视觉。未变的隐藏/冻结状态沿既有心跳间隔重述，非寿命时钟。
- 原 `resources.assets` shader 为 `Brave/Internal/DownwellAfterImage`；材质与位置使用来源的实际浮点参数及 atlas。按实际角色资源的 base/alt、船体及尸体库、Eevee 随机库、607 面具、160 骑士和 667 鼠套库精确匹配 collection GUID；缓存成功匹配，不绑定当前 ghost 身体，不依赖不存在的 tk2d GUID prefab 注册。
- `0xC8` State 与 `0x24` Event 均为单 shadow；固定头 192B 加 GUID/shader 名。Wire 测试运行真实 codec 和协议常量，以纯托管向量/颜色类型替代 Unity；不验证 Harmony 安装、原生行为、联网、像素或实机。源到消费者的独立行为夹具另验。
