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
    uint32_t needed[8]{};
    uint32_t total{};
    uint32_t count{};
    uint32_t exact{};
    uint32_t slots{};
    uint32_t unlocked{};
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
        slot.exact = result->cost_count==slot.count;
        for (unsigned i=0; i<slot.count; ++i) {
            slot.total += result->paid[i];
            if (slot.needed[i]!=result->paid[i]) slot.exact=0;
        }
        slot.slots = result->gear.after.available;
        slot.unlocked = result->gear.after.unlocked;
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

extern "C" __declspec(dllexport) int KILN_CALL ember_crucible_v4_enhance() {
    return items ? 1 : 0;
}

// ABI 3 uses only fixed-width fields. The server supplies validated payers in withdrawal order.
struct ForgeOrder {
    uint32_t size, player, entity, stamp, item, level, slots, unlocked;
    uint32_t target; // 0 adds one locked slot. UINT32_MAX pays only, without writing the anchor.
    uint32_t cost_count, payer_count;
    uint32_t payers[8], ids[8], amounts[8];
};
static_assert(sizeof(ForgeOrder) == 35 * sizeof(uint32_t));
extern "C" __declspec(dllexport) int KILN_CALL ember_crucible_v3_ready() {
    return items ? sizeof(ForgeOrder) : 0;
}

extern "C" __declspec(dllexport) int KILN_CALL ember_crucible_v3_submit(const ForgeOrder* order, uint64_t* ticket) {
    if (!items || !ticket || !order || order->size != sizeof(ForgeOrder)) return -1;
    const auto& o = *order;
    if (!o.player || !o.entity || !o.stamp || !o.item || !o.cost_count || o.cost_count>8 ||
        !o.payer_count || o.payer_count>8) return -1;

    KilnItemsInstance instance{};
    instance.entity = o.entity;
    if (items->read_instances(&instance, 1, sizeof instance, KILN_ITEMS_READ_LOCATION) != KILN_OK ||
        instance.stamp != o.stamp || instance.holder != o.player || instance.item != o.item) return -2;
    KilnItemsGearState state{};
    if (items->gear_read(o.entity, o.stamp, &state) != KILN_OK || state.item != o.item ||
        state.level != o.level || state.available != o.slots || state.unlocked != o.unlocked) return -2;

    KilnItemsUpgradeRequest request{};
    request.size = sizeof request;
    request.flags = KILN_ITEMS_UPGRADE_WRITE;
    request.player = o.player;
    request.cost_count = o.cost_count;
    request.payer_count = o.payer_count;
    request.expect_available = state.available;
    request.gear.size = sizeof request.gear;
    request.gear.flags = KILN_ITEMS_GEAR_DURABILITY_REFRESH;
    request.gear.entity = o.entity;
    request.gear.item = o.item;
    request.gear.stamp = o.stamp;
    if (o.target==UINT32_MAX) {
        request.flags = 0;
        request.gear.flags = 0;
    } else if (o.target >= 0x101 && o.target <= 0x105) {
        // One native paid write unlocks the entire ordered prefix and advances Level by the delta.
        const auto count = o.target - 0x100;
        if (count <= state.unlocked || count > state.available || o.cost_count > 2 ||
            !state.level || state.level + count - state.unlocked > 255) return -2;
        request.gear.flags |= KILN_ITEMS_GEAR_UNLOCKED;
        request.gear.unlocked = static_cast<uint8_t>(count);
    } else if (o.target) {
        if (o.target <= o.level || o.target > 255 || state.type_level_max <= state.type_level_min ||
            o.target < o.unlocked + state.type_level_min || o.target > o.unlocked + state.type_level_max || o.cost_count < 2) return -2;
        request.gear.flags |= KILN_ITEMS_GEAR_LEVEL;
        request.gear.level = o.target;
    } else {
        if (o.slots < 1 || o.slots >= 5 || o.slots >= state.max_available ||
            o.cost_count!=2) return -2;
        request.gear.flags |= KILN_ITEMS_GEAR_AVAILABLE;
        request.gear.available = static_cast<uint8_t>(o.slots+1);
    }
    for (uint32_t i=0; i<o.payer_count; ++i) {
        if (!o.payers[i]) return -1;
        for (uint32_t j=0; j<i; ++j) if (o.payers[j] == o.payers[i]) return -1;
        request.payers[i] = o.payers[i];
    }
    for(uint32_t i=0; i<o.cost_count; ++i) {
        if (!o.ids[i] || !o.amounts[i] || o.amounts[i]>KILN_ITEMS_UPGRADE_MAX_COUNT) return -1;
        for (uint32_t j=0; j<i; ++j) if(o.ids[i]==o.ids[j]) return -1;
        request.costs[i]={o.ids[i],o.amounts[i]};
    }
    std::lock_guard guard(receipt_lock);
    Ticket* slot = nullptr;
    for (auto& entry : tickets) {
        if (!entry.id) { slot = &entry; break; }
        if (entry.done && (!slot || entry.id < slot->id)) slot = &entry;
    }
    if (!slot) return -3;
    *slot = {};
    slot->count=o.cost_count;
    for (uint32_t i=0; i<o.cost_count; ++i) slot->needed[i]=o.amounts[i];
    if (items->gear_upgrade(owner, &request, settled, slot, &slot->id) != KILN_OK) {
        *slot = {};
        return -3;
    }
    *ticket = slot->id;
    return 0;
}

extern "C" __declspec(dllexport) int KILN_CALL ember_crucible_v3_poll(
    uint64_t ticket, int32_t* status, uint32_t* before, uint32_t* after, uint32_t* paid,
    uint32_t* exact, uint32_t* slots, uint32_t* unlocked) {
    if (!ticket || !status || !before || !after || !paid || !exact || !slots || !unlocked) return -1;
    std::lock_guard guard(receipt_lock);
    for (auto& slot : tickets) {
        if (slot.id != ticket) continue;
        if (!slot.done) return 0;
        *status = slot.status;
        *before = slot.before;
        *after = slot.after;
        *paid = slot.total;
        *exact = slot.exact;
        *slots = slot.slots;
        *unlocked = slot.unlocked;
        slot = {};
        return 1;
    }
    return -1;
}
