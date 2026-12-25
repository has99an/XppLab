using System.Net;
using System.Net.Mail;

namespace XppLab.Api.Endpoints;

public sealed class RecoveryEmail(IConfiguration config, ILogger<RecoveryEmail> logger)
{
    private Uri? PublicUrl
    {
        get
        {
            if (!Uri.TryCreate(config["Recovery:PublicBaseUrl"], UriKind.Absolute, out var url)) return null;
            return url.Scheme == "https" || url.IsLoopback && url.Scheme == "http" ? url : null;
        }
    }
    public bool Enabled => config.GetValue<bool>("Recovery:Enabled") &&
        !string.IsNullOrWhiteSpace(config["Recovery:SmtpHost"]) &&
        !string.IsNullOrWhiteSpace(config["Recovery:From"]) && PublicUrl is not null;

    public async Task SendAsync(string email, Guid userId, string token, CancellationToken cancellationToken)
    {
        if (!Enabled) return;
        try
        {
            var reset = new Uri(PublicUrl!, "/reset-password#user=" + userId +
                "&token=" + Uri.EscapeDataString(token));
            using var message = new MailMessage(config["Recovery:From"]!, email)
            {
                Subject = "Reset your XppLab password",
                Body = "Someone requested a password reset for your XppLab account.\n\n" +
                    reset.AbsoluteUri + "\n\nThis link expires in one hour. Ignore this email if you did not request it."
            };
            using var smtp = new SmtpClient(config["Recovery:SmtpHost"], config.GetValue("Recovery:SmtpPort", 587))
            {
                EnableSsl = true,
                UseDefaultCredentials = false,
                Timeout = 15000
            };
            if (!string.IsNullOrEmpty(config["Recovery:SmtpUsername"]))
                smtp.Credentials = new NetworkCredential(config["Recovery:SmtpUsername"], config["Recovery:SmtpPassword"]);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await smtp.SendMailAsync(message, timeout.Token);
        }
        catch (Exception ex) when (ex is SmtpException or FormatException or InvalidOperationException ||
            ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Do not log recipient email, reset token or provider credentials.
            logger.LogWarning("Password recovery delivery failed ({FailureType}).", ex.GetType().Name);
        }
    }
}
