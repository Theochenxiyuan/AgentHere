#pragma once

#include <windows.h>

#include <string>
#include <vector>

struct ExplorerSelectionContext
{
    std::wstring workingDirectory;
    std::vector<std::wstring> selectedPaths;
    DWORD totalSelectedCount{0};
    POINT cursorPosition{};
    bool hasCursorPosition{false};
    HWND explorerWindow{nullptr};
    std::wstring invocationKind;
};

[[nodiscard]] bool SendExplorerActivation(const ExplorerSelectionContext& context) noexcept;
