namespace App.Core.Mail;

public static class MessageNavigationPolicy
{
    public static bool IsHostedDocument(Uri? target, bool hostLoadPending)
    {
        if (target is { IsAbsoluteUri: false }) return false;
        if (target?.AbsoluteUri == "about:blank") return true;
        if (!hostLoadPending) return false;
        if (target is null) return true;
        const string htmlData = "data:text/html";
        var value = target.OriginalString;
        return value.StartsWith(htmlData, StringComparison.OrdinalIgnoreCase)
            && value.Length > htmlData.Length && value[htmlData.Length] is ';' or ',';
    }
}
