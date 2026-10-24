// One-shot diagnostic attachment to the explicitly selected local Human.exe only.
// Unity operations are scheduled by the managed entrypoint on NetGame.preUpdate.
#define UNICODE
#define _UNICODE
#include <windows.h>
#include <psapi.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <wchar.h>
#include <stddef.h>

typedef struct { uint64_t thread, assembly, image, klass, method, exception; } Result;
static unsigned char code[2048];static size_t used;
static void bytes(const unsigned char *v,size_t n){memcpy(code+used,v,n);used+=n;}
static void op(unsigned char b){code[used++]=b;}
static void imm(uint64_t v){memcpy(code+used,&v,8);used+=8;}
static void rax(uint64_t v){op(0x48);op(0xb8);imm(v);}
static void rcx(uint64_t v){op(0x48);op(0xb9);imm(v);}
static void rdx(uint64_t v){op(0x48);op(0xba);imm(v);}
static void r8(uint64_t v){op(0x49);op(0xb8);imm(v);}
static void r9(uint64_t v){op(0x49);op(0xb9);imm(v);}
static void call(uint64_t fn){rax(fn);op(0xff);op(0xd0);}
static void save(uint64_t address){op(0x48);op(0xa3);imm(address);}
static void use_rax_as_rcx(void){const unsigned char v[]={0x48,0x89,0xc1};bytes(v,sizeof(v));}
static size_t check_nonzero(void){const unsigned char v[]={0x48,0x85,0xc0,0x0f,0x84,0,0,0,0};bytes(v,sizeof(v));return used-4;}
static void fix_jump(size_t at,size_t target){int32_t diff=(int32_t)(target-(at+4));memcpy(code+at,&diff,4);}
static uint64_t exported(HMODULE local,uint64_t remote,const char *name){FARPROC fn=GetProcAddress(local,name);if(!fn){fprintf(stderr,"Missing Mono export: %s\n",name);exit(6);}return remote+(uint64_t)((unsigned char*)fn-(unsigned char*)local);}

int wmain(int argc,wchar_t **argv)
{
    if(argc!=3){fwprintf(stderr,L"Usage: AttachOwnBodyProbe <PID> <managed probe DLL>\n");return 2;}
    DWORD pid=wcstoul(argv[1],NULL,10);
    HANDLE process=OpenProcess(PROCESS_QUERY_INFORMATION|PROCESS_VM_READ|PROCESS_VM_WRITE|PROCESS_VM_OPERATION|PROCESS_CREATE_THREAD,FALSE,pid);
    if(!process){fprintf(stderr,"OpenProcess failed: %lu\n",GetLastError());return 3;}
    wchar_t exe[32768];DWORD length=32768;
    if(!QueryFullProcessImageNameW(process,0,exe,&length) || _wcsicmp(exe,L"E:\\SteamLibrary\\steamapps\\common\\Human Fall Flat\\Human.exe")){
        fwprintf(stderr,L"Target is not the authorized game executable\n");CloseHandle(process);return 4;
    }
    HMODULE modules[1024];DWORD needed=0;HMODULE remoteMono=NULL;wchar_t monoPath[32768];
    if(!EnumProcessModulesEx(process,modules,sizeof(modules),&needed,LIST_MODULES_64BIT)){CloseHandle(process);return 5;}
    for(DWORD i=0;i<needed/sizeof(HMODULE) && i<1024;i++){
        wchar_t name[MAX_PATH];GetModuleBaseNameW(process,modules[i],name,MAX_PATH);
        if(!_wcsicmp(name,L"mono-2.0-bdwgc.dll")){remoteMono=modules[i];GetModuleFileNameExW(process,modules[i],monoPath,32768);break;}
    }
    if(!remoteMono){fprintf(stderr,"No loaded game Mono runtime\n");CloseHandle(process);return 5;}
    HMODULE localMono=LoadLibraryExW(monoPath,NULL,DONT_RESOLVE_DLL_REFERENCES);
    if(!localMono){fprintf(stderr,"Cannot map exact Mono exports\n");CloseHandle(process);return 6;}
    uint64_t base=(uint64_t)remoteMono;
    uint64_t root=exported(localMono,base,"mono_get_root_domain"),attach=exported(localMono,base,"mono_thread_attach");
    uint64_t open=exported(localMono,base,"mono_domain_assembly_open"),image=exported(localMono,base,"mono_assembly_get_image");
    uint64_t klass=exported(localMono,base,"mono_class_from_name"),method=exported(localMono,base,"mono_class_get_method_from_name");
    uint64_t invoke=exported(localMono,base,"mono_runtime_invoke"),detach=exported(localMono,base,"mono_thread_detach");
    unsigned char data[4096]={0};
    int count=WideCharToMultiByte(CP_UTF8,0,argv[2],-1,(char*)data+256,3000,NULL,NULL);
    if(count<=0){fprintf(stderr,"Invalid probe path\n");return 7;}
    strcpy_s((char*)data+3500,100,"YxModDiagnostics");strcpy_s((char*)data+3600,100,"OwnBodyEntry");strcpy_s((char*)data+3700,100,"Start");
    void *remoteData=VirtualAllocEx(process,NULL,sizeof(data),MEM_COMMIT|MEM_RESERVE,PAGE_READWRITE);
    void *remoteCode=VirtualAllocEx(process,NULL,sizeof(code),MEM_COMMIT|MEM_RESERVE,PAGE_READWRITE);
    if(!remoteData || !remoteCode){fprintf(stderr,"Remote allocation failed\n");return 8;}
    uint64_t d=(uint64_t)remoteData;size_t jumps[5],jumpCount=0;
    const unsigned char prolog[]={0x48,0x83,0xec,0x28};bytes(prolog,sizeof(prolog));
    call(root);use_rax_as_rcx();call(attach);save(d+offsetof(Result,thread));jumps[jumpCount++]=check_nonzero();
    call(root);use_rax_as_rcx();rdx(d+256);call(open);save(d+offsetof(Result,assembly));jumps[jumpCount++]=check_nonzero();
    use_rax_as_rcx();call(image);save(d+offsetof(Result,image));jumps[jumpCount++]=check_nonzero();
    use_rax_as_rcx();rdx(d+3500);r8(d+3600);call(klass);save(d+offsetof(Result,klass));jumps[jumpCount++]=check_nonzero();
    use_rax_as_rcx();rdx(d+3700);r8(0);call(method);save(d+offsetof(Result,method));jumps[jumpCount++]=check_nonzero();
    use_rax_as_rcx();rdx(0);r8(0);r9(d+offsetof(Result,exception));call(invoke);
    size_t cleanup=used;
    rax(d+offsetof(Result,thread));const unsigned char load[]={0x48,0x8b,0x08};bytes(load,sizeof(load));call(detach);
    const unsigned char end[]={0x31,0xc0,0x48,0x83,0xc4,0x28,0xc3};bytes(end,sizeof(end));
    for(size_t i=0;i<jumpCount;i++)fix_jump(jumps[i],cleanup);
    SIZE_T written;DWORD previous;
    if(!WriteProcessMemory(process,remoteData,data,sizeof(data),&written) || !WriteProcessMemory(process,remoteCode,code,used,&written) ||
       !VirtualProtectEx(process,remoteCode,sizeof(code),PAGE_EXECUTE_READ,&previous)){fprintf(stderr,"Remote setup failed\n");return 9;}
    FlushInstructionCache(process,remoteCode,used);
    HANDLE thread=CreateRemoteThread(process,NULL,0,(LPTHREAD_START_ROUTINE)remoteCode,NULL,0,NULL);
    if(!thread){fprintf(stderr,"Cannot start Mono attachment: %lu\n",GetLastError());return 10;}
    if(WaitForSingleObject(thread,20000)!=WAIT_OBJECT_0){fprintf(stderr,"Attachment still running; remote buffers retained to avoid freeing active code\n");CloseHandle(thread);CloseHandle(process);return 11;}
    Result result;SIZE_T read=0;ReadProcessMemory(process,remoteData,&result,sizeof(result),&read);
    DWORD exitCode;GetExitCodeThread(thread,&exitCode);
    printf("PID=%lu threadExit=%lu attached=%d assembly=%d method=%d managedException=%d\n",pid,exitCode,result.thread!=0,result.assembly!=0,result.method!=0,result.exception!=0);
    VirtualFreeEx(process,remoteCode,0,MEM_RELEASE);VirtualFreeEx(process,remoteData,0,MEM_RELEASE);
    CloseHandle(thread);CloseHandle(process);FreeLibrary(localMono);
    return result.method && !result.exception && exitCode==0 ? 0:12;
}
