#include <windows.h>
typedef BOOL (WINAPI *ProxyFn)(void *);
static ProxyFn real_proxy;
void load_functions(void *module) {
    real_proxy = (ProxyFn)GetProcAddress((HMODULE)module, "WinHttpGetIEProxyConfigForCurrentUser");
}
BOOL WINAPI doorstop_proxy(void *configuration) {
    return real_proxy ? real_proxy(configuration) : FALSE;
}
