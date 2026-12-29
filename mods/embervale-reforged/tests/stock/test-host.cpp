// Verify the shipped DLL's entry points and managed layout against a simulated kiln.items service.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "kiln_native.h"
#include "services/kiln_items.h"
#include <string_view>

static KilnItemsApi api{};
static KilnItemsUpgradeRequest order{};
static KilnItemsUpgradeDoneFn callback{};
static void* cookie{};

static const void* KILN_CALL service(KilnStr name,uint32_t version) {
    return std::string_view(name.ptr,name.len)=="kiln.items" && version==1 ? &api : nullptr;
}
static KilnResult KILN_CALL read_instance(KilnItemsInstance* in,uint32_t,uint32_t,uint32_t) {
    in->holder=1; in->stamp=531; in->item=1234;
    return KILN_OK;
}
static KilnResult KILN_CALL read_gear(KilnEntity,uint32_t,KilnItemsGearState* state) {
    state->item=1234; state->level=19; state->available=4; state->unlocked=2;
    state->type_level_min=5; state->type_level_max=25; state->max_available=5;
    return KILN_OK;
}
static KilnResult KILN_CALL submit(KilnOwner,const KilnItemsUpgradeRequest* r,KilnItemsUpgradeDoneFn done,
                                  void* user,uint64_t* ticket) {
    order=*r; callback=done; cookie=user; *ticket=777;
    return KILN_OK;
}
extern "C" __declspec(dllexport) int start_test(HMODULE module) {
    api.header.size=sizeof api;
    api.gear_upgrade=submit;
    api.gear_read=read_gear;
    api.read_instances=read_instance;
    KilnApi core{};
    core.service=service;
    KilnNativeContext ctx{};
    ctx.size=sizeof ctx; ctx.api=&core; ctx.owner=764;
    using Init=int(KILN_CALL*)(const KilnNativeContext*);
    auto init=reinterpret_cast<Init>(GetProcAddress(module,"kiln_native_init"));
    return init && init(&ctx)==KILN_NATIVE_INIT_OK;
}
extern "C" __declspec(dllexport) int settle_test(int status) {
    if (order.flags==0 && callback) {
        if (order.gear.flags || order.cost_count!=4 || order.payer_count!=2 ||
            order.payers[0]!=1 || order.payers[1]!=3) return 0;
        const uint32_t required[]={3250908839u,2893592883u,2135602472u,1528590138u};
        const uint32_t counts[]={1,5,25,3};
        KilnItemsUpgradeResult result{};
        result.status=status;
        result.gear.before.level=result.gear.after.level=19;
        result.cost_count=4;
        for (int i=0;i<4;i++) {
            if(order.costs[i].item!=required[i] || order.costs[i].count!=counts[i])return 0;
            if(!status)result.paid[i]=counts[i];
        }
        callback(&result,cookie);
        callback=nullptr;
        return 1;
    }
    const bool rarity=order.gear.available==5;
    if(!callback || order.gear.entity!=100 || order.gear.stamp!=531 || order.player!=1 ||
       order.payer_count!=(rarity?4:3) || order.payers[0]!=1 || order.payers[1]!=3 || order.payers[2]!=4 ||
       (rarity && order.payers[3]!=5) || order.cost_count!=2 || order.costs[0].item!=11 ||
       order.costs[1].item!=(rarity?12:13)) return 0;
    KilnItemsUpgradeResult result{};
    result.cost_count=order.cost_count;
    result.status=status;
    result.gear.before.level=19;
    const bool enhance=order.gear.unlocked==4;
    if (enhance && order.gear.flags!=(KILN_ITEMS_GEAR_UNLOCKED|KILN_ITEMS_GEAR_DURABILITY_REFRESH)) return 0;
    result.gear.after.level=status||rarity?19:enhance?21:24;
    result.gear.after.available=status||!rarity?4:5;
    result.gear.after.unlocked=enhance && !status?4:2;
    if(!status) {
        result.paid_from_player=2;
        result.paid[0]=order.costs[0].count;
        result.paid[1]=order.costs[1].count;
    }
    callback(&result,cookie);
    callback=nullptr;
    return 1;
}
