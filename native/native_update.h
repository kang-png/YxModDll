#ifndef YX_NATIVE_UPDATE_H
#define YX_NATIVE_UPDATE_H
#include <windows.h>
void yx_native_update(const WCHAR *directory);
void yx_update_log(const WCHAR *directory, const WCHAR *message, DWORD error);
#endif
