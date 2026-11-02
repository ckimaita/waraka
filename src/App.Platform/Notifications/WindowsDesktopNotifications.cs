using System.Runtime.InteropServices;
using App.Core.Calendar;
namespace App.Platform.Notifications;
/// <summary>Requests a Windows notification-area balloon. OS policy may suppress delivery.</summary>
public sealed class WindowsDesktopNotifications
{
    private nint window; private bool added; private readonly object gate = new();
    public bool IsAvailable => OperatingSystem.IsWindows() && Interlocked.CompareExchange(ref window, 0, 0) != 0;
    public void Attach(nint handle) => Interlocked.Exchange(ref window, handle);
    public Task<ReminderRequestResult> RequestAsync(string title, string body, CancellationToken token = default) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested(); if (!IsAvailable) return ReminderRequestResult.Unavailable;
        lock (gate)
        {
            var data = Data(); data.Icon = LoadIconW(0, new nint(32512)); data.Tip = title[..Math.Min(title.Length, 127)];
            if (!added) { data.Flags = 6; if (!Shell_NotifyIconW(0, ref data)) return ReminderRequestResult.Failed; added = true; data.Version = 4; Shell_NotifyIconW(4, ref data); }
            data.Flags = 16; data.Info = body[..Math.Min(body.Length, 255)]; data.InfoTitle = title[..Math.Min(title.Length, 63)]; data.InfoFlags = 1;
            if (Shell_NotifyIconW(1, ref data)) return ReminderRequestResult.Requested; added = false; return ReminderRequestResult.Failed;
        }
    }, token);
    public Task ClearAsync() => Task.Run(() => { if (!OperatingSystem.IsWindows()) return; lock (gate) { if (added) { var data = Data(); Shell_NotifyIconW(2, ref data); } added = false; Interlocked.Exchange(ref window, 0); } });
    private DataBlock Data() => new() { Size = (uint)Marshal.SizeOf<DataBlock>(), Window = Interlocked.CompareExchange(ref window, 0, 0), Id = 0x57415241, Tip = "", Info = "", InfoTitle = "" };
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DataBlock
    {
        public uint Size; public nint Window; public uint Id; public uint Flags; public uint Callback; public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State; public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags; public Guid Guid; public nint BalloonIcon;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool Shell_NotifyIconW(uint message, ref DataBlock data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern nint LoadIconW(nint instance, nint name);
}
