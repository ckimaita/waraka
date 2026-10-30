namespace App.Mail.Imap;

public sealed record ImapConnectionOptions
{
    public ImapConnectionOptions(string host, int port = 993, bool useSsl = true, string? userName = null, string authenticationType = "oauth2", string? smtpHost = null, int smtpPort = 587, bool smtpUseSsl = false, string? smtpUserName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        SmtpHost = smtpHost; SmtpPort = smtpPort; SmtpUseSsl = smtpUseSsl;
        SmtpUserName = smtpUserName;
        Host = host;
        Port = port;
        UseSsl = useSsl;
        UserName = userName;
        AuthenticationType = string.IsNullOrWhiteSpace(authenticationType) ? "oauth2" : authenticationType;
    }

    public string? SmtpHost { get; }
    public string? SmtpUserName { get; }
    public int SmtpPort { get; }
    public bool SmtpUseSsl { get; }
    public string Host { get; }
    public int Port { get; }
    public bool UseSsl { get; }
    public string? UserName { get; }
    public string AuthenticationType { get; }
}
