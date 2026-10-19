#include <windows.h>
#ifndef _WIN64
#pragma comment(linker, "/alternatename:__imp__UnityMain@16=__imp_UnityMain")
#endif
__declspec(dllimport) int WINAPI UnityMain(HINSTANCE, HINSTANCE, LPWSTR, int);
int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, LPWSTR arguments, int show) {
    return UnityMain(instance, previous, arguments, show);
}
