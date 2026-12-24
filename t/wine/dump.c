// Writes the text of every visible window, and of everything in it, to the file named on the command line.
// With a second argument, it also clicks the button with that text. "first song" double-clicks the first one in the list.
#include <windows.h>
#include <stdio.h>
static HANDLE out;
static WCHAR button[128];
static void put(const WCHAR *s) { char b[65536]; DWORD n = WideCharToMultiByte(CP_UTF8, 0, s, -1, b, sizeof b, 0, 0); if (n > 1) WriteFile(out, b, n - 1, &n, 0); }
static BOOL CALLBACK show(HWND h, LPARAM depth) {
    static WCHAR text[32768]; WCHAR cls[128] = L""; DWORD_PTR r;
    if (!depth && !IsWindowVisible(h)) return TRUE;
    text[0] = 0; GetClassNameW(h, cls, 128);
    SendMessageTimeoutW(h, WM_GETTEXT, 32767, (LPARAM)text, SMTO_ABORTIFHUNG, 2000, &r);
    if (!depth || text[0]) { put(depth ? L"  [" : L"WINDOW ["); put(cls); put(L"] "); put(text); put(L"\r\n"); }
    if (depth && button[0] && !lstrcmpW(text, button)) { PostMessageW(h, BM_CLICK, 0, 0); put(L"  CLICKED\r\n"); }
    if (depth && !lstrcmpW(button, L"first song") && wcsstr(cls, L"SysListView32")) {
        RECT r; GetWindowRect(h, &r); SetCursorPos(r.left + 40, r.top + 30); Sleep(300);
        for (int i = 0; i < 2; i++) { mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0); mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, 0); }
    }
    if (!depth) EnumChildWindows(h, show, 1);
    return TRUE;
}
int main(int c, char **v) {
    out = CreateFileA(v[1], GENERIC_WRITE, 3, 0, CREATE_ALWAYS, 0, 0);
    if (out == INVALID_HANDLE_VALUE) return 1;
    if (c > 2) MultiByteToWideChar(CP_ACP, 0, v[2], -1, button, 128);
    EnumWindows(show, 0); CloseHandle(out); return 0;
}
