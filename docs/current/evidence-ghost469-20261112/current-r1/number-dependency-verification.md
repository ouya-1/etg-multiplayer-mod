# NumberTwo缺依赖核验

`verify-ghost469-number-dependency`独立Opus：8/8调查calls、4/4源码，无shell/修改/执行。`confirmed`仅六条编译错误归因，修后未跑、不记pass。

候选`3a1ad09a`身份/clean与此后docs-only由checker/main交接；原result与sourceHead同候选。`tests/NumberTwoTests.cs:99`fake CoopLife只有deaths/downed，没有revival或CoopRevivalKind；128–145 Configure也不设revival。runner19–44从Lifecycle抽CoopSlotConnected/IsCoopDown/CoopTeamWiped，85–89只编生成fixture+NumberTwo产品，不含Lifecycle类型和HeroSacrifice枚举。

`src/EtgMultiplayerLifecycle.cs:80–87`已有CoopLife.revival，415–418三次读取并比较Chest/ChestImmediate/Boss，恰映射生成162/163。`src/EtgMultiplayerHeroSacrifice.cs:11–19`为namespace级internal enum CoopRevivalKind:byte，Ordinary0/FriendshipCookie1/HeroSacrifice2/Chest3/ChestImmediate4/Boss5。主控diff183–217只改hook/HUD，不改三被切方法或依赖声明；错误不是模板拼接或本次ghost产品造成。

raw20–22保3×CS1061+3×CS0103；result247–286为compile1/testExit与检查数null，289–294生成源已清/EXE不存在。完整458源compiler0/0diag/100warning来自同轮builder，不以切片失败说产品全编译失败。

最小修正建议：只在NumberTwoTests.cs补镜像byte枚举六成员与fake CoopLife.revival。Ordinary仍默认0，不能把Chest设为0；保Configure/所有断言/runner/产品。修后需新TEMP目录重新执行本条回归。实机未验，旧失败不改写。
