#include "kiln_native.h"
#include "services/kiln_items.h"
#include <array>
#include <cstddef>
#include <mutex>

namespace {
const KilnItemsApi* items{};
KilnOwner owner{};
struct Ticket {
    uint64_t id{};
    bool done{};
    int32_t status{};
    uint32_t before{};
    uint32_t after{};
    uint32_t paid{};
};
std::array<Ticket, 128> tickets{};
std::mutex receipt_lock;

void KILN_CALL settled(const KilnItemsUpgradeResult* result, void* user) {
    std::lock_guard guard(receipt_lock);
    auto& slot = *static_cast<Ticket*>(user);
    slot.status = result ? result->status : KILN_ITEMS_GEAR_REFUSED;
    if (result) {
        slot.before = result->gear.before.level;
        slot.after = result->gear.after.level;
        slot.paid = result->paid_from_player;
    }
    slot.done = true;
}
}

extern "C" __declspec(dllexport) int KILN_CALL kiln_native_init(const KilnNativeContext* context) {
    if (!context || context->size < sizeof(KilnNativeContext) || !context->api)
        return KILN_NATIVE_INIT_UNSUPPORTED;
    const auto* api = static_cast<const KilnItemsApi*>(context->api->service({"kiln.items", 10}, 1));
    if (!api || api->header.size < offsetof(KilnItemsApi, gear_upgrade) + sizeof(api->gear_upgrade) ||
        !api->gear_upgrade || !api->read_instances || !api->gear_read)
        return KILN_NATIVE_INIT_UNSUPPORTED;
    items = api;
    owner = context->owner;
    return KILN_NATIVE_INIT_OK;
}

extern "C" __declspec(dllexport) int KILN_CALL ember_crucible_v1_ready() {
    return items != nullptr;
}

extern "C" __declspec(dllexport) int KILN_CALL ember_crucible_v1_reforge(
    uint32_t player, uint32_t entity, uint32_t item, uint32_t expected_level, uint32_t level,
    uint32_t iron_id, uint32_t rune_id, uint64_t* ticket) {
    if (!items || !ticket || !player || !entity || !item || !iron_id || !rune_id || iron_id == rune_id ||
        level <= expected_level || level > 255)
        return -1;

    KilnItemsInstance instance{};
    instance.entity = entity;
    if (items->read_instances(&instance, 1, sizeof instance, KILN_ITEMS_READ_LOCATION) != KILN_OK ||
        !instance.stamp || instance.holder != player || instance.item != item)
        return -2;

    KilnItemsGearState state{};
    if (items->gear_read(entity, instance.stamp, &state) != KILN_OK || state.item != item ||
        state.level != expected_level || state.type_level_max <= state.type_level_min ||
        level < state.unlocked + state.type_level_min || level > state.unlocked + state.type_level_max)
        return -2;

    KilnItemsUpgradeRequest request{};
    request.size = sizeof request;
    request.flags = KILN_ITEMS_UPGRADE_WRITE;
    request.player = player;
    request.cost_count = 2;
    request.payer_count = 1;
    request.expect_available = state.available;
    request.gear.size = sizeof request.gear;
    request.gear.flags = KILN_ITEMS_GEAR_LEVEL | KILN_ITEMS_GEAR_DURABILITY_REFRESH;
    request.gear.entity = entity;
    request.gear.item = item;
    request.gear.stamp = instance.stamp;
    request.gear.level = level;
    request.payers[0] = player;
    request.costs[0] = {iron_id, level - state.level};
    request.costs[1] = {rune_id, 4 * (level - state.level)};

    std::lock_guard guard(receipt_lock);
    Ticket* slot = nullptr;
    for (auto& entry : tickets) {
        if (!entry.id) { slot = &entry; break; }
        if (entry.done && (!slot || entry.id < slot->id)) slot = &entry;
    }
    if (!slot) return -3;
    *slot = {};
    if (items->gear_upgrade(owner, &request, settled, slot, &slot->id) != KILN_OK) {
        *slot = {};
        return -3;
    }
    *ticket = slot->id;
    return 0;
}

extern "C" __declspec(dllexport) int KILN_CALL ember_crucible_v1_poll(
    uint64_t ticket, int32_t* status, uint32_t* before, uint32_t* after, uint32_t* paid) {
    std::lock_guard guard(receipt_lock);
    for (auto& slot : tickets) {
        if (slot.id != ticket) continue;
        if (!slot.done) return 0;
        *status = slot.status;
        *before = slot.before;
        *after = slot.after;
        *paid = slot.paid;
        slot = {};
        return 1;
    }
    return -1;
}
