#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shlobj.h>
#include <thumbcache.h>
#include <propsys.h>
#include <shlwapi.h>
#include <sddl.h>
#include <wrl/client.h>
#include <iostream>
#include <string>
#include <set>
#include "HandlerIds.h"
using Microsoft::WRL::ComPtr;
using GetClass = HRESULT (__stdcall*)(REFCLSID, REFIID, void**);
using CanUnload = HRESULT (__stdcall*)();
static int Checks = 0;
static void Check(bool value, const char* message)
{
	if (!value) { std::cerr << "FAILED: " << message << " (" << std::hex << GetLastError() << ")\n"; ExitProcess(1); }
	++Checks;
}
static std::wstring FullPath(const wchar_t* path)
{
	wchar_t result[32768];
	Check(GetFullPathNameW(path, ARRAYSIZE(result), result, nullptr) != 0, "absolute path");
	return result;
}
static ComPtr<IUnknown> Create(GetClass getClass, REFCLSID id)
{
	ComPtr<IClassFactory> factory;
	Check(SUCCEEDED(getClass(id, IID_PPV_ARGS(&factory))), "class factory");
	ComPtr<IUnknown> result;
	Check(SUCCEEDED(factory->CreateInstance(nullptr, IID_PPV_ARGS(&result))), "COM instance");
	return result;
}
static void Thumbnail(IUnknown* handler, bool expectSuccess)
{
	ComPtr<IThumbnailProvider> provider;
	Check(SUCCEEDED(handler->QueryInterface(IID_PPV_ARGS(&provider))), "thumbnail interface");
	HBITMAP bitmap = nullptr;
	WTS_ALPHATYPE alpha = WTSAT_UNKNOWN;
	auto hr = provider->GetThumbnail(128, &bitmap, &alpha);
	if (!expectSuccess) { Check(FAILED(hr) && !bitmap, "malformed input has no thumbnail"); return; }
	if (FAILED(hr)) { std::cerr << "GetThumbnail HRESULT: " << std::hex << hr << "\n"; }
	Check(SUCCEEDED(hr) && bitmap && alpha == WTSAT_RGB, "thumbnail bitmap");
	BITMAP info{}; GetObjectW(bitmap, sizeof(info), &info);
	Check(info.bmWidth == 128 && info.bmHeight == 128, "thumbnail dimensions");
	auto pixels = static_cast<DWORD*>(info.bmBits);
	bool different = false;
	for (int i = 1; i < 128 * 128; ++i) { if (pixels[i] != pixels[0]) { different = true; break; } }
	Check(different, "thumbnail has rendered content");
	DeleteObject(bitmap);
}
int wmain(int argc, wchar_t** argv)
{
	SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
	if (argc < 3) { std::cerr << "Usage: NativeTests DLL ASSET_DIRECTORY\n"; return 2; }
	if (argc > 3 && std::wstring(argv[3]) == L"--low")
	{
		HANDLE token = nullptr;
		Check(OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_DEFAULT | TOKEN_QUERY, &token) != FALSE, "open own token");
		PSID sid = nullptr; Check(ConvertStringSidToSidW(L"S-1-16-4096", &sid) != FALSE, "low integrity SID");
		TOKEN_MANDATORY_LABEL label{}; label.Label.Attributes = SE_GROUP_INTEGRITY; label.Label.Sid = sid;
		Check(SetTokenInformation(token, TokenIntegrityLevel, &label, sizeof(label) + GetLengthSid(sid)) != FALSE, "run test process at low integrity");
		LocalFree(sid); CloseHandle(token);
	}
	Check(SUCCEEDED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED)), "COM apartment");
	auto dll = LoadLibraryW(FullPath(argv[1]).c_str()); Check(dll != nullptr, "load native DLL");
	auto getClass = reinterpret_cast<GetClass>(GetProcAddress(dll, "DllGetClassObject"));
	auto canUnload = reinterpret_cast<CanUnload>(GetProcAddress(dll, "DllCanUnloadNow"));
	Check(getClass && canUnload && canUnload() == S_OK, "exports and initial unload state");
	auto directory = FullPath(argv[2]);
	WIN32_FIND_DATAW found{};
	auto search = FindFirstFileW((directory + L"\\*.van").c_str(), &found);
	Check(search != INVALID_HANDLE_VALUE, "sample VAN exists"); FindClose(search);
	auto model = directory + L"\\" + found.cFileName;
	{
		auto handler = Create(getClass, ModelThumbnailId);
		ComPtr<IInitializeWithStream> initialize;
		Check(SUCCEEDED(handler.As(&initialize)), "model uses stream initialization");
		ComPtr<IStream> source;
		Check(SUCCEEDED(SHCreateStreamOnFileEx(model.c_str(), STGM_READ | STGM_SHARE_DENY_NONE, 0, FALSE, nullptr, &source)), "source stream");
		Check(SUCCEEDED(initialize->Initialize(source.Get(), STGM_READ)), "initialize stream");
		Check(FAILED(initialize->Initialize(source.Get(), STGM_READ)), "reject repeated initialization");
		Check(canUnload() == S_FALSE, "live COM object pins DLL");
		Thumbnail(handler.Get(), true);
	}
	{
		auto handler = Create(getClass, SceneThumbnailId);
		ComPtr<IInitializeWithStream> unavailable;
		Check(handler.As(&unavailable) == E_NOINTERFACE, "scene needs source file context");
		ComPtr<IInitializeWithFile> initialize; Check(SUCCEEDED(handler.As(&initialize)), "file initialization interface");
		Check(SUCCEEDED(initialize->Initialize(model.c_str(), STGM_READ)), "initialize file");
		Thumbnail(handler.Get(), true);
	}
	{
		auto handler = Create(getClass, ModelThumbnailId);
		ComPtr<IInitializeWithStream> initialize; handler.As(&initialize);
		ComPtr<IStream> source; source.Attach(SHCreateMemStream(reinterpret_cast<const BYTE*>("broken"), 6));
		Check(SUCCEEDED(initialize->Initialize(source.Get(), STGM_READ)), "corrupt stream initialization is lazy");
		Thumbnail(handler.Get(), false);
	}
	{
		ComPtr<IUnknown> handler;
		if (argc > 3 && std::wstring(argv[3]) == L"--shell")
		{
			wchar_t registered[64]; DWORD bytes = sizeof(registered);
			Check(RegGetValueW(HKEY_CURRENT_USER, L"Software\\Classes\\.van\\shellex\\{8895B1C6-B41F-4C1C-A562-0D564250836F}", nullptr,
				RRF_RT_REG_SZ, nullptr, registered, &bytes) == ERROR_SUCCESS, "registered preview identity");
			CLSID registeredId{};
			Check(SUCCEEDED(CLSIDFromString(registered, &registeredId)) && IsPreviewClass(registeredId), "versioned preview identity");
			auto hr = CoCreateInstance(registeredId, nullptr, CLSCTX_LOCAL_SERVER, IID_PPV_ARGS(&handler));
			if (FAILED(hr)) { std::cerr << "Preview host HRESULT: " << std::hex << hr << "\n"; }
			Check(SUCCEEDED(hr), "Windows preview host activation");
		}
		else { handler = Create(getClass, PreviewId); }
		ComPtr<IPreviewHandler> preview; Check(SUCCEEDED(handler.As(&preview)), "preview interface");
		ComPtr<IInitializeWithFile> initialize; handler.As(&initialize);
		ComPtr<IOleWindow> oleWindow; Check(SUCCEEDED(handler.As(&oleWindow)), "OLE window interface");
		Check(SUCCEEDED(initialize->Initialize(model.c_str(), STGM_READ)), "preview file initialization");
		HWND parent = CreateWindowExW(0, L"STATIC", L"Voxel preview integration check", WS_OVERLAPPEDWINDOW, 0, 0, 640, 480, nullptr, nullptr, nullptr, nullptr);
		Check(parent != nullptr, "test host window");
		RECT rect{0, 0, 600, 420};
		Check(SUCCEEDED(preview->SetWindow(parent, &rect)), "set preview host");
		auto start = GetTickCount64();
		Check(SUCCEEDED(preview->DoPreview()) && GetTickCount64() - start < 3000, "asynchronous DoPreview");
		HWND child = nullptr; Check(SUCCEEDED(oleWindow->GetWindow(&child)) && GetParent(child) == parent, "embedded preview child");
		rect = {5, 7, 405, 307};
		Check(SUCCEEDED(preview->SetRect(&rect)), "resize preview");
		RECT actual{}; GetClientRect(child, &actual);
		if (actual.right != 400 || actual.bottom != 300) { std::cerr << "Actual size: " << actual.right << " x " << actual.bottom << "\n"; }
		Check(actual.right == 400 && actual.bottom == 300, "preview client dimensions");
		MSG message{};
		Check(preview->TranslateAccelerator(&message) == S_FALSE, "unhandled keyboard accelerator");
		// Pump the actual child-window timer and paint path through completion.
		while (GetTickCount64() - start < 5000)
		{
			while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) { TranslateMessage(&message); DispatchMessageW(&message); }
			Sleep(20);
		}
		wchar_t caption[512]; GetWindowTextW(child, caption, ARRAYSIZE(caption));
		std::wcout << L"Preview window: " << caption << L"\n";
		std::set<DWORD> sourceColors;
		{
			auto reference = Create(getClass, SceneThumbnailId);
			ComPtr<IInitializeWithFile> init; reference.As(&init);
			Check(SUCCEEDED(init->Initialize(model.c_str(), STGM_READ)), "pixel reference initialization");
			ComPtr<IThumbnailProvider> provider; reference.As(&provider);
			HBITMAP image = nullptr; WTS_ALPHATYPE alpha;
			Check(SUCCEEDED(provider->GetThumbnail(768, &image, &alpha)) && image, "pixel reference bitmap");
			BITMAP info{}; GetObjectW(image, sizeof(info), &info);
			for (int i = 0; i < info.bmWidth * info.bmHeight; ++i) { sourceColors.insert(static_cast<DWORD*>(info.bmBits)[i] & 0xffffff); }
			DeleteObject(image);
		}
		BITMAPINFO bitmapInfo{};
		bitmapInfo.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
		bitmapInfo.bmiHeader.biWidth = 400; bitmapInfo.bmiHeader.biHeight = -300;
		bitmapInfo.bmiHeader.biPlanes = 1; bitmapInfo.bmiHeader.biBitCount = 32;
		void* pixels = nullptr;
		auto painted = CreateDIBSection(nullptr, &bitmapInfo, DIB_RGB_COLORS, &pixels, nullptr, 0);
		auto dc = CreateCompatibleDC(nullptr);
		auto old = SelectObject(dc, painted);
		SendMessageW(child, WM_PRINTCLIENT, reinterpret_cast<WPARAM>(dc), PRF_CLIENT);
		GdiFlush();
		int colored = 0;
		bool exactColors = true;
		for (int i = 0; i < 400 * 300; ++i)
		{
			auto rgb = static_cast<DWORD*>(pixels)[i] & 0xffffff;
			if (rgb != 0x20262e) { ++colored; }
			if (sourceColors.find(rgb) == sourceColors.end()) { exactColors = false; }
		}
		Check(colored > 5000, "preview paints rendered image rather than loading/error text");
		Check(exactColors, "resized preview preserves pixel colors without interpolation");
		SelectObject(dc, old); DeleteDC(dc); DeleteObject(painted);
		Check(SUCCEEDED(preview->Unload()) && !IsWindow(child), "unload destroys preview child");
		Check(SUCCEEDED(initialize->Initialize(model.c_str(), STGM_READ)), "reinitialize after unload");
		Check(SUCCEEDED(preview->DoPreview()), "preview restart");
		Check(SUCCEEDED(preview->Unload()), "cancel active preview");
		for (auto extension : {L"*.vgrp", L"*.venv"})
		{
			search = FindFirstFileW((directory + L"\\" + extension).c_str(), &found);
			if (search == INVALID_HANDLE_VALUE) { continue; } FindClose(search);
			auto file = directory + L"\\" + found.cFileName;
			Check(SUCCEEDED(initialize->Initialize(file.c_str(), STGM_READ)), "scene preview initialization");
			Check(SUCCEEDED(preview->DoPreview()), "start scene preview");
			Check(SUCCEEDED(oleWindow->GetWindow(&child)), "scene preview child");
			auto sceneStart = GetTickCount64();
			for (;;)
			{
				while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) { TranslateMessage(&message); DispatchMessageW(&message); }
				GetWindowTextW(child, caption, ARRAYSIZE(caption));
				if (std::wstring(caption) == L"Voxel-Vorschau" || GetTickCount64() - sceneStart > 10000) { break; }
				Sleep(20);
			}
			if (std::wstring(caption) != L"Voxel-Vorschau") { std::wcerr << caption << L"\n"; }
			Check(std::wstring(caption) == L"Voxel-Vorschau", "scene preview resolves neighbouring assets");
			preview->Unload();
		}
		DestroyWindow(parent);
	}
	if (argc > 3 && std::wstring(argv[3]) == L"--shell")
	{
		for (auto extension : {L"*.van", L"*.vgrp", L"*.venv"})
		{
			search = FindFirstFileW((directory + L"\\" + extension).c_str(), &found);
			Check(search != INVALID_HANDLE_VALUE, "registered shell sample exists"); FindClose(search);
			auto file = directory + L"\\" + found.cFileName;
			ComPtr<IShellItemImageFactory> factory;
			Check(SUCCEEDED(SHCreateItemFromParsingName(file.c_str(), nullptr, IID_PPV_ARGS(&factory))), "registered shell image factory");
			HBITMAP image = nullptr;
			auto hr = factory->GetImage({256, 256}, SIIGBF_THUMBNAILONLY, &image);
			if (FAILED(hr)) { std::wcerr << file << L" HRESULT " << std::hex << hr << L"\n"; }
			Check(SUCCEEDED(hr) && image, "Windows shell resolves installed thumbnail provider");
			DeleteObject(image);
		}
	}
	Check(canUnload() == S_OK, "all COM objects released");
	FreeLibrary(dll); CoUninitialize();
	std::cout << "Native Explorer handler: " << Checks << " checks passed.\n";
	return 0;
}
