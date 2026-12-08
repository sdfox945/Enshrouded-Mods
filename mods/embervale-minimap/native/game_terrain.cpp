// SPDX-License-Identifier: MIT
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "game_terrain.h"
#include <wincodec.h>
#include <wrl/client.h>


#include <algorithm>
#include <array>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <stdexcept>
#include <string>
#include <vector>

namespace minimap {
namespace {

namespace fs = std::filesystem;
using Microsoft::WRL::ComPtr;
constexpr unsigned tileSize = 128;
constexpr unsigned gridSide = 10;
constexpr unsigned channels = 4;

void check(HRESULT status, const char* step) {
    if (FAILED(status)) throw std::runtime_error(std::string(step) + " failed: " + std::to_string(status));
}

void blit(std::vector<std::uint8_t>& atlas, const std::vector<std::uint8_t>& tile,
          unsigned column, unsigned northDownRow) {
    for (unsigned row = 0; row < tileSize; ++row) {
        const auto offset = ((northDownRow * tileSize + row) * atlasSide + column * tileSize) * channels;
        std::copy_n(tile.begin() + row * tileSize * channels, tileSize * channels, atlas.begin() + offset);
    }
}

std::vector<std::uint8_t> decodeTiles(const fs::path& mapTileFolder, bool detailHeights) {
    ComPtr<IWICImagingFactory> factory;
    check(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&factory)),
          "WIC initialization");
    std::vector<std::uint8_t> atlas(atlasSide * atlasSide * channels);
    std::vector<std::uint8_t> tile(tileSize * tileSize * channels);
    for (unsigned column = 0; column < gridSide; ++column) {
        for (unsigned row = 0; row < gridSide; ++row) {
            // Kiln names detail tiles from south to north and shaded tiles from north to south.
            const unsigned fileRow = detailHeights ? gridSide - 1 - row : row;
            const fs::path file = mapTileFolder / (std::to_wstring(column) + L"_" + std::to_wstring(fileRow) + L".webp");
            ComPtr<IWICBitmapDecoder> decoder;
            check(factory->CreateDecoderFromFilename(file.c_str(), nullptr, GENERIC_READ,
                WICDecodeMetadataCacheOnLoad, &decoder), "game relief tile WebP decode");
            ComPtr<IWICBitmapFrameDecode> frame;
            check(decoder->GetFrame(0, &frame), "game relief tile frame");
            if (detailHeights) {
                UINT width = 0, height = 0;
                check(frame->GetSize(&width, &height), "detail height dimensions");
                if (width != 1024 || height != 1024) throw std::runtime_error("Unexpected detail height tile size");
            }
            ComPtr<IWICBitmapScaler> scale;
            check(factory->CreateBitmapScaler(&scale), "tile scaler");
            check(scale->Initialize(frame.Get(), tileSize, tileSize, WICBitmapInterpolationModeFant), "tile resize");
            ComPtr<IWICFormatConverter> convert;
            check(factory->CreateFormatConverter(&convert), "tile format converter");
            check(convert->Initialize(scale.Get(), GUID_WICPixelFormat32bppRGBA, WICBitmapDitherTypeNone,
                nullptr, 0, WICBitmapPaletteTypeCustom), "tile RGBA conversion");
            check(convert->CopyPixels(nullptr, tileSize * channels, static_cast<UINT>(tile.size()), tile.data()),
                "tile pixel copy");
            blit(atlas, tile, column, row);
        }
    }
    return atlas;
}


} // namespace

std::vector<std::uint8_t> buildMapAtlas(const std::filesystem::path& tiles, bool detailHeights) {
    const HRESULT apartment = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (apartment != RPC_E_CHANGED_MODE) check(apartment, "COM initialization");
    struct Apartment {
        bool owned;
        ~Apartment() { if (owned) CoUninitialize(); }
    } guard{SUCCEEDED(apartment)};
    return decodeTiles(tiles, detailHeights);
}


} // namespace minimap
