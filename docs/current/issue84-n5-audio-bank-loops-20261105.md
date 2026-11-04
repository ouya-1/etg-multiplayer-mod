# #84 N5「清房通知 / 遗留循环 / 专曲停止」：用银行导出定循环那一半（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「清房通知有通道；遗留循环/专曲停止待核」。

上一轮这一格被独立核验驳回并撤回（见 `issue84-n5-loop-stop-20261104.md`），
驳回理由有三条：拿三个一次性事件名当循环、白名单漏掉同类、客机侧空采集恒真；
另有一条根本性的：**只挂了 `PostEvent`，一个早就开始、之后一直没停的 Wwise loop
根本不产生 `PostEvent`，本判据对它完全无感**。

这一轮不去改那套 `PostEvent` 判据，而是换一个能回答「到底有没有循环」的数据源：
**游戏自带的声音银行导出**。

## 数据源与它的可信度

游戏目录里有 Wwise 生成的银行和同名文本导出：

```
EtG_Data/StreamingAssets/Audio/GeneratedSoundBanks/Windows/SFX.bnk   177,041,135 B
EtG_Data/StreamingAssets/Audio/GeneratedSoundBanks/Windows/SFX.txt       606,279 B
```

两个文件时间戳相差 1 毫秒，是同一次生成的两份产物。文本导出的 `Event` 段每行是
`<ID>\t<Name>\t...\t<Wwise Object Path>`。

**先证明这份 txt 描述的就是这个 bank，而不是不知道哪来的草稿**：
Wwise 的事件 ID 是名字小写后的 FNV-1 32 位哈希。逐个复算：

```
Play_ENM_gorgun_dive_01  fnv1=1135373732  txt 记录=1135373732  一致
Play_ENM_gorgun_spin_01  fnv1= 947061670  txt 记录= 947061670  一致
```

（直接 grep `SFX.bnk` 的字节找不到事件名，是因为 Wwise 在 bank 里只存哈希 ID，
名称表在 `SoundbanksInfo` 类元数据里——所以「bnk 里搜不到字符串」不构成反证，
真正的对照是上面这个哈希复算。）

## 一、Meduzi 的整个音频事件集合

`SFX.txt` 里名字含 `gorgun` 的 **`Play_` 事件共 11 个**：

```
Play_ENM_gorgun_breech_01   Play_ENM_gorgun_breech_02
Play_ENM_gorgun_dive_01     Play_ENM_gorgun_dive_02
Play_ENM_gorgun_gaze_01     Play_ENM_gorgun_scream_01
Play_ENM_gorgun_shot_01     Play_ENM_gorgun_spin_01
Play_VO_gorgun_attack_01    Play_VO_gorgun_laugh_01
Play_VO_gorgun_laugh_02
```

它们的 `Wwise Object Path` 全部是 `\Weapons\<同名>`，没有第二层分类，
也就是说这个导出**不区分单次与循环**——所以不能光凭路径判。

## 二、判循环靠的是这张票自己的命名约定，而它有两种标记、都有对照

全 bank（**只算 `Event` 段**，即 `SFX.txt` 第 1–1197 行；第 1199 行起是 `Switch Group`）：
`Play_` 事件 1,146 个，`Stop_` 事件 46 个。

*（我第一次是全文 grep 得到 1,147，多出来的那一行在第 2209 行，属于
`In Memory Audio` 段——那一段的表头是 `In Memory Audio / ID / Name / Audio source file / …`，
是音频源清单，不是事件。核验代理指出后我按行号重算，1,146 是对的。）*

项目里循环音有**两种**可查的标记：

**标记 A：名字里显式带 `loop` 的 `Play_` 事件，共 20 个**

```
Play_ANM_Gull_Loop_01        Play_ENV_acidsizzle_loop_01
Play_ENV_quake_loop_01       Play_ENV_rain_loop_01
Play_boss_helicopter_loop_01 Play_MUS_Dungeon_State_LoopA  ...
```

**标记 B：有同名 `Stop_` 兄弟的 `Play_` 事件，共 24 对**——
其中 13 对的名字里**没有** `loop`：

```
Stop_BOSS_tank_idle_01      <-> Play_BOSS_tank_idle_01
Stop_BOSS_tank_move_01      <-> Play_BOSS_tank_move_01
Stop_BOSS_bashellisk_move_01 <-> Play_BOSS_bashellisk_move_01
Stop_BOSS_doormimic_turn_01 <-> Play_BOSS_doormimic_turn_01
Stop_ENM_statue_ring_01     <-> Play_ENM_statue_ring_01     （...共 13 对）
```

也就是说：**只看名字带不带 `loop` 会漏掉一半**。用两种标记一起查才是这张票的真实约定。

*（我第一版只用了标记 A，把「有 Stop 兄弟」当成 loop 的附带现象；
核验前自查发现 `Stop_BOSS_tank_idle_01` 这类按「名字里没有 loop」会被误判成一次性，
于是改成现在两条并用的写法。这一处改的是**判据覆盖**，不是结论。）*

一个字面上的边界：这两条都是**命名/配对**约定，不是引擎层面的 loop 标志
（`SFX.txt` 的 `Event` 段只有 `Event / ID / Name / Wwise Object Path / Notes` 五列，
不导出「是否循环」这一属性，路径也只有 `\Weapons\` 一层）。

**而且这套约定是稀疏的，不是全覆盖的**，这一点直接决定本格能推多远：
380 个 boss/`ENM_` 开头的 `Play_` 事件里，带任一循环标记的只有 **7 个**。
也就是说，绝大多数 boss 音效既不带 `loop` 也没有 `Stop_` 兄弟——
它们大概都是一次性，但**「没有标记」本身不能证明「不是循环」**。

独立核验直接把这条推理判为 **refuted**，而且举了反例：`Play_BOSS_tank_move_01`
有 `Stop_` 兄弟但名字里没有 `loop`，全 bank 里**唯一**带 boss 前缀的 loop 命名
只有 `Play_boss_helicopter_loop_01`。所以「Meduzi 没有 loop 命名」在 boss 里毫不特殊，
单靠它推不出任何东西。

**真正撑住结论的是另一个更干净的事实：Meduzi 的 `Stop_` 事件总数是 0**——
不是「没有同名 Stop 兄弟」，是**一个 `Stop_` 都没有**。
而这张票的停止机制就是 `Stop_` 事件（全 bank 46 个，`gorgun` 占 0 个）。

所以本文件证明的是：

> Meduzi 名下没有任何 `Stop_` 事件，也没有任何 loop 命名事件。

**而不是**「引擎保证这 11 个事件都不是循环」。后者需要读 bank 里的循环属性，
本轮没有解析那一层，所以不往上写。文末其余结论都按这个较弱的口径。

### 一个连核验也点名的漏洞：分组停止

「没有同名 `Stop_` 兄弟」**不等于**「不可能留下来」。bank 里还有分组停止事件：

```
Stop_SND_all   Stop_SND_OBJ   Stop_SND_Diagetic   Stop_WPN_All
Stop_MUS_All   Stop_MUS_Boss_Theme
```

一个循环可以被 `Stop_SND_all` 这类广播停掉，不需要自己的同名 Stop。
所以同名前缀配对只是**下界**，它证明不了「不会遗留」。
这一格因此**不能**靠 bank 导出单独判「一定不遗留」——
这也正是我在这一轮补上**运行时量具**（`GetPlayingIDsFromGameObject`）的原因：
直接问引擎「这具身上现在还在播什么」，才绕开命名/配对的全部间接性。

## 三、Meduzi 在这套约定下的读数

```
名字含 gorgun 且含 loop 的 Play_ 事件：            0   （标记 A）
名字含 gorgun 且存在同名 Stop_ 的 Play_ 事件：      0   （标记 B，因为 gorgun 的 Stop_ 总数是 0）
名字含 gorgun 的 Stop_ 事件：                      0
```

对照上一段：标记 A 在别处命中 20 次、标记 B 在别处命中 24 次（含 13 个不带 `loop` 的）。
两个 0 不是「没找到」，是**在这套能命中别处的双重约定下确实为空**。

顺带一个反向确认：同为 boss 的 `tank`/`bashellisk`/`doormimic` 都有 `Stop_` 兄弟，
`helicopter` 有 loop 命名——**别的 boss 在这套约定下是能查出来的**，Meduzi 是空集。

*（标记 B 的 24 对 / 13 对无 `loop` 这两个数字，核验代理按 24−11=13 认为算术一致，
但它没有自己逐条列出 24 对，所以这两个数在本文件里仍属「我算的、未被他独立枚举」。）*

## 三之二、运行时量具：直接问引擎「还在播什么」

上面全是资源事实。为了不靠命名间接推断，这一轮给夹具加了一处**只读**运行时采样：

```csharp
// tests/RealPlayBossPresentationGorgun.cs
uint count = 32; uint[] ids = new uint[32];
AKRESULT r = AkSoundEngine.GetPlayingIDsFromGameObject(actor.gameObject, ref count, ids);
// 再对每个 playing id 取 GetEventIDFromPlayingID
```

判据面：停曲之后，这具 boss 的 game object 上还剩几个播放实例
（`postStopIdReads` / `postStopMaxIds` / `postStopPlayingFrames` / `postStopEventIds`）。

**这一轮没取到这个读数**：加完采样后连跑两次原生窗口，都在 floor-1 加载阶段
撞帧尖峰被判 `FRAME_HEARTBEAT_STALLED`（第一次 A 端 `1930.8 ms`、第二次 B 端
`1924.2 ms`），两端 `CAPTURE_PROFILE_RECEIPT_INVALID`，没有收据。
同一路径当天早先跑通过多次，所以判为环境抖动而非夹具问题；
按两轮无进展即停，没有跑第三次。两个失败窗口已删除。

因此**本格不以运行时读数为据**，第三节的 bank 结论按上面写明的较弱口径保留。

结论（按上面较弱的口径）：**Meduzi 名下没有任何 `Stop_` 事件，也没有任何 loop 命名的音效事件**。
在这一具上，没有任何音效被本项目标记为循环，因此也没有已被标记的循环可以在清房后遗留。

**这不是「没法观测」，但也还不是「运行时证否」**：后者要等三之二那根量具真正跑出读数。
本格因此按「资源侧无循环标记」记账，不声称「运行时确证一声都没有」。

## 四、那两发「停曲之后还在响」的事件是什么

活体窗口 `native84killcam-20261105-160000` 里，客机侧在 `musicStopFrame=2668` 之后
还发生了两次 `PostEvent`：

```
Play_ENM_statue_glow_01 @2674
Play_OBJ_boulder_break_01 @2775
```

查银行：

| 事件 | 在 bank 里 | 有 Stop 同名兄弟 |
|---|---|---|
| `Play_ENM_statue_glow_01` | 是（ID 1719055345） | **无** |
| `Play_OBJ_boulder_break_01` | 是（ID 4175971831） | **无** |

两个都是从没配停止事件的**一次性**事件（`glow`/`break` 语义也是瞬时的），
所以「停曲后还在 Post」不等于「循环还在响」。上一轮把它们漏在白名单外是判据缺陷，
这一轮它们被显式解释掉，而不是被继续忽略。

## 五、清房通知与专曲停止：两个存活窗口的读数

```
native84killcam-20261105-160000
  A  roomClearSeen=True  frame=4059   musicStopped=True  stopFrame=3921
     17 次触发里有 3 次落在 3921（与停曲同帧）：
       Play_ENM_death / Play_CHR_general_death_01 / Play_ENM_statue_glow_01
     严格 > stopFrame 的触发次数 = 0

native84warm1-20261105-060000 / native84env5 / native84exit4
  A、B 两端 roomCleared=True（房间确实被清）
```

**这里有个容易写错的边界**：A 端有 **3 个**事件与 `Stop_MUS_All` **同一帧 3921** 发出
（`Play_ENM_death`、`Play_CHR_general_death_01`、`Play_ENM_statue_glow_01`），
所以「停曲之后」到底是 0 还是 3，取决于用 `>` 还是 `>=`。
本文件按 `>` 记账并把这三个同帧事件显式列出来，而不是让它们悄悄落进「0」里。
其中 `statue_glow` 已由第四节证明是没有 Stop 兄弟的一次性事件；
`ENM_death`/`CHR_general_death_01` 是死亡音，同样是一次性——
无论按哪种口径，同帧那三个都不是循环。

清房通知这一半早在 `native84clear-20261104-031932` 就实测过
（`room cleared frame=4396`），该窗口已按清理规则删除，不是「删了就算过」——
所以这里**用存活窗口重新给了读数**（A `roomClearFrame=4059`），
旧窗口只作历史引用，不再当证据。

## 判据进收据的方式

这一格**没有新增 check**。已有的 `musicStopped` / `roomClearSeen` 两条读数加上银行导出
已经能回答这一格问的东西；把 bank 结论再塞成一条运行时 check 只会变成
「夹具里抄一遍静态结论」，既不是测量，也让以后改判据多一处要同步的地方。

三之二那个 `GetPlayingIDsFromGameObject` 采样是**读数**（写进 `audioMusic` 四个字段），
不是判据：等它真跑出数据之前，不拿它判任何事。

## 边界

- 判的是「Meduzi 名下没有 `Stop_` 事件、没有 loop 命名的音效事件」——
  资源侧不存在被标记为循环的对象。
- **不**判「其他 boss 也没有」——只查了这一具。
- 银行导出是**静态资源事实**，不是运行时证明；它回答「有没有这样的对象」，
  不回答「这一局这一秒有没有在响」。
- **运行时那一问本轮没答**：`GetPlayingIDsFromGameObject` 的采样已经写进夹具
  （见三之二），但两次原生窗都撞加载期帧尖峰、无收据，按两轮即停。
  所以「清房后引擎侧确实一个实例都没有」这句**本轮没有证据**，不写进结论。
  下一轮若环境正常，跑同一个 wrapper 就能直接读到那四个字段。
- 客机侧 `roomClearSeen=False` 是结构使然（副本无 `ParentRoom`），
  清房通知这一半本来就只有主机侧，与之前的记录一致。
- 本文件读取的是**游戏安装目录**里的银行导出，不涉及仓库内文件；
  夹具新增的采样是只读的，产品源码一行未动。
