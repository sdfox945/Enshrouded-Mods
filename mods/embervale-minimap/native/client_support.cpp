// SPDX-License-Identifier: MIT
#include <windows.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstring>
#include <mutex>

#include "kiln_native.h"
#include "kiln_hook.hpp"
#include "game_terrain.h"
#include "lore_progress.h"

namespace {
struct ClientHookSites {
    char sha256[65];
    uintptr_t selected_character;
    uintptr_t local_weather;
    uintptr_t journal_query{};
    uintptr_t knowledge_version{};
    uint32_t journal_displacement{};
};

constexpr std::array client_builds{
    // Steam client 27093864 (Enshrouded 1.0.2.3).
    ClientHookSites{"12360f808cd3116e4169269e7f8ffd012cdb37ed38956c8dbfebf3bc0bb4bc33", 0xe00490, 0x30662d},
    // Steam client 27234833 (Enshrouded 1.0.2.4).
    ClientHookSites{"598f0973a2bc5752f0e9ce1f70a5fccbe1387f9b9a0a19100b8aa80dabdf21d6", 0xe00760, 0x30671d, 0xf2b9a0, 0xf2a020, 0x00ec4e78},
    // Steam client 27410447 (Enshrouded 1.0.2.5).
    ClientHookSites{"189a2b130a91ebcd87a5735c48e54ec6f6e29f8c91db6d49c3fece672add8478", 0xe00830, 0x30671d, 0xf2ba70, 0xf2a0f0, 0x00ec4e28},
};
constexpr uintptr_t save_manager_character_record = 0x64948;
constexpr uintptr_t character_record_name = 0x20;
constexpr std::array<uint8_t, 11> character_code{0x48, 0x8d, 0x82, 0x48, 0x49, 0x06, 0x00, 0x48, 0x89, 0x41, 0x08};
constexpr std::array<uint8_t, 13> weather_code{0x48, 0x8d, 0x95, 0xa8, 0x01, 0x00, 0x00, 0x49, 0x8b, 0xcc, 0x0f, 0x10, 0x00};

kiln::MidHook2 character_hook, weather_hook;
std::mutex character_lock;
std::array<char, 256> character{};
uint32_t character_length{};
std::atomic<bool> world_live{false};
std::atomic<uint64_t> weather{};

template<class T>
bool read(uintptr_t address, T& value) {
    SIZE_T bytes{};
    return address && ReadProcessMemory(GetCurrentProcess(), reinterpret_cast<const void*>(address),
                                        &value, sizeof value, &bytes) && bytes == sizeof value;
}

void selected_character(KilnRegisters& registers) {
    // The game's character-slot getter is about to return a successfully selected record.
    std::array<char, 256> name{};
    uint32_t length = 0;
    if (registers.rdx && read(registers.rdx + save_manager_character_record + character_record_name, name)) {
        const auto end = std::find(name.begin(), name.end(), '\0');
        if (end != name.end()) length = static_cast<uint32_t>(end - name.begin());
    }
    const std::lock_guard lock(character_lock);
    character = name;
    character_length = length;
}

void observe_weather(KilnRegisters& registers) {
    const uint64_t now = GetTickCount64();
    if (!world_live.load(std::memory_order_acquire) || now - (weather.load(std::memory_order_relaxed) >> 16) < 200) return;
    std::array<float, 4> weights{};
    if (!read(registers.rax, weights)) return;
    float sum = 0;
    size_t best = 0;
    for (size_t i = 0; i < weights.size(); ++i) {
        if (!std::isfinite(weights[i]) || weights[i] < -0.0001f || weights[i] > 1.0001f) return;
        sum += weights[i];
        if (weights[i] > weights[best]) best = i;
    }
    if (std::abs(sum - 1) > 0.01f) return;
    constexpr uint32_t kind[]{1, 3, 4, 5};
    weather.store((now << 16) | kind[best], std::memory_order_release);
}

void KILN_CALL on_world(const KilnWorldEvent* event, void*) {
    if (event->kind != KILN_WORLD_CLIENT) return;
    bool started = event->event == KILN_WORLD_STARTED;
    world_live.store(started, std::memory_order_release);
    weather.store(0, std::memory_order_release);
    minimap::reset_lore_progress();
    if (!started) {
        const std::lock_guard lock(character_lock);
        character_length = 0;
    }
}

template<size_t N>
bool install(const KilnNativeContext& ctx, kiln::MidHook2& hook, uintptr_t rva, const std::array<uint8_t, N>& code,
             void (*observe)(KilnRegisters&), const char* label) {
    const auto base = reinterpret_cast<uintptr_t>(GetModuleHandleW(nullptr));
    std::array<uint8_t, N> bytes{};
    return base && read(base + rva, bytes) && code == bytes &&
        hook.install_checked(ctx.api, ctx.owner, base + rva, observe, label);
}
}  // namespace

extern "C" __declspec(dllexport) uint32_t KILN_CALL minimap_character_name(char* dst, uint32_t capacity) {
    const std::lock_guard lock(character_lock);
    if (!dst || capacity < character_length || !character_length) return 0;
    std::memcpy(dst, character.data(), character_length);
    return character_length;
}

extern "C" __declspec(dllexport) uint32_t KILN_CALL minimap_weather() {
    const auto value = weather.load(std::memory_order_acquire);
    return world_live.load(std::memory_order_acquire) && GetTickCount64() - (value >> 16) < 2000
        ? static_cast<uint32_t>(value & 0xffff) : 0;
}

static int read_map_atlas(const wchar_t* tile_directory, uint8_t* dst, size_t capacity, bool detail_heights) {
    constexpr size_t atlas_bytes = minimap::atlasSide * minimap::atlasSide * 4;
    if (!tile_directory || !dst || capacity != atlas_bytes) return 0;
    try {
        const auto atlas = minimap::buildMapAtlas(tile_directory, detail_heights);
        if (atlas.size() != capacity) return 0;
        std::memcpy(dst, atlas.data(), capacity);
        return 1;
    } catch (...) { return 0; }
}

extern "C" __declspec(dllexport) int KILN_CALL minimap_read_game_terrain(const wchar_t* tile_directory,
                                                                        uint8_t* dst, size_t capacity) {
    return read_map_atlas(tile_directory, dst, capacity, false);
}

extern "C" __declspec(dllexport) int KILN_CALL minimap_read_detail_heights(const wchar_t* tile_directory,
                                                                          uint8_t* dst, size_t capacity) {
    return read_map_atlas(tile_directory, dst, capacity, true);
}

extern "C" __declspec(dllexport) int KILN_CALL minimap_read_map_icon(const wchar_t* file,
                                                                     uint8_t* dst, size_t capacity) {
    constexpr size_t iconBytes = minimap::mapIconSide * minimap::mapIconSide * 4;
    if (!file || !dst || capacity != iconBytes) return 0;
    try { return minimap::readMapIcon(file, dst) ? 1 : 0; }
    catch (...) { return 0; }
}

extern "C" __declspec(dllexport) int KILN_CALL kiln_native_init(const KilnNativeContext* ctx) {
    if (!ctx || ctx->size < sizeof(KilnNativeContext) || ctx->side != KILN_SIDE_CLIENT || !ctx->api)
        return KILN_NATIVE_INIT_UNSUPPORTED;
    const auto terrain_only = [ctx]() {
        constexpr char message[] =
            "Minimap terrain decoding ready. Character, weather and journal hooks are unavailable on this client.";
        ctx->api->log(ctx->owner, KILN_LOG_WARN, {message, sizeof message - 1});
        return KILN_NATIVE_INIT_OK;
    };
    if (!ctx->hooks_enabled) return terrain_only();
    KilnBuildInfo build{};
    build.size = sizeof build;
    if (ctx->api->build_info(&build) != KILN_OK || !build.verified)
        return terrain_only();
    const auto sites = std::find_if(client_builds.begin(), client_builds.end(), [&build](const auto& candidate) {
        return std::memcmp(build.exe_sha256, candidate.sha256, sizeof candidate.sha256) == 0;
    });
    if (sites == client_builds.end()) return terrain_only();

    KilnHandle world{};
    if (ctx->api->subscribe_world(ctx->owner, &on_world, nullptr, &world) != KILN_OK)
        return terrain_only();
    const bool name_ok = install(*ctx, character_hook, sites->selected_character, character_code,
                                 &selected_character, "minimap/SelectedCharacter");
    const bool weather_ok = install(*ctx, weather_hook, sites->local_weather, weather_code,
                                    &observe_weather, "minimap/LocalWeather");
    const bool lore_ok = minimap::start_lore_progress(*ctx, sites->journal_query, sites->knowledge_version,
                                                      sites->journal_displacement);
    if (!name_ok || !weather_ok) {
        constexpr char names[] = "Minimap character-name observation unavailable.";
        constexpr char climate[] = "Minimap local-weather observation unavailable.";
        if (!name_ok) ctx->api->log(ctx->owner, KILN_LOG_WARN, {names, sizeof names - 1});
        if (!weather_ok) ctx->api->log(ctx->owner, KILN_LOG_WARN, {climate, sizeof climate - 1});
    }
    if (sites->journal_query && !lore_ok) {
        constexpr char lore[] = "Minimap client journal lore progress unavailable.";
        ctx->api->log(ctx->owner, KILN_LOG_WARN, {lore, sizeof lore - 1});
    }
    return KILN_NATIVE_INIT_OK;
}
