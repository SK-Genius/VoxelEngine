#pragma once
#include <windows.h>

inline constexpr CLSID ModelThumbnailId = {0x74f6f0a1, 0x9927, 0x47d7, {0x94,0x4d,0x59,0xcb,0x8a,0x8f,0x84,0x61}};
inline constexpr CLSID SceneThumbnailId = {0x74f6f0a2, 0x9927, 0x47d7, {0x94,0x4d,0x59,0xcb,0x8a,0x8f,0x84,0x61}};
inline constexpr CLSID PreviewId = {0x74f6f0a5, 0x9927, 0x47d7, {0x94,0x4d,0x59,0xcb,0x8a,0x8f,0x84,0x61}};

// Installations use the last six bytes as a render-package fingerprint. A new
// identity makes Explorer release its cached provider when the package changes.
inline bool IsPreviewClass(REFCLSID id)
{
	return id.Data1 == PreviewId.Data1 && id.Data2 == PreviewId.Data2
		&& id.Data3 == PreviewId.Data3 && id.Data4[0] == 0x94 && id.Data4[1] == 0x4d;
}
