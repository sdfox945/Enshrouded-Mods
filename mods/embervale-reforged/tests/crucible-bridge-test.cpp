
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
    state->max_available = 5;
    state->unlocked = 2;
    return KILN_OK;
}
KilnResult KILN_CALL submit(KilnOwner owner, const KilnItemsUpgradeRequest* request, KilnItemsUpgradeDoneFn done, void* user, uint64_t* ticket) {
    assert(owner == 764 && request->player == 16 && request->expect_available == 3);
    assert(request->gear.stamp == 531);
    assert(request->costs[0].item==55 && request->payer_count>0 && request->payer_count<=8);
    if (!request->flags) {
        assert(request->cost_count==8 && request->gear.flags==0 && !request->gear.level && !request->gear.available);
    } else if (request->gear.unlocked) {
        assert(request->gear.unlocked == 3 && request->cost_count==2);
        assert(request->gear.flags == (KILN_ITEMS_GEAR_UNLOCKED | KILN_ITEMS_GEAR_DURABILITY_REFRESH));
    } else if(request->gear.level) {
        assert(request->gear.level==17);
        assert(request->gear.flags == (KILN_ITEMS_GEAR_LEVEL | KILN_ITEMS_GEAR_DURABILITY_REFRESH));
        assert(request->cost_count==2 && request->costs[0].count==5);
        assert(request->costs[1].item==66 && request->costs[1].count==20);
    } else {
        assert(request->gear.available==4 && request->gear.flags==(KILN_ITEMS_GEAR_AVAILABLE|KILN_ITEMS_GEAR_DURABILITY_REFRESH));
        assert(request->cost_count==2 && request->costs[0].count==5);
    }
    for(uint32_t i=0;i<request->payer_count;++i) assert(request->payers[i]==16+i);
    callback=done;
    cookie=user;
    *ticket=42+submitted++;
    return KILN_OK;
}
}
int main() {
    fake.header.size=sizeof fake;
    fake.gear_upgrade=submit;
    fake.gear_read=read_gear;
    fake.read_instances=read_instance;
    KilnApi api{};
    api.service=service;
    KilnNativeContext init{};
    init.size=sizeof init;
    init.api=&api;
    init.owner=764;
    assert(kiln_native_init(&init)==KILN_NATIVE_INIT_OK && ember_crucible_v3_ready()==sizeof(ForgeOrder));
    assert(ember_crucible_v4_enhance()==1);
    for (uint32_t level : {0u,17u,259u}) {
        ForgeOrder o{sizeof(ForgeOrder),16,100,531,1234,12,3,2,level,2,8,{16,17,18,19,20,21,22,23},{55,66},{5,20}};
        uint64_t ticket;
        int start=submitted;
        holder=17;
        assert(ember_crucible_v3_submit(&o,&ticket)==-2);
        holder=16;
        for (int invalid=0;invalid<8;++invalid) {
            auto bad=o;
            switch(invalid) {
                case 0: bad.stamp++; break;
                case 1: bad.level--; break;
                case 2: bad.slots--; break;
                case 3: bad.payer_count=9; break;
                case 4: bad.payers[3]=16; break;
                case 5: bad.payers[0]=0; break;
                case 6: bad.amounts[0]=0; break;
                case 7: bad.target=23; break;
            }
            assert(ember_crucible_v3_submit(&bad,&ticket)<0);
        }
        assert(submitted==start);
        for (unsigned n : {1u,2u,8u}) {
            o.payer_count=n;
            assert(ember_crucible_v3_submit(&o,&ticket)==0);
            int32_t status;
            uint32_t before,after,paid,extra,slots,unlocked;
            auto poll=[&](){return ember_crucible_v3_poll(ticket,&status,&before,&after,&paid,&extra,&slots,&unlocked);};
            assert(poll()==0);
            KilnItemsUpgradeResult result{};
            result.status=KILN_ITEMS_GEAR_DONE;
            result.gear.before.level=12;
            result.gear.after.level=level==259?13:level?17:12;
            result.gear.after.available=level?3:4;
            result.gear.after.unlocked=level==259?3:2;
            result.paid_from_player=1;
            result.cost_count=2;
            result.paid[0]=5;
            result.paid[1]=20;
            callback(&result,cookie);
            assert(poll()==1 && status==0 && before==12 && after==(level==259?13:level?17:12));
            assert(paid==25 && extra==1 && slots==(level?3:4) && unlocked==(level==259?3:2));
            assert(poll()==-1);
        }
        assert(submitted==start+3);
    }
    ForgeOrder pay{sizeof(ForgeOrder),16,100,531,1234,12,3,2,UINT32_MAX,8,8,
        {16,17,18,19,20,21,22,23},{55,66,77,88,99,110,121,132},{5,20,10,20,30,30,50,60}};
    uint64_t id;
    assert(ember_crucible_v3_submit(&pay,&id)==0);
    KilnItemsUpgradeResult r{};
    r.cost_count=8;
    for(int i=0;i<8;i++) r.paid[i]=pay.amounts[i];
    callback(&r,cookie);
    int32_t code; uint32_t a,b,c,d,e,f;
    assert(ember_crucible_v3_poll(id,&code,&a,&b,&c,&d,&e,&f)==1 && code==0 && d==1 && c==225);
    pay.cost_count=9;
    assert(ember_crucible_v3_submit(&pay,&id)==-1);
    std::puts("PASS native v4 enhance, rarity and level, stale stamp, ownership, limits, 1/2/8 payers, split receipt and one settlement");
}
