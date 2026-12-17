using System;

namespace EtgMultiplayer
{
    // #83 故障宝箱双魔眼（Glitch Beholsters）——Unity-free 纯规则，供产品与离线门共用。
    //
    // 原生真源（decompiled/BeholsterController.cs:68-92，Start）：
    //   if (base.aiActor.ParentRoom != null
    //       && base.aiActor.ParentRoom.area.PrototypeRoomName == "DoubleBeholsterRoom01")
    //   {
    //       GameManager.Instance.Dungeon.IsGlitchDungeon = true;            // :72
    //       healthHaver.SetHealthMaximum(GetMaxHealth() * 1f);              // :73-74（GlitchWorldHealthModifier = 1f）
    //       healthHaver.ForceSetCurrentHealth(GetMaxHealth());
    //       sprite.usesOverrideMaterial = true;                             // :75
    //       sprite.renderer.material.shader = ShaderCache.Acquire("Brave/Internal/Glitch"); // :76
    //   }
    //
    // 本类只承担"要不要补故障外观"的判定与两个原生字面量；**不碰血量**（上限/当前值仍由主机
    // 0x8B/0xC2/0x70 权威下发，本地再乘一次 GlitchWorldHealthModifier 会二次施加），也不碰协议。
    // 因为不引用 Unity/游戏程序集，这个文件可以用 csc -langversion:5 单独离线编译（与 JammedRules 同形）。
    public static class GlitchBeholsterRules
    {
        // 与 BeholsterController.cs:71 的字面量逐字符一致；用 Ordinal 相等（不是 Contains/前缀），
        // 避免 `DoubleBeholsterRoom02` / `etgm-glitch-control` 这类"看着像"的房名误命中。
        public const string RoomName = "DoubleBeholsterRoom01";

        // 与 BeholsterController.cs:76 的 ShaderCache.Acquire 参数逐字符一致。
        public const string ShaderName = "Brave/Internal/Glitch";

        public static bool IsGlitchRoomName(string prototypeRoomName)
        {
            // 原生用 == 判房名（序数字符串相等）；这里改用 Ordinal 比较保持同义且不受区域文化影响。
            return !string.IsNullOrEmpty(prototypeRoomName)
                && string.Equals(prototypeRoomName, RoomName, StringComparison.Ordinal);
        }

        public static bool ShouldApply(bool isClient, bool hasBeholsterController, string prototypeRoomName)
        {
            // 只补客机复制体：
            //   * 主机上原生 Start 自己已经做过（BeholsterController.cs:68-92）；
            //   * 复制体的 BeholsterController 被产品整段禁用（src/EtgMultiplayerMod.cs:2474-2499），
            //     原生 Start 永远不会替复制体执行 ⇒ 客机必须自己补；
            //   * 非 Beholster 的复制体即便落在同名房（正常流程不可能）也不碰。
            return isClient && hasBeholsterController && IsGlitchRoomName(prototypeRoomName);
        }
    }
}
