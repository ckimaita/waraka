using System.Security.Cryptography;
using System.Text;
using App.Core.Mail;

namespace App.AttachmentHandoffSpike;

// S8 prototype only. No production callers until the remaining S8 gates are resolved.
public enum FileCategory { Ordinary, Executable, ActiveContent, Archive, Unknown, Mismatch }
public enum NativeState { Protected, Unavailable, Rejected }
public enum HandoffDecision { ConfirmOpen, ConfirmSave, AllowSave, Block }

public static class HandoffPolicy
{
    private static readonly HashSet<string> Executables = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".com", ".scr", ".msi", ".msp", ".msix", ".appx", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".jse", ".wsf", ".wsh",
        ".lnk", ".url", ".scf", ".reg", ".cpl", ".hta", ".jar", ".py", ".sh", ".bash", ".zsh", ".desktop", ".app", ".pkg", ".dmg", ".deb", ".rpm", ".appimage", ".run", ".command"
    };
    private static readonly HashSet<string> Active = new(StringComparer.OrdinalIgnoreCase)
    { ".docm", ".dotm", ".xlsm", ".xltm", ".xlam", ".xlsb", ".pptm", ".ppsm", ".potm", ".html", ".htm", ".xhtml", ".svg", ".mht", ".mhtml" };
    private static readonly HashSet<string> Archives = new(StringComparer.OrdinalIgnoreCase)
    { ".zip", ".7z", ".rar", ".gz", ".tar", ".bz2", ".xz", ".iso" };

    public static FileCategory Classify(string name, string? declaredMime, ReadOnlySpan<byte> content)
    {
        // Never silently reinterpret a deceptive/sanitized name as an eligible document.
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (!string.Equals(name, AttachmentNames.Safe(name), StringComparison.Ordinal)) return FileCategory.Mismatch;
        if (Executables.Contains(extension)) return FileCategory.Executable;
        if (Active.Contains(extension)) return FileCategory.ActiveContent;
        if (Archives.Contains(extension)) return FileCategory.Archive;
        var mime = declaredMime?.Split(';')[0].Trim().ToLowerInvariant();
        // Explicit native formats and shebangs override innocent names and MIME declarations.
        if (content.StartsWith("MZ"u8) || content.StartsWith<byte>([0x7f, 0x45, 0x4c, 0x46]) || content.StartsWith("#!"u8) ||
            content.StartsWith<byte>([0xcf, 0xfa, 0xed, 0xfe]) || content.StartsWith<byte>([0xfe, 0xed, 0xfa, 0xcf]) || content.StartsWith<byte>([0xca, 0xfe, 0xba, 0xbe])) return FileCategory.Mismatch;
        if (content.StartsWith("%PDF-"u8)) return extension == ".pdf" && mime == "application/pdf" ? FileCategory.Ordinary : FileCategory.Mismatch;
        if (content.StartsWith<byte>([137, 80, 78, 71, 13, 10, 26, 10])) return extension == ".png" && mime == "image/png" ? FileCategory.Ordinary : FileCategory.Mismatch;
        if (content.StartsWith<byte>([255, 216, 255])) return extension is ".jpg" or ".jpeg" && mime == "image/jpeg" ? FileCategory.Ordinary : FileCategory.Mismatch;
        // ZIP/compound documents require bounded package inspection before claiming macro-free.
        // This probe intentionally does not yet classify Office containers as ordinary.
        if (content.StartsWith("PK"u8) || content.StartsWith<byte>([0xd0, 0xcf, 0x11, 0xe0])) return FileCategory.Unknown;
        if (extension == ".txt" && mime == "text/plain")
        {
            try
            {
                var text = new UTF8Encoding(false, true).GetString(content).TrimStart('\ufeff', ' ', '\r', '\n', '\t');
                if (text.StartsWith("#!", StringComparison.Ordinal) || text.StartsWith('<')) return FileCategory.Mismatch;
                return text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')) ? FileCategory.Unknown : FileCategory.Ordinary;
            }
            catch (DecoderFallbackException) { return FileCategory.Unknown; }
        }
        return FileCategory.Unknown;
    }

    public static HandoffDecision Decide(bool open, FileCategory category, NativeState native)
    {
        if (native == NativeState.Rejected) return HandoffDecision.Block;
        if (open) return category == FileCategory.Ordinary && native == NativeState.Protected ? HandoffDecision.ConfirmOpen : HandoffDecision.Block;
        return category != FileCategory.Ordinary || native != NativeState.Protected ? HandoffDecision.ConfirmSave : HandoffDecision.AllowSave;
    }

    public static bool SameContent(ReadOnlySpan<byte> expectedHash, ReadOnlySpan<byte> bytes) =>
        CryptographicOperations.FixedTimeEquals(expectedHash, SHA256.HashData(bytes));
}
