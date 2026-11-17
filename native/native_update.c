/* Startup fallback only. No CLR, external executable or loader-lock work. */
#include "native_update.h"
#include <winhttp.h>
#include <bcrypt.h>
#include <commctrl.h>
#include <strsafe.h>
#include <shlwapi.h>
#include <stdarg.h>

/* Bounded Windows formatting keeps the loader independent of a C runtime. */
static HRESULT yx_printfw(WCHAR *out, SIZE_T capacity, const WCHAR *format, ...) {
    va_list args; va_start(args, format);
    int n = wvnsprintfW(out, (int)capacity, format, args); va_end(args);
    return n < 0 || (SIZE_T)n >= capacity ? STRSAFE_E_INSUFFICIENT_BUFFER : S_OK;
}
static HRESULT yx_printfa(char *out, SIZE_T capacity, const char *format, ...) {
    va_list args; va_start(args, format);
    int n = wvnsprintfA(out, (int)capacity, format, args); va_end(args);
    return n < 0 || (SIZE_T)n >= capacity ? STRSAFE_E_INSUFFICIENT_BUFFER : S_OK;
}
#define StringCchPrintfW yx_printfw
#define StringCchPrintfA yx_printfa

#define YX_MANIFEST_MAX 65536
#define YX_FILE_MAX (64 * 1024 * 1024)
#define YX_FILES_MAX 66
#define YX_PATH_MAX 32768

typedef struct {
    char path[513], url[513], hash[65], when[8];
    DWORD size;
} YxFile;
typedef struct {
    char version[41], hash[65], components[65], assets[65];
    ULONGLONG published;
    DWORD size, assets_size, count;
    YxFile files[64];
} YxManifest;
typedef struct {
    WCHAR directory[YX_PATH_MAX];
    volatile LONG cancelled, done, received, total;
    SRWLOCK state_lock;
    WCHAR stage[256];
    HANDLE ui_thread;
    BOOL interactive;
} YxUpdate;
typedef struct {
    WCHAR target[YX_PATH_MAX], pending[YX_PATH_MAX], backup[YX_PATH_MAX];
    BOOL existed, committed;
} YxPending;

static void *yx_alloc(SIZE_T size) { return HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, size); }
static void yx_free(void *p) { if (p) HeapFree(GetProcessHeap(), 0, p); }
static BOOL yx_exists(const WCHAR *p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; }
static BOOL yx_join(WCHAR *out, const WCHAR *root, const WCHAR *relative) {
    return SUCCEEDED(StringCchPrintfW(out, YX_PATH_MAX, L"%s\\%s", root, relative));
}
static BOOL yx_parents(const WCHAR *path) {
    WCHAR *copy = yx_alloc(YX_PATH_MAX * sizeof(WCHAR));
    if (!copy) return FALSE;
    StringCchCopyW(copy, YX_PATH_MAX, path);
    BOOL ok = TRUE;
    for (WCHAR *p = copy + 3; *p; ++p) {
        if (*p != L'\\') continue;
        *p = 0;
        if (!CreateDirectoryW(copy, NULL) && GetLastError() != ERROR_ALREADY_EXISTS) ok = FALSE;
        *p = L'\\';
        if (!ok) break;
    }
    yx_free(copy); return ok;
}
static BOOL yx_write(const WCHAR *path, const void *bytes, DWORD size) {
    if (!yx_parents(path)) return FALSE;
    HANDLE f = CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE) return FALSE;
    DWORD written = 0;
    BOOL ok = WriteFile(f, bytes, size, &written, NULL) && written == size && FlushFileBuffers(f);
    CloseHandle(f); return ok;
}
void yx_update_log(const WCHAR *directory, const WCHAR *message, DWORD error) {
    WCHAR *path = yx_alloc(YX_PATH_MAX * sizeof(WCHAR));
    if (!path) return;
    yx_join(path, directory, L".yxmod-x64\\bootstrap.log");
    if (yx_parents(path)) {
        HANDLE f = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
                               NULL, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
        if (f != INVALID_HANDLE_VALUE) {
            SYSTEMTIME t; GetLocalTime(&t);
            WCHAR line[1024]; char utf8[4096]; DWORD written;
            StringCchPrintfW(line, 1024, L"%04u-%02u-%02uT%02u:%02u:%02u [native] %s (error=%lu)\r\n",
                t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, message, error);
            int size = WideCharToMultiByte(CP_UTF8, 0, line, -1, utf8, sizeof(utf8), NULL, NULL);
            if (size > 0) WriteFile(f, utf8, size - 1, &written, NULL);
            CloseHandle(f);
        }
    }
    yx_free(path);
}
static BOOL yx_digest(const BYTE *bytes, DWORD size, char hash[65]) {
    BCRYPT_ALG_HANDLE alg = NULL; BCRYPT_HASH_HANDLE h = NULL; BYTE digest[32];
    BOOL ok = BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, NULL, 0) >= 0 &&
        BCryptCreateHash(alg, &h, NULL, 0, NULL, 0, 0) >= 0 &&
        BCryptHashData(h, (PUCHAR)bytes, size, 0) >= 0 && BCryptFinishHash(h, digest, 32, 0) >= 0;
    if (h) BCryptDestroyHash(h);
    if (alg) BCryptCloseAlgorithmProvider(alg, 0);
    if (ok) {
        const char hex[] = "0123456789abcdef";
        for (DWORD i = 0; i < 32; ++i) { hash[i * 2] = hex[digest[i] >> 4]; hash[i * 2 + 1] = hex[digest[i] & 15]; }
        hash[64] = 0;
    }
    return ok;
}
static BYTE *yx_read(const WCHAR *path, DWORD maximum, DWORD *size) {
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return NULL;
    LARGE_INTEGER length; BYTE *data = NULL; DWORD got;
    if (GetFileSizeEx(f, &length) && length.QuadPart >= 0 && length.QuadPart <= maximum) {
        data = yx_alloc((SIZE_T)length.QuadPart + 1);
        if (data && (!ReadFile(f, data, (DWORD)length.QuadPart, &got, NULL) || got != length.QuadPart)) {
            yx_free(data); data = NULL;
        }
        if (data) *size = (DWORD)length.QuadPart;
    }
    CloseHandle(f); return data;
}
static BOOL yx_matches(const BYTE *data, DWORD size, DWORD expected, const char *hash) {
    char actual[65];
    return size == expected && yx_digest(data, size, actual) && !lstrcmpA(actual, hash);
}
static BOOL yx_installed(const WCHAR *path, DWORD size, const char *hash) {
    DWORD length = 0; BYTE *data = yx_read(path, size, &length);
    BOOL ok = data && yx_matches(data, length, size, hash); yx_free(data); return ok;
}
static BOOL yx_hex(const char *s, DWORD length) {
    if (lstrlenA(s) != length) return FALSE;
    for (DWORD i = 0; i < length; ++i) if (!((s[i] >= '0' && s[i] <= '9') || (s[i] >= 'a' && s[i] <= 'f'))) return FALSE;
    return TRUE;
}
static BOOL yx_starts(const char *value, const char *prefix) {
    while (*prefix) if (*value++ != *prefix++) return FALSE;
    return TRUE;
}
static BOOL yx_number(const char *s, ULONGLONG maximum, ULONGLONG *result) {
    ULONGLONG n = 0;
    if (!*s) return FALSE;
    for (; *s; ++s) {
        if (*s < '0' || *s > '9' || n > (maximum - (*s - '0')) / 10) return FALSE;
        n = n * 10 + (*s - '0');
        if (n > maximum) return FALSE;
    }
    *result = n; return TRUE;
}
/* Parse all fields once, rejecting duplicate keys and embedded NUL bytes. */
typedef struct { char *key, *value; } YxField;
static const char *yx_value(YxField *fields, DWORD count, const char *key) {
    for (DWORD i = 0; i < count; ++i) if (!lstrcmpA(fields[i].key, key)) return fields[i].value;
    return "";
}
static BOOL yx_relative(const char *path) {
    if (!*path || lstrlenA(path) > 512) return FALSE;
    const char *part = path;
    for (const char *p = path;; ++p) {
        unsigned char c = (unsigned char)*p;
        if (c && (c < 32 || c == '\\' || c == ':' || c == '?' || c == '#' || c == '%' ||
                  c == '<' || c == '>' || c == '|' || c == '*' || c == '"')) return FALSE;
        if (!c || c == '/') {
            SIZE_T n = p - part;
            if (!n || part[n - 1] == '.' || part[n - 1] == ' ') return FALSE;
            char base[5] = {0}; DWORD j = 0;
            while (j < n && j < 4 && part[j] != '.') { base[j] = part[j]; ++j; }
            if (!lstrcmpiA(base, "CON") || !lstrcmpiA(base, "PRN") || !lstrcmpiA(base, "AUX") || !lstrcmpiA(base, "NUL") ||
                (j == 4 && ((base[0] == 'C' || base[0] == 'c') && (base[1] == 'O' || base[1] == 'o') && (base[2] == 'M' || base[2] == 'm') ||
                            (base[0] == 'L' || base[0] == 'l') && (base[1] == 'P' || base[1] == 'p') && (base[2] == 'T' || base[2] == 't')) && base[3] >= '1' && base[3] <= '9')) return FALSE;
            if (!c) break;
            part = p + 1;
        }
    }
    return TRUE;
}
static BOOL yx_parse(const BYTE *data, DWORD size, YxManifest *m) {
    if (!size || size > YX_MANIFEST_MAX) return FALSE;
    for (DWORD i = 0; i < size; ++i) if (!data[i]) return FALSE;
    char *copy = yx_alloc(size + 1); YxField *fields = yx_alloc(512 * sizeof(YxField));
    if (!copy || !fields) { yx_free(copy); yx_free(fields); return FALSE; }
    CopyMemory(copy, data, size); DWORD count = 0; BOOL ok = FALSE;
    for (char *line = copy; *line;) {
        char *end = line; while (*end && *end != '\n') ++end;
        char *next = *end ? end + 1 : end; *end = 0;
        if (end > line && end[-1] == '\r') end[-1] = 0;
        if (*line) {
            char *eq = line; while (*eq && *eq != '=') ++eq;
            if (!*eq || eq == line || count == 512) goto finish;
            *eq++ = 0;
            for (DWORD i = 0; i < count; ++i) if (!lstrcmpA(fields[i].key, line)) goto finish;
            fields[count].key = line; fields[count++].value = eq;
        }
        line = next;
    }
#define VALUE(k) yx_value(fields, count, k)
    ULONGLONG n;
    if (lstrcmpA(VALUE("format"), "1") || lstrcmpA(VALUE("channel"), "x64") || lstrcmpA(VALUE("file"), "YxModDll-x64.dll") ||
        !yx_hex(VALUE("version"), 40) || !yx_hex(VALUE("sha256"), 64) ||
        !yx_number(VALUE("size"), 32 * 1024 * 1024, &n) || n < 65536) goto finish;
    m->size = (DWORD)n;
    if (!yx_number(VALUE("published"), MAXLONGLONG, &m->published) || !m->published) goto finish;
    StringCchCopyA(m->version, 41, VALUE("version")); StringCchCopyA(m->hash, 65, VALUE("sha256"));
    if (*VALUE("components") || *VALUE("installer_size") || *VALUE("installer_sha256") || *VALUE("updater")) {
        if (!yx_hex(VALUE("components"), 64) || !yx_hex(VALUE("installer_sha256"), 64) ||
            !yx_number(VALUE("installer_size"), 128 * 1024 * 1024, &n) || n < 65536 ||
            (*VALUE("updater") && !yx_hex(VALUE("updater"), 64))) goto finish;
        StringCchCopyA(m->components, 65, VALUE("components"));
    }
    if (*VALUE("assets_file") || *VALUE("assets_size") || *VALUE("assets_sha256")) {
        if (lstrcmpA(VALUE("assets_file"), "YxModAssets-x64.dll") || !yx_hex(VALUE("assets_sha256"), 64) ||
            !yx_number(VALUE("assets_size"), 32 * 1024 * 1024, &n) || n < 1024) goto finish;
        m->assets_size = (DWORD)n; StringCchCopyA(m->assets, 65, VALUE("assets_sha256"));
    }
    if (*VALUE("component_format") && lstrcmpA(VALUE("component_format"), "1")) goto finish;
    char ids[64][49]; DWORD id_count = 0; ULONGLONG total = 0;
    for (DWORD i = 0; i < count; ++i) {
        if (!yx_starts(fields[i].key, "entry.")) continue;
        const char *id = fields[i].key + 6, *end = id;
        while (*end && *end != '.') ++end;
        SIZE_T len = end - id;
        if (!*end || !len || len > 48 || id[0] < 'a' || id[0] > 'z' || !*VALUE("component_format")) goto finish;
        for (DWORD j = 0; j < len; ++j) if (!((id[j] >= 'a' && id[j] <= 'z') || (id[j] >= '0' && id[j] <= '9') || id[j] == '_' || id[j] == '-')) goto finish;
        char key_id[49]; CopyMemory(key_id, id, len); key_id[len] = 0;
        BOOL found = FALSE;
        for (DWORD j = 0; j < id_count; ++j) if (!lstrcmpA(ids[j], key_id)) found = TRUE;
        if (!found) { if (id_count == 64) goto finish; StringCchCopyA(ids[id_count++], 49, key_id); }
    }
    for (DWORD i = 0; i < id_count; ++i) {
        char key[80]; YxFile *f = &m->files[i];
#define ENTRY(k) (StringCchPrintfA(key, 80, "entry.%s.%s", ids[i], k), VALUE(key))
        if (!yx_relative(ENTRY("path"))) goto finish; StringCchCopyA(f->path, 513, ENTRY("path"));
        if (!yx_relative(ENTRY("url"))) goto finish; StringCchCopyA(f->url, 513, ENTRY("url"));
        if (!yx_hex(ENTRY("sha256"), 64)) goto finish; StringCchCopyA(f->hash, 65, ENTRY("sha256"));
        if (!yx_number(ENTRY("size"), YX_FILE_MAX, &n) || !n || (total += n) > 128 * 1024 * 1024) goto finish;
        f->size = (DWORD)n;
        if (lstrcmpA(ENTRY("when"), "startup") && lstrcmpA(ENTRY("when"), "runtime")) goto finish;
        StringCchCopyA(f->when, 8, ENTRY("when"));
        if (!lstrcmpA(f->when, "runtime")) {
            if (!yx_starts(f->path, ".yxmod-x64/")) goto finish;
            BOOL hash_part = FALSE;
            for (char *p = f->path; *p; ++p) if ((p == f->path || p[-1] == '/') && yx_starts(p, f->hash) && (p[64] == '/' || !p[64])) hash_part = TRUE;
            if (!hash_part) goto finish;
        }
        char first[513]; StringCchCopyA(first, 513, f->path);
        for (char *p = first; *p; ++p) if (*p == '/') { *p = 0; break; }
        const char *reserved[] = {"Human.exe", "UnityPlayer.dll", "winhttp.dll", "YXWIN64.dll", "YxMod-x64.exe", "YxModDll-x64.dll", ".yxmod-x64"};
        for (DWORD j = 0; j < 6; ++j) if (!lstrcmpiA(first, reserved[j])) goto finish;
        /* Receipts, pending files and shared lock names belong to the updater. */
        if (!lstrcmpiA(first, reserved[6]) && lstrcmpA(f->when, "runtime")) goto finish;
        for (DWORD j = 0; j < i; ++j) if (!lstrcmpiA(f->path, m->files[j].path)) goto finish;
#undef ENTRY
    }
    m->count = id_count; ok = TRUE;
finish:
#undef VALUE
    yx_free(fields); yx_free(copy); return ok;
}

static void yx_stage(YxUpdate *u, const WCHAR *stage, DWORD total) {
    AcquireSRWLockExclusive(&u->state_lock); StringCchCopyW(u->stage, 256, stage);
    InterlockedExchange(&u->total, total); InterlockedExchange(&u->received, 0);
    ReleaseSRWLockExclusive(&u->state_lock);
}
/* Import from the system directory: the game's winhttp.dll is an x86 guard. */
typedef struct {
    HMODULE module;
    HINTERNET (WINAPI *Open)(LPCWSTR,DWORD,LPCWSTR,LPCWSTR,DWORD);
    BOOL (WINAPI *Close)(HINTERNET);
    BOOL (WINAPI *Crack)(LPCWSTR,DWORD,DWORD,LPURL_COMPONENTS);
    BOOL (WINAPI *Timeouts)(HINTERNET,int,int,int,int);
    HINTERNET (WINAPI *Connect)(HINTERNET,LPCWSTR,INTERNET_PORT,DWORD);
    HINTERNET (WINAPI *Request)(HINTERNET,LPCWSTR,LPCWSTR,LPCWSTR,LPCWSTR,LPCWSTR const*,DWORD);
    BOOL (WINAPI *Send)(HINTERNET,LPCWSTR,DWORD,LPVOID,DWORD,DWORD,DWORD_PTR);
    BOOL (WINAPI *Receive)(HINTERNET,LPVOID);
    BOOL (WINAPI *Headers)(HINTERNET,DWORD,LPCWSTR,LPVOID,LPDWORD,LPDWORD);
    BOOL (WINAPI *Read)(HINTERNET,LPVOID,DWORD,LPDWORD);
} YxHttp;
static BOOL yx_http_open(YxHttp *h) {
    WCHAR system[MAX_PATH]; UINT n = GetSystemDirectoryW(system, MAX_PATH);
    if (!n || n > MAX_PATH - 14) return FALSE;
    StringCchCatW(system, MAX_PATH, L"\\winhttp.dll"); h->module = LoadLibraryExW(system, NULL, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!h->module) return FALSE;
#define IMPORT(field, name) *(FARPROC *)&h->field = GetProcAddress(h->module, name); if (!h->field) return FALSE
    IMPORT(Open,"WinHttpOpen"); IMPORT(Close,"WinHttpCloseHandle"); IMPORT(Crack,"WinHttpCrackUrl");
    IMPORT(Timeouts,"WinHttpSetTimeouts"); IMPORT(Connect,"WinHttpConnect"); IMPORT(Request,"WinHttpOpenRequest");
    IMPORT(Send,"WinHttpSendRequest"); IMPORT(Receive,"WinHttpReceiveResponse"); IMPORT(Headers,"WinHttpQueryHeaders"); IMPORT(Read,"WinHttpReadData");
#undef IMPORT
    return TRUE;
}
static BYTE *yx_download(YxUpdate *u, YxHttp *h, const WCHAR *url, DWORD maximum, DWORD *size, BOOL manifest) {
    URL_COMPONENTS parts = {0}; WCHAR host[256], path[2048];
    parts.dwStructSize = sizeof(parts); parts.lpszHostName = host; parts.dwHostNameLength = 256;
    parts.lpszUrlPath = path; parts.dwUrlPathLength = 2048;
    if (u->cancelled || !h->Crack(url, 0, 0, &parts) || (parts.nScheme != INTERNET_SCHEME_HTTP && parts.nScheme != INTERNET_SCHEME_HTTPS)) return NULL;
    if (manifest && parts.nScheme != INTERNET_SCHEME_HTTPS && lstrcmpW(host, L"127.0.0.1") && lstrcmpiW(host, L"localhost")) return NULL;
    HINTERNET session = h->Open(L"YxMod-x64-native/1", WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, NULL, NULL, 0), connection = NULL, request = NULL;
    BYTE *data = NULL; DWORD received = 0, status = 0, status_size = sizeof(status), count;
    if (!session) return NULL;
    int timeout = manifest ? 3000 : 10000;
    h->Timeouts(session, timeout, timeout, timeout, timeout);
    connection = h->Connect(session, host, parts.nPort, 0);
    if (!connection) goto finish;
    request = h->Request(connection, L"GET", path, NULL, NULL, NULL, parts.nScheme == INTERNET_SCHEME_HTTPS ? WINHTTP_FLAG_SECURE : 0);
    if (!request || !h->Send(request, L"Cache-Control: no-cache\r\n", (DWORD)-1, NULL, 0, 0, 0) || !h->Receive(request, NULL) ||
        !h->Headers(request, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, NULL, &status, &status_size, NULL) || status != 200) goto finish;
    /* Check the final URL too: HTTPS manifests must never downgrade on redirect. */
    WCHAR final_url[2048]; DWORD final_size = sizeof(final_url);
    typedef BOOL (WINAPI *QueryOptionFn)(HINTERNET,DWORD,LPVOID,LPDWORD);
    QueryOptionFn query = (QueryOptionFn)GetProcAddress(h->module, "WinHttpQueryOption");
    if (manifest && (!query || !query(request, WINHTTP_OPTION_URL, final_url, &final_size) ||
        (CompareStringOrdinal(url, 8, L"https://", 8, TRUE) == CSTR_EQUAL &&
         CompareStringOrdinal(final_url, 8, L"https://", 8, TRUE) != CSTR_EQUAL))) goto finish;
    data = yx_alloc((SIZE_T)maximum + 1);
    if (!data) goto finish;
    while (!u->cancelled) {
        if (!h->Read(request, data + received, min(65536, maximum + 1 - received), &count)) goto failed;
        if (!count) { *size = received; goto finish; }
        received += count;
        if (received > maximum) goto failed;
        InterlockedExchange(&u->received, received);
    }
failed:
    yx_free(data); data = NULL;
finish:
    if (request) h->Close(request);
    if (connection) h->Close(connection);
    h->Close(session); return data;
}

static BOOL yx_destination(WCHAR *out, const WCHAR *root, const char *relative) {
    WCHAR wide[513];
    if (!MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, relative, -1, wide, 513)) return FALSE;
    for (WCHAR *p = wide; *p; ++p) if (*p == '/') *p = L'\\';
    return yx_join(out, root, wide);
}
static BOOL yx_prepare(YxUpdate *u, YxHttp *http, const WCHAR *source, const YxFile *f, YxPending *p) {
    if (!yx_destination(p->target, u->directory, f->path)) return FALSE;
    if (yx_installed(p->target, f->size, f->hash)) return TRUE;
    WCHAR url[2048], relative[513]; DWORD size = 0;
    if (!MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, f->url, -1, relative, 513) ||
        FAILED(StringCchPrintfW(url, 2048, L"%s/%s", source, relative))) return FALSE;
    yx_stage(u, L"正在下载 YxMod 更新文件", f->size);
    BYTE *data = yx_download(u, http, url, f->size, &size, FALSE);
    BOOL ok = data && yx_matches(data, size, f->size, f->hash);
    if (ok) {
        ok = SUCCEEDED(StringCchPrintfW(p->pending, YX_PATH_MAX, L"%s.yx64-native-%lu", p->target, GetCurrentProcessId())) &&
             SUCCEEDED(StringCchPrintfW(p->backup, YX_PATH_MAX, L"%s.yx64-native-backup-%lu", p->target, GetCurrentProcessId()));
        if (ok) ok = yx_write(p->pending, data, size) && yx_installed(p->pending, f->size, f->hash);
        else { *p->pending = 0; *p->backup = 0; }
    }
    yx_free(data); return ok;
}
static BOOL yx_commit(YxPending *pending, DWORD count) {
    BOOL ok = TRUE;
    for (DWORD i = 0; i < count; ++i) {
        YxPending *p = &pending[i];
        if (!*p->pending) continue;
        p->existed = yx_exists(p->target);
        if (p->existed ? !ReplaceFileW(p->target, p->pending, p->backup, 0, NULL, NULL) :
            !MoveFileExW(p->pending, p->target, MOVEFILE_WRITE_THROUGH)) { ok = FALSE; break; }
        p->committed = TRUE;
    }
    if (!ok) for (DWORD i = count; i > 0; --i) {
        YxPending *p = &pending[i - 1];
        if (!p->committed) continue;
        if (p->existed) {
            /* Keep the sole backup if restoration fails. */
            if (MoveFileExW(p->backup, p->target, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) p->committed = FALSE;
        } else if (DeleteFileW(p->target)) p->committed = FALSE;
    }
    return ok;
}
static void yx_pending_free(YxPending *pending, DWORD count, BOOL committed) {
    for (DWORD i = 0; i < count; ++i) {
        if (*pending[i].pending) DeleteFileW(pending[i].pending);
        if (committed && *pending[i].backup) DeleteFileW(pending[i].backup);
    }
    yx_free(pending);
}
/* This fallback deliberately leaves engine/loader upgrades to an offline
 * installation. It never installs new Mod code against mismatched components. */
static BOOL yx_update_source(YxUpdate *u, YxHttp *http, const WCHAR *source) {
    WCHAR url[2048]; DWORD size = 0, local_size = 0; BOOL ok = FALSE;
    StringCchPrintfW(url, 2048, L"%s/YxModDll-x64.manifest", source);
    yx_stage(u, L"正在检查更新…", 0);
    BYTE *text = yx_download(u, http, url, YX_MANIFEST_MAX, &size, TRUE);
    YxManifest *m = yx_alloc(sizeof(YxManifest)), *local = yx_alloc(sizeof(YxManifest));
    WCHAR *path = yx_alloc(YX_PATH_MAX * sizeof(WCHAR)); BYTE *local_text = NULL;
    YxPending *pending = NULL; DWORD count = 0;
    if (!text || !m || !local || !path || !yx_parse(text, size, m)) goto finish;
    yx_join(path, u->directory, L".yxmod-x64\\YxModDll-x64.manifest");
    local_text = yx_read(path, YX_MANIFEST_MAX, &local_size);
    BOOL local_valid = local_text && yx_parse(local_text, local_size, local);
    if (local_valid && local->published > m->published) goto finish;
    /* A portable ZIP may not have a receipt yet; its compiled component ID
     * still establishes runtime compatibility without executing its EXE. */
    if (*m->components && (lstrcmpA(m->components, YX_NATIVE_COMPONENTS) ||
        (local_valid && *local->components && lstrcmpA(local->components, m->components)))) {
        yx_update_log(u->directory, L"配套组件版本不同，保留现有版本继续启动；请退出游戏后手动安装新版完整包。", 0);
        yx_stage(u, L"配套组件需手动更新，本次继续启动游戏。", 0);
        if (u->ui_thread) for (DWORD i = 0; i < 60 && !u->cancelled; ++i) Sleep(25);
        ok = TRUE; goto finish;
    }
    pending = yx_alloc(sizeof(YxPending) * (YX_FILES_MAX + 2));
    if (!pending) goto finish;
    if (*m->assets) {
        YxFile asset = {0};
        StringCchPrintfA(asset.path, 513, ".yxmod-x64/assets/%s/YxModAssets-x64.dll", m->assets);
        StringCchPrintfA(asset.url, 513, "assets/%s/YxModAssets-x64.dll", m->assets);
        StringCchCopyA(asset.hash, 65, m->assets); asset.size = m->assets_size;
        if (!yx_prepare(u, http, source, &asset, &pending[count++])) goto finish;
    }
    for (DWORD i = 0; i < m->count; ++i) {
        YxFile *f = &m->files[i];
        if (lstrcmpA(f->when, "startup")) continue; /* immutable resources are also handled in-game */
        if (!yx_prepare(u, http, source, f, &pending[count++])) goto finish;
    }
    YxFile mod = {0};
    StringCchCopyA(mod.path, 513, "YxModDll-x64.dll"); StringCchCopyA(mod.hash, 65, m->hash); mod.size = m->size;
    StringCchPrintfA(mod.url, 513, "versions/%s/%s/YxModDll-x64.dll", m->version, m->hash);
    if (!yx_prepare(u, http, source, &mod, &pending[count++]) || u->cancelled) goto finish;
    YxPending *receipt = &pending[count++];
    if (!yx_join(receipt->target, u->directory, L".yxmod-x64\\YxModDll-x64.manifest") ||
        FAILED(StringCchPrintfW(receipt->pending, YX_PATH_MAX, L"%s.yx64-native-%lu", receipt->target, GetCurrentProcessId())) ||
        FAILED(StringCchPrintfW(receipt->backup, YX_PATH_MAX, L"%s.yx64-native-backup-%lu", receipt->target, GetCurrentProcessId()))) {
        *receipt->pending = 0; *receipt->backup = 0; goto finish;
    }
    if (!yx_write(receipt->pending, text, size)) goto finish;
    yx_stage(u, L"正在完成更新，即将启动游戏…", 0);
    ok = yx_commit(pending, count);
    if (ok) {
        yx_join(path, u->directory, L".yxmod-x64\\update-success.stamp"); yx_write(path, "x64", 3);
        yx_update_log(u->directory, L"DLL 备用更新完成，继续启动游戏。", 0);
    }
finish:
    if (pending) yx_pending_free(pending, count, ok);
    yx_free(path); yx_free(local_text); yx_free(local); yx_free(m); yx_free(text); return ok;
}

static LRESULT CALLBACK yx_update_window(HWND window, UINT message, WPARAM w, LPARAM l) {
    YxUpdate *u = (YxUpdate *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (message == WM_NCCREATE) { u = ((CREATESTRUCTW *)l)->lpCreateParams; SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)u); }
    if (u && (message == WM_CLOSE || (message == WM_COMMAND && LOWORD(w) == 4))) {
        InterlockedExchange(&u->cancelled, 1); EnableWindow(GetDlgItem(window, 4), FALSE);
        SetWindowTextW(GetDlgItem(window, 5), L"正在停止下载，请稍候…"); return 0;
    }
    if (message == WM_DESTROY) { PostQuitMessage(0); return 0; }
    return DefWindowProcW(window, message, w, l);
}
static DWORD WINAPI yx_update_ui(void *arg) {
    YxUpdate *u = arg;
    /* Avoid a flashing window for cached/local checks. */
    ULONGLONG start = GetTickCount64();
    while (!u->done && GetTickCount64() - start < 500) Sleep(25);
    if (u->done) return 0;
    HMODULE module = NULL;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)yx_native_update, &module);
    ACTCTXW act = {0}; act.cbSize = sizeof(act); act.dwFlags = ACTCTX_FLAG_RESOURCE_NAME_VALID | ACTCTX_FLAG_HMODULE_VALID;
    act.lpResourceName = MAKEINTRESOURCEW(2); act.hModule = module;
    HANDLE context = CreateActCtxW(&act); ULONG_PTR cookie = 0;
    if (context != INVALID_HANDLE_VALUE) ActivateActCtx(context, &cookie);
    INITCOMMONCONTROLSEX controls = {sizeof(controls), ICC_PROGRESS_CLASS}; InitCommonControlsEx(&controls);
    WNDCLASSW wc = {0}; wc.lpfnWndProc = yx_update_window; wc.hInstance = module;
    wc.hIcon = LoadIconW(module, MAKEINTRESOURCEW(101)); wc.hCursor = LoadCursorW(NULL, IDC_ARROW);
    wc.hbrBackground = (HBRUSH)(COLOR_BTNFACE + 1); wc.lpszClassName = L"YxModNativeUpdate";
    RegisterClassW(&wc);
    HDC screen = GetDC(NULL); int dpi = GetDeviceCaps(screen, LOGPIXELSX); ReleaseDC(NULL, screen);
#define PX(n) MulDiv(n, dpi, 96)
    DWORD style = WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
    RECT rect = {0, 0, PX(480), PX(175)}; AdjustWindowRectEx(&rect, style, FALSE, WS_EX_DLGMODALFRAME);
    HWND window = CreateWindowExW(WS_EX_DLGMODALFRAME, wc.lpszClassName, L"YxMod x64 — 启动前更新", style,
        (GetSystemMetrics(SM_CXSCREEN) - (rect.right - rect.left)) / 2, (GetSystemMetrics(SM_CYSCREEN) - (rect.bottom - rect.top)) / 2,
        rect.right - rect.left, rect.bottom - rect.top, NULL, NULL, module, u);
    if (!window) goto finish;
    HFONT font = CreateFontW(-MulDiv(825, dpi, 7200), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET, 0, 0, CLEARTYPE_QUALITY, 0, L"Microsoft Sans Serif");
    const WCHAR *classes[] = {L"STATIC", PROGRESS_CLASSW, L"STATIC", L"BUTTON", L"STATIC"};
    int xs[] = {20,20,20,325,20}, ys[] = {18,46,77,119,125}, widths[] = {440,440,440,135,290}, heights[] = {22,22,22,30,35};
    HWND bar = NULL;
    for (int i = 0; i < 5; ++i) {
        HWND control = CreateWindowExW(0, classes[i], i == 3 ? L"跳过本次更新" : i == 4 ? L"更新完成后将自动继续启动游戏。" : L"",
            WS_CHILD | WS_VISIBLE | (i == 1 ? PBS_MARQUEE : 0) | (i == 3 ? WS_TABSTOP : 0), PX(xs[i]), PX(ys[i]), PX(widths[i]), PX(heights[i]),
            window, (HMENU)(INT_PTR)(i + 1), module, NULL);
        SendMessageW(control, WM_SETFONT, (WPARAM)font, TRUE); if (i == 1) bar = control;
    }
    ShowWindow(window, SW_SHOWNORMAL);
    DWORD last_bytes = 0, previous_total = MAXDWORD; ULONGLONG last_time = GetTickCount64();
    WCHAR previous_stage[256] = L""; DWORD speed = 0;
    MSG msg;
    while (!u->done) {
        while (PeekMessageW(&msg, NULL, 0, 0, PM_REMOVE)) { if (!IsDialogMessageW(window, &msg)) { TranslateMessage(&msg); DispatchMessageW(&msg); } }
        WCHAR stage[256], detail[256]; DWORD total, received;
        AcquireSRWLockShared(&u->state_lock); StringCchCopyW(stage, 256, u->stage); total = u->total; received = u->received; ReleaseSRWLockShared(&u->state_lock);
        ULONGLONG now = GetTickCount64();
        if (lstrcmpW(stage, previous_stage) || received < last_bytes || total != previous_total) { last_bytes = 0; last_time = now; speed = 0; }
        if (now - last_time >= 500) { speed = (DWORD)((ULONGLONG)(received - last_bytes) * 1000 / (now - last_time)); last_bytes = received; last_time = now; }
        StringCchCopyW(previous_stage, 256, stage);
        if (total != previous_total) {
            SetWindowLongPtrW(bar, GWL_STYLE, WS_CHILD | WS_VISIBLE | (total ? 0 : PBS_MARQUEE));
            SendMessageW(bar, PBM_SETMARQUEE, !total, 30); previous_total = total;
        }
        SetWindowTextW(GetDlgItem(window, 1), stage);
        if (total) {
            DWORD percent = (DWORD)min(100, (ULONGLONG)received * 100 / total);
            SendMessageW(bar, PBM_SETPOS, percent, 0);
            StringCchPrintfW(detail, 256, L"%lu%%   %lu.%02lu / %lu.%02lu MB   %lu KB/s", percent,
                received / 1048576, (DWORD)((ULONGLONG)received * 100 / 1048576 % 100), total / 1048576,
                (DWORD)((ULONGLONG)total * 100 / 1048576 % 100), speed / 1024);
        } else StringCchCopyW(detail, 256, L"正在处理，请稍候…");
        SetWindowTextW(GetDlgItem(window, 3), detail);
        MsgWaitForMultipleObjects(0, NULL, FALSE, 100, QS_ALLINPUT);
    }
    DestroyWindow(window); if (font) DeleteObject(font);
finish:
    if (cookie) DeactivateActCtx(0, cookie);
    if (context != INVALID_HANDLE_VALUE) ReleaseActCtx(context);
#undef PX
    return 0;
}
static HANDLE yx_update_mutex(const WCHAR *directory) {
    /* Same UTF-8/invariant-uppercase SHA-256 identity as Bootstrap.cs. */
    WCHAR *upper = yx_alloc(YX_PATH_MAX * sizeof(WCHAR)); char *utf8 = yx_alloc(YX_PATH_MAX * 4); char hash[65];
    HANDLE mutex = NULL; WCHAR name[80];
    if (upper && utf8 && LCMapStringEx(LOCALE_NAME_INVARIANT, LCMAP_UPPERCASE, directory, -1, upper, YX_PATH_MAX, NULL, NULL, 0)) {
        int size = WideCharToMultiByte(CP_UTF8, 0, upper, -1, utf8, YX_PATH_MAX * 4, NULL, NULL);
        if (size > 0 && yx_digest((BYTE *)utf8, size - 1, hash)) {
            WCHAR identity[25]; MultiByteToWideChar(CP_UTF8, 0, hash, 24, identity, 24); identity[24] = 0;
            StringCchPrintfW(name, 80, L"Local\\YxMod-x64-%s", identity); mutex = CreateMutexW(NULL, FALSE, name);
        }
    }
    yx_free(upper); yx_free(utf8); return mutex;
}
static BOOL yx_cached(YxUpdate *u) {
    WCHAR *path = yx_alloc(YX_PATH_MAX * sizeof(WCHAR));
    YxManifest *m = yx_alloc(sizeof(YxManifest)); BYTE *text = NULL; DWORD size = 0; BOOL ok = FALSE;
    if (!path || !m) goto finish;
    yx_join(path, u->directory, L".yxmod-x64\\update-success.stamp");
    WIN32_FILE_ATTRIBUTE_DATA stamp; FILETIME now;
    if (!GetFileAttributesExW(path, GetFileExInfoStandard, &stamp)) goto finish;
    GetSystemTimeAsFileTime(&now);
    ULARGE_INTEGER a, b; a.LowPart = now.dwLowDateTime; a.HighPart = now.dwHighDateTime;
    b.LowPart = stamp.ftLastWriteTime.dwLowDateTime; b.HighPart = stamp.ftLastWriteTime.dwHighDateTime;
    if (a.QuadPart < b.QuadPart || a.QuadPart - b.QuadPart >= 6ULL * 3600 * 10000000) goto finish;
    yx_join(path, u->directory, L".yxmod-x64\\YxModDll-x64.manifest");
    text = yx_read(path, YX_MANIFEST_MAX, &size);
    if (!text || !yx_parse(text, size, m) || lstrcmpA(m->components, YX_NATIVE_COMPONENTS)) goto finish;
    yx_join(path, u->directory, L"YxModDll-x64.dll");
    if (!yx_installed(path, m->size, m->hash)) goto finish;
    if (*m->assets) {
        WCHAR relative[160], hash[65]; MultiByteToWideChar(CP_UTF8, 0, m->assets, -1, hash, 65);
        StringCchPrintfW(relative, 160, L".yxmod-x64\\assets\\%s\\YxModAssets-x64.dll", hash);
        if (!yx_join(path, u->directory, relative) || !yx_installed(path, m->assets_size, m->assets)) goto finish;
    }
    for (DWORD i = 0; i < m->count; ++i) if (!lstrcmpA(m->files[i].when, "startup") &&
        (!yx_destination(path, u->directory, m->files[i].path) || !yx_installed(path, m->files[i].size, m->files[i].hash))) goto finish;
    ok = TRUE;
finish:
    yx_free(path); yx_free(m); yx_free(text); return ok;
}
void yx_native_update(const WCHAR *directory) {
    YxUpdate *u = yx_alloc(sizeof(YxUpdate)); YxHttp http = {0};
    if (!u) return;
    StringCchCopyW(u->directory, YX_PATH_MAX, directory);
    WCHAR *skip = yx_alloc(YX_PATH_MAX * sizeof(WCHAR));
    if (!skip) { yx_free(u); return; }
    yx_join(skip, directory, L"skip_update.flag"); BOOL skipped = yx_exists(skip); yx_free(skip);
    if (skipped) { yx_free(u); return; }
    HANDLE mutex = yx_update_mutex(directory);
    DWORD wait = mutex ? WaitForSingleObject(mutex, 0) : WAIT_FAILED;
    /* Never start a second updater. If somebody else owns the lock, wait until
     * file replacement ends before allowing Unity to load those files. */
    if (wait == WAIT_TIMEOUT) {
        yx_update_log(directory, L"另一更新器已接管，等待其结束后启动，不重复检查或下载。", 0);
        wait = WaitForSingleObject(mutex, INFINITE);
        if (wait == WAIT_OBJECT_0 || wait == WAIT_ABANDONED) ReleaseMutex(mutex);
        CloseHandle(mutex); yx_free(u); return;
    }
    if (wait != WAIT_OBJECT_0 && wait != WAIT_ABANDONED) { if (mutex) CloseHandle(mutex); yx_free(u); return; }
    if (yx_cached(u) || !yx_http_open(&http)) goto finish;
    u->interactive = StrStrW(GetCommandLineW(), L"-batchmode") == NULL;
    if (u->interactive) u->ui_thread = CreateThread(NULL, 0, yx_update_ui, u, 0, NULL);
    const WCHAR *sources[] = {
        L"https://download.mc1.top/x64", L"https://cdn.mc1.top/x64",
        L"https://fxclient.oss-cn-beijing.aliyuncs.com/YxModDll/x64",
        L"https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64",
        L"https://edgeone.gh-proxy.com/https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64"
    };
    BOOL updated = FALSE;
    for (DWORD i = 0; i < sizeof(sources) / sizeof(sources[0]) && !u->cancelled; ++i)
        if (yx_update_source(u, &http, sources[i])) { updated = TRUE; break; }
    if (!updated) yx_update_log(directory, u->cancelled ? L"玩家跳过 DLL 备用更新，继续启动。" : L"DLL 备用更新未完成，保留现有文件继续启动。", GetLastError());
finish:
    InterlockedExchange(&u->done, 1);
    if (u->ui_thread) { WaitForSingleObject(u->ui_thread, INFINITE); CloseHandle(u->ui_thread); }
    if (http.module) FreeLibrary(http.module);
    ReleaseMutex(mutex); CloseHandle(mutex); yx_free(u);
}
