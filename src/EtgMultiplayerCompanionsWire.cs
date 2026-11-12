using System;

namespace EtgMultiplayer
{
    // P5-12 / P5-13（同伴 / 宠物 / 随从 + Guon 石）的**线格式真源**与**纯动作函数**。
    //
    // 本文件 **Unity-free**（只依赖 System），因此可以被离线夹具直接编译并断言，
    // 与 `JammedRules`（`EtgMultiplayerJammed.cs:15`）、`LordOfTheJammedRules`、
    // `PendingProjectilePolicy` 同例：形状校验的"真源"与产品侧调用的是同一份代码，
    // 而离线断言断的正是这两个函数。
    //
    // 为什么这条通道存在（路线 = 各端本地重建表现）：
    //   原生的同伴是"道具 → `EnemyDatabase.GetOrLoadByGuid(guid)` → Instantiate AIActor →
    //   `CompanionController.Initialize(PlayerController)` → `owner.companions.Add`"
    //   （`decompiled/CompanionItem.cs:46-84`、`decompiled/MulticompanionItem.cs:30-45`、
    //   `decompiled/CompanionSynergyProcessor.cs:32-46`、`decompiled/ActiveSummonItem.cs:48-60`），
    //   句柄里那个 `PlayerController` 只有**主人自己那一端**有（主机对远端玩家只有 ghost）。
    //   所以持有端上报"我身上有哪些同伴/环绕体（身份 + 动画相位）"，其余各端用同一个原生预制体
    //   在本地重建一份**纯表现**副本：不跑 AI、不带碰撞、不产生伤害/掉落。
    //
    // Revision 120 adds the floor/binding namespace and upgraded-orbital identity.
    // Older peers are explicitly incompatible; these are not optional tail fields.
    //   MsgState (0x9E, 持有端 -> 主机 -> 全体)：一份**全量**表 —— 该槽位当前活着的同伴/环绕体。
    //     每拍都发全量，于是"丢了某一拍"只会晚一点收敛，不需要 ACK；某个 key 不再出现 =
    //     它在持有端已经不存在（死亡/掉落/换层/换同伴），接收端在宽限期后清掉。
    //   MsgEnds  (0x9F, 持有端 -> 主机 -> 全体)：显式移除，只做"立刻消失"的优化，
    //     丢了也无所谓（下一拍的全量表同样会让它消失）。
    //
    // kind=4（悬浮召唤枪，#226）：0x9E 既有全量表新增一种 owned 记录。它不是 PlayerOrbital：
    //   HoveringGunController 只是 IPlayerOrbital 的一个实现，OVERHEAD 形态甚至不进 owner.orbitals，
    //   目标枪/创建者在自身也没有可读字段。它的姿态（sprite 世界位置/朝向/FlipY/可见）每拍变化，
    //   所以 kind=4 把姿态放进 definition 载荷（defLen 恒为 HoverPoseLength=12），随全量表每拍重发；
    //   kind=1..3 的 10B 头、defLen∈[1..40]、长度公式 total=14+Σ(10+defLen)、count≤20 与既有校验逐字不变。
    //   协议号随本批格式变更升版（实际值只看 EtgMultiplayerProtocol.cs；旧构建由会话准入 revision 全等拒绝）。
    public static class CompanionsWire
    {
        public const byte MsgState = 0x9E;
        public const byte MsgEnds = 0x9F;

        // [0..3] magic, [4] type, [5] slot（0 = 主机的玩家，1..3 = 客户端）, [6] count,
        // [7] revision, [8..11] sequence, [12..15] floor, [16..19] origin binding,
        // [20..21] reserved. Revision 120 rejects the previous unbound format.
        public const int StateHeader = 22;
        // [0..3] uint key, [4] flags, [5] kind, [6] clip, [7] frame, [8] angle(0..255),
        // [9] definition length, [10..] definition（仅当 flags 的 bit0 置位时存在）。
        public const int RecordHeaderSize = 10;
        // 一条记录最多 10 + 40 字节；上限保证一份包永远落在 `DatagramBudget`(1200) 之内：
        //   22 + 20×(10+40) = 1022 ≤ 1164（内层上限 = DatagramBudget - EnvelopeSize）。
        // 实测 `AIActor.EnemyGuid` 是 32 位十六进制文本，40 是留了余量的硬上限。
        public const int MaxRecords = 20;
        public const int ActorGuidMax = 40;
        // 环绕体身份的**变体标记**最大长度（ASCII，跟在 4 字节物品 id 之后）。
        // 原生有两条以上创建链会产出 `SourceItem == null` 的合法环绕体
        // （`decompiled/OrbitalSynergyProcessor.cs:37-49` 与 `decompiled/CompanionItem.cs:52-57`），
        // 而同一件物品上可以挂**多个** `OrbitalSynergyProcessor`、各带不同的 `OrbitalPrefab`（:11）。
        // 只传物品 id 时接收端只能"挑第一个非空的"还原，多 processor 或"本体 + processor"并存时
        // 会还原成另一个预制体 —— 那是把可见对象同步成了**错误实例**，不是同步。
        // 变体标记把创建点本身带上线：`"i"` = 物品自身的 `PlayerOrbitalItem` 预制体；
        // `"p<N>"` = 该物品上第 N 个 `OrbitalSynergyProcessor` 的 `OrbitalPrefab`。
        // 空串保留旧语义（接收端按老规则回退），于是新旧发送端都能被同一个校验器接受。
        public const int OrbitalVariantMax = 8;
        public const int EndsHeader = 20;
        public const byte MaxSlot = 3;

        public const byte KindActor = 1;      // `AIActor` 同伴：identity = `AIActor.EnemyGuid`（ASCII）
        public const byte KindOrbital = 2;    // `PlayerOrbital` 环绕体（含 9 种 Guon）：identity = 物品 id（LE int32）
        public const byte KindOrbitalUpgrade = 3;
        // 悬浮召唤枪（decompiled/HoveringGunSynergyProcessor.cs:217、
        // decompiled/OnActiveItemUsedSynergyProcessor.cs:102）：非 Gun 实例、非 PlayerOrbital，
        // 身份=目标枪 gunId + 创建 processor 的 hover 下标；姿态随 definition 每拍重发。
        public const byte KindHover = 4;

        // kind=4 的 definition 固定 12 字节（小端）：
        //   [0..1] gunId u16（目标 Gun.PickupObjectId，接收端用本机数据库模板还原图集）
        //   [2..3] spriteId u16（持有端实际显示的 tk2d sprite id）
        //   [4..5] aim u16（朝向角，65536/360 量化；持有端 sprite/rotator 的世界 z）
        //   [6..7] relX i16、[8..9] relY i16（sprite 世界位 − 玩家 transform.position，1/256 量化）
        //   [10] creatorIndex u8（创建它的 processor 的 m_hovers 下标）
        //   [11] creatorKind u8（0=武器侧 HoveringGunSynergyProcessor，1=道具侧 OnActiveItemUsedSynergyProcessor）
        // 姿态不进 clip/frame/angle：那三个字节是 kind=1..3 的语义，本 kind 写 0 且形状闸门拒绝非 0
        // （"不能拿 Orbital 相位字段冒充 aim"）。
        public const int HoverPoseLength = 12;
        public const int HoverGunIdOffset = 0;
        public const int HoverSpriteIdOffset = 2;
        public const int HoverAimOffset = 4;
        public const int HoverRelXOffset = 6;
        public const int HoverRelYOffset = 8;
        public const int HoverCreatorIndexOffset = 10;
        public const int HoverCreatorKindOffset = 11;
        public const byte HoverCreatorKindWeapon = 0;
        public const byte HoverCreatorKindItem = 1;
        public const float HoverRelScale = 256f;
        public const float HoverAimScale = 65536f / 360f;
        // kind=4 专用：sprite 垂直翻转（原生 tk2dBaseSprite.FlipY）。kind=1..3 不允许置这一位（M1）。
        public const byte FlagHoverYFlip = 16;

        public const byte FlagDefinition = 1; // 本记录带身份定义
        public const byte FlagFlip = 2;       // 精灵水平翻转（原生 `tk2dBaseSprite.FlipX`）
        public const byte FlagMoving = 4;     // 持有端说"这具身体正在移动"（只用于诊断）
        public const byte FlagVisible = 8;    // 持有端说"这一帧它被画出来了"
        public const byte FlagLuteBuff = 32;

        private const byte FlagKnown = FlagDefinition | FlagFlip | FlagMoving | FlagVisible;
        // kind=4 的允许掩码：没有可选的身份缺省（definition 必带）、没有水平 Flip（垂直翻转是
        // FlagHoverYFlip）、没有 moving 诊断位；其余位一律拒绝。kind=1..3 仍只认上面的 FlagKnown
        // （bit4 在旧 kind 上仍被拒 —— STONE-1 / M1）。
        private const byte FlagKnownHover = FlagDefinition | FlagVisible | FlagHoverYFlip;

        // 记录形状的唯一解析器：校验器与产品侧的读取都走它，于是不可能出现
        // "闸门放过了但解析越界"这种两套判据的经典错位。
        public static bool TryReadRecord(byte[] data, int at, out int key, out byte flags, out byte kind,
            out int clip, out int frame, out int angle, out int defOffset, out int defLength, out int next)
        {
            key = 0; flags = 0; kind = 0; clip = 0; frame = 0; angle = 0;
            defOffset = 0; defLength = 0; next = at;
            if (data == null || at < 0 || at > data.Length - RecordHeaderSize) return false;
            key = BitConverter.ToInt32(data, at);
            flags = data[at + 4];
            kind = data[at + 5];
            clip = data[at + 6];
            frame = data[at + 7];
            angle = data[at + 8];
            defLength = data[at + 9];
            if (kind != KindActor && kind != KindOrbital && kind != KindOrbitalUpgrade && kind != KindHover)
                return false;
            // M1：先读 kind 再按 kind 选允许掩码。kind=1..3 仍拒 bit4；
            // 只有 kind=4 接受 FlagHoverYFlip，且写端只在 kind=4 上置它。
            byte allowedFlags = kind == KindHover ? FlagKnownHover
                : kind == KindActor ? (byte)(FlagKnown | FlagLuteBuff) : FlagKnown;
            if ((flags & ~allowedFlags) != 0) return false;
            if (defLength > data.Length - at - RecordHeaderSize) return false;
            bool hasDefinition = (flags & FlagDefinition) != 0;
            if (kind == KindHover)
            {
                // kind=4 的身位就是 definition：没有可选缺省。长度/保留字节/创建者类型都在这里拒，
                // 消费端不再二次猜测（M2：不落入 Actor/OrbitalDefinition 分支）。
                if (!hasDefinition || defLength != HoverPoseLength) return false;
                // clip/frame/angle 是 kind=1..3 的动画/相位语义，悬浮枪不借这几个字段表达 aim。
                if (clip != 0 || frame != 0 || angle != 0) return false;
                int hoverDefOffset = at + RecordHeaderSize;
                if (BitConverter.ToUInt16(data, hoverDefOffset + HoverGunIdOffset) == 0) return false;
                byte hoverCreatorKind = data[hoverDefOffset + HoverCreatorKindOffset];
                if (hoverCreatorKind != HoverCreatorKindWeapon && hoverCreatorKind != HoverCreatorKindItem)
                    return false;
                defOffset = hoverDefOffset;
                next = hoverDefOffset + HoverPoseLength;
                return true;
            }
            if (hasDefinition)
            {
                if (defLength <= 0) return false;
                if (kind == KindOrbital || kind == KindOrbitalUpgrade)
                {
                    // 4 字节 LE 物品 id（旧格式到此为止）+ 可选 ASCII 变体标记。
                    if (defLength < 4 || defLength > 4 + OrbitalVariantMax) return false;
                    if (BitConverter.ToInt32(data, at + RecordHeaderSize) <= 0) return false;
                    for (int i = 4; i < defLength; i++)
                    {
                        byte v = data[at + RecordHeaderSize + i];
                        if (v < 0x20 || v > 0x7E) return false;
                    }
                }
                else
                {
                    if (defLength > ActorGuidMax) return false;
                    for (int i = 0; i < defLength; i++)
                    {
                        byte c = data[at + RecordHeaderSize + i];
                        if (c < 0x20 || c > 0x7E) return false;
                    }
                }
            }
            else if (defLength != 0) return false;
            if (at + RecordHeaderSize + defLength > data.Length) return false;
            defOffset = at + RecordHeaderSize;
            next = defOffset + defLength;
            return true;
        }

        // 唯一的记录写入器：产品侧的发送路径用它，离线夹具也用它造样本，
        // 于是"写出来的东西"与"校验器接受的东西"是同一份定义。
        public static int WriteRecord(byte[] data, int at, uint key, byte flags, byte kind, int clip, int frame,
            int angle, byte[] definition, int definitionLength)
        {
            BitConverter.GetBytes(unchecked((int)key)).CopyTo(data, at);
            data[at + 4] = flags;
            data[at + 5] = kind;
            data[at + 6] = (byte)clip;
            data[at + 7] = (byte)frame;
            data[at + 8] = (byte)angle;
            data[at + 9] = (byte)definitionLength;
            if (definitionLength > 0 && definition != null)
                Array.Copy(definition, 0, data, at + RecordHeaderSize, definitionLength);
            return at + RecordHeaderSize + definitionLength;
        }

        // 环绕体身份定义（kind=2/3）的唯一解码器：前 4 字节 LE 物品 id，其后是可选 ASCII 变体标记。
        // 发送端组定义、接收端解身份、离线夹具断样本都走它，于是"写出去的变体"与"读回来的变体"
        // 不可能像两套判据那样对不上。
        public static bool OrbitalDefinition(byte[] data, int defOffset, int defLength, out int itemId,
            out string variant)
        {
            itemId = 0;
            variant = "";
            if (data == null || defOffset < 0 || defLength < 4) return false;
            if (defOffset > data.Length - defLength) return false;
            itemId = BitConverter.ToInt32(data, defOffset);
            if (itemId <= 0) return false;
            int extra = defLength - 4;
            if (extra <= 0) return true;
            char[] characters = new char[extra];
            for (int i = 0; i < extra; i++) characters[i] = (char)data[defOffset + 4 + i];
            variant = new string(characters);
            return true;
        }

        // kind=4 姿态定义（12B）的唯一编码器：发送端与离线夹具都走它，于是"写出去的姿态"与
        // "读回来的姿态"不可能像两套判据那样对不上。
        public static void WriteHoverPose(byte[] definition, int gunId, int spriteId, float aimDegrees,
            float relX, float relY, byte creatorIndex, byte creatorKind)
        {
            if (definition == null || definition.Length < HoverPoseLength) return;
            int gun = gunId < 0 ? 0 : (gunId > 65535 ? 65535 : gunId);
            int sprite = spriteId < 0 ? 0 : (spriteId > 65535 ? 65535 : spriteId);
            definition[HoverGunIdOffset] = (byte)(gun & 0xFF);
            definition[HoverGunIdOffset + 1] = (byte)(gun >> 8);
            definition[HoverSpriteIdOffset] = (byte)(sprite & 0xFF);
            definition[HoverSpriteIdOffset + 1] = (byte)(sprite >> 8);
            float wrapped = aimDegrees % 360f;
            if (wrapped < 0f) wrapped += 360f;
            int aim = (int)Math.Round(wrapped * HoverAimScale, MidpointRounding.AwayFromZero);
            if (aim >= 65536) aim -= 65536;
            if (aim < 0) aim = 0;
            definition[HoverAimOffset] = (byte)(aim & 0xFF);
            definition[HoverAimOffset + 1] = (byte)(aim >> 8);
            short x = QuantiseHoverRel(relX);
            short y = QuantiseHoverRel(relY);
            definition[HoverRelXOffset] = (byte)(x & 0xFF);
            definition[HoverRelXOffset + 1] = (byte)((x >> 8) & 0xFF);
            definition[HoverRelYOffset] = (byte)(y & 0xFF);
            definition[HoverRelYOffset + 1] = (byte)((y >> 8) & 0xFF);
            definition[HoverCreatorIndexOffset] = creatorIndex;
            definition[HoverCreatorKindOffset] = creatorKind;
        }

        private static short QuantiseHoverRel(float value)
        {
            float scaled = value * HoverRelScale;
            if (scaled > short.MaxValue) scaled = short.MaxValue;
            if (scaled < short.MinValue) scaled = short.MinValue;
            return (short)Math.Round(scaled, MidpointRounding.AwayFromZero);
        }

        // kind=4 姿态定义的唯一解码器。判据与 TryReadRecord 的 kind=4 分支同一份：
        // 长度必须恰为 12、gunId 非 0、creatorKind∈{0,1}；姿态字段只是数值搬运，不在这里猜。
        public static bool HoverPose(byte[] data, int defOffset, int defLength, out int gunId, out int spriteId,
            out float aimDegrees, out float relX, out float relY, out byte creatorIndex, out byte creatorKind)
        {
            gunId = 0; spriteId = 0; aimDegrees = 0f; relX = 0f; relY = 0f; creatorIndex = 0; creatorKind = 0;
            if (data == null || defOffset < 0 || defLength != HoverPoseLength) return false;
            if (defOffset > data.Length - HoverPoseLength) return false;
            gunId = BitConverter.ToUInt16(data, defOffset + HoverGunIdOffset);
            spriteId = BitConverter.ToUInt16(data, defOffset + HoverSpriteIdOffset);
            aimDegrees = BitConverter.ToUInt16(data, defOffset + HoverAimOffset) / HoverAimScale;
            relX = BitConverter.ToInt16(data, defOffset + HoverRelXOffset) / HoverRelScale;
            relY = BitConverter.ToInt16(data, defOffset + HoverRelYOffset) / HoverRelScale;
            creatorIndex = data[defOffset + HoverCreatorIndexOffset];
            creatorKind = data[defOffset + HoverCreatorKindOffset];
            if (gunId == 0) return false;
            return creatorKind == HoverCreatorKindWeapon || creatorKind == HoverCreatorKindItem;
        }

        public static bool IsStateShape(byte[] data, byte revision)
        {
            if (data == null || data.Length < StateHeader) return false;
            if (data[4] != MsgState || data[7] != revision) return false;
            if (data[5] > MaxSlot) return false;
            if (data[6] > MaxRecords) return false;
            if (BitConverter.ToInt32(data,12) <= 0 || BitConverter.ToUInt32(data,16) == 0) return false;
            if (data[20] != 0 || data[21] != 0) return false;
            int at = StateHeader;
            for (int i = 0; i < data[6]; i++)
            {
                int key, defOffset, defLength, next;
                byte flags, kind;
                int clip, frame, angle;
                if (!TryReadRecord(data, at, out key, out flags, out kind, out clip, out frame, out angle,
                        out defOffset, out defLength, out next)) return false;
                if (key == 0) return false;
                int previousAt = StateHeader;
                for (int j = 0; j < i; j++)
                {
                    if (BitConverter.ToInt32(data, previousAt) == key) return false;
                    previousAt += RecordHeaderSize + data[previousAt + 9];
                }
                at = next;
            }
            return at == data.Length;
        }

        public static bool IsEndsShape(byte[] data, byte revision)
        {
            if (data == null || data.Length < EndsHeader) return false;
            if (data[4] != MsgEnds || data[7] != revision) return false;
            if (data[5] > MaxSlot) return false;
            if (data[6] > MaxRecords) return false;
            if (BitConverter.ToInt32(data,12) <= 0 || BitConverter.ToUInt32(data,16) == 0) return false;
            if (data.Length != EndsHeader + data[6] * 4) return false;
            for (int i = 0; i < data[6]; i++)
                if (BitConverter.ToInt32(data, EndsHeader + i * 4) == 0) return false;
            return true;
        }

        public static byte AngleToByte(float degrees)
        {
            float wrapped = degrees % 360f;
            if (wrapped < 0f) wrapped += 360f;
            int quantized = (int)Math.Round(wrapped * (256f / 360f), MidpointRounding.AwayFromZero);
            if (quantized >= 256) quantized -= 256;
            if (quantized < 0) quantized = 0;
            return (byte)quantized;
        }

        public static float AngleFromByte(byte value)
        {
            return value * (360f / 256f);
        }

        // 两个角度之间的最短有向差（-180..180]）。相位纠偏用它，所以跨 0/360 不会绕一整圈。
        public static float ShortestAngleDelta(float from, float to)
        {
            float delta = (to - from) % 360f;
            if (delta > 180f) delta -= 360f;
            if (delta <= -180f) delta += 360f;
            return delta;
        }
    }

    // 纯动作函数：原生那条链的判据搬过来，去掉一切 Unity 依赖，所以离线可断言。
    //
    // 跟随（`decompiled/CompanionFollowPlayerBehavior.cs`）：
    //   · :204 `IdealRadius`（默认 3f）以内就停住；超过它才开始走向主人；
    //   · :228-232 超过 `CatchUpRadius`（默认 7f）进入"追赶"，速度从 `CatchUpSpeed`(7)
    //     线性升到 `CatchUpMaxSpeed`(10)，升满需 `CatchUpAccelTime`(5s)；
    //   · :218/:256/:281 超过 30 单位、或路径不通，直接 `CompanionWarp` 瞬移到主人身上。
    public static class CompanionMotion
    {
        public const float WarpDistance = 30f;

        public static bool ShouldWarp(float distance)
        {
            return distance > WarpDistance;
        }

        public static bool InCatchUp(float distance, float catchUpRadius)
        {
            return distance > catchUpRadius;
        }

        public static float CatchUpSpeedAt(float catchUpSpeed, float catchUpMaxSpeed, float catchUpAccelTime,
            float catchUpTime)
        {
            if (catchUpAccelTime <= 0f) return catchUpMaxSpeed;
            float t = catchUpTime / catchUpAccelTime;
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return catchUpSpeed + (catchUpMaxSpeed - catchUpSpeed) * t;
        }

        // 本帧应该朝目标走多远（0 = 已经在理想半径内，停住）。
        // 钳到"目标点前 0.9 倍理想半径"是为了不越过主人来回抖（原生靠寻路，纯表现副本靠这条路）。
        public static float FollowStep(float distance, float idealRadius, float catchUpRadius, float walkSpeed,
            float catchUpSpeed, float catchUpMaxSpeed, float catchUpAccelTime, float catchUpTime, float dt,
            out bool catchUp)
        {
            catchUp = false;
            if (dt <= 0f) return 0f;
            float stopDistance = idealRadius * 0.9f;
            if (distance <= stopDistance) return 0f;
            float speed = walkSpeed;
            if (distance > catchUpRadius)
            {
                catchUp = true;
                speed = CatchUpSpeedAt(catchUpSpeed, catchUpMaxSpeed, catchUpAccelTime, catchUpTime);
            }
            float step = speed * dt;
            float room = distance - stopDistance;
            if (step > room) step = room;
            if (step < 0f) step = 0f;
            return step;
        }

        // 环绕角度（`decompiled/PlayerOrbital.cs:366`）：
        //   num3 = 360/同层数量*tierIndex + ScaledTimeSinceStartup * orbitDegreesPerSecond
        // 每端的 `ScaledTimeSinceStartup` 不同（进程启动时刻不同），所以相位常量由持有端上报、
        // 接收端自己推进；`wireDegrees` 是持有端那颗石头的**实际方位角**（含分层与序号项），
        // 于是接收端不必自己复算 tier —— 分层布局原样跟着持有端。
        public static float PhaseOffset(float wireDegrees, float localScaledTime, float degreesPerSecond)
        {
            return Normalize(wireDegrees - localScaledTime * degreesPerSecond);
        }

        public static float AngleAt(float phaseOffset, float localScaledTime, float degreesPerSecond)
        {
            return Normalize(phaseOffset + localScaledTime * degreesPerSecond);
        }

        // 纠偏率：每收到一拍就把相位常量朝持有端的方向挪一点点，于是滞后的一拍不会让石头跳一下。
        public static float BlendPhase(float phaseOffset, float targetOffset, float rate)
        {
            if (rate <= 0f) return phaseOffset;
            if (rate > 1f) rate = 1f;
            return Normalize(phaseOffset + CompanionsWire.ShortestAngleDelta(phaseOffset, targetOffset) * rate);
        }

        public static float Normalize(float degrees)
        {
            float wrapped = degrees % 360f;
            if (wrapped < 0f) wrapped += 360f;
            return wrapped;
        }

        // 环绕体离主人中心超过 20 单位直接瞬移（`decompiled/PlayerOrbital.cs:353-358`）。
        public const float OrbitalSnapDistance = 20f;

        public static bool ShouldSnapOrbital(float distance)
        {
            return distance > OrbitalSnapDistance;
        }
    }

    // 离线夹具入口（`*ForTest`）：造样本 / 读样本的唯一入口，位于 Unity-free 文件里，
    // 所以离线 harness 可以直接编译并调用它断言 —— 与产品侧的发送/接收共用同一套常量与同一个
    // `WriteRecord`/`TryReadRecord`，不会出现"夹具断的格式与产品发的格式是两份"这种经典错位。
    public static class CompanionsForTest
    {
        private static int VariantLength(string[] variants, int index)
        {
            if (variants == null || index < 0 || index >= variants.Length) return 0;
            string variant = variants[index];
            if (string.IsNullOrEmpty(variant)) return 0;
            // **不截断**：夹具必须能造出越界/带控制字节的样本，让形状闸门自己去拒 —— 截断会把
            // "闸门能不能挡住非法定义"这件事从夹具里抹掉。
            return variant.Length;
        }

        public static byte[] BuildStateForTest(int slot, byte revision, int count, uint[] keys, byte[] kinds,
            byte[] clips, byte[] frames, byte[] angles, bool[] withDefinition, string[] guids, int[] itemIds)
        {
            return BuildStateForTest(slot, revision, count, keys, kinds, clips, frames, angles, withDefinition, guids,
                itemIds, null);
        }

        public static byte[] BuildStateForTest(int slot, byte revision, int count, uint[] keys, byte[] kinds,
            byte[] clips, byte[] frames, byte[] angles, bool[] withDefinition, string[] guids, int[] itemIds,
            string[] variants)
        {
            int size = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                size += CompanionsWire.RecordHeaderSize;
                if (withDefinition == null || !withDefinition[i]) continue;
                if (kinds[i] == CompanionsWire.KindActor && guids != null && guids[i] != null) size += guids[i].Length;
                else if (kinds[i] == CompanionsWire.KindOrbital || kinds[i] == CompanionsWire.KindOrbitalUpgrade)
                    size += 4 + VariantLength(variants, i);
            }
            byte[] data = new byte[size];
            data[4] = CompanionsWire.MsgState;
            data[5] = (byte)slot;
            data[6] = (byte)count;
            data[7] = revision;
            BitConverter.GetBytes(1).CopyTo(data,12);
            BitConverter.GetBytes(77u).CopyTo(data,16);
            int at = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                bool wants = withDefinition != null && withDefinition[i];
                byte[] definition = null;
                int definitionLength = 0;
                if (wants && kinds[i] == CompanionsWire.KindActor && guids != null && guids[i] != null)
                {
                    definitionLength = guids[i].Length;
                    definition = new byte[definitionLength];
                    for (int c = 0; c < definitionLength; c++) definition[c] = (byte)guids[i][c];
                }
                else if (wants && (kinds[i] == CompanionsWire.KindOrbital || kinds[i] == CompanionsWire.KindOrbitalUpgrade))
                {
                    int extra = VariantLength(variants, i);
                    definitionLength = 4 + extra;
                    definition = new byte[definitionLength];
                    BitConverter.GetBytes(itemIds != null ? itemIds[i] : 0).CopyTo(definition, 0);
                    if (extra > 0)
                        for (int c = 0; c < extra; c++) definition[4 + c] = (byte)variants[i][c];
                }
                byte flags = (byte)(wants ? CompanionsWire.FlagDefinition : 0);
                at = CompanionsWire.WriteRecord(data, at, keys[i], flags, kinds[i], clips[i], frames[i], angles[i],
                    definition, definitionLength);
            }
            return data;
        }

        // kind=4 样本构造器（合法/非法都由参数决定；闸门自己去拒，不在夹具里截断）。
        // count=keys.Length；withDefinition/definitionLengths 让夹具能造"kind4 不带定义 / 长度非 12"，
        // clips/frames/angles/extraFlags 让夹具能造"保留字节非 0 / 旧 kind 上的 bit4"这类负控。
        public static byte[] BuildHoverStateForTest(int slot, byte revision, uint[] keys, int[] gunIds, int[] spriteIds,
            float[] aims, float[] relXs, float[] relYs, byte[] creatorIndexes, byte[] creatorKinds, int[] clips,
            int[] frames, int[] angles, byte[] extraFlags, bool[] withDefinition, int[] definitionLengths)
        {
            int count = keys == null ? 0 : keys.Length;
            int size = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                size += CompanionsWire.RecordHeaderSize;
                if (withDefinition == null || !withDefinition[i]) continue;
                size += definitionLengths != null ? definitionLengths[i] : CompanionsWire.HoverPoseLength;
            }
            byte[] data = new byte[size];
            data[4] = CompanionsWire.MsgState;
            data[5] = (byte)slot;
            data[6] = (byte)count;
            data[7] = revision;
            BitConverter.GetBytes(1).CopyTo(data,12);
            BitConverter.GetBytes(77u).CopyTo(data,16);
            int at = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                bool wants = withDefinition != null && withDefinition[i];
                int definitionLength = wants
                    ? (definitionLengths != null ? definitionLengths[i] : CompanionsWire.HoverPoseLength)
                    : 0;
                byte[] definition = null;
                if (wants)
                {
                    definition = new byte[definitionLength];
                    if (definitionLength == CompanionsWire.HoverPoseLength)
                        CompanionsWire.WriteHoverPose(definition, gunIds != null ? gunIds[i] : 0,
                            spriteIds != null ? spriteIds[i] : 0, aims != null ? aims[i] : 0f,
                            relXs != null ? relXs[i] : 0f, relYs != null ? relYs[i] : 0f,
                            creatorIndexes != null ? creatorIndexes[i] : (byte)0,
                            creatorKinds != null ? creatorKinds[i] : (byte)0);
                }
                byte flags = (byte)(wants ? CompanionsWire.FlagDefinition : 0);
                if (extraFlags != null) flags |= extraFlags[i];
                at = CompanionsWire.WriteRecord(data, at, keys[i], flags, CompanionsWire.KindHover,
                    clips != null ? clips[i] : 0, frames != null ? frames[i] : 0, angles != null ? angles[i] : 0,
                    definition, definitionLength);
            }
            return data;
        }

        // kind=4 记录读回（只经 TryReadRecord + HoverPose，与产品同一套判据）。
        public static bool HoverStateEntry(byte[] state, int index, out uint key, out byte flags, out int gunId,
            out int spriteId, out float aimDegrees, out float relX, out float relY, out byte creatorIndex,
            out byte creatorKind)
        {
            key = 0; flags = 0; gunId = 0; spriteId = 0; aimDegrees = 0f; relX = 0f; relY = 0f;
            creatorIndex = 0; creatorKind = 0;
            if (state == null || index < 0 || index >= state[6]) return false;
            int at = CompanionsWire.StateHeader;
            for (int i = 0; i <= index; i++)
            {
                int recordKey, defOffset, defLength, next;
                byte recordFlags, recordKind;
                int clip, frame, angle;
                if (!CompanionsWire.TryReadRecord(state, at, out recordKey, out recordFlags, out recordKind, out clip,
                        out frame, out angle, out defOffset, out defLength, out next)) return false;
                if (i != index) { at = next; continue; }
                key = unchecked((uint)recordKey);
                flags = recordFlags;
                return recordKind == CompanionsWire.KindHover
                    && CompanionsWire.HoverPose(state, defOffset, defLength, out gunId, out spriteId, out aimDegrees,
                        out relX, out relY, out creatorIndex, out creatorKind);
            }
            return false;
        }

        public static byte[] BuildEndsForTest(int slot, byte revision, uint[] keys)
        {
            byte[] data = new byte[CompanionsWire.EndsHeader + keys.Length * 4];
            data[4] = CompanionsWire.MsgEnds;
            data[5] = (byte)slot;
            data[6] = (byte)keys.Length;
            data[7] = revision;
            BitConverter.GetBytes(1).CopyTo(data,12);
            BitConverter.GetBytes(77u).CopyTo(data,16);
            for (int i = 0; i < keys.Length; i++)
                BitConverter.GetBytes(unchecked((int)keys[i])).CopyTo(data, CompanionsWire.EndsHeader + i * 4);
            return data;
        }

        // -1 = 形状不合法（夹具用它把"闸门拒绝"与"解析出的条数"分开）。
        public static int StateCount(byte[] state, byte revision)
        {
            if (!CompanionsWire.IsStateShape(state, revision)) return -1;
            return state[6];
        }

        public static bool StateEntry(byte[] state, int index, out uint key, out byte kind, out int clip, out int frame,
            out int angle, out string guid, out int itemId)
        {
            string variant;
            return StateEntry(state, index, out key, out kind, out clip, out frame, out angle, out guid, out itemId,
                out variant);
        }

        public static bool StateEntry(byte[] state, int index, out uint key, out byte kind, out int clip, out int frame,
            out int angle, out string guid, out int itemId, out string variant)
        {
            key = 0; kind = 0; clip = 0; frame = 0; angle = 0; guid = ""; itemId = 0; variant = "";
            if (state == null || index < 0 || index >= state[6]) return false;
            int at = CompanionsWire.StateHeader;
            for (int i = 0; i <= index; i++)
            {
                int recordKey, defOffset, defLength, next;
                byte flags, recordKind;
                int c, f, a;
                if (!CompanionsWire.TryReadRecord(state, at, out recordKey, out flags, out recordKind, out c, out f,
                        out a, out defOffset, out defLength, out next)) return false;
                if (i == index)
                {
                    key = unchecked((uint)recordKey);
                    kind = recordKind;
                    clip = c; frame = f; angle = a;
                    if ((flags & CompanionsWire.FlagDefinition) != 0)
                    {
                        if (recordKind == CompanionsWire.KindOrbital || recordKind == CompanionsWire.KindOrbitalUpgrade)
                            CompanionsWire.OrbitalDefinition(state, defOffset, defLength, out itemId, out variant);
                        // kind=4 的 definition 是 12B 姿态载荷，不是 ASCII 身份；读它请走 HoverStateEntry。
                        else if (recordKind != CompanionsWire.KindHover)
                        {
                            char[] characters = new char[defLength];
                            for (int n = 0; n < defLength; n++) characters[n] = (char)state[defOffset + n];
                            guid = new string(characters);
                        }
                    }
                    return true;
                }
                at = next;
            }
            return false;
        }

        public static int EndsKey(byte[] ends, int index)
        {
            if (ends == null || index < 0 || index >= ends[6]) return 0;
            return BitConverter.ToInt32(ends, CompanionsWire.EndsHeader + index * 4);
        }
    }
}
