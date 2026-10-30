using App.UI.Commands;

namespace App.UI.Mail;

public static class ReadMailCommands
{
    public static IReadOnlyList<CommandDefinition> Definitions =>
    [
        new("mail.next", "MailNext", "index"),
        new("mail.previous", "MailPrevious", "index"),
        new("mail.first", "MailFirst", "index"),
        new("mail.last", "MailLast", "index"),
        new("mail.open", "MailOpen", "index"),
    ];
}
