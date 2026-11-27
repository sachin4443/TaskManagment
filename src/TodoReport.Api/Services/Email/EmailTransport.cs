using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Services.Email;

public interface IEmailTransport
{
    Task SendAsync(EmailSettings settings, string? password, EmailJob job, CancellationToken ct);
}

public class SmtpEmailTransport : IEmailTransport
{
    public async Task SendAsync(EmailSettings settings, string? password, EmailJob job, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(settings.SmtpHost)) throw new InvalidOperationException("SMTP host is not configured.");
        if (string.IsNullOrWhiteSpace(settings.SenderEmail)) throw new InvalidOperationException("Sender email is not configured.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.SenderName, settings.SenderEmail));
        foreach (var to in job.To) message.To.Add(MailboxAddress.Parse(to));
        foreach (var cc in job.Cc) message.Cc.Add(MailboxAddress.Parse(cc));
        if (!string.IsNullOrWhiteSpace(settings.ReplyToEmail)) message.ReplyTo.Add(MailboxAddress.Parse(settings.ReplyToEmail));
        message.Subject = job.Subject;
        message.Body = new BodyBuilder { HtmlBody = job.HtmlBody }.ToMessageBody();

        var security = settings.Security switch
        {
            "None" => SecureSocketOptions.None,
            "SslOnConnect" => SecureSocketOptions.SslOnConnect,
            "Auto" => SecureSocketOptions.Auto,
            _ => SecureSocketOptions.StartTls
        };

        using var client = new SmtpClient { Timeout = 30000 };
        await client.ConnectAsync(settings.SmtpHost, settings.SmtpPort, security, ct);
        if (!string.IsNullOrWhiteSpace(settings.SmtpUserName))
            await client.AuthenticateAsync(settings.SmtpUserName, password ?? "", ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
    }
}
