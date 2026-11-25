#define main RegistryFixtureMain
#include "registry_fixture.cpp"
#undef main

struct ReceiveCounterSockets : public StubSockets
{
    SteamNetworkingMessage_t* pending[3];
    int pendingCount;
    int connectionCalls;
    int pollGroupCalls;

    ReceiveCounterSockets() : pendingCount(0), connectionCalls(0), pollGroupCalls(0)
    {
        memset(pending, 0, sizeof(pending));
    }

    int ReceiveMessagesOnConnection(HSteamNetConnection connection,
        SteamNetworkingMessage_t** messages, int capacity)
    {
        (void)connection;
        ++connectionCalls;
        int count = pendingCount < capacity ? pendingCount : capacity;
        for (int index = 0; index < count; ++index)
            messages[index] = pending[index];
        pendingCount -= count;
        for (int index = 0; index < pendingCount; ++index)
            pending[index] = pending[index + count];
        return count;
    }

    int ReceiveMessagesOnPollGroup(HSteamNetPollGroup pollGroup,
        SteamNetworkingMessage_t** messages, int capacity)
    {
        (void)pollGroup;
        ++pollGroupCalls;
        int count = pendingCount < capacity ? pendingCount : capacity;
        for (int index = 0; index < count; ++index)
            messages[index] = pending[index];
        pendingCount -= count;
        for (int index = 0; index < pendingCount; ++index)
            pending[index] = pending[index + count];
        return count;
    }
};

int main(void)
{
    setvbuf(stdout, NULL, _IONBF, 0);
    StubUtils utils;
    for (int pollGroup = 0; pollGroup <= 1; ++pollGroup)
    {
        ReceiveCounterSockets sockets;
        OpenFakeContext(&sockets, kCtxToken, &utils);
        const int sizes[] = { 400, 64, 128 };
        EgmNetReceivedMessage slots[3] = {};
        uint8_t buffers[3][64];
        uint8_t unchanged[64];
        uint8_t copied[64];
        memset(buffers, 0xa5, sizeof(buffers));
        memset(unchanged, 0xa5, sizeof(unchanged));
        memset(copied, 0x31, sizeof(copied));
        for (int index = 0; index < 3; ++index)
        {
            sockets.pending[index] = utils.AllocateMessage(sizes[index]);
            memset(sockets.pending[index]->m_pData, 0x30 + index, sizes[index]);
            sockets.pending[index]->m_conn = 201;
            slots[index].structSize = sizeof(slots[index]);
            slots[index].data = buffers[index];
            slots[index].capacity = sizeof(buffers[index]);
        }
        sockets.pendingCount = 3;
        EgmNetReceiveRequest request = {};
        request.structSize = sizeof(request);
        request.abiVersion = EGMT_ABI_VERSION;
        request.contextToken = kCtxToken;
        request.connection = pollGroup ? 0 : 201;
        request.pollGroup = pollGroup ? 301 : 0;
        request.messages = slots;
        request.slotCount = 3;
        EgmNetMessageCounters before = {};
        before.structSize = sizeof(before);
        CheckEq("read counters before receive", EgmNet_GetMessageCounters(&before), EGMT_OK);
        int releasesBefore = g_messageReleases;
        EgmNetReceiveResult result = {};
        result.structSize = sizeof(result);
        CheckEq("mixed receive succeeds", EgmNet_ReceiveMessages(&request, &result), EGMT_OK);
        CheckEq("batch receives all messages", result.messagesReceived, 3);
        CheckEq("batch releases all messages", result.messagesReleased, 3);
        CheckEq("SDK releases each message once", g_messageReleases - releasesBefore, 3);
        CheckEq("batch counts both oversized messages", result.truncatedCount, 2);
        CheckEq("batch counts discarded payload bytes", result.bytesTruncated, 528);
        CheckEq("batch counts exact-fit payload bytes", result.bytesCopied, 64);
        Check("oversized destination buffers stay untouched",
            memcmp(buffers[0], unchanged, sizeof(unchanged)) == 0
            && memcmp(buffers[2], unchanged, sizeof(unchanged)) == 0);
        Check("exact-fit destination receives the payload",
            memcmp(buffers[1], copied, sizeof(copied)) == 0);
        CheckEq("connection receive dispatch", sockets.connectionCalls, pollGroup ? 0 : 1);
        CheckEq("poll group receive dispatch", sockets.pollGroupCalls, pollGroup ? 1 : 0);
        EgmNetMessageCounters after = {};
        after.structSize = sizeof(after);
        CheckEq("read counters after receive", EgmNet_GetMessageCounters(&after), EGMT_OK);
        CheckEq(pollGroup ? "poll group truncated bytes counter delta" : "connection truncated bytes counter delta",
            after.bytesTruncated - before.bytesTruncated, 528);
        CheckEq("copied bytes counter delta", after.bytesReceived - before.bytesReceived, 64);
        CheckEq("received messages counter delta", after.messagesReceived - before.messagesReceived, 3);
        CheckEq("released messages counter delta",
            after.messagesReleasedAfterReceive - before.messagesReleasedAfterReceive, 3);
        CheckEq("receive calls counter delta", after.receiveCalls - before.receiveCalls, 1);

        result.structSize = sizeof(result);
        CheckEq("empty receive succeeds", EgmNet_ReceiveMessages(&request, &result), EGMT_OK);
        CheckEq("empty receive has no messages", result.messagesReceived, 0);
        CheckEq("empty receive has no truncated bytes", result.bytesTruncated, 0);
        CheckEq("empty receive does not release again", g_messageReleases - releasesBefore, 3);
        EgmNetMessageCounters empty = {};
        empty.structSize = sizeof(empty);
        CheckEq("read counters after empty receive", EgmNet_GetMessageCounters(&empty), EGMT_OK);
        CheckEq("empty receive preserves truncated counter", empty.bytesTruncated, after.bytesTruncated);
        CheckEq("empty receive preserves copied counter", empty.bytesReceived, after.bytesReceived);
        CheckEq("empty receive preserves message counter", empty.messagesReceived, after.messagesReceived);
        CheckEq("close receive context", EgmNet_CloseContext(kCtxToken), EGMT_OK);
    }
    printf("RECEIVE_COUNTER_FIXTURE checks=%d failures=%d\n", (int)g_checks, (int)g_failures);
    return g_failures == 0 ? 0 : 1;
}
