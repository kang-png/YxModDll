#ifndef PROXY_H
#define PROXY_H
#include "../../crt.h"
#include "../../util/logging.h"
#include <windows.h>
extern void load_functions(void *dll);
static inline void load_proxy(char_t *module_name) {
    // YXWIN64 forwards the real system WinHTTP API. Later native dependencies
    // can reuse this loaded x64 DLL instead of finding the local x86 guard.
    WCHAR system_path[MAX_PATH];
    UINT length = GetSystemDirectoryW(system_path, MAX_PATH);
    ASSERT_F(length && length + 13 < MAX_PATH, "System directory too long");
    lstrcatW(system_path, L"\\winhttp.dll");
    void *handle = LoadLibraryW(system_path);
    ASSERT_F(handle != NULL, "Unable to load system winhttp.dll");
    load_functions(handle);
}
#endif
