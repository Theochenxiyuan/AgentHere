#pragma once

#include <windows.h>

// {7E4D92B1-8C35-4A6E-9F14-2B8D6C5E0A93}
inline constexpr CLSID CLSID_AgentHereCommand = {
    0x7e4d92b1,
    0x8c35,
    0x4a6e,
    {0x9f, 0x14, 0x2b, 0x8d, 0x6c, 0x5e, 0x0a, 0x93}};

void ModuleAddRef() noexcept;
void ModuleRelease() noexcept;
HMODULE ModuleHandle() noexcept;
HRESULT CreateExplorerCommand(REFIID interfaceId, void** result) noexcept;
