#include <windows.h>

// Deliberately blocked test DLL: exercises the real managed by-ref phase ABI without graphics.
extern "C" __declspec(dllexport) HRESULT __stdcall CaptureClient(HWND, const wchar_t*, LONG* phase)
{
    InterlockedExchange(phase, 11);
    Sleep(6000);
    return E_FAIL;
}
