// SPDX-License-Identifier: MIT
#pragma once

#include <cstdint>
#include <filesystem>
#include <vector>

namespace minimap {
inline constexpr unsigned atlasSide = 1280;
std::vector<std::uint8_t> buildMapAtlas(const std::filesystem::path& tiles, bool detailHeights);
}
