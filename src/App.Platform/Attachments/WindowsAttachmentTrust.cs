using App.Core.Mail;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace App.Platform.Attachments;

public sealed record NativeProbeResult(AttachmentProtection State, int PolicyResult, int? SaveResult, bool OriginPresent, bool ContentUnchanged);

// Native worker only; never invokes Execute/Prompt. The parent bounds execution and verifies content.
[SupportedOSPlatform("windows")]
public static class WindowsAttachmentTrust
{
    public static NativeProbeResult Check(string path)
    {
        using var input = File.OpenRead(path);
        var before = SHA256.HashData(input);
        input.Close();
        IAttachmentExecute? attachment = null;
        try
        {
            attachment = (IAttachmentExecute)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("4125dd96-e03a-4103-8f70-e0597d803b9c"), true)!)!;
            var client = new Guid("34464b7e-dc50-4fa4-9d07-a4fd29b398de");
            Marshal.ThrowExceptionForHR(attachment.SetClientGuid(ref client));
            Marshal.ThrowExceptionForHR(attachment.SetLocalPath(path));
            // Microsoft email guidance: omit Source/Referrer, keeping default Restricted zone.
            var policy = attachment.CheckPolicy();
            if (policy < 0) return new(AttachmentProtection.Rejected, policy, null, false, false);
            if (policy is not (0 or 1)) return new(AttachmentProtection.Unavailable, policy, null, false, false);
            var saved = attachment.Save();
            if (saved < 0) return new(AttachmentProtection.Rejected, policy, saved, false, false);
            if (saved != 0) return new(AttachmentProtection.Unavailable, policy, saved, false, false);
            bool origin;
            try
            {
                var evidence = File.ReadAllText(path + ":Zone.Identifier");
                origin = evidence.Split('\n').Select(s => s.Trim()).Any(s => s is "ZoneId=3" or "ZoneId=4");
            }
            catch (IOException) { origin = false; }
            var unchanged = File.Exists(path) && new FileInfo(path).Length <= 104857600 && AttachmentHandoffPolicy.SameContent(before, File.ReadAllBytes(path));
            var state = policy == 1 ? AttachmentProtection.PromptRequired : AttachmentProtection.Protected;
            return new(unchanged && origin ? state : AttachmentProtection.Unavailable, policy, saved, origin, unchanged);
        }
        catch (Exception error) when (error is COMException or PlatformNotSupportedException or UnauthorizedAccessException or IOException)
        {
            return new(AttachmentProtection.Unavailable, error.HResult, null, false, false);
        }
        finally { if (attachment is not null) Marshal.FinalReleaseComObject(attachment); }
    }

    // ABI/order checked against installed Windows SDK 10.0.22621.0 ShObjIdl_core.h.
    [ComImport, Guid("73db1241-1e85-4581-8e4f-a81e1d0f8c57"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAttachmentExecute
    {
        [PreserveSig] int SetClientTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        [PreserveSig] int SetClientGuid(ref Guid guid);
        [PreserveSig] int SetLocalPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        [PreserveSig] int SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int SetSource([MarshalAs(UnmanagedType.LPWStr)] string source);
        [PreserveSig] int SetReferrer([MarshalAs(UnmanagedType.LPWStr)] string referrer);
        [PreserveSig] int CheckPolicy();
        [PreserveSig] int Prompt(IntPtr parent, int prompt, out int action);
        [PreserveSig] int Save();
        [PreserveSig] int Execute(IntPtr parent, [MarshalAs(UnmanagedType.LPWStr)] string? verb, out IntPtr process);
        [PreserveSig] int SaveWithUI(IntPtr parent);
        [PreserveSig] int ClearClientState();
    }
}
