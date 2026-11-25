static void CheckProbePair(StubSockets* sockets, const EgmNetSocketPairRequest& request)
{
    ClearRegistry();
    sockets->Reset();
    StubUtils utils;
    OpenFakeContext(sockets, kCtxToken, &utils);
    EgmNetSocketPairResult pair = {};
    pair.structSize = sizeof(pair);
    CheckEq("probe pair creates", EgmNet_CreateSocketPair(&request, &pair), EGMT_OK);
    CheckEq("probe pair applies tokens", pair.userDataApplied, 1);
    CheckEq("probe pair loopback preserved", pair.useNetworkLoopback, request.useNetworkLoopback);
    CheckEq("probe pair lanes preserved", pair.lanesRequested, request.laneCount);
    const uint32_t handles[] = { pair.connection1, pair.connection2 };
    for (int endpoint = 0; endpoint < 2; ++endpoint)
    {
        const uint8_t payload[] = { 3, 8, 17, 29 };
        EgmNetSendEntry entry = {};
        entry.connection = handles[endpoint];
        entry.data = payload;
        entry.size = sizeof(payload);
        EgmNetSendResultEntry slot = {};
        slot.structSize = sizeof(slot);
        EgmNetSendRequest send = {};
        send.structSize = sizeof(send);
        send.abiVersion = EGMT_ABI_VERSION;
        send.contextToken = kCtxToken;
        send.entries = &entry;
        send.entryCount = 1;
        EgmNetSendResult result = {};
        result.structSize = sizeof(result);
        result.entries = &slot;
        result.entriesCapacity = 1;
        CheckEq("probe send call succeeds", EgmNet_SendMessages(&send, &result), EGMT_OK);
        CheckEq("probe endpoint sends payload", result.entriesQueued, 1);
        CheckEq("probe endpoint closes", EgmNet_CloseConnection(kCtxToken, handles[endpoint], 0, 0), EGMT_OK);
    }
    CheckEq("probe both endpoints reach SDK send", sockets->sendCalls, 2);
    CheckEq("probe both endpoints close in SDK", sockets->closeCalls, 2);
    CheckEq("probe pair leaves no registry entries", TrackedCount(), 0);
    ClearRegistry();
    sockets->Reset();
    CheckEq("probe context closes", EgmNet_CloseContext(kCtxToken), EGMT_OK);
}
