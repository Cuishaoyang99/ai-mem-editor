// HeapGoldTarget — pointer-chain + display-proxy test target for GameMemTool.
// Layout (engine resolve: each level ReadQword(addr) then +offset):
//   g_worldRoot (static) → World* → +0x10 Player* → +0x20 Gold (double)
//   DisplayGold at Player+0x28 is refreshed from Gold every 200ms.

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <atomic>
#include <thread>
#include <chrono>

#pragma pack(push, 1)
struct Player {
    char pad0[0x20];
    double gold;          // +0x20
    double displayGold;   // +0x28
};

struct World {
    char pad0[0x10];
    Player* player;       // +0x10
};
#pragma pack(pop)

// Module .data static root — ASLR-safe when saved as module+RVA + offsets.
static World* g_worldRoot = nullptr;

static std::atomic<bool> g_running{true};
static std::atomic<bool> g_touchGold{true};

static Player* AllocPlayer(double initialGold) {
    auto* p = static_cast<Player*>(VirtualAlloc(
        nullptr, sizeof(Player), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE));
    if (!p) return nullptr;
    std::memset(p, 0, sizeof(Player));
    p->gold = initialGold;
    p->displayGold = initialGold;
    return p;
}

static World* AllocWorld(Player* player) {
    auto* w = static_cast<World*>(VirtualAlloc(
        nullptr, sizeof(World), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE));
    if (!w) return nullptr;
    std::memset(w, 0, sizeof(World));
    w->player = player;
    return w;
}

static void DisplaySyncThread() {
    while (g_running.load(std::memory_order_relaxed)) {
        World* w = g_worldRoot;
        if (w && w->player) {
            // Copy real gold → display proxy (writes to display are overwritten).
            w->player->displayGold = w->player->gold;
            if (g_touchGold.load(std::memory_order_relaxed)) {
                // Touch gold so HW access breakpoints can fire without user input.
                volatile double sink = w->player->gold;
                (void)sink;
            }
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(200));
    }
}

static void PrintBanner() {
    HMODULE mod = GetModuleHandleW(nullptr);
    auto base = reinterpret_cast<uintptr_t>(mod);
    auto rootAddr = reinterpret_cast<uintptr_t>(&g_worldRoot);
    auto rva = rootAddr - base;

    Player* player = g_worldRoot ? g_worldRoot->player : nullptr;
    auto goldAddr = player ? reinterpret_cast<uintptr_t>(&player->gold) : 0;
    auto displayAddr = player ? reinterpret_cast<uintptr_t>(&player->displayGold) : 0;
    auto worldAddr = reinterpret_cast<uintptr_t>(g_worldRoot);
    auto playerAddr = reinterpret_cast<uintptr_t>(player);

    char path[MAX_PATH]{};
    GetModuleFileNameA(mod, path, MAX_PATH);
    const char* exeName = path;
    for (const char* p = path; *p; ++p)
        if (*p == '\\' || *p == '/') exeName = p + 1;

    std::printf("=== HeapGoldTarget (pointer-chain test) ===\n");
    std::printf("PID=%lu\n", GetCurrentProcessId());
    std::printf("Module=%s\n", exeName);
    std::printf("ModuleBase=0x%llX\n", static_cast<unsigned long long>(base));
    std::printf("g_worldRoot_addr=0x%llX  RootStaticRVA=0x%llX\n",
                static_cast<unsigned long long>(rootAddr),
                static_cast<unsigned long long>(rva));
    std::printf("World*=0x%llX  Player*=0x%llX\n",
                static_cast<unsigned long long>(worldAddr),
                static_cast<unsigned long long>(playerAddr));
    std::printf("GoldAddr=0x%llX  DisplayAddr=0x%llX\n",
                static_cast<unsigned long long>(goldAddr),
                static_cast<unsigned long long>(displayAddr));
    std::printf("\nexpected_chain = %s+0x%llX -> +0x10 -> +0x20\n",
                exeName, static_cast<unsigned long long>(rva));
    std::printf("  resolve: Read(module+RVA)=World* ; Read(World*+0x10)=Player* ; final=Player*+0x20\n");
    std::printf("display_proxy = Player+0x28 (refreshed from Gold every 200ms)\n");
    std::printf("\nCommands: [a] add gold  [s] spend  [w] write Display only  [t] toggle touch  [r] reprint  [q] quit\n\n");
    std::fflush(stdout);
}

static void PrintStatus() {
    Player* player = g_worldRoot && g_worldRoot->player ? g_worldRoot->player : nullptr;
    if (!player) {
        std::printf("(no player)\n");
        std::fflush(stdout);
        return;
    }
    std::printf("Gold=%.1f  Display=%.1f  GoldAddr=0x%llX  DisplayAddr=0x%llX\n",
                player->gold, player->displayGold,
                static_cast<unsigned long long>(reinterpret_cast<uintptr_t>(&player->gold)),
                static_cast<unsigned long long>(reinterpret_cast<uintptr_t>(&player->displayGold)));
    std::fflush(stdout);
}

int wmain() {
    SetConsoleOutputCP(CP_UTF8);
    SetConsoleCP(CP_UTF8);
    setvbuf(stdout, nullptr, _IONBF, 0);
    setvbuf(stderr, nullptr, _IONBF, 0);

    Player* player = AllocPlayer(1234.0);
    World* world = AllocWorld(player);
    if (!player || !world) {
        std::fprintf(stderr, "alloc failed\n");
        return 1;
    }
    g_worldRoot = world;

    std::thread sync(DisplaySyncThread);
    PrintBanner();
    PrintStatus();
    std::fflush(stdout);

    HANDLE hIn = GetStdHandle(STD_INPUT_HANDLE);
    DWORD mode = 0;
    const bool hasConsole = hIn != INVALID_HANDLE_VALUE && GetConsoleMode(hIn, &mode);
    if (hasConsole)
        SetConsoleMode(hIn, mode & ~(ENABLE_LINE_INPUT | ENABLE_ECHO_INPUT));

    auto lastPrint = std::chrono::steady_clock::now();
    while (g_running.load()) {
        if (hasConsole && WaitForSingleObject(hIn, 200) == WAIT_OBJECT_0) {
            INPUT_RECORD rec{};
            DWORD read = 0;
            while (PeekConsoleInputW(hIn, &rec, 1, &read) && read > 0) {
                ReadConsoleInputW(hIn, &rec, 1, &read);
                if (rec.EventType != KEY_EVENT || !rec.Event.KeyEvent.bKeyDown)
                    continue;
                wchar_t ch = rec.Event.KeyEvent.uChar.UnicodeChar;
                if (ch >= L'A' && ch <= L'Z') ch = static_cast<wchar_t>(ch - L'A' + L'a');
                Player* p = g_worldRoot ? g_worldRoot->player : nullptr;
                if (!p) continue;
                switch (ch) {
                case L'a':
                    p->gold += 100.0;
                    std::printf("[a] Gold += 100 -> ");
                    PrintStatus();
                    break;
                case L's':
                    p->gold -= 50.0;
                    std::printf("[s] Gold -= 50 -> ");
                    PrintStatus();
                    break;
                case L'w':
                    p->displayGold = 99999.0;
                    std::printf("[w] wrote Display=99999 (will be overwritten) -> ");
                    PrintStatus();
                    break;
                case L't':
                    g_touchGold.store(!g_touchGold.load());
                    std::printf("[t] touchGold=%s\n", g_touchGold.load() ? "on" : "off");
                    break;
                case L'r':
                    PrintBanner();
                    PrintStatus();
                    break;
                case L'q':
                    g_running.store(false);
                    break;
                default:
                    break;
                }
            }
        } else if (!hasConsole) {
            std::this_thread::sleep_for(std::chrono::milliseconds(200));
        }

        auto now = std::chrono::steady_clock::now();
        if (now - lastPrint >= std::chrono::seconds(1)) {
            PrintStatus();
            lastPrint = now;
        }
    }

    if (hasConsole)
        SetConsoleMode(hIn, mode);
    sync.join();

    if (g_worldRoot && g_worldRoot->player)
        VirtualFree(g_worldRoot->player, 0, MEM_RELEASE);
    if (g_worldRoot)
        VirtualFree(g_worldRoot, 0, MEM_RELEASE);
    g_worldRoot = nullptr;
    return 0;
}
