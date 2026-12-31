using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Dustline.Game.Platform;

/// <summary>
/// Reads how far the hand moved the mouse. The pointer is no use for that: Windows speeds it up as the hand gets
/// faster, so the same way of the hand would turn the view by different angles.
/// </summary>
internal static class RawMouse
{
    /// <summary>The window message that <see cref="TryRead"/> understands, WM_INPUT.</summary>
    internal const int Message = 0x00FF;

    private const ushort GenericDesktopPage = 1;
    private const ushort MouseUsage = 2;
    private const uint DataCommand = 0x10000003;
    private const uint MouseType = 0;
    private const ushort AbsoluteFlag = 1;

    /// <summary>Asks Windows to send this window the movements of every mouse while it has the focus.</summary>
    internal static void Listen(nint window)
    {
        Device[] mouse = [new() { UsagePage = GenericDesktopPage, Usage = MouseUsage, Window = window }];
        if (!RegisterRawInputDevices(mouse, 1, (uint)Marshal.SizeOf<Device>()))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows does not hand over the mouse movements.");
        }
    }

    /// <summary>Reads the movement a message brings, in steps of the mouse to the right and down.</summary>
    internal static bool TryRead(nint messageData, out int right, out int down)
    {
        Span<byte> packet = stackalloc byte[Marshal.SizeOf<Packet>()];
        uint size = (uint)packet.Length;
        uint read = GetRawInputData(messageData, DataCommand, ref MemoryMarshal.GetReference(packet), ref size, (uint)Marshal.SizeOf<Header>());
        // It fails with the largest number, for instance for a device that sends more than a mouse does.
        return TryParse(read <= packet.Length ? packet[..(int)read] : [], out right, out down);
    }

    internal static bool TryParse(ReadOnlySpan<byte> packet, out int right, out int down)
    {
        (right, down) = (0, 0);
        // shortcut: mice that send places instead of movements (remote desktop, some virtual machines) do not turn the
        // view. Remember the last place and take the difference if the game has to run there.
        if (!MemoryMarshal.TryRead(packet, out Packet data) || data.Header.Type != MouseType || (data.Flags & AbsoluteFlag) != 0)
        {
            return false;
        }

        (right, down) = (data.Right, data.Down);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Device
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public nint Window;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Type;
        public uint Size;
        public nint Device;
        public nint Parameter;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Packet
    {
        public Header Header;
        public ushort Flags;
        public uint Buttons;
        public uint RawButtons;
        public int Right;
        public int Down;
        public uint Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(Device[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(nint messageData, uint command, ref byte data, ref uint size, uint headerSize);
}
