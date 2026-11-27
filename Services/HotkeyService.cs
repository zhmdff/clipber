using System.Runtime.InteropServices;
using Serilog;

namespace Clipber.Services;

/// <summary>
/// Registers a system-wide hotkey using a Low-Level Keyboard Hook.
/// This allows capturing reserved/blocked key combinations like Win+Shift+V.
/// </summary>
public class HotkeyService : IDisposable
{
    // ── Win32 Keyboard Hook ──────────────────────────────────────────────────
    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;

    private LowLevelKeyboardProc? _proc;
    private IntPtr _hookId = IntPtr.Zero;

    // Configured hotkeys
    private uint _configuredModifiers;
    private uint _configuredKey;
    private uint _vaultModifiers;
    private uint _vaultKey;

    public event EventHandler? HotkeyPressed;
    public event EventHandler? VaultHotkeyPressed;

    // ── Start ─────────────────────────────────────────────────────────────────
    public void Start(
        uint modifiers = 0x0008 | 0x0004,
        uint vk = 0x56 /* V */,
        uint vaultModifiers = 0x0008 | 0x0004,
        uint vaultVk = 0x48 /* H */)
    {
        _configuredModifiers = modifiers;
        _configuredKey = vk;
        _vaultModifiers = vaultModifiers;
        _vaultKey = vaultVk;

        _proc = HookCallback;
        using (var curProcess = System.Diagnostics.Process.GetCurrentProcess())
        using (var curModule = curProcess.MainModule)
        {
            if (curModule?.ModuleName != null)
            {
                _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(curModule.ModuleName), 0);
                var error = Marshal.GetLastWin32Error();
                if (_hookId == IntPtr.Zero)
                    Log.Error("Keyboard hook failed with Win32 error {Error}; hotkeys will not work", error);
                else
                    Log.Information("Keyboard hook installed: popup mods {Mods} key {Key}, vault mods {VaultMods} key {VaultKey}",
                        modifiers, vk, vaultModifiers, vaultVk);
            }
        }
    }

    public void ReRegister(uint modifiers, uint vk)
    {
        _configuredModifiers = modifiers;
        _configuredKey = vk;
    }

    public void ReRegisterVault(uint modifiers, uint vk)
    {
        _vaultModifiers = modifiers;
        _vaultKey = vk;
    }

    // ── Hook Callback ────────────────────────────────────────────────────────
    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
        {
            int vkCode = Marshal.ReadInt32(lParam);

            if (ChordMatches(vkCode, _configuredKey, _configuredModifiers))
            {
                HotkeyPressed?.Invoke(this, EventArgs.Empty);
                return (IntPtr)1;
            }

            if (ChordMatches(vkCode, _vaultKey, _vaultModifiers))
            {
                VaultHotkeyPressed?.Invoke(this, EventArgs.Empty);
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private static bool ChordMatches(int vkCode, uint key, uint modifiers)
    {
        if (vkCode != key)
            return false;

        bool altMatch = ((modifiers & 0x0001) != 0) == IsModifierDown(0x0001);
        bool ctrlMatch = ((modifiers & 0x0002) != 0) == IsModifierDown(0x0002);
        bool shiftMatch = ((modifiers & 0x0004) != 0) == IsModifierDown(0x0004);
        bool winMatch = ((modifiers & 0x0008) != 0) == IsModifierDown(0x0008);

        return altMatch && ctrlMatch && shiftMatch && winMatch;
    }

    private static bool IsModifierDown(uint modFlag)
    {
        if (modFlag == 0x0001) // Alt
            return (GetAsyncKeyState(0x12) & 0x8000) != 0;
        if (modFlag == 0x0002) // Control
            return (GetAsyncKeyState(0x11) & 0x8000) != 0;
        if (modFlag == 0x0004) // Shift
            return (GetAsyncKeyState(0x10) & 0x8000) != 0;
        if (modFlag == 0x0008) // Win
            return (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0;
        return false;
    }

    // ── Dispose ──────────────────────────────────────────────────────────────
    public void Dispose()
    {
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
        GC.SuppressFinalize(this);
    }
}
