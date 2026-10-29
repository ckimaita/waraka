namespace App.Mail.Imap;

public sealed record ImapConnectionOptions
{
	public ImapConnectionOptions(string host, int port = 993, bool useSsl = true, string? userName = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
		Host = host;
		Port = port;
		UseSsl = useSsl;
		UserName = userName;
	}

	public string Host { get; }
	public int Port { get; }
	public bool UseSsl { get; }
	public string? UserName { get; }
}
