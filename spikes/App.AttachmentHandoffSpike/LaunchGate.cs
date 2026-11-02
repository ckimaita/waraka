using App.Core.Mail;

namespace App.AttachmentHandoffSpike;

// Injected launcher permits proof of policy without opening any real associated application.
public static class LaunchGate
{
    public static bool TryOpen(AttachmentCategory category, AttachmentProtection native, bool confirmed, Action launch,
        byte[]? checkedHash = null, Func<byte[]>? readCurrent = null)
    {
        if (AttachmentHandoffPolicy.Decide(true, category, native) != AttachmentDecision.ConfirmOpen || !confirmed) return false;
        if (checkedHash is not null)
        {
            try
            {
                if (readCurrent is null || !AttachmentHandoffPolicy.SameContent(checkedHash, readCurrent())) return false;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        launch(); return true;
    }
}
