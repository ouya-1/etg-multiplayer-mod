using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-25②（玩家 6 种 meter：燃烧/中毒/诅咒/潜行/石化/愤怒）：采集 + 上线 + 他人视图表现。
    //
    // **本项是表现级的**：收不到只是"看不到火/看不到石头色"，机制后果仍由既有通道负责
    // （落血走每槽位生命上报、Curse 走 vitals 偏移 2、潜行/石化/愤怒是使用者自身状态）。
    // 所以这里**绝不**把 meter 当判定用（"meter ≥ 阈值 ⇒ 能否被抓/判死"那一类会让 J3 从否
    // 变成是，必须回到机制层重评并升版）。
    //
    // 载体：vitals 核心记录的偏移 3（`MeterWire.StatusOffsetInCore`，见
    // `src/EtgMultiplayerMeterWire.cs`）⇒ 0 新消息、0 升版、长度不变，旧包读作 0。
    //
    // 6 种 meter 各自的处理（逐个的依据都在注释里）：
    //   燃烧      bit0 ← `IsOnFire || CurrentFireMeterValue > 0`；表现在**本端已有两条通道**：
    //             协议 46 的 `_FlatColor`（原生的火色就是写在这个平色通道上，
    //             `src/EtgMultiplayerWeapons.cs:45-55,163-233` + `EtgMultiplayerMod.cs:3500-3520`）
    //             与**本模块新增**的火星/火苗爆发（原生 `GameActorFireEffect.EffectTick`，
    //             `decompiled/GameActorFireEffect.cs:74-114`）。身上那两种"火 sprite"这个构建里
    //             从没出现过（连权威端自己也是 0，`src/EtgMultiplayerEnemyStatus.cs:534-543`
    //             记的正是这条实测），所以接收端也**不建**它们。
    //   中毒      bit1 ← `CurrentPoisonMeterValue > 0`；表现=绿色叠加（协议 46 的 `_OverrideColor`，
    //             原生就是 `Color.Lerp(a, green, meter)`，`decompiled/PlayerController.cs:2194-2201`）。
    //             原生玩家中毒**没有** OverheadVFX 这一路（那一份是敌人身上的 `VFX_Poison_Status`），
    //             所以接收端不多放对象（"画面必须与权威端看得见的东西一致"）。
    //   诅咒罐    bit2 ← `CurrentCurseMeterValue > 0`（**不是** Curse 属性本身；罐子按
//             `decompiled/CursePotController.cs:117-121` 灌满并 +1 Curse）。表现=黑色叠加，
    //             原生 `Color.Lerp(a, black, meter)`（`decompiled/PlayerController.cs:2202-2206`），
    //             同样由协议 46 的 `_OverrideColor` 承载。
    //   潜行      已在线（`FlagStealthed = 0x04`，`src/EtgMultiplayerMod.cs:110,4519`）⇒ **不重复占位**
    //             （设计包 §2.2 的裁定），本模块只在表现计数里报告它。
    //   石化      bit3 ← `CurrentStoneGunTimer > 0`。**锚点核实**（设计包标"未查到"的那个）：
    //             `PlayerController.CurrentStoneGunTimer`（`decompiled/PlayerController.cs:174`）
    //             是玩家身上的"石头"计时器：它**挡攻击**（`m_CanAttack` `:828`、开火 `:1604`），
    //             每帧递减并把身体染成石头色 `new Color(0.4f,0.4f,0.33f, …)`（`:2207-2211`），
    //             写入方是 Meduzi 石眼（`decompiled/MeduziStoneEyesBehavior.cs:91`，`stoneDuration=3f`）、
    //             巨石龙（`DraGunBoulderController.cs:73`）与挑战词条冲击波
    //             （`FloorShockwaveChallengeModifier.cs:109`）。全库 `grep -ri petrif decompiled/*.cs`
    //             零命中 ⇒ 这就是本构建里"石化"的唯一玩家端状态。表现=石头色，同样走协议 46 的
    //             `_FlatColor`（原生就是 `ChangeFlatColorOverride`），接收端不另建对象。
    //   愤怒      bit4 ← `RagePassiveItem.m_isRaged`（私有实例字段，`decompiled/RagePassiveItem.cs:14,50,97`，
    //             反射取源）。表现=红色平色（`flatColorOverride = (0.5,0,0,0.75)`，`RagePassiveItem.cs:8`
    //             → `baseFlatColorOverride` → `_FlatColor`，协议 46 已承载）**加上本模块新增的**
    //             黑烟爆发（原生 `RagePassiveItem.cs:81-86`：`dt*40/s`、`BLACK_PHANTOM_SMOKE`、
    //             方向 up、速度 90、寿命 0.5s）。那个 `OverheadVFX` 是**物品实例**上的 prefab 引用，
    //             接收端解析不到 ⇒ 不造替代物。
    //
    // 结论：这 6 项里"颜色"这一层在协议 46 里**已经**是逐帧镜像的（比 1 个 bit 更高保真），
    // 本模块补的是(1) 状态位本身（诊断/HUD/未来挂点）、(2) 原生确实存在但镜像端缺的那两股爆发。
    public partial class EtgMultiplayerPlugin
    {
        private readonly MeterTable meterTable = new MeterTable(MaxPeers);
        private readonly List<int> meterSlotsScratch = new List<int>();
        private readonly Dictionary<int, MeterSparkState> meterSparks = new Dictionary<int, MeterSparkState>();

        private byte meterLastBits;
        private long meterReads, meterCollectFailed, meterUpdates, meterBursts, meterVfxMissing;
        private long meterPresentFrames, meterPresentSlots;

        // 每个槽位的爆发计数器（与实体侧的 `EnemyStatusVfx` 同一个套路：登记表比"每帧重建"便宜，
        // 而且状态清了就要把条目收掉）。
        private sealed class MeterSparkState
        {
            public float embers;
            public float flames;
            public float rage;
            // 头顶愤怒脸谱（#519）。原生只有持有 353 的那台机器会造它
            //（`decompiled/RagePassiveItem.cs:36-38`），所以镜像端要自己建一份同 prefab 的。
            public GameObject rageVfx;
            // 脸谱剩余存活秒数：原生 `m_elapsed > 1f` 就播退场（`:79-84`），
            // 不是跟满 `Duration = 5`。
            public float rageFaceIdle;
        }

        private static FieldInfo rageFlagField;

        // 本机自己那名玩家的 meter 位。读不到就返回**上一次**的位（保持最后一次已知状态），
        // 不制造"状态清了"的假事件——这是表现层，宁可少显示一次也不能造事件。
        private byte CollectLocalMeterBits()
        {
            try
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                if (player == null) { meterCollectFailed++; return meterLastBits; }
                byte bits = 0;
                // 燃烧：布尔口与 meter 都要看——原生火焰 VFX 挂在 `IsOnFire` 上
                // （`decompiled/PlayerController.cs:663-690`），红色叠加挂在 meter 上（`:2167-2190`）。
                if (player.IsOnFire || player.CurrentFireMeterValue > 0f) bits |= MeterWire.Fire;
                if (player.CurrentPoisonMeterValue > 0f) bits |= MeterWire.Poison;
                if (player.CurrentCurseMeterValue > 0f) bits |= MeterWire.CurseAura;
                if (player.CurrentStoneGunTimer > 0f) bits |= MeterWire.Petrified;
                if (LocalRageActive(player)) bits |= MeterWire.Rage;
                bits = MeterWire.Mask(bits);
                meterLastBits = bits;
                meterReads++;
                return bits;
            }
            catch (Exception)
            {
                meterCollectFailed++;
                return meterLastBits;
            }
        }

        // 愤怒：`RagePassiveItem.m_isRaged` 是私有实例字段，只在**使用者自己那台机器**的背包里
        // 存在 ⇒ 采集端必须触到那个实例（反射，同族做法在 mod 里已有大量先例）。
        // 单独一个方法：即便将来某个构建里没有这个类型，也只有这一位退化成"读不到"，
        // 其余四位的采集不受影响。
        private static bool LocalRageActive(PlayerController player)
        {
            try
            {
                if (player.passiveItems == null) return false;
                if (rageFlagField == null)
                    rageFlagField = typeof(RagePassiveItem).GetField("m_isRaged",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                if (rageFlagField == null) return false;
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    RagePassiveItem rage = player.passiveItems[i] as RagePassiveItem;
                    if (rage == null) continue;
                    object value = rageFlagField.GetValue(rage);
                    if (value is bool && (bool)value) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        // 主机侧权威表 / 客户端侧镜像表的唯一写入口（形态与 `NotePlayerCurse` 相同）。
        private void NotePlayerMeters(int slot, byte bits)
        {
            if (meterTable.Set(slot, bits)) meterUpdates++;
        }

        // 他人视图：只有**原生确实看得见、而镜像端缺**的两股爆发要自己发。位置取 vitals 通道里
        // 那一槽的命中盒（`hitboxOffset/hitboxSize` 随生命一起上来的），所以爆发落在与射手
        // 自己屏幕上同一个身体范围里。
        private void TickMeterPresentation(float dt)
        {
            if (dt <= 0f || !sessionStarted) return;
            meterPresentFrames++;
            meterSlotsScratch.Clear();
            meterTable.CopySlots(meterSlotsScratch);
            int shader = ShaderQualityValue();
            bool shaderHigh = shader == 2;                       // HIGH（原生火星的闸门）
            bool shaderAboveVeryLow = shader != 0 && shader != 3; // 原生黑烟的闸门
            for (int s = 0; s < meterSlotsScratch.Count; s++)
            {
                int slot = meterSlotsScratch[s];
                byte bits = meterTable.BitsFor(slot);
                MeterSparkState state;
                if (bits == 0)
                {
                    if (meterSparks.TryGetValue(slot, out state)) DespawnRageFace(state);
                    meterSparks.Remove(slot);
                    continue;
                }
                GameObject ghost;
                PlayerVitals vitals;
                if (!ghosts.TryGetValue(slot, out ghost) || ghost == null
                    || !playerVitals.TryGetValue(slot, out vitals) || vitals == null)
                {
                    if (meterSparks.TryGetValue(slot, out state)) DespawnRageFace(state);
                    meterSparks.Remove(slot);
                    continue;
                }
                if (!meterSparks.TryGetValue(slot, out state))
                {
                    state = new MeterSparkState();
                    meterSparks[slot] = state;
                }
                meterPresentSlots++;
                if ((bits & MeterWire.Fire) != 0)
                    EmitBurningSparks(state, ghost.transform.position, vitals, dt, shaderHigh);
                if ((bits & MeterWire.Rage) != 0)
                {
                    if (PresentationFor(slot).visible)
                        EmitRageSparks(state, ghost.transform.position, vitals, dt, shaderAboveVeryLow);
                    // 脸谱不跟满整个 Rage。原生 `HandleRage` 的循环里 `m_elapsed > 1f` 就
                    // `PlayAndDestroyObject("rage_face_vfx_out")` 并把引用置空
                    //（`decompiled/RagePassiveItem.cs:79-84`），而 Rage 本身持续 `Duration = 5`。
                    // 原生另有「再次受伤时 `m_elapsed = 0` 并把已置空的实例重建」（`:34-41`）——
                    // 镜像端只收到 bit4、收不到逐个受伤事件，所以只能做到「出现 1 秒后退场」。
                    if (state.rageVfx == null && state.rageFaceIdle <= 0f)
                    {
                        state.rageVfx = SpawnRageFace(ghost, BodySpriteFor(slot, ghost));
                        if (state.rageVfx != null) state.rageFaceIdle = 1f;
                    }
                    else if (state.rageVfx != null && (state.rageFaceIdle -= dt) <= 0f)
                    {
                        DespawnRageFace(state);
                    }
                }
                else if (state.rageVfx != null)
                {
                    DespawnRageFace(state);
                }
            }
        }

        private static int ShaderQualityValue()
        {
            try
            {
                return GameManager.Options == null ? 0 : (int)GameManager.Options.ShaderQuality;
            }
            catch (Exception) { return 0; }
        }

        // 原生 `GameActorFireEffect.EffectTick`（`decompiled/GameActorFireEffect.cs:74-114`）的原样复刻：
        //   * 火星 `EMBERS_SWIRLING`：30/秒，只在 HIGH 下发；
        //   * 火苗 `STRAIGHT_UP_FIRE`（绿火 `STRAIGHT_UP_GREEN_FIRE`）：
        //     `round(flameNumPerSquareUnit * 0.5 * min(30, 面积))`/秒，方向/速度都是 0。
        // 只调用 `GlobalSparksDoer`，不碰 `HealthHaver` ⇒ 不产生任何伤害或点燃判定。
        private void EmitBurningSparks(MeterSparkState state, Vector3 position, PlayerVitals vitals,
            float dt, bool shaderHigh)
        {
            Vector2 center = (Vector2)position + vitals.hitboxOffset;
            Vector2 half = vitals.hitboxSize * 0.5f;
            Vector2 bottomLeft = center - half;
            Vector2 topRight = center + half;
            if (shaderHigh)
            {
                state.embers += 30f * dt;
                if (state.embers > 1f)
                {
                    int count = Mathf.FloorToInt(state.embers);
                    state.embers -= count;
                    try
                    {
                        GlobalSparksDoer.DoRandomParticleBurst(count, bottomLeft, topRight,
                            new Vector3(1f, 1f, 0f), 120f, 0.75f, null, null, null,
                            GlobalSparksDoer.SparksType.EMBERS_SWIRLING);
                        meterBursts++;
                    }
                    catch (Exception) { meterVfxMissing++; }
                }
            }
            GameActorFireEffect fire = null;
            try
            {
                // 火的速率参数取自本端自己的 goop 定义表里那个 fire 效果（定义表是 R4 同步过来的，
                // 四端拿到同一份数据）；解析不到就只发火星、把缺口计数——不猜预制体、不编速率。
                GameActorEffect effect = StatusEffectFor("fire");
                fire = effect as GameActorFireEffect;
            }
            catch (Exception) { fire = null; }
            if (fire == null) { meterVfxMissing++; return; }
            int perSecond = Mathf.RoundToInt((float)fire.flameNumPerSquareUnit * 0.5f
                * Mathf.Min(30f, Mathf.Min(vitals.hitboxSize.x * vitals.hitboxSize.y)));
            state.flames += dt * (float)perSecond;
            if (state.flames <= 1f) return;
            int flames = Mathf.FloorToInt(state.flames);
            state.flames -= flames;
            Vector2 min = bottomLeft + Vector2.Min(half * 0.15f, new Vector2(0.25f, 0.25f));
            Vector2 max = topRight - Vector2.Min(half * 0.15f, new Vector2(0.25f, 0.25f));
            max.y -= Mathf.Min(half.y * 0.1f, 0.1f);
            try
            {
                GlobalSparksDoer.DoRandomParticleBurst(flames, min, max, Vector3.zero, 0f, 0f,
                    null, null, null, fire.IsGreenFire
                        ? GlobalSparksDoer.SparksType.STRAIGHT_UP_GREEN_FIRE
                        : GlobalSparksDoer.SparksType.STRAIGHT_UP_FIRE);
                meterBursts++;
            }
            catch (Exception) { meterVfxMissing++; }
        }

        // 原生退场不是直接销毁：`instanceVFX.GetComponent<tk2dSpriteAnimator>()
        // .PlayAndDestroyObject("rage_face_vfx_out")`（`decompiled/RagePassiveItem.cs:81-83`）。
        // 客机上那份是纯绘图对象（`SpawnVFX` + `HeightOffGround`），照同一条退场剪辑播完即销毁。
        private static void DespawnRageFace(MeterSparkState state)
        {
            if (state.rageVfx == null) { state.rageFaceIdle = 0f; return; }
            tk2dSpriteAnimator animator = state.rageVfx.GetComponent<tk2dSpriteAnimator>();
            if (animator != null) animator.PlayAndDestroyObject("rage_face_vfx_out");
            else UnityEngine.Object.Destroy(state.rageVfx);
            state.rageVfx = null;
            state.rageFaceIdle = 0f;
        }

        // 原生 `RagePassiveItem.HandleReceivedDamage`（`decompiled/RagePassiveItem.cs:36-38`）
        // 用 `m_player.PlayEffectOnActor(OverheadVFX, (0,1.375,0), attached:true, alreadyMiddleCenter:true)`
        // 造头顶脸谱。那份 prefab 在数据库里可取（`GetById(353) as RagePassiveItem`，
        // 运行时读到的名字是 `VFX_Rage`）。
        //
        // 这里不能直接调 `PlayEffectOnActor`：ghost 是剥了逻辑的视觉体
        //（`MakeGhost` 销毁所有 `MonoBehaviour`），没有 `GameActor`。所以照
        // `decompiled/GameActor.cs:920-944` 的 `attached:true` 分支做同样三件事：
        // `SpawnVFX` → 按 `sprite.WorldCenter + offset` 定位 → 挂到身体 sprite 上。
        private static GameObject SpawnRageFace(GameObject ghost, tk2dBaseSprite body)
        {
            if (ghost == null || body == null) return null;
            RagePassiveItem rage = null;
            try { rage = PickupObjectDatabase.GetById(353) as RagePassiveItem; } catch (Exception) { }
            if (rage == null || rage.OverheadVFX == null) return null;
            try
            {
                GameObject face = SpawnManager.SpawnVFX(rage.OverheadVFX);
                tk2dBaseSprite sprite = face.GetComponent<tk2dBaseSprite>();
                sprite.transform.position = body.WorldCenter.ToVector3ZUp() + new Vector3(0f, 1.375f, 0f);
                face.transform.parent = ghost.transform;
                sprite.HeightOffGround = 0.2f;
                body.AttachRenderer(sprite);
                return face;
            }
            catch (Exception) { return null; }
        }

        // 原生 `RagePassiveItem.HandleRage` 的那条循环（`decompiled/RagePassiveItem.cs:81-86`）：
        // `particleCounter += dt*40`，爆发 `BLACK_PHANTOM_SMOKE`、方向 up、速度 90、寿命 0.5，
        // 喷射范围是身体矩形的左下/右上。
        private void EmitRageSparks(MeterSparkState state, Vector3 position, PlayerVitals vitals,
            float dt, bool shaderAboveVeryLow)
        {
            if (!shaderAboveVeryLow) return;
            state.rage += dt * 40f;
            if (state.rage <= 1f) return;
            int count = Mathf.FloorToInt(state.rage);
            state.rage -= count;
            Vector2 center = (Vector2)position + vitals.hitboxOffset;
            Vector2 half = vitals.hitboxSize * 0.5f;
            try
            {
                GlobalSparksDoer.DoRandomParticleBurst(count, center - half, center + half,
                    Vector3.up, 90f, 0.5f, null, null, null,
                    GlobalSparksDoer.SparksType.BLACK_PHANTOM_SMOKE);
                meterBursts++;
            }
            catch (Exception) { meterVfxMissing++; }
        }

        private void ResetMeterSession()
        {
            foreach (MeterSparkState state in meterSparks.Values)
                if (state.rageVfx != null) DespawnRageFace(state);
            meterTable.Clear();
            meterSparks.Clear();
            meterLastBits = 0;
            meterReads = meterUpdates = meterBursts = meterVfxMissing = 0;
            meterPresentFrames = meterPresentSlots = 0;
        }

        // 诊断行（夹具抓取）：每槽位 5 个状态的字符位 + 计数。`F-C--` = 火与诅咒罐。
        private string DescribeMeterAuthority()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(meterTable.Describe());
            sb.Append(":upd").Append(meterUpdates).Append(":read").Append(meterReads)
                .Append(":readFail").Append(meterCollectFailed).Append(":burst").Append(meterBursts)
                .Append(":vfxMissing").Append(meterVfxMissing).Append(":slots").Append(meterPresentSlots)
                .Append(":frames").Append(meterPresentFrames);
            int stealth = 0;
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
                if (pair.Value != null && pair.Value.remoteStealthed) stealth++;
            sb.Append(":stealthSlots").Append(stealth);
            return sb.ToString();
        }

        // ---------------------------------------------------------------------------------------
        // 离线自检入口（`build/probe-stats-*` 反射驱动；**产品行为零改动**）。
        // ---------------------------------------------------------------------------------------

        // 从**产品自己那条上报路径**产出的字节里取状态位并落进权威表：偏移用的是
        // `MeterWire.StatusOffsetInCore`（与 `WriteVitalsCore`/`ReadVitalsCore` 同一个常量），
        // 所以"写进去的那一位"和"读出来的那一位"不可能各写一个 3。
        public string MeterAuthorityForTest(int slot, byte[] reportPacket)
        {
            if (reportPacket == null || reportPacket.Length < 8 + MeterWire.StatusOffsetInCore + 1) return "";
            byte raw = reportPacket[8 + MeterWire.StatusOffsetInCore];
            NotePlayerMeters(slot, raw);
            return DescribeMeterAuthority();
        }

        public string MeterAuthorityForTest()
        {
            return DescribeMeterAuthority();
        }

        // 位表本体（夹具不必自己写一份掩码）。
        public bool MeterBitForTest(int position)
        {
            return MeterWire.BitAt(position) != 0;
        }
    }
}
