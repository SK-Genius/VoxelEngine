#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shlobj.h>
#include <thumbcache.h>
#include <propsys.h>
#include <shlwapi.h>
#include <wrl/client.h>
#include <algorithm>
#include <new>
#include <string>
#include "HandlerIds.h"

using Microsoft::WRL::ComPtr;
static HMODULE Module;
static long Objects;
static constexpr DWORD TimeoutMs = 20000;
static constexpr wchar_t WindowClass[] = L"VoxelGames.ExplorerPreview.1";

static HRESULT LastErrorResult() { return HRESULT_FROM_WIN32(GetLastError()); }

class DpiScope
{
	DPI_AWARENESS_CONTEXT previous;
public:
	explicit DpiScope(HWND parent) : previous(SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(parent))) { }
	~DpiScope() { if (previous) { SetThreadDpiAwarenessContext(previous); } }
};

// No shell, command interpreter, editor instance, or inherited handles.
static std::wstring Quote(const std::wstring& value)
{
	std::wstring result = L"\"";
	size_t slashes = 0;
	for (wchar_t c : value)
	{
		if (c == L'\\') { ++slashes; continue; }
		result.append(c == L'"' ? slashes * 2 + 1 : slashes, L'\\');
		slashes = 0;
		result += c;
	}
	result.append(slashes * 2, L'\\');
	return result + L'"';
}

class RenderJob
{
	HANDLE process = nullptr;
	HANDLE job = nullptr;
	std::wstring directory;
	ULONGLONG started = 0;
public:
	std::wstring output;
	const wchar_t* stage = L"initialization";
	~RenderJob() { Reset(); }
	void Reset()
	{
		if (job) { TerminateJobObject(job, ERROR_CANCELLED); }
		if (process) { WaitForSingleObject(process, 1000); CloseHandle(process); process = nullptr; }
		if (job) { CloseHandle(job); job = nullptr; }
		if (!directory.empty())
		{
			DeleteFileW((directory + L"\\input.van").c_str());
			DeleteFileW(output.c_str());
			DeleteFileW((output + L".error").c_str());
			RemoveDirectoryW(directory.c_str());
			directory.clear();
		}
		output.clear();
	}
	HRESULT Start(std::wstring input, IStream* stream, UINT size)
	{
		Reset();
		stage = L"temporary directory";
		// Explorer can use a low-integrity host; ordinary TEMP is not writable.
		PWSTR lowDirectory = nullptr;
		auto location = SHGetKnownFolderPath(FOLDERID_LocalAppDataLow, 0, nullptr, &lowDirectory);
		if (FAILED(location)) { return location; }
		std::wstring temp(lowDirectory); CoTaskMemFree(lowDirectory);
		temp += L"\\VoxelGames";
		if (!CreateDirectoryW(temp.c_str(), nullptr) && GetLastError() != ERROR_ALREADY_EXISTS) { return LastErrorResult(); }
		temp += L"\\ExplorerPreview";
		if (!CreateDirectoryW(temp.c_str(), nullptr) && GetLastError() != ERROR_ALREADY_EXISTS) { return LastErrorResult(); }
		GUID id;
		if (FAILED(CoCreateGuid(&id))) { return E_FAIL; }
		wchar_t name[40];
		StringFromGUID2(id, name, 40);
		directory = temp + L"\\VoxelPreview-" + name;
		if (!CreateDirectoryW(directory.c_str(), nullptr)) { return LastErrorResult(); }
		output = directory + L"\\preview.bmp";
		if (stream)
		{
			input = directory + L"\\input.van";
			STATSTG stat{};
			auto hr = stream->Stat(&stat, STATFLAG_NONAME);
			if (FAILED(hr)) { return hr; }
			if (stat.cbSize.QuadPart > 64ull * 1024 * 1024) { return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE); }
			LARGE_INTEGER zero{};
			hr = stream->Seek(zero, STREAM_SEEK_SET, nullptr);
			if (FAILED(hr)) { return hr; }
			HANDLE file = CreateFileW(input.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_TEMPORARY, nullptr);
			if (file == INVALID_HANDLE_VALUE) { return LastErrorResult(); }
			BYTE buffer[16384];
			ULONGLONG total = 0;
			for (;;)
			{
				ULONG read = 0;
				hr = stream->Read(buffer, sizeof(buffer), &read);
				if (FAILED(hr) || !read) { break; }
				total += read;
				if (total > 64ull * 1024 * 1024) { hr = HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE); break; }
				DWORD written = 0;
				if (!WriteFile(file, buffer, read, &written, nullptr) || written != read) { hr = E_FAIL; break; }
			}
			CloseHandle(file);
			if (FAILED(hr)) { return hr; }
		}
		stage = L"module path";
		wchar_t modulePath[32768];
		if (!GetModuleFileNameW(Module, modulePath, ARRAYSIZE(modulePath))) { return LastErrorResult(); }
		std::wstring base(modulePath);
		base.resize(base.find_last_of(L"\\/"));
		auto executable = base + L"\\VoxelExplorer.Render.exe";
		auto command = Quote(executable) + L" " + Quote(input) + L" " + Quote(output) + L" " + std::to_wstring(size);
		stage = L"create job";
		job = CreateJobObjectW(nullptr, nullptr);
		if (!job) { return LastErrorResult(); }
		JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
		limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | JOB_OBJECT_LIMIT_PROCESS_MEMORY | JOB_OBJECT_LIMIT_ACTIVE_PROCESS;
		limits.BasicLimitInformation.ActiveProcessLimit = 1;
		limits.ProcessMemoryLimit = 1536ull * 1024 * 1024;
		stage = L"job limits";
		if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, &limits, sizeof(limits))) { return LastErrorResult(); }
		STARTUPINFOW startup{sizeof(startup)};
		PROCESS_INFORMATION info{};
		stage = L"create renderer process";
		if (!CreateProcessW(executable.c_str(), command.data(), nullptr, nullptr, FALSE,
			CREATE_NO_WINDOW | CREATE_SUSPENDED, nullptr, base.c_str(), &startup, &info)) { return LastErrorResult(); }
		process = info.hProcess;
		stage = L"assign renderer job";
		if (!AssignProcessToJobObject(job, process))
		{
			auto hr = LastErrorResult();
			TerminateProcess(process, ERROR_CANCELLED);
			CloseHandle(info.hThread);
			return hr;
		}
		started = GetTickCount64();
		stage = L"resume renderer";
		if (ResumeThread(info.hThread) == static_cast<DWORD>(-1))
		{
			auto hr = LastErrorResult(); CloseHandle(info.hThread); return hr;
		}
		CloseHandle(info.hThread);
		return S_OK;
	}
	HRESULT Poll()
	{
		if (!process) { return E_UNEXPECTED; }
		if (WaitForSingleObject(process, 0) == WAIT_TIMEOUT)
		{
			if (GetTickCount64() - started < TimeoutMs) { return E_PENDING; }
			TerminateJobObject(job, ERROR_TIMEOUT);
			return HRESULT_FROM_WIN32(ERROR_TIMEOUT);
		}
		DWORD code = 1;
		if (!GetExitCodeProcess(process, &code)) { return LastErrorResult(); }
		return code == 0 ? S_OK : HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
	}
	HRESULT Wait()
	{
		if (process) { WaitForSingleObject(process, TimeoutMs); }
		return Poll();
	}
	HBITMAP Bitmap() const
	{
		return static_cast<HBITMAP>(LoadImageW(nullptr, output.c_str(), IMAGE_BITMAP, 0, 0, LR_LOADFROMFILE | LR_CREATEDIBSECTION));
	}
};

class Handler final : public IThumbnailProvider, public IInitializeWithStream,
	public IInitializeWithFile, public IPreviewHandler, public IOleWindow,
	public IObjectWithSite, public IPreviewHandlerVisuals
{
	long references = 1;
	const bool preview;
	const bool streamInput;
	std::wstring path;
	ComPtr<IStream> stream;
	ComPtr<IUnknown> site;
	HWND parent = nullptr;
	HWND window = nullptr;
	RECT rect{};
	HBITMAP bitmap = nullptr;
	COLORREF background = RGB(32, 38, 46);
	COLORREF foreground = RGB(225, 231, 238);
	HFONT font = nullptr;
	std::wstring message = L"Vorschau wird geladen ...";
	RenderJob render;

	static LRESULT CALLBACK WindowProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp)
	{
		Handler* self = reinterpret_cast<Handler*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
		if (msg == WM_NCCREATE)
		{
			self = static_cast<Handler*>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams);
			SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
		}
		if (!self) { return DefWindowProcW(hwnd, msg, wp, lp); }
		if (msg == WM_TIMER)
		{
			auto hr = self->render.Poll();
			if (hr != E_PENDING)
			{
				KillTimer(hwnd, 1);
				if (SUCCEEDED(hr)) { self->bitmap = self->render.Bitmap(); }
				self->message = self->bitmap ? L"" : hr == HRESULT_FROM_WIN32(ERROR_TIMEOUT)
					? L"Die Vorschau hat das Zeitlimit erreicht." : L"Keine Vorschau: Datei oder referenzierte Assets konnten nicht gelesen werden.";
				SetWindowTextW(hwnd, self->bitmap ? L"Voxel-Vorschau" : self->message.c_str());
				self->render.Reset();
				InvalidateRect(hwnd, nullptr, FALSE);
			}
			return 0;
		}
		if (msg == WM_ERASEBKGND) { return 1; }
		if (msg == WM_PAINT || msg == WM_PRINTCLIENT)
		{
			PAINTSTRUCT paint;
			HDC dc = msg == WM_PAINT ? BeginPaint(hwnd, &paint) : reinterpret_cast<HDC>(wp);
			RECT client; GetClientRect(hwnd, &client);
			HBRUSH brush = CreateSolidBrush(self->background);
			FillRect(dc, &client, brush); DeleteObject(brush);
			if (self->bitmap)
			{
				BITMAP bmp{}; GetObjectW(self->bitmap, sizeof(bmp), &bmp);
				int side = std::max(1L, std::min(client.right, client.bottom));
				HDC source = CreateCompatibleDC(dc);
				auto old = SelectObject(source, self->bitmap);
				SetStretchBltMode(dc, COLORONCOLOR);
				StretchBlt(dc, (client.right - side) / 2, (client.bottom - side) / 2, side, side,
					source, 0, 0, bmp.bmWidth, bmp.bmHeight, SRCCOPY);
				SelectObject(source, old); DeleteDC(source);
			}
			else
			{
				SetBkMode(dc, TRANSPARENT); ::SetTextColor(dc, self->foreground);
				auto old = SelectObject(dc, self->font ? self->font : GetStockObject(DEFAULT_GUI_FONT));
				InflateRect(&client, -12, -12);
				DrawTextW(dc, self->message.c_str(), -1, &client, DT_CENTER | DT_WORDBREAK | DT_NOPREFIX);
				SelectObject(dc, old);
			}
			if (msg == WM_PAINT) { EndPaint(hwnd, &paint); }
			return 0;
		}
		if (msg == WM_SIZE) { InvalidateRect(hwnd, nullptr, FALSE); }
		if (msg == WM_NCDESTROY) { SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0); }
		return DefWindowProcW(hwnd, msg, wp, lp);
	}
	void Resize()
	{
		DpiScope dpi(parent);
		if (window) { SetWindowPos(window, nullptr, rect.left, rect.top, std::max(0L, rect.right - rect.left), std::max(0L, rect.bottom - rect.top), SWP_NOZORDER | SWP_NOACTIVATE); }
	}
public:
	Handler(bool isPreview, bool usesStream) : preview(isPreview), streamInput(usesStream) { InterlockedIncrement(&Objects); }
	~Handler()
	{
		Unload();
		if (font) { DeleteObject(font); }
		InterlockedDecrement(&Objects);
	}
	IFACEMETHODIMP QueryInterface(REFIID iid, void** result) override
	{
		if (!result) { return E_POINTER; }
		*result = nullptr;
		if (iid == IID_IUnknown) { *result = static_cast<IThumbnailProvider*>(this); }
		else if (iid == IID_IThumbnailProvider && !preview) { *result = static_cast<IThumbnailProvider*>(this); }
		else if (iid == IID_IInitializeWithStream && streamInput) { *result = static_cast<IInitializeWithStream*>(this); }
		else if (iid == IID_IInitializeWithFile) { *result = static_cast<IInitializeWithFile*>(this); }
		else if (iid == IID_IPreviewHandler && preview) { *result = static_cast<IPreviewHandler*>(this); }
		else if (iid == IID_IOleWindow && preview) { *result = static_cast<IOleWindow*>(this); }
		else if (iid == IID_IObjectWithSite && preview) { *result = static_cast<IObjectWithSite*>(this); }
		else if (iid == IID_IPreviewHandlerVisuals && preview) { *result = static_cast<IPreviewHandlerVisuals*>(this); }
		if (!*result) { return E_NOINTERFACE; }
		AddRef(); return S_OK;
	}
	IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&references); }
	IFACEMETHODIMP_(ULONG) Release() override
	{
		auto count = InterlockedDecrement(&references);
		if (!count) { delete this; }
		return count;
	}
	IFACEMETHODIMP Initialize(IStream* source, DWORD) override
	{
		if (!source) { return E_INVALIDARG; }
		if (stream || !path.empty()) { return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED); }
		stream = source; return S_OK;
	}
	IFACEMETHODIMP Initialize(LPCWSTR file, DWORD) override
	{
		if (!file || !*file || PathIsRelativeW(file)) { return E_INVALIDARG; }
		if (stream || !path.empty()) { return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED); }
		auto extension = PathFindExtensionW(file);
		if (_wcsicmp(extension, L".van") && _wcsicmp(extension, L".vgrp") && _wcsicmp(extension, L".venv")) { return E_INVALIDARG; }
		try { path = file; return S_OK; } catch (...) { return E_OUTOFMEMORY; }
	}
	IFACEMETHODIMP GetThumbnail(UINT size, HBITMAP* result, WTS_ALPHATYPE* alpha) override
	{
		if (!result || !alpha) { return E_POINTER; }
		*result = nullptr; *alpha = WTSAT_UNKNOWN;
		if (!size || (!stream && path.empty())) { return E_INVALIDARG; }
		try
		{
			RenderJob task;
			auto hr = task.Start(path, stream.Get(), std::min(size, 1024u));
			if (FAILED(hr)) { return hr; }
			hr = task.Wait(); if (FAILED(hr)) { return hr; }
			*result = task.Bitmap();
			if (!*result) { return E_FAIL; }
			*alpha = WTSAT_RGB; return S_OK;
		}
		catch (...) { return E_OUTOFMEMORY; }
	}
	IFACEMETHODIMP SetWindow(HWND hwnd, const RECT* area) override
	{
		if (!hwnd || !area) { return E_INVALIDARG; }
		parent = hwnd; rect = *area;
		if (window) { SetParent(window, parent); Resize(); }
		return S_OK;
	}
	IFACEMETHODIMP SetRect(const RECT* area) override
	{
		if (!area) { return E_POINTER; }
		rect = *area; Resize(); return S_OK;
	}
	IFACEMETHODIMP DoPreview() override
	{
		if (!parent || path.empty()) { return E_UNEXPECTED; }
		if (window) { return S_OK; }
		try
		{
			DpiScope dpi(parent);
			WNDCLASSW wc{}; wc.hInstance = Module; wc.lpszClassName = WindowClass;
			wc.lpfnWndProc = WindowProc; wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
			if (!RegisterClassW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) { return LastErrorResult(); }
			window = CreateWindowExW(0, WindowClass, L"Voxel-Vorschau", WS_CHILD | WS_VISIBLE,
				0, 0, 0, 0, parent, nullptr, Module, this);
			if (!window) { return LastErrorResult(); }
			Resize();
			auto hr = render.Start(path, nullptr, 768);
			if (FAILED(hr))
			{
				wchar_t code[24]; swprintf_s(code, L" (0x%08X)", static_cast<unsigned>(hr));
				message = L"Renderprogramm: " + std::wstring(render.stage) + code;
				render.Reset();
			}
			else if (!SetTimer(window, 1, 50, nullptr)) { render.Reset(); message = L"Die Vorschau konnte nicht gestartet werden."; }
			SetWindowTextW(window, message.c_str());
			InvalidateRect(window, nullptr, FALSE);
			return S_OK;
		}
		catch (...) { return E_OUTOFMEMORY; }
	}
	IFACEMETHODIMP Unload() override
	{
		if (window) { KillTimer(window, 1); DestroyWindow(window); window = nullptr; }
		render.Reset();
		if (bitmap) { DeleteObject(bitmap); bitmap = nullptr; }
		stream.Reset(); path.clear();
		message = L"Vorschau wird geladen ...";
		return S_OK;
	}
	IFACEMETHODIMP SetFocus() override { if (window) { ::SetFocus(window); return S_OK; } return E_FAIL; }
	IFACEMETHODIMP QueryFocus(HWND* result) override { if (!result) { return E_POINTER; } *result = GetFocus(); return S_OK; }
	IFACEMETHODIMP TranslateAccelerator(MSG* msg) override
	{
		if (!msg) { return E_POINTER; }
		ComPtr<IPreviewHandlerFrame> frame;
		return site && SUCCEEDED(site.As(&frame)) ? frame->TranslateAccelerator(msg) : S_FALSE;
	}
	IFACEMETHODIMP GetWindow(HWND* result) override { if (!result) { return E_POINTER; } *result = window; return window ? S_OK : E_FAIL; }
	IFACEMETHODIMP ContextSensitiveHelp(BOOL) override { return E_NOTIMPL; }
	IFACEMETHODIMP SetSite(IUnknown* value) override { site = value; return S_OK; }
	IFACEMETHODIMP GetSite(REFIID iid, void** result) override
	{
		if (!result) { return E_POINTER; } *result = nullptr;
		return site ? site->QueryInterface(iid, result) : E_FAIL;
	}
	IFACEMETHODIMP SetBackgroundColor(COLORREF color) override { background = color; if (window) { InvalidateRect(window, nullptr, FALSE); } return S_OK; }
	IFACEMETHODIMP SetTextColor(COLORREF color) override { foreground = color; if (window) { InvalidateRect(window, nullptr, FALSE); } return S_OK; }
	IFACEMETHODIMP SetFont(const LOGFONTW* value) override
	{
		if (!value) { return E_POINTER; }
		auto replacement = CreateFontIndirectW(value); if (!replacement) { return LastErrorResult(); }
		if (font) { DeleteObject(font); } font = replacement;
		if (window) { InvalidateRect(window, nullptr, FALSE); } return S_OK;
	}
};

class Factory final : public IClassFactory
{
	long references = 1;
	bool preview, stream;
public:
	Factory(bool isPreview, bool usesStream) : preview(isPreview), stream(usesStream) { InterlockedIncrement(&Objects); }
	~Factory() { InterlockedDecrement(&Objects); }
	IFACEMETHODIMP QueryInterface(REFIID iid, void** result) override
	{
		if (!result) { return E_POINTER; } *result = nullptr;
		if (iid != IID_IUnknown && iid != IID_IClassFactory) { return E_NOINTERFACE; }
		*result = static_cast<IClassFactory*>(this); AddRef(); return S_OK;
	}
	IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&references); }
	IFACEMETHODIMP_(ULONG) Release() override { auto count = InterlockedDecrement(&references); if (!count) { delete this; } return count; }
	IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** result) override
	{
		if (!result) { return E_POINTER; } *result = nullptr;
		if (outer) { return CLASS_E_NOAGGREGATION; }
		auto handler = new(std::nothrow) Handler(preview, stream);
		if (!handler) { return E_OUTOFMEMORY; }
		auto hr = handler->QueryInterface(iid, result); handler->Release(); return hr;
	}
	IFACEMETHODIMP LockServer(BOOL lock) override { if (lock) { InterlockedIncrement(&Objects); } else { InterlockedDecrement(&Objects); } return S_OK; }
};

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** result)
{
	if (!result) { return E_POINTER; } *result = nullptr;
	if (!IsPreviewClass(clsid) && clsid != ModelThumbnailId && clsid != SceneThumbnailId) { return CLASS_E_CLASSNOTAVAILABLE; }
	auto factory = new(std::nothrow) Factory(IsPreviewClass(clsid), clsid == ModelThumbnailId);
	if (!factory) { return E_OUTOFMEMORY; }
	auto hr = factory->QueryInterface(iid, result); factory->Release(); return hr;
}
STDAPI DllCanUnloadNow() { return InterlockedCompareExchange(&Objects, 0, 0) == 0 ? S_OK : S_FALSE; }
BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID)
{
	if (reason == DLL_PROCESS_ATTACH) { Module = instance; DisableThreadLibraryCalls(instance); }
	if (reason == DLL_PROCESS_DETACH) { UnregisterClassW(WindowClass, instance); }
	return TRUE;
}
