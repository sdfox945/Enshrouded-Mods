// SPDX-License-Identifier: MIT
#include <windows.h>

#include <algorithm>
#include <array>
#include <cstddef>
#include <mutex>

#include "lore_progress.h"

namespace {
constexpr uint32_t max_entries = 640;
constexpr uint64_t expiry_ms = 2500;
constexpr uint64_t refresh_ms = 500;
constexpr uint8_t compare_equals = 2;
constexpr uint8_t simple_bool = 1;
constexpr uint8_t query_satisfied = 0x04;
struct LoreKey {
    uint32_t id, player_only;
    bool operator==(const LoreKey&) const = default;
};

// The Hotfix 8 client journal evaluates this bool requirement against replicated knowledge.
struct JournalQuery {
    uint32_t id, value;
    uint8_t comparison, type, player_only, padding;
};
struct JournalOptions {
    uint32_t mode;
    uint8_t use_mode;
};
struct JournalResult {
    uint8_t error;
    uint32_t detail;
    uint8_t flags;
};
static_assert(sizeof(LoreKey) == 8 && sizeof(JournalQuery) == 12 && sizeof(JournalOptions) == 8 &&
              sizeof(JournalResult) == 12 && offsetof(JournalResult, flags) == 8);
using Evaluate = JournalResult*(KILN_CALL*)(JournalResult*, uintptr_t, const JournalQuery*, const JournalOptions*);
using Version = uint16_t(KILN_CALL*)(uintptr_t);
const KilnApi* api{};
Evaluate evaluate{};
Version knowledge_version{};
constexpr char knowledge_name[] = "G38Knowledge";

std::mutex lock;
std::array<LoreKey, max_entries> requested{};
std::array<uint8_t, max_entries> flags{};
uint32_t count{};
uint64_t request_time{}, sample_time{}, last_attempt{}, generation{};
uint16_t last_version{};
bool failed{};

bool safe_version(uintptr_t knowledge, uint16_t& version) {
    __try { version = knowledge_version(knowledge); return true; }
    __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}

bool read_lore(uintptr_t knowledge, const LoreKey* keys, uint8_t* result, uint32_t length) {
    // Journal's default progression mode (0), with the mode option enabled.
    // For a personal requirement the game resolves the active player's replica.
    const JournalOptions options{0, 1};
    __try {
        for (uint32_t i = 0; i < length; ++i) {
            JournalResult state{};
            const JournalQuery query{keys[i].id, 1, compare_equals, simple_bool,
                                     static_cast<uint8_t>(keys[i].player_only), 0};
            evaluate(&state, knowledge, &query, &options);
            // The game's journal tests bit 2. Other bits can be present in either result.
            result[i] = state.error == 0 && (state.flags & query_satisfied) != 0 ? 1 : 0;
        }
        return true;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}

void KILN_CALL after_client_tick(const KilnTickInfo*, void*) {
    const uint64_t now = GetTickCount64();
    uint64_t batch_generation;
    uint32_t length;
    {
        const std::lock_guard guard(lock);
        if (failed || !count || now - request_time >= expiry_ms || now - last_attempt < refresh_ms)
            return;
        last_attempt = now;
        batch_generation = generation;
        length = count;
    }
    const auto world = api->world(KILN_WORLD_CLIENT);
    const auto knowledge = world ? api->singleton(world, {knowledge_name, sizeof knowledge_name - 1}) : 0;
    if (!knowledge) return;

    uint16_t version{};
    const bool version_ok = safe_version(knowledge, version);
    std::array<LoreKey, max_entries> keys{};
    {
        const std::lock_guard guard(lock);
        if (batch_generation != generation) return;
        if (!version_ok) { sample_time = 0; return; }
        if (sample_time && version == last_version) { sample_time = now; return; }
        std::copy_n(requested.begin(), length, keys.begin());
    }
    std::array<uint8_t, max_entries> result{};
    const bool ok = read_lore(knowledge, keys.data(), result.data(), length);
    const std::lock_guard guard(lock);
    if (!ok) { failed = true; sample_time = 0; return; }
    if (batch_generation != generation) return;
    std::copy_n(result.begin(), length, flags.begin());
    last_version = version;
    sample_time = now;
}

template<size_t N>
bool has_code(uintptr_t address, const std::array<uint8_t, N>& expected) {
    std::array<uint8_t, N> actual{};
    SIZE_T bytes{};
    return ReadProcessMemory(GetCurrentProcess(), reinterpret_cast<const void*>(address), actual.data(),
                             actual.size(), &bytes) && bytes == N && actual == expected;
}
} // namespace

bool minimap::start_lore_progress(const KilnNativeContext& context, uintptr_t journal_query, uintptr_t version,
                                  uint32_t journal_displacement) {
    if (!journal_query || !version) return false;
    const auto base = reinterpret_cast<uintptr_t>(GetModuleHandleW(nullptr));
    const std::array<uint8_t, 15> query_entry{0x40, 0x53, 0x48, 0x83, 0xec, 0x30, 0x8b, 0x05,
        static_cast<uint8_t>(journal_displacement), static_cast<uint8_t>(journal_displacement >> 8),
        static_cast<uint8_t>(journal_displacement >> 16), static_cast<uint8_t>(journal_displacement >> 24),
        0x48, 0x8b, 0xd9};
    constexpr std::array<uint8_t, 15> version_entry{0x48, 0x8b, 0x51, 0x10, 0x48, 0x8b, 0x82, 0x60,
        0x01, 0x00, 0x00, 0x80, 0x78, 0x76, 0x00};
    if (!base || !has_code(base + journal_query, query_entry) || !has_code(base + version, version_entry)) return false;
    api = context.api;
    evaluate = reinterpret_cast<Evaluate>(base + journal_query);
    knowledge_version = reinterpret_cast<Version>(base + version);
    KilnHandle tick{};
    return api->subscribe_world_tick(context.owner, KILN_WORLD_CLIENT, KILN_TICK_POST,
                                    &after_client_tick, nullptr, &tick) == KILN_OK;
}

void minimap::reset_lore_progress() {
    const std::lock_guard guard(lock);
    ++generation;
    count = 0;
    sample_time = 0;
    last_attempt = 0;
}

extern "C" __declspec(dllexport) int KILN_CALL minimap_lore_progress(const LoreKey* keys, uint8_t* result, uint32_t length) {
    if (!keys || !result || !length || length > max_entries) return 0;
    const std::lock_guard guard(lock);
    if (failed) return 0;
    const uint64_t now = GetTickCount64();
    request_time = now;
    if (length != count || !std::equal(keys, keys + length, requested.begin())) {
        std::copy_n(keys, length, requested.begin());
        count = length;
        ++generation;
        sample_time = 0;
        return 0;
    }
    if (!sample_time || now - sample_time >= expiry_ms) return 0;
    std::copy_n(flags.begin(), length, result);
    return 1;
}
