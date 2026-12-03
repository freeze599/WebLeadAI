
using System.Net;
using System.Net.Mail;
using System.Text;

namespace WebLeadAI.Services;

public sealed class MemberEmailService(
    IConfiguration config,
    ILogger<MemberEmailService> logger)
{
    public async Task SendAsync(
        string recipient,
        string subject,
        string body,
        CancellationToken cancellationToken = default)
    {
        if (!config.GetValue("MemberEmail:Enabled", false))
        {
            throw new InvalidOperationException(
                "Member email service is disabled.");
        }

        string host =
            config["MemberEmail:Smtp:Host"] ?? "";

        string? from =
            config["MemberEmail:From"];

        string? username =
            config["MemberEmail:Smtp:Username"];

        string? password =
            config["MemberEmail:Smtp:Password"];

        int port =
            config.GetValue("MemberEmail:Smtp:Port", 587);

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(from) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            port is < 1 or > 65535 ||
            !MailAddress.TryCreate(from, out var fromAddress) ||
            !MailAddress.TryCreate(recipient, out var toAddress))
        {
            throw new InvalidOperationException(
                "Member email configuration is invalid.");
        }

        using var message = new MailMessage(
            fromAddress, toAddress)
        {
            Subject = subject,
            Body = body,
            IsBodyHtml = false,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8
        };

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(
                username, password),
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 15000
        };

        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        await client.SendMailAsync(
            message, timeout.Token);

        logger.LogInformation(
            "YUMEXO member email sent successfully.");
    }
}
