using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace App.ImageIsolationSpike;

[SupportedOSPlatform("windows")]
internal static class NativeSandbox
{
    [StructLayout(LayoutKind.Sequential)] internal struct Capabilities { public IntPtr Sid, List; public uint Count, Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Startup
    {
        public uint Size; public IntPtr Reserved, Desktop, Title;
        public uint X, Y, Width, Height, XChars, YChars, Fill, Flags;
        public ushort Show, ReservedCount; public IntPtr ReservedBytes, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)] private struct StartupEx { public Startup Startup; public IntPtr Attributes; }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessInfo { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }
    [StructLayout(LayoutKind.Sequential)] private struct BasicLimits { public long ProcessTime, JobTime; public uint Flags; public UIntPtr Minimum, Maximum; public uint Processes; public UIntPtr Affinity; public uint Priority, Scheduling; }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong A, B, C, D, E, F; }
    [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimits { public BasicLimits Basic; public IoCounters Io; public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob; }

    internal static (uint ExitCode, bool TimedOut) Run(string executable, string commandLine, string workingDirectory, IntPtr sid, uint timeoutMilliseconds = 20_000)
    {
        IntPtr attributes = IntPtr.Zero, caps = IntPtr.Zero, environment = IntPtr.Zero, job = IntPtr.Zero;
        var process = new ProcessInfo(); var initialized = false;
        try
        {
            nuint size = 0; _ = InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            attributes = Marshal.AllocHGlobal(checked((int)size));
            Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref size)); initialized = true;
            caps = Marshal.AllocHGlobal(Marshal.SizeOf<Capabilities>()); Marshal.StructureToPtr(new Capabilities { Sid = sid }, caps, false);
            Check(UpdateProcThreadAttribute(attributes, 0, (UIntPtr)0x20009, caps, (UIntPtr)Marshal.SizeOf<Capabilities>(), IntPtr.Zero, IntPtr.Zero));
            job = CreateJobObject(IntPtr.Zero, null); if (job == IntPtr.Zero) throw new Win32Exception();
            var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = 0x2000 | 0x8 | 0x100 | 0x2, Processes = 1, ProcessTime = TimeSpan.FromSeconds(5).Ticks }, ProcessMemory = (UIntPtr)(256 * 1024 * 1024) };
            var limitBytes = Marshal.AllocHGlobal(Marshal.SizeOf<ExtendedLimits>());
            try { Marshal.StructureToPtr(limits, limitBytes, false); Check(SetInformationJobObject(job, 9, limitBytes, (uint)Marshal.SizeOf<ExtendedLimits>())); }
            finally { Marshal.FreeHGlobal(limitBytes); }
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in new[] { "SystemRoot", "WINDIR", "SystemDrive", "USERPROFILE", "LOCALAPPDATA", "APPDATA", "ALLUSERSPROFILE", "PUBLIC", "ProgramData", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "ComSpec" })
                if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value) variables[name] = value;
            variables["PATH"] = Path.Combine(windows, "System32"); variables["TEMP"] = workingDirectory; variables["TMP"] = workingDirectory;
            variables["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"; variables["DOTNET_EnableDiagnostics"] = "0"; variables["COMPlus_EnableDiagnostics"] = "0";
            environment = Marshal.StringToHGlobalUni(string.Join('\0', variables.Select(pair => pair.Key + "=" + pair.Value)) + "\0\0");

            var startup = new StartupEx { Startup = new Startup { Size = (uint)Marshal.SizeOf<StartupEx>() }, Attributes = attributes };
            Check(CreateProcess(executable, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false, 0x80000 | 0x4 | 0x08000000 | 0x400, environment, workingDirectory, ref startup, out process));
            Check(AssignProcessToJobObject(job, process.Process));
            if (ResumeThread(process.Thread) == uint.MaxValue) throw new Win32Exception();
            var timedOut = WaitForSingleObject(process.Process, timeoutMilliseconds) == 258;
            if (timedOut) { Check(TerminateJobObject(job, 1)); _ = WaitForSingleObject(process.Process, 5000); }
            Check(GetExitCodeProcess(process.Process, out var code)); return (code, timedOut);
        }
        finally
        {
            if (job != IntPtr.Zero) _ = CloseHandle(job); // Kill-on-close also covers failures after suspended creation.
            if (process.Process != IntPtr.Zero) { _ = TerminateProcess(process.Process, 1); _ = WaitForSingleObject(process.Process, 5000); _ = CloseHandle(process.Process); }
            if (process.Thread != IntPtr.Zero) _ = CloseHandle(process.Thread);
            if (initialized) DeleteProcThreadAttributeList(attributes);
            if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
            if (caps != IntPtr.Zero) Marshal.FreeHGlobal(caps);
            if (environment != IntPtr.Zero) Marshal.FreeHGlobal(environment);
        }
    }
    private static void Check(bool success, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(success))] string? operation = null) { if (!success) { var error = new Win32Exception(); error.Data["Operation"] = operation; throw error; } }
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] internal static extern int CreateAppContainerProfile(string name, string display, string description, IntPtr capabilities, uint count, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] internal static extern int DeleteAppContainerProfile(string name);
    [DllImport("advapi32.dll")] internal static extern IntPtr FreeSid(IntPtr sid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nuint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, UIntPtr attribute, IntPtr value, UIntPtr size, IntPtr previous, IntPtr returned);
    [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateProcessW", SetLastError = true)] private static extern bool CreateProcess(string executable, StringBuilder command, IntPtr processAttributes, IntPtr threadAttributes, bool inherit, uint flags, IntPtr environment, string directory, ref StartupEx startup, out ProcessInfo process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObject(IntPtr security, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr job, int information, IntPtr value, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateJobObject(IntPtr job, uint code);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
