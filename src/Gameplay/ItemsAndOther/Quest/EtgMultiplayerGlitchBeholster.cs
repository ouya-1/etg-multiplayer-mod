using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    // #83 故障宝箱双魔眼：客机复制体的故障材质补全（display-only）。
    //
    // 为什么需要：复制体是 Instantiate(prefab) 出来的，产品把除 tk2dBaseSprite /
    // PlayParticleSystemDuringBossIntro / AdditionalBraveLight 之外的 MonoBehaviour 全禁用
    // （src/EtgMultiplayerMod.cs:2474-2499），因此原生 BeholsterController.Start（:68-92）在客机
    // 永远不会运行 ⇒ 客机双魔眼没有 Glitch shader、也没有 Dungeon.IsGlitchDungeon 置位，
    // 而主机两具都有 ⇒ 用户看到的"主机故障、客机普通"。
    //
    // 只照抄原生 Start 里**表现**那三句（:72/:75/:76），逐具执行：
    //   GameManager.Instance.Dungeon.IsGlitchDungeon = true;
    //   sprite.usesOverrideMaterial = true;
    //   sprite.renderer.material.shader = ShaderCache.Acquire("Brave/Internal/Glitch");
    //
    // 为什么两具同 GUID 也独立：主机为每个 actor 分配一个 wire id（无 GUID 去重），客机按 id 各建
    // 一个 GameObject；renderer.material 取的是"这一具自己的材质实例" ⇒ 两具各自一份 Glitch 材质。
    //
    // 为什么本地不乘 GlitchWorldHealthModifier（BeholsterController.cs:32 = 1f）：客机血量上限/当前值
    // 一律由主机 0x8B/0xC2/0x70 权威下发（src/EtgMultiplayerEnemyHealth.cs:371-377/389-424），
    // 本地再乘一次就是二次施加。原生那句 SetHealthMaximum/ForceSetCurrentHealth（:73-74）在产品语义里
    // 属于"权威状态"，不由 display 路径复制。
    //
    // 边界：不新增 Harmony 钩子、不新增消息/opcode（Revision 139 不变）、不改
    // src/EtgMultiplayerBeholsterCharge.cs（主树版本为权威）、不引用旁支 wip/84-scream2。
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GlitchBeholsterTailState
        {
            public int glitchBeholsterBodies;
            public int glitchBeholsterRooms;
            public int glitchBeholsterFailures;
            public int glitchBeholsterLogged;
        }

        private readonly GlitchBeholsterTailState glitchBeholsterTailState = new GlitchBeholsterTailState();

        // 由复制体创建尾部调用：src/EtgMultiplayerMod.cs:2563（RestoreReplicaNativeVisuals 之后 1 行；
        // #93 合入 0522972 后由 sisyphus 放行，离线门报 call-site=wired；上下文见 PREREG §4.3）。
        private void RestoreReplicaGlitchBeholsterVisuals(EnemyState state)
        {
            if (!IsClient) return;
            if (state == null || state.actor == null) return;
            AIActor actor = state.actor;
            try
            {
                // 原生门禁是"这一具是不是 Beholster"+"房间名是不是 DoubleBeholsterRoom01"（:70-71）。
                BeholsterController controller = actor.GetComponent<BeholsterController>();
                RoomHandler room = controller == null ? null : ReplicaRoomForGlitch(actor);
                string roomName = room == null || room.area == null ? null : room.area.PrototypeRoomName;
                if (!GlitchBeholsterRules.ShouldApply(IsClient, controller != null, roomName)) return;

                tk2dBaseSprite sprite = actor.sprite;
                if (sprite == null || sprite.renderer == null)
                {
                    NoteGlitchBeholsterSkipped(state, "sprite");
                    return;
                }
                Shader shader = ShaderCache.Acquire(GlitchBeholsterRules.ShaderName);
                if (shader == null)
                {
                    NoteGlitchBeholsterSkipped(state, "shader");
                    return;
                }

                // :75 逐字同义。tk2dSprite.UpdateMaterial（decompiled/tk2dSprite.cs:292-330）在
                // usesOverrideMaterial == false 时会把 renderer.sharedMaterial 换回 sprite collection 的
                // 默认材质 ⇒ 不置 override 的话，换集合/重建 mesh 时 Glitch shader 会被原生覆盖。
                sprite.usesOverrideMaterial = true;

                // :76 逐字同义，但走 renderer.material（实例）而不是 sharedMaterial：
                // 同一 prefab 的两具身体各自拿到独立实例 ⇒ 任何一具的故障材质都不会串到另一具。
                Material material = sprite.renderer.material;
                if (material == null)
                {
                    NoteGlitchBeholsterSkipped(state, "material");
                    return;
                }
                material.shader = shader;

                // :72 逐字同义。整层共用一个布尔位，原生全树只有这一处赋值、也没有复位点
                // （decompiled/Dungeonator/Dungeon.cs:146 声明；读取点：GameUIBossHealthController.cs:183-191、
                //  BossCardUIController.cs:137-138、RewardPedestal.cs:232、AmmonomiconDeathPageController.cs:334）。
                // 置位后客机的 Boss 血条标签/卡片/底座/死亡页才会与主机同一套故障语义。
                GameManager manager = GameManager.Instance;
                if (manager != null && manager.Dungeon != null && !manager.Dungeon.IsGlitchDungeon)
                {
                    manager.Dungeon.IsGlitchDungeon = true;
                    glitchBeholsterTailState.glitchBeholsterRooms++;
                }

                glitchBeholsterTailState.glitchBeholsterBodies++;
                if (glitchBeholsterTailState.glitchBeholsterLogged < 8)
                {
                    glitchBeholsterTailState.glitchBeholsterLogged++;
                    LogBoth("glitch beholster replica material id=" + state.wireId + " guid=" + state.guid
                        + " sprite=" + sprite.name + " shader=" + shader.name);
                }
            }
            catch (Exception e)
            {
                NoteGlitchBeholsterSkipped(state, e.GetType().Name + " " + e.Message);
            }
        }

        private void NoteGlitchBeholsterSkipped(EnemyState state, string reason)
        {
            glitchBeholsterTailState.glitchBeholsterFailures++;
            if (glitchBeholsterTailState.glitchBeholsterFailures <= 8)
            {
                LogBoth("glitch beholster replica visual skipped: " + reason
                    + " id=" + (state == null ? 0 : state.wireId)
                    + " guid=" + (state == null || state.guid == null ? "-" : state.guid));
            }
        }

        // 复制体不跑 ConfigureOnPlacement ⇒ ParentRoom 通常为 null。这里与
        // src/EtgMultiplayerBossDeathView.cs:22-44 同口径：先 CheckInBoundsAndValid 排除"最近房间"误选，
        // 再按绝对坐标取房；拿不到就返回 null（宁可不补，也不猜房间）。
        private static RoomHandler ReplicaRoomForGlitch(AIActor actor)
        {
            RoomHandler room = actor.ParentRoom;
            if (room != null) return room;
            GameManager manager = GameManager.Instance;
            if (manager == null || manager.IsLoadingLevel || manager.Dungeon == null
                || manager.Dungeon.data == null) return null;
            Vector3 position = actor.transform.position;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
            if (!manager.Dungeon.data.CheckInBoundsAndValid(cell)) return null;
            return manager.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
        }
    }
}
