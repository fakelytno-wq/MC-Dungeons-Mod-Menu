// Original, bounded game-thread adapter. No ProcessEvent detour or remote thread.
// SetWindowsHookEx delivers one request to the game's own window message thread.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>
#include <string.h>
#include <stddef.h>

#define MAGIC 0x45464935u
#define MESSAGE_NAME L"EmeraldForge.ItemCreation.v1"
#define MAX_ITEMS 4096

#pragma pack(push, 8)
typedef struct {
    uint32_t magic, version;
    volatile LONG state; // 0 pending, 1 executing, 2 done, -1 cancelled
    LONG result; // 1 verified, negative = refusal/error; attempted distinguishes unknown
    uint64_t deadline, base, world, instance, local, controller, pawn, stash;
    uint64_t addFunction, maxFunction, storageFunction;
    int32_t typeId, power, rarity, attempted;
    int32_t beforeCount, afterCount, storageCount, maxCount;
    unsigned char enchantments[144];
} Request;
#pragma pack(pop)
_Static_assert(sizeof(Request)==280,"IPC request size");
_Static_assert(offsetof(Request,attempted)==116,"IPC attempt offset");
_Static_assert(offsetof(Request,beforeCount)==120,"IPC item count offset");
_Static_assert(offsetof(Request,enchantments)==136,"IPC enchantment offset");

typedef void (*ProcessEventFn)(void *,void *,void *);
static BOOL read_at(uint64_t a, void *b, SIZE_T n) {
    SIZE_T got=0;
    return a>=65536 && ReadProcessMemory(GetCurrentProcess(),(void *)(uintptr_t)a,b,n,&got) && got==n;
}
static uint64_t ptr(uint64_t a) { uint64_t v=0;read_at(a,&v,8);return v; }
static int32_t i32(uint64_t a) { int32_t v=-1;read_at(a,&v,4);return v; }
static BOOL name_is(uint64_t base,int32_t id,const char *expected) {
    if(id<0||id>10000000)return FALSE;
    uint64_t names=ptr(base+0x46513B8),chunk=ptr(names+(id/16384)*8),entry=ptr(chunk+(id%16384)*8);
    int32_t h=i32(entry+8);if((h>>1)!=id||(h&1))return FALSE;
    char text[96]={0};SIZE_T n=strlen(expected)+1;
    return n<=sizeof(text)&&read_at(entry+12,text,n)&&memcmp(text,expected,n)==0;
}
static BOOL object_valid(uint64_t base,uint64_t obj) {
    uint64_t v=ptr(obj);return v>=base && v<base+0x4650000;
}
static BOOL function_valid(Request *r,uint64_t f,const char *name,int size) {
    uint16_t params=0;
    if(!object_valid(r->base,f)||!name_is(r->base,i32(f+24),name)||!name_is(r->base,i32(ptr(f+16)+24),"Function"))return FALSE;
    if(!read_at(f+0x9E,&params,2)||params!=size)return FALSE;
    uint64_t c=ptr(r->stash+16),outer=ptr(f+32);
    for(int i=0;i<10&&c;i++,c=ptr(c+64))if(c==outer)return TRUE;
    return FALSE;
}
static BOOL session_valid(Request *r) {
    return ptr(r->base+0x47540B0)==r->world && ptr(r->world+0x160)==r->instance &&
        ptr(r->local+0x30)==r->controller && ptr(r->controller+0x360)==r->pawn && ptr(r->pawn+0xEC0)==r->stash &&
        i32(r->instance+0x40)==1 && ptr(ptr(r->instance+0x38))==r->local && object_valid(r->base,r->stash);
}
static BOOL collect_items(Request *r,uint64_t *items,int *count) {
    uint64_t data=ptr(r->stash+0x300);int n=i32(r->stash+0x308),cap=i32(r->stash+0x30C);
    if(n<0||cap<n||cap>MAX_ITEMS)return FALSE;
    *count=0;
    for(int j=0;j<n;j++) {
        uint64_t slot=ptr(data+j*8);if(!slot)continue;
        if(!object_valid(r->base,slot))return FALSE;
        uint64_t item=ptr(slot+0x30);if(!item)continue;
        if(!object_valid(r->base,item)||*count>=MAX_ITEMS)return FALSE;
        items[(*count)++]=item;
    }
    uint64_t equip=ptr(r->stash+0x320);int ne=i32(r->stash+0x328),ce=i32(r->stash+0x32C);
    if(ne<0||ne>16||ce<ne||ce>64)return FALSE;
    for(int j=0;j<ne;j++) {
        uint64_t slot=ptr(equip+j*24+8);if(!slot||!object_valid(r->base,slot))return FALSE;
        uint64_t item=ptr(slot+0x30);if(!item)continue;
        if(!object_valid(r->base,item)||*count>=MAX_ITEMS)return FALSE;
        items[(*count)++]=item;
    }
    for(int i=0;i<*count;i++)for(int j=0;j<i;j++)if(items[i]==items[j])return FALSE;
    return TRUE;
}
static void execute_request(Request *r) {
    static const unsigned char code[]={0x40,0x55,0x56,0x57,0x41,0x54,0x41,0x55,0x41,0x56,0x41,0x57,0x48,0x81,0xEC,0xF0,0,0,0};
    unsigned char actual[sizeof(code)];
    r->result=-2;
    if(!session_valid(r)||!read_at(r->base+0x1244C30,actual,sizeof(actual))||memcmp(code,actual,sizeof(code)))return;
    if(!function_valid(r,r->addFunction,"ClientAddItem",0x78)||!function_valid(r,r->maxFunction,"GetMaxInventoryCount",4)||!function_valid(r,r->storageFunction,"GetNumItemsInStorageChest",4))return;
    BOOL inspect=r->typeId==0 && r->power==0;
    if(!inspect && (r->typeId<1||r->power<1||r->power>263||r->rarity<0||r->rarity>2))return;
    uint64_t *before=HeapAlloc(GetProcessHeap(),HEAP_ZERO_MEMORY,MAX_ITEMS*8),*after=HeapAlloc(GetProcessHeap(),HEAP_ZERO_MEMORY,MAX_ITEMS*8);
    if(!before||!after){r->result=-3;goto cleanup;}
    if(!collect_items(r,before,&r->beforeCount)){r->result=-4;goto cleanup;}
    ProcessEventFn pe=(ProcessEventFn)(uintptr_t)(r->base+0x1244C30);
    r->maxCount=0;r->storageCount=-1;
    pe((void *)(uintptr_t)r->stash,(void *)(uintptr_t)r->maxFunction,&r->maxCount);
    pe((void *)(uintptr_t)r->stash,(void *)(uintptr_t)r->storageFunction,&r->storageCount);
    if(inspect){r->result=2;goto cleanup;}
    // Include equipped items conservatively. Never grant at/over the actual game cap.
    if(r->maxCount<1||r->maxCount>MAX_ITEMS||r->storageCount<0||r->storageCount>MAX_ITEMS||r->beforeCount+r->storageCount>=r->maxCount){r->result=-5;goto cleanup;}
    if(!session_valid(r)||GetTickCount64()>r->deadline){r->result=-6;goto cleanup;}
    unsigned char params[0x78]={0};
    float raw=(r->power+9)/10.0f+0.00001f;
    memcpy(params+0x0C,&r->typeId,4);memcpy(params+0x14,&raw,4);params[0x38]=(unsigned char)r->rarity;
    if(r->enchantments[0]) {
        uint64_t ep=(uint64_t)(uintptr_t)r->enchantments;int32_t nine=9;
        memcpy(params+0x18,&ep,8);memcpy(params+0x20,&nine,4);memcpy(params+0x24,&nine,4);
    }
    r->attempted=1;MemoryBarrier();
    pe((void *)(uintptr_t)r->stash,(void *)(uintptr_t)r->addFunction,params);
    r->result=-7;
    if(!session_valid(r)||!collect_items(r,after,&r->afterCount)||r->afterCount!=r->beforeCount+1)goto cleanup;
    for(int i=0;i<r->beforeCount;i++) {
        BOOL found=FALSE;for(int j=0;j<r->afterCount;j++)if(before[i]==after[j]){found=TRUE;break;}
        if(!found)goto cleanup;
    }
    for(int i=0;i<r->afterCount;i++) {
        BOOL old=FALSE;for(int j=0;j<r->beforeCount;j++)if(after[i]==before[j]){old=TRUE;break;}
        if(!old) {
            float p=0;int id=i32(after[i]+0x28+0x0C);read_at(after[i]+0x28+0x14,&p,4);
            if(id==r->typeId && p>raw-0.0001f && p<raw+0.0001f)r->result=1;
        }
    }
cleanup:
    if(before)HeapFree(GetProcessHeap(),0,before);if(after)HeapFree(GetProcessHeap(),0,after);
}

__declspec(dllexport) LRESULT CALLBACK ForgeItemHook(int code,WPARAM wp,LPARAM lp) {
    if(code>=0 && wp==PM_REMOVE && lp) {
        MSG *msg=(MSG *)lp;
        if(msg->message==RegisterWindowMessageW(MESSAGE_NAME)) {
            WCHAR mapping[100];wsprintfW(mapping,L"Local\\EmeraldForge.Item.%lu.",GetCurrentProcessId());
            SIZE_T prefix=lstrlenW(mapping);uint64_t token=(uint64_t)msg->wParam;
            for(int i=0;i<16;i++)mapping[prefix+i]=L"0123456789ABCDEF"[(token>>((15-i)*4))&15];
            mapping[prefix+16]=0;
            HANDLE h=OpenFileMappingW(FILE_MAP_ALL_ACCESS,FALSE,mapping);
            if(h) {
                Request *r=MapViewOfFile(h,FILE_MAP_ALL_ACCESS,0,0,sizeof(Request));
                if(r) {
                    if(r->magic==MAGIC && r->version==1 && GetTickCount64()<=r->deadline && InterlockedCompareExchange(&r->state,1,0)==0) {
                        __try {execute_request(r);} __except(EXCEPTION_EXECUTE_HANDLER) {r->result=-8;}
                        MemoryBarrier();InterlockedExchange(&r->state,2);
                    }
                    UnmapViewOfFile(r);
                }
                CloseHandle(h);
            }
        }
    }
    return CallNextHookEx(NULL,code,wp,lp);
}
BOOL WINAPI DllMain(HINSTANCE dll,DWORD reason,LPVOID reserved) { (void)reserved;if(reason==DLL_PROCESS_ATTACH)DisableThreadLibraryCalls(dll);return TRUE; }
