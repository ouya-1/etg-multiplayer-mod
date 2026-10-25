# 01 — Wwise 基础设施与生命周期

## 1. 分层：不要混淆游戏代码、Unity 集成与 SoundBank

原版声音链至少有三层：

```text
玩法/动画/UI 代码
  └─ 选择事件名或数值 ID，选择 Unity GameObject
       └─ Wwise Unity 集成（AkSoundEngine / AkGameObj / AkEvent / AkAmbient）
            └─ 已加载 SoundBank 内的 Event、容器、Switch、RTPC、Bus 与媒体
```

反编译 C# 能精确回答前两层的大部分问题，却不能仅凭 `Play_WPN_gun_shot_01` 知道 Bank 内究竟有几个 variation、是否循环或如何混音。必须保留这个边界。

## 2. 初始化与 Bank

- `AkInitializer` 是全局初始化组件：单实例、`DontDestroyOnLoad`，在启用时初始化，在 `LateUpdate` 驱动控制器，在暂停/焦点/退出时转发应用生命周期。见 [AkInitializer.cs](../../decompiled/AkInitializer.cs#L10-L116)。
- 控制器每帧末依次 `AkCallbackManager.PostCallbacks()`、`AkBankManager.DoUnloadBanks()`、`AkSoundEngine.RenderAudio()`，见 [AkSoundEngineController.cs](../../decompiled/AkSoundEngineController.cs#L70-L75)。应用暂停/失焦通过 Wwise Suspend/Wakeup，不是游戏音乐状态切换，见 [同文件 `:191-214`](../../decompiled/AkSoundEngineController.cs#L191-L214)。
- 游戏主动加载 `SFX.bnk`。同步入口在 [GameManager.AttemptSoundEngineInitialization](../../decompiled/GameManager.cs#L2391-L2405)，异步入口及回调在同文件 `:2406-2426`；角色选择、主菜单和快速开始也有加载入口，详见 [索引](06-源码索引.md)。
- 加载完成还会设置 listener spatialization，并把 `GameManager.AUDIO_ENABLED` 置真。部分业务调用显式检查这个标志，另一些没有，不能假设所有路径都有同一个开关。
- `AkBank`/`AkBankManager` 是 Unity 集成层的额外 Bank 管理路径。加载、卸载和引用计数是资源生命周期，不是应跨端发送的音频事件。

**同步含义：**两端各自初始化自己的 Wwise 和 Bank。网络层不应共享 native handle、Bank ID 或内存地址。若远端声音失败，应先排除本机初始化、Bank 和 emitter 注册，再追查网络。

## 3. `PostEvent`：名字、对象、回调与返回值

字符串与数值 ID 两套重载都在 [AkSoundEngine.PostEvent](../../decompiled/AkSoundEngine.cs#L930-L1043)。常见业务形式是：

```csharp
uint playingId = AkSoundEngine.PostEvent(eventName, gameObject);
```

带回调的形式可传 flags、callback 和 cookie。`playingId` 是本地播放实例身份；0 不能靠猜解释为某一种错误。`AkEvent` 在初始化正常且返回 0 时会报告无法 post，见 [AkEvent.HandleEvent](../../decompiled/AkEvent.cs#L38-L57)。

### 3.1 事件名不只在字符串字面量里

存在至少四类来源：

1. 代码字面量，例如 `Play_WPN_gun_shot_01`。
2. 可序列化字段，例如 `ActorAudioEvent.eventName`、`Gun.OverrideNormalFireAudioEvent`、Boss intro 的 `BossMusicEvent`。
3. 动态拼接，例如 Gun 的 shot/finale/charge 编号。
4. `AkEvent.eventID` 等数值 ID；这通常需要 Unity 资源和 SoundBank 元数据才能还原准确名字。

因此“源码 grep 没搜到事件名”只说明该处没有字面量，不证明没有音频。

### 3.2 `AkEvent`/`AkAmbient` 不是普通字符串调用的同义词

[AkEvent](../../decompiled/AkEvent.cs#L38-L63) 使用 `eventID`，可选择 `ExecuteActionOnEvent`，可携带 callbacks，也可以把 `useOtherObject` 指定的对象当 emitter。`AkAmbient` 还支持多点位置。只 transpile `PostEvent(string, GameObject)` 无法覆盖这些数值重载和 Action 路径。

## 4. 发射体与监听者

### 4.1 `AkGameObj` 注册与更新

[AkGameObj.cs](../../decompiled/AkGameObj.cs#L49-L139) 给出完整基本生命周期：

- `Awake` 注册 GameObject，并立即设置位置与环境。
- 非静态对象在 `Update` 检测 position/forward/up 改变，然后调用 `SetObjectPosition`。
- `OnDestroy` 注销 Wwise GameObject，并处理带 destroy trigger 的 Wwise 组件。
- `isEnvironmentAware` 会影响环境/AuxSend；并非只有一个位置向量。

另有 `AkSoundEngine.PreGameObjectAPICallUserHook`/`AutoRegister`：对未注册对象调用 API 时，集成层可能自动补 `AkGameObj` 或 auto object，见 [AkSoundEngine.cs](../../decompiled/AkSoundEngine.cs#L2700-L2723)。所以不能由“业务代码没写 Register”断定未注册；当前 Mod 的远端 emitter 则仍显式检查注册结果，便于失败处理和清理。

**关键细节：**`GetPosition()` 返回 `vector2.WithZ(vector2.y)`，见 [AkGameObj.GetPosition](../../decompiled/AkGameObj.cs#L130-L138)。也就是把 Unity 的 Y 同时用于 Wwise Z，符合游戏的 2D 平面投影。`AudioListenerController.LateUpdate` 也把监听者 Z 写成 Y，见 [AudioListenerController.cs](../../decompiled/AudioListenerController.cs#L15-L16)。远端重建 emitter 时必须沿用这个约定，不能直接把 `(x,y,z)` 原样当 Wwise 坐标。

### 4.2 Listener 是每端本地概念

`AkAudioListener` 要求 `AkGameObj`，维护默认 listener 集合及 emitter-specific listener 关系，见 [AkAudioListener.cs](../../decompiled/AkAudioListener.cs#L5-L164)。`AkGameObj` 还支持 listener mask/list。原版在菜单/主玩家生命周期内切换本地 listener：GameManager 相关入口见 [GameManager.cs](../../decompiled/GameManager.cs#L1049-L1063)，PlayerController 相关入口见 [PlayerController.cs](../../decompiled/PlayerController.cs#L1310-L1370)。

多人分房探索时，不能把“主机当前玩家附近可听”当作所有客户端的收听条件。原则上每个客户端使用自己的本地 listener，再播放与本地场景有关的世界声音；不要为了声像把远端玩家的相机或音量设置复制过来。

## 5. Switch、State、RTPC

| 机制 | 原生签名/例子 | 作用域与同步重点 |
| --- | --- | --- |
| Switch | `SetSwitch(group,state,gameObject)`；`WPN_Guns`、`CHR_Player`、`CHR_Enemy`、`FS_Surfaces`、`ENV_Trap` | **对象上的离散状态**。要与对应 owner/emitter、顺序和生命周期绑定 |
| State | `SetState(group,state)`；直接游戏业务字符串调用很少，通用组件是 `AkState`/`AK.Wwise.State` | **全局状态**。不能因为名字相似就和 Switch 共用协议 |
| RTPC | `SetRTPCValue(name,value[,gameObject])` | 可全局或按对象。`Pitch_Metronome`、`Pitch_Minecart` 与音量是不同语义 |

具体业务例子：

- 角色身份与脚步材质：[PlayerController.cs](../../decompiled/PlayerController.cs#L1000-L1010)、[同文件脚步 Switch](../../decompiled/PlayerController.cs#L1650-L1663)。
- 敌人身份与地面材质：[AIActor.cs](../../decompiled/AIActor.cs#L968-L979)、[同文件 `:1235-1262`](../../decompiled/AIActor.cs#L1235-L1262)。
- 枪型与附加模块：[Gun.cs](../../decompiled/Gun.cs#L3890-L3956)。
- 连杀音高与矿车速度：[MetronomeItem.cs](../../decompiled/MetronomeItem.cs#L125-L166)、[MineCartController.cs](../../decompiled/MineCartController.cs#L380-L395)。

**本地设置例外：**[GameOptions.cs](../../decompiled/GameOptions.cs#L348-L388) 把 `MusicVolume`、`SoundVolume`、`UIVolume` 分别写入全局 `VOL_MUS`、`VOL_SFX`、`VOL_UI`。这些属于玩家自己的设置，绝不能随主机状态覆盖。

## 6. 停止、暂停、Flush 与回调

- 很多“停止”仍是事件，例如 `Stop_WPN_gun_loop_01`、`Stop_MUS_All`、`Stop_MUS_Boss_Theme`。必须同步相应控制流，不能只同步 start。
- `ExecuteActionOnEvent` 提供按事件/对象的 Stop/Pause/Resume 等动作，组件路径见 `AkEvent`、`AkAmbient`、`AK.Wwise.Event`；不要把它和 `StopAll` 混为一谈。
- `AkSoundEngine.StopAll(gameObject)` 是对象级清理；无参 `StopAll()` 是全局级。见 [AkSoundEngine.cs](../../decompiled/AkSoundEngine.cs#L1282-L1292)。
- [GameManager.FlushMusicAudio](../../decompiled/GameManager.cs#L2800-L2807) 发 `Stop_MUS_All` 并清 core music ID；[FlushAudio](../../decompiled/GameManager.cs#L2809-L2818) 还发 `Stop_SND_All`、清 prepared events、调用 `StopAll`。
- `WwiseEventTracker` 通过 `AK_EndOfEvent`、`AK_Duration` 维护本地播放状态与估算时长，见 [WwiseEventTracker.cs](../../decompiled/WwiseEventTracker.cs#L1-L27)。`AK_Duration` 的毫秒值在该类中除以 1000 转为秒。
- 音乐控制器另有自己的 `AK_Starvation`/`AK_EndOfEvent` 日志回调，但日志不是完整恢复状态机。

网络同步不能只保留“最后一次 PostEvent”。一个 loop 在迟到、owner 销毁、换层、暂停或重连时如何停止，必须与第一声一起设计。

## 7. 同步边界检查表

1. 两端各自初始化，不传 Bank/native ID。
2. 先确定 emitter，不要只记录触发组件。
3. 使用与原版相同的 2D 位置投影和本地 listener。
4. Switch/RTPC 要绑定对象与顺序；State 和音量要区分全局/本地。
5. `PostEvent` 返回的 playing ID 只留在本机；回调也本机执行。
6. start、stop、Action、owner 销毁、换层和重连使用同一套身份/作用域。
7. 对数值 `AkEvent` 和序列化字段补资源元数据，不把字符串 hook 当全覆盖。
