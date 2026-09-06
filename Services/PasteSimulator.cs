using System.Runtime.InteropServices;

namespace Clipber.Services;

public static class PasteSimulator
{
    private const byte VkControl = 0x11;
    private const byte VkV = 0x56;
    private const uint KeyeventfKeyup = 0x0002;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);

    public static void Paste()
    {
        keybd_event(VkControl, 0, 0, 0);
        keybd_event(VkV, 0, 0, 0);
        keybd_event(VkV, 0, KeyeventfKeyup, 0);
        keybd_event(VkControl, 0, KeyeventfKeyup, 0);
    }
}
