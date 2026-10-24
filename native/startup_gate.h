#ifndef YX_STARTUP_GATE_H
#define YX_STARTUP_GATE_H
#include <windows.h>
BOOL yx_install_startup_gate(void);
#ifdef _WIN64
void yx_configure_engine_workers(const WCHAR *directory);
#endif
#endif
