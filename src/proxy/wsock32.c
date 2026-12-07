/*
 * Tzar: The Burden of the Crown - HD Patch (wsock32.dll proxy)
 * In-memory byte-pattern patches for Tzar.exe (GOG / Steam 1.10).
 * All Winsock imports are forwarded natively to ws2_32.dll via wsock32.def.
 * No CRT dependency; compiled as 32-bit x86 DLL.
 *
 * License: PolyForm Noncommercial 1.0.0
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#pragma comment(linker, "/export:accept=ws2_32.accept,@1")
#pragma comment(linker, "/export:bind=ws2_32.bind,@2")
#pragma comment(linker, "/export:closesocket=ws2_32.closesocket,@3")
#pragma comment(linker, "/export:connect=ws2_32.connect,@4")
#pragma comment(linker, "/export:getpeername=ws2_32.getpeername,@5")
#pragma comment(linker, "/export:getsockname=ws2_32.getsockname,@6")
#pragma comment(linker, "/export:htons=ws2_32.htons,@9")
#pragma comment(linker, "/export:ioctlsocket=ws2_32.ioctlsocket,@12")
#pragma comment(linker, "/export:listen=ws2_32.listen,@13")
#pragma comment(linker, "/export:recvfrom=ws2_32.recvfrom,@17")
#pragma comment(linker, "/export:sendto=ws2_32.sendto,@20")
#pragma comment(linker, "/export:setsockopt=ws2_32.setsockopt,@21")
#pragma comment(linker, "/export:socket=ws2_32.socket,@23")
#pragma comment(linker, "/export:gethostbyname=ws2_32.gethostbyname,@52")
#pragma comment(linker, "/export:WSAAsyncSelect=ws2_32.WSAAsyncSelect,@101")
#pragma comment(linker, "/export:WSAGetLastError=ws2_32.WSAGetLastError,@111")
#pragma comment(linker, "/export:WSAStartup=ws2_32.WSAStartup,@115")
#pragma comment(linker, "/export:WSACleanup=ws2_32.WSACleanup,@116")

#pragma function(memcpy)
void * __cdecl memcpy(void *dst, const void *src, size_t n) {
    BYTE *d = (BYTE *)dst;
    const BYTE *s = (const BYTE *)src;
    while (n--) *d++ = *s++;
    return dst;
}

/* ---- Minimal logging (no CRT) ---- */
static char g_logPath[MAX_PATH];
static int  g_logEnabled = 0;

static void LogStr(const char *s) {
    HANDLE f;
    DWORD written;
    if (!g_logEnabled || g_logPath[0] == 0) return;
    f = CreateFileA(g_logPath, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
                    NULL, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    WriteFile(f, s, (DWORD)lstrlenA(s), &written, NULL);
    CloseHandle(f);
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

/* ---- Optional MIDI IAT debug hooks (active only when [Debug] Log=1) ---- */
typedef UINT (WINAPI *PFN_midiStreamOpen)(LPVOID, LPUINT, DWORD, DWORD_PTR, DWORD_PTR, DWORD);
typedef UINT (WINAPI *PFN_midiStreamProperty)(LPVOID, LPBYTE, DWORD);
typedef UINT (WINAPI *PFN_midiStreamRestart)(LPVOID);
typedef UINT (WINAPI *PFN_midiOutGetNumDevs)(void);

static PFN_midiStreamOpen     g_origMidiStreamOpen     = NULL;
static PFN_midiStreamProperty g_origMidiStreamProperty = NULL;
static PFN_midiStreamRestart  g_origMidiStreamRestart  = NULL;
static PFN_midiOutGetNumDevs  g_origMidiOutGetNumDevs  = NULL;

static UINT WINAPI Hook_midiStreamOpen(LPVOID phms, LPUINT puDevId, DWORD cMidi,
                                       DWORD_PTR dwCb, DWORD_PTR dwInst, DWORD fdwOpen) {
    UINT inDev = puDevId ? *puDevId : 0xDEAD;
    UINT rc = g_origMidiStreamOpen(phms, puDevId, cMidi, dwCb, dwInst, fdwOpen);
    LogStr("MIDI: midiStreamOpen(inDev="); LogDec((int)inDev);
    LogStr(", flags="); LogHex(fdwOpen);
    LogStr(") -> rc="); LogDec((int)rc);
    if (puDevId) { LogStr(" outDev="); LogDec((int)*puDevId); }
    LogStr("\r\n");
    return rc;
}

static UINT WINAPI Hook_midiStreamProperty(LPVOID hms, LPBYTE lpprop, DWORD dwProp) {
    UINT rc = g_origMidiStreamProperty(hms, lpprop, dwProp);
    LogStr("MIDI: midiStreamProperty(prop="); LogHex(dwProp);
    LogStr(") -> rc="); LogDec((int)rc); LogStr("\r\n");
    return rc;
}

static UINT WINAPI Hook_midiStreamRestart(LPVOID hms) {
    UINT rc = g_origMidiStreamRestart(hms);
    LogStr("MIDI: midiStreamRestart() -> rc="); LogDec((int)rc); LogStr("\r\n");
    return rc;
}

static UINT WINAPI Hook_midiOutGetNumDevs(void) {
    UINT n = g_origMidiOutGetNumDevs();
    LogStr("MIDI: midiOutGetNumDevs() -> "); LogDec((int)n); LogStr("\r\n");
    return n;
}

static void HookWinmmIat(HMODULE hMain) {
    IMAGE_DOS_HEADER *dos = (IMAGE_DOS_HEADER *)hMain;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)((BYTE *)hMain + dos->e_lfanew);
    DWORD impRva = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT].VirtualAddress;
    IMAGE_IMPORT_DESCRIPTOR *imp;
    if (!impRva) return;
    imp = (IMAGE_IMPORT_DESCRIPTOR *)((BYTE *)hMain + impRva);
    for (; imp->Name; imp++) {
        const char *dll = (const char *)((BYTE *)hMain + imp->Name);
        if (!EndsWithIgnoreCase(dll, "winmm.dll")) continue;
        {
            IMAGE_THUNK_DATA *orig = (IMAGE_THUNK_DATA *)((BYTE *)hMain + imp->OriginalFirstThunk);
            IMAGE_THUNK_DATA *iat  = (IMAGE_THUNK_DATA *)((BYTE *)hMain + imp->FirstThunk);
            for (; orig->u1.AddressOfData; orig++, iat++) {
                IMAGE_IMPORT_BY_NAME *ibn;
                if (orig->u1.Ordinal & IMAGE_ORDINAL_FLAG) continue;
                ibn = (IMAGE_IMPORT_BY_NAME *)((BYTE *)hMain + orig->u1.AddressOfData);
                if (lstrcmpA((const char *)ibn->Name, "midiStreamOpen") == 0) {
                    void *fn = (void *)Hook_midiStreamOpen;
                    g_origMidiStreamOpen = (PFN_midiStreamOpen)(void *)iat->u1.Function;
                    PatchBytes(&iat->u1.Function, &fn, sizeof(fn));
                } else if (lstrcmpA((const char *)ibn->Name, "midiStreamProperty") == 0) {
                    void *fn = (void *)Hook_midiStreamProperty;
                    g_origMidiStreamProperty = (PFN_midiStreamProperty)(void *)iat->u1.Function;
                    PatchBytes(&iat->u1.Function, &fn, sizeof(fn));
                } else if (lstrcmpA((const char *)ibn->Name, "midiStreamRestart") == 0) {
                    void *fn = (void *)Hook_midiStreamRestart;
                    g_origMidiStreamRestart = (PFN_midiStreamRestart)(void *)iat->u1.Function;
                    PatchBytes(&iat->u1.Function, &fn, sizeof(fn));
                } else if (lstrcmpA((const char *)ibn->Name, "midiOutGetNumDevs") == 0) {
                    void *fn = (void *)Hook_midiOutGetNumDevs;
                    g_origMidiOutGetNumDevs = (PFN_midiOutGetNumDevs)(void *)iat->u1.Function;
                    PatchBytes(&iat->u1.Function, &fn, sizeof(fn));
                }
            }
        }
    }
}

static void ApplyPatches(void) {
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

    if (!GetModuleFileNameA(NULL, exePath, MAX_PATH)) return;
    if (!EndsWithIgnoreCase(exePath, "\\tzar.exe") &&
        !EndsWithIgnoreCase(exePath, "\\tzar_.exe")) {
        return; /* Only patch the game executable */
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
        lstrcpyA(g_logPath, logPath);
        g_logEnabled = 1;
        DeleteFileA(g_logPath);
        LogStr("TzarHD wsock32.dll proxy loaded\r\n");
        LogStr("  Width="); LogDec(width);
        LogStr(" SkipConfigCheck="); LogDec(skipConfig);
        LogStr(" SkipLogos="); LogDec(skipLogos);
        LogStr(" SkipIntro="); LogDec(skipIntro);
        LogStr("\r\n");
    }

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
            PatchBytes(hit + 16, nops, 2);
            PatchBytes(hit + 25, nops, 2);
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

    if (debugLog) {
        HookWinmmIat(hMain);
        LogStr("OK: MIDI IAT debug hooks installed\r\n");
    }
}

BOOL WINAPI DllMain(HINSTANCE hInst, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(hInst);
        ApplyPatches();
    }
    return TRUE;
}
