using System.ComponentModel.DataAnnotations;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Options;
using MimeKit;
using tm_graph_src.Options;

namespace tm_graph.Services;



public class EmailSenderService(IOptions<EmailOptions> emailOptions) : IEmailSender
{

    private readonly EmailOptions _options = emailOptions.Value;

    private readonly MailboxAddress _address = new(emailOptions.Value.FromName, emailOptions.Value.Address);

    public async Task SendEmailAsync([EmailAddress] string email, string subject, string htmlMessage)
    {
        var message = new MimeMessage();
        message.From.Add(_address);
        message.To.Add((new MailboxAddress(null, email)));
        message.Subject = subject;
        message.Body = (new BodyBuilder() { TextBody = htmlMessage }).ToMessageBody();
        using (var client = new SmtpClient())
        {
            try
            {
                await client.ConnectAsync(host: _options.SmtpServer, port: _options.Port, _options.SecureSocketOption);
                await client.AuthenticateAsync(_options.Address, _options.Password);

                await client.SendAsync(new SendRequest(message));
            }
            finally
            {
                if (client.IsConnected) await client.DisconnectAsync(true);
            }
        }
    }
    
}
