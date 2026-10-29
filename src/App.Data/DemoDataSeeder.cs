using System.Text.Json;
using App.Data.Repositories;
using App.Data.Sqlite;

namespace App.Data;

public sealed class DemoDataSeeder(
    AccountRepository accountRepository,
    MailFolderRepository folderRepository,
    MessageRepository messageRepository,
    MailReadRepository readRepository, App.Core.Time.IAppClock clock)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var accounts = await accountRepository.ListAsync(cancellationToken);
        var demoAccount = accounts.FirstOrDefault(account => account.Email == "demo@waraka.local");
        if (demoAccount is not null)
        {
            return;
        }

        var accountId = await accountRepository.AddAsync(
            "Demo account",
            "demo",
            "demo@waraka.local",
            JsonSerializer.Serialize(new { host = "demo.local", port = 0 }),
            "demo-account",
            JsonSerializer.Serialize(new { enabled = false }),
            cancellationToken);
        var folderId = await folderRepository.UpsertAsync(accountId, "Inbox", "inbox", null, null, null, null, cancellationToken);
        var now = clock.GetCurrentInstant().ToUnixTimeMilliseconds();

        await AddMessageAsync(
            folderId,
            "Welcome to Waraka",
            "team@waraka.local",
            "Waraka Team",
            now - TimeSpan.FromMinutes(12).TotalMilliseconds,
            "Your local mail workspace is ready to explore.",
            "<p>Welcome to <strong>Waraka</strong>!</p><p>This sample message demonstrates the reading pane and cached message rendering.</p>",
            cancellationToken);
        await AddMessageAsync(
            folderId,
            "Your weekly project summary",
            "alex@example.test",
            "Alex Morgan",
            now - TimeSpan.FromHours(3).TotalMilliseconds,
            "Three tasks were completed this week, and two are ready for review.",
            "<p>Hi there,</p><p>Three tasks were completed this week, and two are ready for review.</p><p>Thanks,<br>Alex</p>",
            cancellationToken);
        await AddMessageAsync(
            folderId,
            "Design notes for the new shell",
            "sam@example.test",
            "Sam Lee",
            now - TimeSpan.FromDays(1).TotalMilliseconds,
            "A few thoughts about navigation, accessibility, and keyboard support.",
            "<h2>Design notes</h2><ul><li>Keep navigation predictable.</li><li>Make the reading pane accessible.</li><li>Support keyboard-first workflows.</li></ul>",
            cancellationToken);
    }

    private async Task AddMessageAsync(
        long folderId,
        string subject,
        string fromAddress,
        string fromName,
        double dateUtc,
        string snippet,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        var date = Convert.ToInt64(dateUtc);
        var messageId = await messageRepository.AddAsync(
            folderId, subject, fromAddress, fromName, date, htmlBody.Length, 0, false, "cached", snippet, cancellationToken);
        await readRepository.SaveBodyAsync(messageId, snippet, htmlBody, htmlBody, null, cancellationToken);
    }
}
