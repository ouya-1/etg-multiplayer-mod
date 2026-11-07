using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

internal static class BabyDragunCaptureTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        Console.Error.WriteLine("FAIL " + name);
        Environment.Exit(1);
    }

    private static BabyDragunController Baby(int itemId, int segments)
    {
        GameObject prefab = ItemPrefab(itemId, segments);
        BabyDragunController controller = new BabyDragunController();
        GameObject body = new GameObject("baby");
        controller.gameObject = body;
        controller.transform = body.transform;
        body.components.Add(controller);
        PlayerOrbital orbital = controller.gameObject.AddComponent<PlayerOrbital>();
        orbital.SourceItem = new PlayerOrbitalItem { PickupObjectId = itemId };
        PlayerController owner = new PlayerController { IsPrimaryPlayer = true };
        orbital.Owner = owner;
        for (int index = 0; index < segments; index++)
        {
            GameObject segment = new GameObject("segment");
            tk2dSprite sprite = segment.AddComponent<tk2dSprite>();
            sprite.Collection = new tk2dSpriteCollectionData();
            sprite.spriteId = 200 + index;
            sprite.HeightOffGround = 1f + index;
            controller.Segments.Add(segment.transform);
        }
        AIAnimator head = new AIAnimator();
        GameObject headObject = new GameObject("head");
        head.gameObject = headObject;
        head.transform = headObject.transform;
        headObject.components.Add(head);
        head.sprite = head.gameObject.AddComponent<tk2dSprite>();
        head.sprite.Collection = new tk2dSpriteCollectionData();
        head.sprite.spriteId = 100;
        head.sprite.gameObject.AddComponent<MeshRenderer>();
        controller.HeadAnimator = head;
        return controller;
    }

    private static GameObject ItemPrefab(int itemId, int segments)
    {
        BabyDragunController controller = new BabyDragunController();
        GameObject prefabObject = new GameObject("prefab");
        controller.gameObject = prefabObject;
        controller.transform = prefabObject.transform;
        prefabObject.components.Add(controller);
        PlayerOrbital orbital = controller.gameObject.AddComponent<PlayerOrbital>();
        AIAnimator head = new AIAnimator();
        GameObject headObject = new GameObject("prefabHead");
        head.gameObject = headObject;
        head.transform = headObject.transform;
        headObject.components.Add(head);
        head.sprite = head.gameObject.AddComponent<tk2dSprite>();
        head.sprite.Collection = new tk2dSpriteCollectionData();
        head.sprite.spriteId = 99;
        head.sprite.gameObject.AddComponent<MeshRenderer>();
        controller.HeadAnimator = head;
        for (int index = 0; index < segments; index++)
        {
            GameObject segment = new GameObject("prefabSegment");
            tk2dSprite sprite = segment.AddComponent<tk2dSprite>();
            sprite.Collection = new tk2dSpriteCollectionData();
            sprite.spriteId = 150 + index;
            segment.AddComponent<MeshRenderer>();
            controller.Segments.Add(segment.transform);
        }
        PlayerOrbitalItem item = new PlayerOrbitalItem { PickupObjectId = itemId, OrbitalPrefab = orbital };
        PickupObjectDatabase.Items[itemId] = item;
        return controller.gameObject;
    }

    private static EtgMultiplayerPlugin Host(int itemId, uint key, out BabyDragunController baby)
    {
        GameManager.Instance = new GameManager();
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        baby = Baby(itemId, 20);
        plugin.AddLocal(key, itemId, baby.GetComponent<PlayerOrbital>());
        DraGunController parent = new DraGunController();
        GameObject parentObject = new GameObject("dragun");
        parent.gameObject = parentObject;
        parent.transform = parentObject.transform;
        parent.aiActor = new AIActor();
        parentObject.components.Add(parent);
        baby.Parent = parent;
        return plugin;
    }

    public static int Main()
    {
        int item = 450;
        Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
        BabyDragunController baby;
        EtgMultiplayerPlugin host = Host(item, 7, out baby);
        host.MakeRoom(GameManager.Instance, room);
        host.SetRoom(baby, room);
        host.TestCapture(baby);
        host.TestRegister(baby);
        Check(host.HostInstance != 0 && host.HostCompanion == 7, "host conversion identity");
        Check(host.Removed(7) && host.LocalCount == 0, "old companion key retired");
        Check(host.Packets.Count == 2 && host.Packets[0][5] == BabyDragunWire.KindBirth
            && host.Packets[1][5] == BabyDragunWire.KindPose, "birth then pose");
        Check(BabyDragunWire.Valid(host.Packets[0], BabyDragunWire.Revision)
            && BabyDragunWire.Valid(host.Packets[1], BabyDragunWire.Revision), "host packets valid");
        Check(host.Packets[1][6] == 21, "one head and twenty segments");
        int poseCount = host.Packets.Count;
        host.TestTick();
        Check(host.Packets.Count == poseCount, "pose cadence");

        BabyDragunController stagedBaby;
        EtgMultiplayerPlugin staged = Host(item, 15, out stagedBaby);
        staged.MakeRoom(GameManager.Instance, room);
        staged.SetRoom(stagedBaby, room);
        DraGunController stagedParent = stagedBaby.Parent;
        stagedBaby.Parent = null;
        staged.TestCapture(stagedBaby);
        Check(staged.HostInstance == 0, "capture waits for the native parent assignment");
        stagedBaby.Parent = stagedParent;
        staged.TestRegister(stagedBaby);
        Check(staged.HostInstance != 0 && staged.Packets.Count == 2
            && staged.Packets[0][5] == BabyDragunWire.KindBirth, "register reads the parent assigned by BecomeEnemy");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        client.SetClient(true, 0);
        client.MakeRoom(GameManager.Instance, room);
        GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = room };
        client.AddProxy(0, 7);
        client.TestHandle(host.Packets[0]);
        Check(!client.HasProxy(0, 7), "birth retires owner slot proxy");
        Check(client.ClientSprites == 21, "client pure sprite set");
        Check(client.ClientPureSpritesOnly, "client view has no native gameplay components");
        Check(client.ClientOwner == 0, "client owner slot");
        EtgMultiplayerPlugin slotTwo = new EtgMultiplayerPlugin();
        slotTwo.SetClient(true, 2);
        slotTwo.MakeRoom(GameManager.Instance, room);
        slotTwo.AddProxy(2, 7);
        byte[] slotTwoBirth = BabyDragunWire.BuildBirth(2, 91, 7, item, 20, 0, 0, 2, BabyDragunWire.Revision);
        slotTwo.TestHandle(slotTwoBirth);
        Check(slotTwo.ClientOwner == 2 && !slotTwo.HasProxy(2, 7), "owner slot carried");
        byte[] pose = host.Packets[1];
        client.TestHandle(pose);
        Check(client.ClientSequence == BitConverter.ToUInt32(pose, 8), "pose sequence applied");
        Check(!client.ClientHidden && client.ClientRoot.activeSelf, "first pose shows same-room view");
        Check(client.ClientDepthUpdates == 0, "consumed depth is not recomputed");
        client.MoveBabyHead(-9999f, -9999f);
        client.TestTick();
        Check(client.ClientRoot != null && !client.ClientHidden, "head outside dungeon cells does not hide");
        client.TestTick();
        Check(!client.ClientHidden, "same room keeps view visible");
        Dungeonator.RoomHandler otherRoom = new Dungeonator.RoomHandler();
        otherRoom.area.basePosition = new IntVector2(40, 40);
        otherRoom.area.dimensions = new IntVector2(10, 10);
        GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = otherRoom };
        client.TestTick();
        Check(client.ClientHidden && !client.ClientRoot.activeSelf && client.ClientRoot != null,
            "other room hides without destroying");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
        client.TestTick();
        Check(!client.ClientHidden && client.ClientRoot.activeSelf, "returning room shows view");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
        ((Dungeonator.RoomHandler)GameManager.Instance.PrimaryPlayer.CurrentRoom).area.basePosition =
            new IntVector2(room.area.basePosition.x, room.area.basePosition.y);
        client.TestTick();
        Check(!client.ClientHidden && client.ClientRoot.activeSelf,
            "room identity uses the same base cell without a position lookup");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
        byte[] stale = (byte[])pose.Clone();
        BitConverter.GetBytes(BitConverter.ToUInt32(pose, 8) - 1).CopyTo(stale, 8);
        uint before = client.ClientSequence;
        client.TestHandle(stale);
        Check(client.ClientSequence == before, "stale pose ignored");
        byte[] wrongSlot = (byte[])pose.Clone();
        wrongSlot[BabyDragunWire.OwnerSlotOffset] = 2;
        client.TestHandle(wrongSlot);
        Check(client.ClientSequence == before, "foreign owner ignored");

        byte[] terminal = BabyDragunWire.BuildTerminal(BitConverter.ToUInt32(pose, 8) + 1,
            BitConverter.ToUInt32(pose, 12), 7, 0, BabyDragunWire.Revision);
        client.TestHandle(terminal);
        Check(client.ClientRoot == null, "terminal destroys view");

        EtgMultiplayerPlugin otherSlot = new EtgMultiplayerPlugin();
        otherSlot.SetClient(true, 1);
        otherSlot.MakeRoom(GameManager.Instance, room);
        otherSlot.AddProxy(1, 7);
        otherSlot.TestHandle(host.Packets[0]);
        Check(otherSlot.HasProxy(1, 7), "owner slot proxy isolation");

        GameManager.Instance = new GameManager();
        EtgMultiplayerPlugin noSource = new EtgMultiplayerPlugin();
        noSource.MakeRoom(GameManager.Instance, room);
        baby = Baby(0, 20);
        DraGunController noSourceParent = new DraGunController();
        GameObject noSourceParentObject = new GameObject("noSourceParent");
        noSourceParent.gameObject = noSourceParentObject;
        noSourceParent.transform = noSourceParentObject.transform;
        noSourceParent.aiActor = new AIActor();
        noSourceParent.aiActor.ParentRoom = room;
        noSourceParentObject.components.Add(noSourceParent);
        baby.Parent = noSourceParent;
        baby.GetComponent<PlayerOrbital>().SourceItem = null;
        noSource.SetRoom(baby, room);
        noSource.TestCapture(baby);
        noSource.TestRegister(baby);
        Check(noSource.Packets.Count == 0 && noSource.HostInstance == 0, "missing item id is explicit");

        EtgMultiplayerPlugin missingKey = Host(item, 0, out baby);
        missingKey.MakeRoom(GameManager.Instance, room);
        missingKey.SetRoom(baby, room);
        missingKey.TestCapture(baby);
        missingKey.TestRegister(baby);
        Check(missingKey.Packets.Count == 0 && missingKey.HostInstance == 0, "missing companion key is explicit");

        GameManager.Instance = new GameManager();
        EtgMultiplayerPlugin parentMissing = new EtgMultiplayerPlugin();
        baby = Baby(item, 20);
        parentMissing.AddLocal(14, item, baby.GetComponent<PlayerOrbital>());
        parentMissing.MakeRoom(GameManager.Instance, room);
        parentMissing.TestCapture(baby);
        parentMissing.TestRegister(baby);
        Check(parentMissing.Packets.Count == 0 && parentMissing.HostInstance == 0,
            "missing parent boss room is explicit");

        EtgMultiplayerPlugin sourceLess = new EtgMultiplayerPlugin();
        GameManager.Instance = new GameManager();
        baby = Baby(item, 20);
        DraGunController sourceLessParent = new DraGunController();
        GameObject sourceLessParentObject = new GameObject("sourceLessParent");
        sourceLessParent.gameObject = sourceLessParentObject;
        sourceLessParent.transform = sourceLessParentObject.transform;
        sourceLessParent.aiActor = new AIActor();
        sourceLessParent.aiActor.ParentRoom = room;
        sourceLessParentObject.components.Add(sourceLessParent);
        baby.Parent = sourceLessParent;
        PlayerOrbital sourceLessOrbital = baby.GetComponent<PlayerOrbital>();
        sourceLessOrbital.SourceItem = null;
        sourceLess.MakeRoom(GameManager.Instance, room);
        sourceLess.SetRoom(baby, room);
        sourceLess.AddLocal(11, item, sourceLessOrbital);
        sourceLess.TestCapture(baby);
        sourceLess.TestRegister(baby);
        Check(sourceLess.HostCompanion == 11 && sourceLess.HostInstance != 0,
            "source-less entry supplies the real companion key and item id");

        GameManager.Instance = new GameManager();
        EtgMultiplayerPlugin namedOwner = new EtgMultiplayerPlugin();
        baby = Baby(item, 20);
        DraGunController namedParent = new DraGunController();
        GameObject namedParentObject = new GameObject("namedParent");
        namedParent.gameObject = namedParentObject;
        namedParent.transform = namedParentObject.transform;
        namedParent.aiActor = new AIActor();
        namedParent.aiActor.ParentRoom = room;
        namedParentObject.components.Add(namedParent);
        baby.Parent = namedParent;
        baby.GetComponent<PlayerOrbital>().Owner = new PlayerController
            { IsPrimaryPlayer = false, characterIdentity = PlayableCharacters.Convict };
        namedOwner.MakeRoom(GameManager.Instance, room);
        namedOwner.AddLocal(13, item, baby.GetComponent<PlayerOrbital>());
        namedOwner.SetRoom(baby, room);
        namedOwner.TestCapture(baby);
        namedOwner.TestRegister(baby);
        Check(namedOwner.HostOwner == 0 && namedOwner.HostInstance != 0,
            "capture uses the real companion owner slot");

        // 已提升的远端proxy进入真实runtime的capture/register；预制体创建与原生Start由游戏窗验证。
        GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { CurrentRoom = room } };
        EtgMultiplayerPlugin remoteHost = new EtgMultiplayerPlugin();
        remoteHost.MakeRoom(GameManager.Instance, room);
        BabyDragunController remoteBaby = Baby(735, 20);
        remoteBaby.Parent = new DraGunController { aiActor = new AIActor { ParentRoom = room } };
        PlayerOrbital remoteOrbital = remoteBaby.GetComponent<PlayerOrbital>();
        remoteOrbital.SourceItem = null;
        remoteOrbital.Owner = null;
        remoteHost.AddNativeProxy(1, 17, 735, remoteBaby);
        remoteHost.TestCapture(remoteBaby);
        Check(remoteOrbital.Owner == GameManager.Instance.PrimaryPlayer, "remote unlink borrows only the native context");
        remoteOrbital.DecoupleBabyDragun();
        int afterUnlink = UnityEngine.Object.Destroyed;
        remoteHost.TestRegister(remoteBaby);
        Check(remoteOrbital.Owner == null, "remote owner restored before orbital OnDestroy");
        Check(remoteHost.HostOwner == 1 && remoteHost.HostCompanion == 17 && remoteHost.HostInstance != 0,
            "remote capture keeps actual slot and key");
        Check(!remoteHost.HasProxy(1, 17) && UnityEngine.Object.Destroyed == afterUnlink,
            "handoff retires proxy entry without destroying the converted root");
        Check(remoteBaby.HeadAnimator.enabled, "handoff resumes the paused native animator");
        Check(remoteHost.LocalCount == 0 && !remoteHost.Removed(17), "remote key is not retired as a host-local key");

        EtgMultiplayerPlugin holder = new EtgMultiplayerPlugin();
        holder.SetClient(true, 1);
        BabyDragunController heldBaby = Baby(735, 20);
        PlayerOrbital heldOrbital = heldBaby.GetComponent<PlayerOrbital>();
        heldOrbital.Owner = GameManager.Instance.PrimaryPlayer;
        heldOrbital.Owner.orbitals.Add(heldOrbital);
        heldOrbital.Owner.passiveItems.Add(heldOrbital.SourceItem);
        holder.AddLocal(17, 735, heldOrbital);
        holder.TestHandle(remoteHost.Packets[0]);
        Check(heldOrbital.decoupleCalls == 1, "birth invokes the owner's native Decouple stub");
        Check(heldOrbital.Owner.orbitals.Count == 0 && heldOrbital.Owner.passiveItems.Count == 0,
            "native Decouple side effects are not replaced by a presentation-only removal");
        Check(holder.ClientOwner == 1 && holder.ClientSprites == 21 && holder.ClientPureSpritesOnly,
            "real holder changes to the existing pure presentation view");
        holder.TestHandle(remoteHost.Packets[0]);
        Check(heldOrbital.decoupleCalls == 1, "existing birth view does not repeat owner consumption");

        EtgMultiplayerPlugin unrelatedHolder = new EtgMultiplayerPlugin();
        unrelatedHolder.SetClient(true, 2);
        BabyDragunController unrelatedBaby = Baby(735, 20);
        PlayerOrbital unrelatedOrbital = unrelatedBaby.GetComponent<PlayerOrbital>();
        unrelatedHolder.AddLocal(17, 735, unrelatedOrbital);
        unrelatedHolder.TestHandle(remoteHost.Packets[0]);
        Check(unrelatedOrbital.decoupleCalls == 0, "same local key in another slot is not consumed");

        // 提升后、自然转换前（最长一秒的轮询）同伴通道收到退休信号：只退表项，不能提前拆掉原生体。
        EtgMultiplayerPlugin pending = new EtgMultiplayerPlugin();
        BabyDragunController pendingBaby = Baby(735, 20);
        pending.AddNativeProxy(1, 17, 735, pendingBaby);
        int beforePending = UnityEngine.Object.Destroyed;
        pending.TestRetireProxy(1, 17);
        Check(!pending.HasProxy(1, 17) && UnityEngine.Object.Destroyed == beforePending,
            "retiring a promoted proxy leaves the native body alive");
        EtgMultiplayerPlugin plain = new EtgMultiplayerPlugin();
        plain.AddProxy(1, 17);
        int beforePlain = UnityEngine.Object.Destroyed;
        plain.TestRetireProxy(1, 17);
        Check(!plain.HasProxy(1, 17) && UnityEngine.Object.Destroyed == beforePlain + 1,
            "a presentation-only proxy is still destroyed when retired");

        // 换层/会话结束清空整表：这一秒里那场战斗已经结束，提升体必须被销毁并归还借用 owner，
        // 不能作为"归 Boss 生命周期"的孤儿留在换层后的世界里。
        EtgMultiplayerPlugin changingFloor = new EtgMultiplayerPlugin();
        BabyDragunController floorBaby = Baby(735, 20);
        PlayerOrbital floorOrbital = floorBaby.GetComponent<PlayerOrbital>();
        // 提升出来的副本没有本地库存，Owner 原本就是 null（原生 Initialize 从未跑过）。
        floorOrbital.Owner = null;
        changingFloor.AddNativeProxy(1, 17, 735, floorBaby);
        changingFloor.TestCapture(floorBaby);
        Check(floorOrbital.Owner == GameManager.Instance.PrimaryPlayer, "promotion borrows the owner for the sync call");
        changingFloor.TestRegister(floorBaby);
        Check(floorOrbital.Owner == null, "owner restored after the handoff");
        // 重新借一次，模拟"已提升、原生尚未轮询转换"就被换层清表的瞬间。
        changingFloor.AddNativeProxy(2, 91, 735, floorBaby);
        PlayerOrbital borrowed = floorBaby.GetComponent<PlayerOrbital>();
        Check(ReferenceEquals(borrowed, floorOrbital), "same orbital component is reused");
        borrowed.Owner = GameManager.Instance.PrimaryPlayer;
        int beforeFloor = UnityEngine.Object.Destroyed;
        changingFloor.TestClearProxies("floor 1->2");
        Check(!changingFloor.HasProxy(2, 91) && !changingFloor.HasProxy(1, 17),
            "floor change clears every promoted entry");
        // 表里当时有两具提升体（slot1/key17 与 slot2/key91），各销毁一次。
        Check(UnityEngine.Object.Destroyed == beforeFloor + 2, "floor change destroys both promoted bodies");
        Check(borrowed.Owner == null, "floor change returns the borrowed owner before destroy");
        EtgMultiplayerPlugin sessionEnd = new EtgMultiplayerPlugin();
        BabyDragunController sessionBaby = Baby(735, 20);
        sessionBaby.GetComponent<PlayerOrbital>().Owner = GameManager.Instance.PrimaryPlayer;
        sessionEnd.AddNativeProxy(1, 17, 735, sessionBaby);
        sessionEnd.TestClearProxies("session closed");
        Check(!sessionEnd.HasProxy(1, 17), "session close clears promoted entries");

        // 持有端撤下这具幼龙（ENDS）：转换已无意义，提升体必须真的拆掉，不能只退表留孤儿。
        EtgMultiplayerPlugin ends = new EtgMultiplayerPlugin();
        BabyDragunController endsBaby = Baby(735, 20);
        PlayerOrbital endsOrbital = endsBaby.GetComponent<PlayerOrbital>();
        endsOrbital.Owner = GameManager.Instance.PrimaryPlayer;
        ends.AddNativeProxy(1, 17, 735, endsBaby);
        int beforeEnds = UnityEngine.Object.Destroyed;
        ends.TestHandleEnds(new uint[] { 17 });
        Check(!ends.HasProxy(1, 17), "owner ENDS removes the promoted entry");
        Check(UnityEngine.Object.Destroyed > beforeEnds, "owner ENDS destroys the promoted body");
        Check(endsOrbital.Owner == null, "owner ENDS returns the borrowed owner");

        // 同一个 key 被复用成别的身份：旧提升体同样不能留。
        EtgMultiplayerPlugin reused = new EtgMultiplayerPlugin();
        BabyDragunController reusedBaby = Baby(735, 20);
        reusedBaby.GetComponent<PlayerOrbital>().Owner = GameManager.Instance.PrimaryPlayer;
        reused.AddNativeProxy(1, 17, 735, reusedBaby);
        int beforeReused = UnityEngine.Object.Destroyed;
        reused.TestApplyRecordKindChanged(1, 17, 1);
        Check(UnityEngine.Object.Destroyed > beforeReused, "a reused key destroys the stale promoted body");

        host.TestClear();
        Check(host.HostInstance == 0, "clear host");
        client.TestClear();
        Check(client.ClientRoot == null, "clear client");

        Console.WriteLine("PASS BabyDragunCapture checks=" + checks);
        return 0;
    }
}
