#define main ExistingFixtureMain
#include "../../build/next-round/s4-review-20260929/native/tree/tests/registry_fixture.cpp"
#undef main

int main()
{
    StubSockets sockets;
    Case09(&sockets);
    int before = sockets.closeCalls;
    int result = EgmNet_CloseConnection(kCtxToken, 100, 0, 0);
    bool bypass = result == EGMT_OK && sockets.closeCalls == before + 1
        && sockets.find(100) == NULL;
    printf("S4_SECOND_CLOSE bypass=%d result=%d additionalClose=%d survivor=%d\n",
        bypass, result, sockets.closeCalls - before, sockets.find(100) != NULL);

    ClearRegistry();
    sockets.Reset();
    OpenFakeContext(&sockets, kCtxToken);
    uint64_t token = 0;
    EgmAllocateConnectionTokenValue(&token);
    RegisterViaConnectP2P(&sockets, token, 200);
    sockets.failClose = true;
    int first = EgmNet_CloseContext(kCtxToken);
    sockets.failClose = false;
    int second = EgmNet_CloseContext(kCtxToken);
    bool stranded = first == EGMT_OK && second == EGMT_ERR_CONTEXT_NOT_OPEN
        && TrackedCount() == 1 && sockets.find(200) != NULL;
    printf("S4_CLOSE_FAILURE stranded=%d first=%d retry=%d tracked=%d survivor=%d\n",
        stranded, first, second, TrackedCount(), sockets.find(200) != NULL);
    printf("S4_NATIVE_REPRODUCED %d/2 (not product PASS)\n", (int)bypass + (int)stranded);
    return bypass && stranded ? 0 : 1;
}
