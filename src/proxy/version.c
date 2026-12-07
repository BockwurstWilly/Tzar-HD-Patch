/*
 * Tzar: The Burden of the Crown - HD Patch (version.dll proxy)
 * In-memory byte-pattern patches for Tzar.exe (GOG / Steam 1.10).
 * No CRT dependency; compiled as 32-bit x86 DLL.
 *
 * License: PolyForm Noncommercial 1.0.0
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#pragma function(memcpy)
void * __cdecl memcpy(void *dst, const void *src, size_t n) {
    BYTE *d = (BYTE *)dst;
    const BYTE *s = (const BYTE *)src;
    while (n--) *d++ = *s++;
    return dst;
}

/* ---- Real version.dll forwarding ---- */
static HMODULE g_realVersion = NULL;

typedef BOOL  (WINAPI *PFN_GetFileVersionInfoA)(LPCSTR, DWORD, DWORD, LPVOID);
typedef DWORD (WINAPI *PFN_GetFileVersionInfoSizeA)(LPCSTR, LPDWORD);
typedef BOOL  (WINAPI *PFN_VerQueryValueA)(LPCVOID, LPCSTR, LPVOID*, PUINT);
typedef BOOL  (WINAPI *PFN_GetFileVersionInfoW)(LPCWSTR, DWORD, DWORD, LPVOID);
typedef DWORD (WINAPI *PFN_GetFileVersionInfoSizeW)(LPCWSTR, LPDWORD);
typedef BOOL  (WINAPI *PFN_VerQueryValueW)(LPCVOID, LPCWSTR, LPVOID*, PUINT);
typedef DWORD (WINAPI *PFN_VerLanguageNameA)(DWORD, LPSTR, DWORD);
typedef DWORD (WINAPI *PFN_VerLanguageNameW)(DWORD, LPWSTR, DWORD);

static PFN_GetFileVersionInfoA     pGetFileVersionInfoA;
static PFN_GetFileVersionInfoSizeA pGetFileVersionInfoSizeA;
static PFN_VerQueryValueA          pVerQueryValueA;
static PFN_GetFileVersionInfoW     pGetFileVersionInfoW;
static PFN_GetFileVersionInfoSizeW pGetFileVersionInfoSizeW;
static PFN_VerQueryValueW          pVerQueryValueW;
static PFN_VerLanguageNameA        pVerLanguageNameA;
static PFN_VerLanguageNameW        pVerLanguageNameW;

static void LoadRealVersion(void) {
    char sysDir[MAX_PATH];
    UINT n;
    if (g_realVersion) return;
    n = GetSystemDirectoryA(sysDir, MAX_PATH - 16);
    if (n == 0 || n >= MAX_PATH - 16) return;
    lstrcatA(sysDir, "\\version.dll");
    g_realVersion = LoadLibraryA(sysDir);
    if (!g_realVersion) return;
    pGetFileVersionInfoA     = (PFN_GetFileVersionInfoA)GetProcAddress(g_realVersion, "GetFileVersionInfoA");
    pGetFileVersionInfoSizeA = (PFN_GetFileVersionInfoSizeA)GetProcAddress(g_realVersion, "GetFileVersionInfoSizeA");
    pVerQueryValueA          = (PFN_VerQueryValueA)GetProcAddress(g_realVersion, "VerQueryValueA");
    pGetFileVersionInfoW     = (PFN_GetFileVersionInfoW)GetProcAddress(g_realVersion, "GetFileVersionInfoW");
    pGetFileVersionInfoSizeW = (PFN_GetFileVersionInfoSizeW)GetProcAddress(g_realVersion, "GetFileVersionInfoSizeW");
    pVerQueryValueW          = (PFN_VerQueryValueW)GetProcAddress(g_realVersion, "VerQueryValueW");
    pVerLanguageNameA        = (PFN_VerLanguageNameA)GetProcAddress(g_realVersion, "VerLanguageNameA");
    pVerLanguageNameW        = (PFN_VerLanguageNameW)GetProcAddress(g_realVersion, "VerLanguageNameW");
}

BOOL WINAPI Proxy_GetFileVersionInfoA(LPCSTR a, DWORD b, DWORD c, LPVOID d) {
    LoadRealVersion();
    return pGetFileVersionInfoA ? pGetFileVersionInfoA(a, b, c, d) : FALSE;
}
DWORD WINAPI Proxy_GetFileVersionInfoSizeA(LPCSTR a, LPDWORD b) {
    LoadRealVersion();
    return pGetFileVersionInfoSizeA ? pGetFileVersionInfoSizeA(a, b) : 0;
}
BOOL WINAPI Proxy_VerQueryValueA(LPCVOID a, LPCSTR b, LPVOID *c, PUINT d) {
    LoadRealVersion();
    return pVerQueryValueA ? pVerQueryValueA(a, b, c, d) : FALSE;
}
BOOL WINAPI Proxy_GetFileVersionInfoW(LPCWSTR a, DWORD b, DWORD c, LPVOID d) {
    LoadRealVersion();
    return pGetFileVersionInfoW ? pGetFileVersionInfoW(a, b, c, d) : FALSE;
}
DWORD WINAPI Proxy_GetFileVersionInfoSizeW(LPCWSTR a, LPDWORD b) {
    LoadRealVersion();
    return pGetFileVersionInfoSizeW ? pGetFileVersionInfoSizeW(a, b) : 0;
}
BOOL WINAPI Proxy_VerQueryValueW(LPCVOID a, LPCWSTR b, LPVOID *c, PUINT d) {
    LoadRealVersion();
    return pVerQueryValueW ? pVerQueryValueW(a, b, c, d) : FALSE;
}
DWORD WINAPI Proxy_VerLanguageNameA(DWORD a, LPSTR b, DWORD c) {
    LoadRealVersion();
    return pVerLanguageNameA ? pVerLanguageNameA(a, b, c) : 0;
}
DWORD WINAPI Proxy_VerLanguageNameW(DWORD a, LPWSTR b, DWORD c) {
    LoadRealVersion();
    return pVerLanguageNameW ? pVerLanguageNameW(a, b, c) : 0;
}

/* ---- Minimal logging (no CRT) ---- */
static HANDLE g_logFile = INVALID_HANDLE_VALUE;

static void LogStr(const char *s) {
    DWORD written;
    if (g_logFile == INVALID_HANDLE_VALUE) return;
    WriteFile(g_logFile, s, (DWORD)lstrlenA(s), &written, NULL);
}

static void LogHex(DWORD v) {
    static const char hex[] = "0123456789ABCDEF";
    char buf[11];
    int i;
    buf[0] = '0'; buf[1] = 'x';
    for (i = 0; i < 8; i++) buf[2 + i] = hex[(v >> (28 - i * 4)) & 0xF];
    buf[10] = 0;
    LogStr(buf);
}

static void LogDec(int v) {
    char buf[16];
    char tmp[16];
    int i = 0, j = 0;
    if (v < 0) { buf[j++] = '-'; v = -v; }
    if (v == 0) tmp[i++] = '0';
    while (v > 0) { tmp[i++] = (char)('0' + (v % 10)); v /= 10; }
    while (i > 0) buf[j++] = tmp[--i];
    buf[j] = 0;
    LogStr(buf);
}

/* ---- Byte-pattern scanner and safe memory patcher ---- */
static BYTE *FindUniquePattern(BYTE *base, DWORD size, const BYTE *pat, DWORD patLen) {
    DWORD i, j;
    BYTE *found = NULL;
    if (size < patLen) return NULL;
    for (i = 0; i <= size - patLen; i++) {
        for (j = 0; j < patLen; j++) {
            if (base[i + j] != pat[j]) break;
        }
        if (j == patLen) {
            if (found != NULL) return NULL; /* Not unique -> abort */
            found = base + i;
        }
    }
    return found;
}

static BOOL PatchBytes(void *addr, const void *bytes, DWORD len) {
    DWORD oldProt;
    DWORD i;
    BYTE *dst = (BYTE *)addr;
    const BYTE *src = (const BYTE *)bytes;
    if (!VirtualProtect(addr, len, PAGE_EXECUTE_READWRITE, &oldProt))
        return FALSE;
    for (i = 0; i < len; i++) dst[i] = src[i];
    VirtualProtect(addr, len, oldProt, &oldProt);
    FlushInstructionCache(GetCurrentProcess(), addr, len);
    return TRUE;
}

static BOOL EndsWithIgnoreCase(const char *str, const char *suffix) {
    int sl = lstrlenA(str);
    int xl = lstrlenA(suffix);
    int i;
    if (sl < xl) return FALSE;
    for (i = 0; i < xl; i++) {
        char a = str[sl - xl + i];
        char b = suffix[i];
        if (a >= 'A' && a <= 'Z') a += 32;
        if (b >= 'A' && b <= 'Z') b += 32;
        if (a != b) return FALSE;
    }
    return TRUE;
}

static void ApplyPatches(HMODULE hSelf) {
    char exePath[MAX_PATH];
    char iniPath[MAX_PATH];
    char logPath[MAX_PATH];
    int i, lastSlash = -1;
    int width, skipConfig, skipLogos, skipIntro, debugLog;
    HMODULE hMain;
    IMAGE_DOS_HEADER *dos;
    IMAGE_NT_HEADERS *nt;
    IMAGE_SECTION_HEADER *sec;
    BYTE *textBase = NULL;
    DWORD textSize = 0;
    BYTE *hit;

    (void)hSelf;

    if (!GetModuleFileNameA(NULL, exePath, MAX_PATH)) return;
    if (!EndsWithIgnoreCase(exePath, "\\tzar.exe") &&
        !EndsWithIgnoreCase(exePath, "\\tzar_.exe")) {
        return; /* Only patch the game executable, not Setup.exe or TzarEdit.exe */
    }

    for (i = 0; exePath[i]; i++) {
        if (exePath[i] == '\\' || exePath[i] == '/') lastSlash = i;
    }
    if (lastSlash < 0 || lastSlash > MAX_PATH - 32) return;

    for (i = 0; i <= lastSlash; i++) {
        iniPath[i] = exePath[i];
        logPath[i] = exePath[i];
    }
    iniPath[lastSlash + 1] = 0;
    logPath[lastSlash + 1] = 0;
    lstrcatA(iniPath, "TzarHD.ini");
    lstrcatA(logPath, "TzarHD.log");

    width      = (int)GetPrivateProfileIntA("Display", "Width", 1024, iniPath);
    skipConfig = (int)GetPrivateProfileIntA("Fixes", "SkipConfigCheck", 1, iniPath);
    skipLogos  = (int)GetPrivateProfileIntA("Fixes", "SkipLogos", 1, iniPath);
    skipIntro  = (int)GetPrivateProfileIntA("Fixes", "SkipIntro", 0, iniPath);
    debugLog   = (int)GetPrivateProfileIntA("Debug", "Log", 0, iniPath);

    if (debugLog) {
        g_logFile = CreateFileA(logPath, GENERIC_WRITE, FILE_SHARE_READ, NULL,
                                CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
        LogStr("TzarHD version.dll proxy loaded\r\n");
        LogStr("  Width="); LogDec(width);
        LogStr(" SkipConfigCheck="); LogDec(skipConfig);
        LogStr(" SkipLogos="); LogDec(skipLogos);
        LogStr(" SkipIntro="); LogDec(skipIntro);
        LogStr("\r\n");
    }

    /* Locate .text section of Tzar.exe */
    hMain = GetModuleHandleA(NULL);
    dos = (IMAGE_DOS_HEADER *)hMain;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return;
    nt = (IMAGE_NT_HEADERS *)((BYTE *)hMain + dos->e_lfanew);
    if (nt->Signature != IMAGE_NT_SIGNATURE) return;
    sec = IMAGE_FIRST_SECTION(nt);
    for (i = 0; i < nt->FileHeader.NumberOfSections; i++) {
        if (sec[i].Name[0] == '.' && sec[i].Name[1] == 't' &&
            sec[i].Name[2] == 'e' && sec[i].Name[3] == 'x' && sec[i].Name[4] == 't') {
            textBase = (BYTE *)hMain + sec[i].VirtualAddress;
            textSize = sec[i].Misc.VirtualSize;
            break;
        }
    }
    if (!textBase || textSize == 0) {
        LogStr("ERROR: .text section not found\r\n");
        return;
    }

    /* 1. Bypass "Invalid TZAR configuration detected" (sound + ddraw device count mismatch) */
    if (skipConfig) {
        static const BYTE patCfg[] = {
            0xa1, 0xb8, 0xf6, 0x5c, 0x00, 0x85, 0xc0, 0x74, 0x13,
            0xe8, 0x12, 0xaf, 0x07, 0x00, 0x85, 0xc0, 0x75, 0x0a,
            0xe8, 0xb9, 0xff, 0xff, 0xff, 0x85, 0xc0, 0x75, 0x01,
            0xc3, 0xb8, 0x01, 0x00, 0x00, 0x00, 0xc3
        };
        static const BYTE nops[2] = { 0x90, 0x90 };
        hit = FindUniquePattern(textBase, textSize, patCfg, sizeof(patCfg));
        if (hit) {
            PatchBytes(hit + 16, nops, 2); /* ignore CheckSoundDevices mismatch */
            PatchBytes(hit + 25, nops, 2); /* ignore CheckVideoDevices mismatch */
            LogStr("OK: SkipConfigCheck patched at "); LogHex((DWORD)hit); LogStr("\r\n");
        } else {
            LogStr("WARN: SkipConfigCheck pattern not found\r\n");
        }
    }

    /* 2. Widescreen width (> 1024, up to 2048) + dirty-rect 16px -> 32px expansion */
    if (width > 1024 && width <= 2048) {
        WORD w16 = (WORD)width;
        static const BYTE patW1[] = {
            0x85, 0xc0, 0x74, 0x12, 0x66, 0xc7, 0x05, 0x32, 0x77, 0x58, 0x00,
            0x00, 0x04, 0x66, 0xc7, 0x05, 0x34, 0x77, 0x58, 0x00, 0x00, 0x03
        };
        static const BYTE patW2[] = {
            0x51, 0x53, 0x8b, 0x5c, 0x24, 0x10, 0x56, 0x57, 0x66, 0x81, 0xfb,
            0x00, 0x04, 0xbf, 0x58, 0x02, 0x00, 0x00, 0x75, 0x05, 0xbf, 0x00, 0x03, 0x00
        };
        static const BYTE patDr1[] = { 0x0f, 0xbf, 0xc1, 0x2b, 0xc5, 0xc1, 0xf8, 0x04, 0x66, 0x3d, 0x20, 0x00 };
        static const BYTE patDr2[] = { 0x18, 0x00, 0x00, 0x2b, 0xce, 0xc1, 0xf9, 0x04, 0x66, 0x83, 0xf9, 0x1f };
        static const BYTE patDr3[] = { 0x1a, 0x85, 0xd8, 0x75, 0x11, 0x66, 0x83, 0xc5, 0x10, 0x66, 0x89, 0x6c };
        static const BYTE patDr4[] = { 0x1a, 0x85, 0x02, 0x74, 0x12, 0x66, 0x83, 0x44, 0x24, 0x1c, 0x10, 0x0b };
        static const BYTE patDr5[] = { 0x85, 0x42, 0x04, 0x74, 0x58, 0x66, 0x83, 0x44, 0x24, 0x1c, 0x10, 0x0b };
        static const BYTE patDr6[] = { 0x2c, 0x75, 0xeb, 0xeb, 0x46, 0x66, 0x81, 0xc5, 0x00, 0x02, 0x66, 0x89 };
        static const BYTE patDr7[] = { 0x04, 0x85, 0xd8, 0x75, 0x12, 0x66, 0x83, 0xc5, 0x10, 0x66, 0x89, 0x6c };
        static const BYTE patDr8[] = { 0x85, 0x42, 0x04, 0x74, 0x10, 0x66, 0x83, 0x44, 0x24, 0x1c, 0x10, 0x0b };

        BYTE *hW1 = FindUniquePattern(textBase, textSize, patW1, sizeof(patW1));
        BYTE *hW2 = FindUniquePattern(textBase, textSize, patW2, sizeof(patW2));
        BYTE *hD1 = FindUniquePattern(textBase, textSize, patDr1, sizeof(patDr1));
        BYTE *hD2 = FindUniquePattern(textBase, textSize, patDr2, sizeof(patDr2));
        BYTE *hD3 = FindUniquePattern(textBase, textSize, patDr3, sizeof(patDr3));
        BYTE *hD4 = FindUniquePattern(textBase, textSize, patDr4, sizeof(patDr4));
        BYTE *hD5 = FindUniquePattern(textBase, textSize, patDr5, sizeof(patDr5));
        BYTE *hD6 = FindUniquePattern(textBase, textSize, patDr6, sizeof(patDr6));
        BYTE *hD7 = FindUniquePattern(textBase, textSize, patDr7, sizeof(patDr7));
        BYTE *hD8 = FindUniquePattern(textBase, textSize, patDr8, sizeof(patDr8));

        if (hW1 && hW2 && hD1 && hD2 && hD3 && hD4 && hD5 && hD6 && hD7 && hD8) {
            BYTE b05 = 0x05, b20 = 0x20;
            WORD w1024 = 1024;
            PatchBytes(hW1 + 11, &w16, 2);
            PatchBytes(hW2 + 11, &w16, 2);
            PatchBytes(hD1 + 7, &b05, 1);
            PatchBytes(hD2 + 7, &b05, 1);
            PatchBytes(hD3 + 8, &b20, 1);
            PatchBytes(hD4 + 10, &b20, 1);
            PatchBytes(hD5 + 10, &b20, 1);
            PatchBytes(hD6 + 8, &w1024, 2);
            PatchBytes(hD7 + 8, &b20, 1);
            PatchBytes(hD8 + 10, &b20, 1);
            LogStr("OK: Widescreen width="); LogDec(width); LogStr(" + 8 dirty-rect patches applied\r\n");
        } else {
            LogStr("WARN: Widescreen/dirty-rect pattern mismatch, skipped\r\n");
        }
    }

    /* 3. Skip publisher/developer logo videos (keep tzar.ddv intro unless SkipIntro=1) */
    if (skipLogos || skipIntro) {
        static const BYTE patLogo[] = {
            0x39, 0x1d, 0x5c, 0xb5, 0x9d, 0x00, 0x75, 0x4e, 0x68, 0x90, 0xae, 0x58
        };
        hit = FindUniquePattern(textBase, textSize, patLogo, sizeof(patLogo));
        if (hit) {
            DWORD *flags = *(DWORD **)(hit + 2);
            if (skipLogos) {
                flags[0] = 1; /* logo0.bmp */
                flags[1] = 1; /* logo1.ddv / talon.ddv */
                flags[2] = 1; /* logo1.bmp */
                flags[3] = 1; /* logo2.ddv / pan.ddv */
                flags[4] = 1; /* logo3.ddv / hmm.ddv */
            }
            if (skipIntro) {
                flags[5] = 1; /* tzar.ddv */
            }
            LogStr("OK: Logo flags set at "); LogHex((DWORD)flags); LogStr("\r\n");
        } else {
            LogStr("WARN: Logo pattern not found\r\n");
        }
    }

    if (g_logFile != INVALID_HANDLE_VALUE) {
        CloseHandle(g_logFile);
        g_logFile = INVALID_HANDLE_VALUE;
    }
}

BOOL WINAPI DllMain(HINSTANCE hInst, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(hInst);
        LoadRealVersion();
        ApplyPatches(hInst);
    }
    return TRUE;
}
