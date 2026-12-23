#include <windows.h>
#include <dwmapi.h>
#include <d3d11.h>
#include <wincodec.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <chrono>
#include <thread>

using namespace winrt;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;

enum class NativeCapturePhase : LONG
{
    NotEntered = 0, ApartmentInit = 1, WindowValidation = 2, CaptureItem = 3,
    DeviceCreate = 4, FramePool = 5, SessionStart = 6, FrameWait = 7,
    SourceTexture = 8, StagingTexture = 9, Copy = 10, Map = 11, Encode = 12,
    FrameClose = 13, SessionClose = 14, PoolClose = 15, NativeRelease = 16,
    ApartmentUninit = 17, Complete = 18, Unmap = 19, ActivationFactory = 20
};

static void EnterPhase(LONG* phase, NativeCapturePhase value)
{
    if (phase) InterlockedExchange(phase, static_cast<LONG>(value));
}

extern "C" __declspec(dllexport) HRESULT __stdcall CaptureClient(HWND window, const wchar_t* path, LONG* phase)
{
    try
    {
        struct Apartment {
            LONG* phase;
            explicit Apartment(LONG* value) : phase(value) {
                EnterPhase(phase, NativeCapturePhase::ApartmentInit);
                init_apartment(apartment_type::multi_threaded);
            }
            ~Apartment() {
                EnterPhase(phase, NativeCapturePhase::ApartmentUninit);
                uninit_apartment();
                EnterPhase(phase, NativeCapturePhase::Complete);
            }
        } apartment{phase};
        EnterPhase(phase, NativeCapturePhase::WindowValidation);
        if (!GraphicsCaptureSession::IsSupported()) return E_NOTIMPL;
        RECT bounds{}, client{};
        POINT origin{};
        check_hresult(DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, &bounds, sizeof(bounds)));
        if (!GetClientRect(window, &client) || !ClientToScreen(window, &origin)
            || client.right != 960 || client.bottom != 540) return E_INVALIDARG;
        const int x = origin.x - bounds.left, y = origin.y - bounds.top;
        if (x < 0 || y < 0 || x + 960 > bounds.right - bounds.left || y + 540 > bounds.bottom - bounds.top)
            return E_INVALIDARG;
        EnterPhase(phase, NativeCapturePhase::ActivationFactory);
        auto interop = get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        GraphicsCaptureItem item{nullptr};
        EnterPhase(phase, NativeCapturePhase::CaptureItem);
        check_hresult(interop->CreateForWindow(window, guid_of<GraphicsCaptureItem>(), put_abi(item)));
        com_ptr<ID3D11Device> device;
        com_ptr<ID3D11DeviceContext> context;
        EnterPhase(phase, NativeCapturePhase::DeviceCreate);
        check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr, 0, D3D11_SDK_VERSION, device.put(), nullptr, context.put()));
        EnterPhase(phase, NativeCapturePhase::FramePool);
        auto dxgi = device.as<IDXGIDevice>();
        com_ptr<IInspectable> inspectable;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(dxgi.get(), inspectable.put()));
        auto nativeDevice = inspectable.as<IDirect3DDevice>();
        auto pool = Direct3D11CaptureFramePool::CreateFreeThreaded(nativeDevice,
            DirectXPixelFormat::B8G8R8A8UIntNormalized, 1, item.Size());
        auto session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled(false);
        EnterPhase(phase, NativeCapturePhase::SessionStart);
        session.StartCapture();
        EnterPhase(phase, NativeCapturePhase::FrameWait);
        Direct3D11CaptureFrame frame{nullptr};
        auto deadline = std::chrono::steady_clock::now() + std::chrono::milliseconds(800);
        while (!(frame = pool.TryGetNextFrame())) {
            if (std::chrono::steady_clock::now() >= deadline) {
                EnterPhase(phase, NativeCapturePhase::SessionClose);
                session.Close();
                EnterPhase(phase, NativeCapturePhase::PoolClose);
                pool.Close();
                EnterPhase(phase, NativeCapturePhase::NativeRelease);
                return HRESULT_FROM_WIN32(WAIT_TIMEOUT);
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(5));
        }
        EnterPhase(phase, NativeCapturePhase::SourceTexture);
        auto size = frame.ContentSize();
        if (size.Width != bounds.right - bounds.left || size.Height != bounds.bottom - bounds.top)
            return E_INVALIDARG;
        auto access = frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
        com_ptr<ID3D11Texture2D> source;
        check_hresult(access->GetInterface(__uuidof(ID3D11Texture2D), source.put_void()));
        D3D11_TEXTURE2D_DESC desc{};
        source->GetDesc(&desc);
        if (desc.Format != DXGI_FORMAT_B8G8R8A8_UNORM || desc.Width < static_cast<UINT>(x + 960)
            || desc.Height < static_cast<UINT>(y + 540)) return E_INVALIDARG;
        desc.Width = 960; desc.Height = 540; desc.MipLevels = 1; desc.ArraySize = 1;
        desc.Usage = D3D11_USAGE_STAGING; desc.BindFlags = 0; desc.MiscFlags = 0;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        com_ptr<ID3D11Texture2D> staging;
        EnterPhase(phase, NativeCapturePhase::StagingTexture);
        check_hresult(device->CreateTexture2D(&desc, nullptr, staging.put()));
        D3D11_BOX region{static_cast<UINT>(x), static_cast<UINT>(y), 0,
            static_cast<UINT>(x + 960), static_cast<UINT>(y + 540), 1};
        EnterPhase(phase, NativeCapturePhase::Copy);
        context->CopySubresourceRegion(staging.get(), 0, 0, 0, 0, source.get(), 0, &region);
        D3D11_MAPPED_SUBRESOURCE pixels{};
        EnterPhase(phase, NativeCapturePhase::Map);
        check_hresult(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &pixels));
        struct Unmap {
            ID3D11DeviceContext* context;
            ID3D11Texture2D* texture;
            LONG* phase;
            ~Unmap() {
                EnterPhase(phase, NativeCapturePhase::Unmap);
                context->Unmap(texture, 0);
                EnterPhase(phase, NativeCapturePhase::NativeRelease);
            }
        } unmap{context.get(), staging.get(), phase};
        EnterPhase(phase, NativeCapturePhase::Encode);
        com_ptr<IWICImagingFactory> factory;
        check_hresult(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
            __uuidof(IWICImagingFactory), factory.put_void()));
        com_ptr<IWICStream> stream;
        check_hresult(factory->CreateStream(stream.put()));
        check_hresult(stream->InitializeFromFilename(path, GENERIC_WRITE));
        com_ptr<IWICBitmapEncoder> encoder;
        check_hresult(factory->CreateEncoder(GUID_ContainerFormatPng, nullptr, encoder.put()));
        check_hresult(encoder->Initialize(stream.get(), WICBitmapEncoderNoCache));
        com_ptr<IWICBitmapFrameEncode> output;
        check_hresult(encoder->CreateNewFrame(output.put(), nullptr));
        check_hresult(output->Initialize(nullptr));
        check_hresult(output->SetSize(960, 540));
        WICPixelFormatGUID format = GUID_WICPixelFormat32bppBGRA;
        check_hresult(output->SetPixelFormat(&format));
        if (format != GUID_WICPixelFormat32bppBGRA) return E_FAIL;
        check_hresult(output->WritePixels(540, pixels.RowPitch, pixels.RowPitch * 540,
            static_cast<BYTE*>(pixels.pData)));
        check_hresult(output->Commit());
        check_hresult(encoder->Commit());
        EnterPhase(phase, NativeCapturePhase::FrameClose);
        frame.Close();
        EnterPhase(phase, NativeCapturePhase::SessionClose);
        session.Close();
        EnterPhase(phase, NativeCapturePhase::PoolClose);
        pool.Close();
        EnterPhase(phase, NativeCapturePhase::NativeRelease);
        return S_OK;
    }
    catch (...) { return to_hresult(); }
}
