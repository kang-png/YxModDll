/* Configure the old engine before it creates its queue and thread storage.
 * Only the matching x64 engine is eligible. No on-disk engine edit. */
#include <windows.h>
#include <wincrypt.h>

static BOOL matching_engine(HMODULE module) {
    static const BYTE expected[32] = {
        0x14,0x9e,0x42,0x43,0x5f,0x9e,0xe3,0x7d,0x8b,0xdc,0x0e,0x40,0xa1,0x2a,0x8d,0x30,
        0xc6,0x81,0x84,0x68,0xe2,0xd6,0x92,0x5c,0x73,0x6e,0xd8,0x7e,0xbe,0xda,0x6a,0x97 };
    static WCHAR path[32768];
    static BYTE buffer[65536];
    BYTE digest[32]; DWORD read, size = 32;
    HCRYPTPROV provider = 0; HCRYPTHASH hash = 0;
    HANDLE file = INVALID_HANDLE_VALUE; BOOL valid = FALSE;
    if (!GetModuleFileNameW(module, path, 32768)) goto done;
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (file == INVALID_HANDLE_VALUE) goto done;
    if (!CryptAcquireContextW(&provider, NULL, NULL, PROV_RSA_AES, CRYPT_VERIFYCONTEXT)) goto done;
    if (!CryptCreateHash(provider, CALG_SHA_256, 0, 0, &hash)) goto done;
    for (;;) {
        if (!ReadFile(file, buffer, sizeof(buffer), &read, NULL)) goto done;
        if (!read) break;
        if (!CryptHashData(hash, buffer, read, 0)) goto done;
    }
    if (!CryptGetHashParam(hash, HP_HASHVAL, digest, &size, 0) || size != 32) goto done;
    for (DWORD i = 0; i < 32; ++i) if (digest[i] != expected[i]) goto done;
    valid = TRUE;
done:
    if (hash) CryptDestroyHash(hash);
    if (provider) CryptReleaseContext(provider, 0);
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
    return valid;
}

void yx_configure_engine_workers(const WCHAR *directory) {
    static WCHAR path[32768];
    char message[128]; DWORD written;
    wsprintfW(path, L"%s\\YxModEngineWorkerProbe.ini", directory);
    UINT workers = GetPrivateProfileIntW(L"Renderer", L"WorkerCount", 0, path);
    BOOL probe = workers > 0;
    if (workers > 128) return;
    if (!probe) {
        wsprintfW(path, L"%s\\YxModEngine.ini", directory);
        if (!GetPrivateProfileIntW(L"Performance", L"OptimizeJobQueue", 0, path)) return;
        SYSTEM_INFO system;
        GetSystemInfo(&system);
        // Preserve the original count on smaller systems. On large systems,
        // bound oversubscription while keeping a parallel native job queue.
        if (system.dwNumberOfProcessors <= 9) return;
        workers = 8;
    }
    BOOL applied = FALSE;
    HMODULE engine = GetModuleHandleW(L"UnityPlayer.dll");
    if (engine && matching_engine(engine)) {
        BYTE *site = (BYTE *)engine + 0x4a4ad5;
        const BYTE expected[8] = {0xe8,0x66,0x10,0x5c,0,0x8d,0x58,0xff};
        BOOL same = TRUE;
        for (DWORD i = 0; i < 8; ++i) if (site[i] != expected[i]) same = FALSE;
        if (same) {
            DWORD protection, ignored;
            if (VirtualProtect(site, 8, PAGE_EXECUTE_READWRITE, &protection)) {
                /* Default-count path: mov ebx, workers; nop; nop; nop.
                 * Constructor and all dependent storage see the same count. */
                site[0] = 0xbb; site[1] = (BYTE)workers;
                site[2] = site[3] = site[4] = 0;
                site[5] = site[6] = site[7] = 0x90;
                VirtualProtect(site, 8, protection, &ignored);
                FlushInstructionCache(GetCurrentProcess(), site, 8);
                applied = TRUE;
            }
        }
    }
    if (!probe) return;
    wsprintfW(path, L"%s\\YxModEngineWorkerProbeResult.txt", directory);
    HANDLE output = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, NULL, CREATE_ALWAYS, 0, NULL);
    if (output != INVALID_HANDLE_VALUE) {
        int length = wsprintfA(message, "requested=%u; applied=%u; beforeUnityMain=1\r\n", workers, applied);
        WriteFile(output, message, length, &written, NULL); CloseHandle(output);
    }
}
