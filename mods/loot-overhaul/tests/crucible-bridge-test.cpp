
#include "kiln_native.h"
#include "services/kiln_items.h"
#include <cassert>
#include <cstdio>
#include <string_view>
#include "ember-crucible-native.cpp"

namespace {
KilnItemsApi fake{};
uint32_t holder = 16;
uint32_t current_level = 12;
KilnItemsUpgradeDoneFn callback{};
void* cookie{};
int submitted = 0;

const void* KILN_CALL service(KilnStr name, uint32_t version) {
    return std::string_view(name.ptr, name.len) == "kiln.items" && version == 1 ? &fake : nullptr;
}
KilnResult KILN_CALL read_instance(KilnItemsInstance* input, uint32_t count, uint32_t size, uint32_t flags) {
    assert(count == 1 && size == sizeof *input && flags == KILN_ITEMS_READ_LOCATION && input->entity == 100);
    input->holder = holder;
    input->item = 1234;
    input->stamp = 531;
    return KILN_OK;
}
KilnResult KILN_CALL read_gear(KilnEntity entity, uint32_t stamp, KilnItemsGearState* state) {
    assert(entity == 100 && stamp == 531);
    state->item = 1234;
    state->level = current_level;
    state->type_level_min = 5;
    state->type_level_max = 20;
    state->available = 3;
    state->unlocked = 2;
    return KILN_OK;
}
KilnResult KILN_CALL submit(KilnOwner owner, const KilnItemsUpgradeRequest* request, KilnItemsUpgradeDoneFn done, void* user, uint64_t* ticket) {
    assert(owner == 764 && request->player == 16 && request->expect_available == 3);
    assert(request->gear.stamp == 531 && request->gear.level == 17 && request->flags == KILN_ITEMS_UPGRADE_WRITE);
    assert(request->gear.flags == (KILN_ITEMS_GEAR_LEVEL | KILN_ITEMS_GEAR_DURABILITY_REFRESH));
    assert(request->cost_count == 2 && request->costs[0].item == 55 && request->costs[0].count == 5);
    assert(request->costs[1].item == 66 && request->costs[1].count == 20 && request->payers[0] == 16);
    callback = done;
    cookie = user;
    *ticket = 42;
    ++submitted;
    return KILN_OK;
}
}
int main() {
    fake.header.size = sizeof fake;
    fake.gear_upgrade = submit;
    fake.gear_read = read_gear;
    fake.read_instances = read_instance;
    KilnApi api{};
    api.service = service;
    KilnNativeContext init{};
    init.size = sizeof init;
    init.api = &api;
    init.owner = 764;
    assert(kiln_native_init(&init) == KILN_NATIVE_INIT_OK && ember_crucible_v1_ready() == 1);
    uint64_t ticket;
    holder = 17;
    assert(ember_crucible_v1_reforge(16,100,1234,12,17,55,66,&ticket) == -2 && submitted == 0);
    holder = 16;
    assert(ember_crucible_v1_reforge(16,100,1234,11,17,55,66,&ticket) == -2 && submitted == 0);
    assert(ember_crucible_v1_reforge(16,100,1234,12,23,55,66,&ticket) == -2 && submitted == 0);
    assert(ember_crucible_v1_reforge(16,100,1234,12,17,55,66,&ticket) == 0 && ticket == 42 && submitted == 1);
    int32_t status;
    uint32_t before, after, paid;
    assert(ember_crucible_v1_poll(ticket,&status,&before,&after,&paid) == 0);
    KilnItemsUpgradeResult result{};
    result.status = KILN_ITEMS_GEAR_DONE;
    result.gear.before.level = 12;
    result.gear.after.level = 17;
    result.paid_from_player = 25;
    callback(&result,cookie);
    assert(ember_crucible_v1_poll(ticket,&status,&before,&after,&paid) == 1);
    assert(status == 0 && before == 12 && after == 17 && paid == 25);
    assert(ember_crucible_v1_poll(ticket,&status,&before,&after,&paid) == -1);
    std::puts("PASS: ownership and stale-level rejection, native limit, combined debit/write request, one settled receipt");
}
