// Runs a managed regression executable inside the game's exact Mono DLL.
// Usage: host <game directory> <test.exe> [test arguments...]
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>

int main(int argc, char **argv) {
    char runtime[MAX_PATH], managed[MAX_PATH], config[MAX_PATH];
    if (argc < 3) return 2;
    snprintf(runtime, sizeof(runtime), "%s\\Human_Data\\MonoBleedingEdge\\EmbedRuntime\\mono-2.0-bdwgc.dll", argv[1]);
    snprintf(managed, sizeof(managed), "%s\\Human_Data\\Managed", argv[1]);
    snprintf(config, sizeof(config), "%s\\Human_Data\\MonoBleedingEdge\\etc", argv[1]);
    HMODULE module = LoadLibraryA(runtime);
    if (!module) { fprintf(stderr, "Cannot load game Mono: %lu\n", GetLastError()); return 3; }
    void (__cdecl *set_dirs)(const char *, const char *) = (void *)GetProcAddress(module, "mono_set_dirs");
    void (__cdecl *set_path)(const char *) = (void *)GetProcAddress(module, "mono_set_assemblies_path");
    void (__cdecl *parse)(const char *) = (void *)GetProcAddress(module, "mono_config_parse");
    void *(__cdecl *init)(const char *, const char *) = (void *)GetProcAddress(module, "mono_jit_init_version");
    void *(__cdecl *open)(void *, const char *) = (void *)GetProcAddress(module, "mono_domain_assembly_open");
    int (__cdecl *run)(void *, void *, int, char **) = (void *)GetProcAddress(module, "mono_jit_exec");
    if (!set_dirs || !set_path || !parse || !init || !open || !run) return 4;
    set_dirs(managed, config); set_path(managed); parse(NULL);
    void *domain = init("YxEmojiTests", "v4.0.30319");
    if (!domain) return 5;
    void *assembly = open(domain, argv[2]);
    if (!assembly) return 6;
    return run(domain, assembly, argc - 2, argv + 2);
}
