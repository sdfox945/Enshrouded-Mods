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

struct ComApartment {
    HRESULT result = CoInitializeEx(nullptr, COINIT_MULTITHREADED);

    ComApartment() { if (result != RPC_E_CHANGED_MODE) check(result, "COM initialization"); }
    ~ComApartment() { if (SUCCEEDED(result)) CoUninitialize(); }
};

ComPtr<IWICImagingFactory> imagingFactory() {
    ComPtr<IWICImagingFactory> factory;
    check(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&factory)),
          "WIC initialization");
    return factory;
}

ComPtr<IWICBitmapFrameDecode> readFrame(IWICImagingFactory& factory, const fs::path& file) {
    ComPtr<IWICBitmapDecoder> decoder;
    check(factory.CreateDecoderFromFilename(file.c_str(), nullptr, GENERIC_READ,
        WICDecodeMetadataCacheOnLoad, &decoder), "WebP decode");
    ComPtr<IWICBitmapFrameDecode> frame;
    check(decoder->GetFrame(0, &frame), "WebP frame");
    return frame;
}

ComPtr<IWICFormatConverter> convertRgba(IWICImagingFactory& factory, IWICBitmapSource& source) {
    ComPtr<IWICFormatConverter> convert;
    check(factory.CreateFormatConverter(&convert), "WIC format converter");
    check(convert->Initialize(&source, GUID_WICPixelFormat32bppRGBA, WICBitmapDitherTypeNone,
        nullptr, 0, WICBitmapPaletteTypeCustom), "WIC RGBA conversion");
    return convert;
}

void blit(std::vector<std::uint8_t>& atlas, const std::vector<std::uint8_t>& tile,
          unsigned column, unsigned northDownRow) {
    for (unsigned row = 0; row < tileSize; ++row) {
        const auto offset = ((northDownRow * tileSize + row) * atlasSide + column * tileSize) * channels;
        std::copy_n(tile.begin() + row * tileSize * channels, tileSize * channels, atlas.begin() + offset);
    }
}

std::vector<std::uint8_t> decodeTiles(const fs::path& mapTileFolder, bool detailHeights) {
    const auto factory = imagingFactory();
    std::vector<std::uint8_t> atlas(atlasSide * atlasSide * channels);
    std::vector<std::uint8_t> tile(tileSize * tileSize * channels);
    for (unsigned column = 0; column < gridSide; ++column) {
        for (unsigned row = 0; row < gridSide; ++row) {
            // Kiln names detail tiles from south to north and shaded tiles from north to south.
            const unsigned fileRow = detailHeights ? gridSide - 1 - row : row;
            const fs::path file = mapTileFolder / (std::to_wstring(column) + L"_" + std::to_wstring(fileRow) + L".webp");
            const auto frame = readFrame(*factory.Get(), file);
            if (detailHeights) {
                UINT width = 0, height = 0;
                check(frame->GetSize(&width, &height), "detail height dimensions");
                if (width != 1024 || height != 1024) throw std::runtime_error("Unexpected detail height tile size");
            }
            ComPtr<IWICBitmapScaler> scale;
            check(factory->CreateBitmapScaler(&scale), "tile scaler");
            check(scale->Initialize(frame.Get(), tileSize, tileSize, WICBitmapInterpolationModeFant), "tile resize");
            const auto convert = convertRgba(*factory.Get(), *scale.Get());
            check(convert->CopyPixels(nullptr, tileSize * channels, static_cast<UINT>(tile.size()), tile.data()),
                "tile pixel copy");
            blit(atlas, tile, column, row);
        }
    }
    return atlas;
}


} // namespace

std::vector<std::uint8_t> buildMapAtlas(const std::filesystem::path& tiles, bool detailHeights) {
    const ComApartment apartment;
    return decodeTiles(tiles, detailHeights);
}

bool readMapIcon(const std::filesystem::path& file, std::uint8_t* rgba) {
    const ComApartment apartment;
    const auto factory = imagingFactory();
    const auto frame = readFrame(*factory.Get(), file);
    UINT width = 0, height = 0;
    check(frame->GetSize(&width, &height), "map icon dimensions");
    const unsigned largest = std::max(width, height);
    if (!width || !height || largest > 512) return false;
    ComPtr<IWICBitmapScaler> scale;
    IWICBitmapSource* source = frame.Get();
    if (largest > mapIconSide) {
        width = std::max(1u, width * mapIconSide / largest);
        height = std::max(1u, height * mapIconSide / largest);
        check(factory->CreateBitmapScaler(&scale), "map icon scaler");
        check(scale->Initialize(source, width, height, WICBitmapInterpolationModeFant), "map icon resize");
        source = scale.Get();
    }

    const auto convert = convertRgba(*factory.Get(), *source);
    constexpr unsigned iconBytes = mapIconSide * mapIconSide * channels;
    std::array<std::uint8_t, iconBytes> pixels;
    const unsigned stride = width * channels;
    check(convert->CopyPixels(nullptr, stride, stride * height, pixels.data()), "map icon pixel copy");
    std::fill_n(rgba, iconBytes, std::uint8_t{});
    const unsigned left = (mapIconSide - width) / 2;
    const unsigned top = (mapIconSide - height) / 2;
    for (unsigned row = 0; row < height; ++row) {
        const auto offset = ((top + row) * mapIconSide + left) * channels;
        std::copy_n(pixels.begin() + row * stride, stride, rgba + offset);
    }
    return true;
}

} // namespace minimap
