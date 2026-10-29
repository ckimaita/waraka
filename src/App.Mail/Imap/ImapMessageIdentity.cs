using System.Text;

namespace App.Mail.Imap;

public static class ImapMessageIdentity
{
    public static string Create(string folder, uint validity, uint uid) =>
        $"imap:{Convert.ToBase64String(Encoding.UTF8.GetBytes(folder))}:{validity}:{uid}";

    public static (string Folder, uint Validity, uint Uid) Parse(string identity)
    {
        var parts = identity.Split(':');
        if (parts.Length != 4 || parts[0] != "imap" || !uint.TryParse(parts[2], out var validity) ||
            !uint.TryParse(parts[3], out var uid) || uid == 0)
            throw new ArgumentException("Invalid server message identity.", nameof(identity));
        return (Encoding.UTF8.GetString(Convert.FromBase64String(parts[1])), validity, uid);
    }
}
