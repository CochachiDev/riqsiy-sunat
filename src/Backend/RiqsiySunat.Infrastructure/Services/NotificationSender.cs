using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Services;

public class NotificationSender : INotificationSender
{
    private readonly IConfiguration _configuration;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<NotificationSender> _logger;

    public NotificationSender(
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        ILogger<NotificationSender> logger)
    {
        _configuration = configuration;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<(bool Sent, string? InfoOrError)> SendEmailAsync(
        string toEmail,
        string subject,
        string htmlBody,
        CancellationToken ct = default)
    {
        var host = _configuration["Notifications:Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            _logger.LogInformation("[NOTIF-EMAIL-SKIPPED] SMTP no configurado. Destino={To} Asunto={Subject}", toEmail, subject);
            return (false, "Correo SMTP no configurado en el servidor");
        }

        try
        {
            var port = int.TryParse(_configuration["Notifications:Smtp:Port"], out var p) ? p : 587;
            var username = _configuration["Notifications:Smtp:Username"];
            var password = _configuration["Notifications:Smtp:Password"];
            var from = _configuration["Notifications:Smtp:From"] ?? username ?? "notificaciones@riqsiysunat.pe";
            var enableSsl = !string.Equals(_configuration["Notifications:Smtp:EnableSsl"], "false", StringComparison.OrdinalIgnoreCase);

            using var message = new MailMessage(from, toEmail, subject, htmlBody) { IsBodyHtml = true };
            using var smtp = new SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                Timeout = 15000
            };

            if (!string.IsNullOrWhiteSpace(username))
                smtp.Credentials = new NetworkCredential(username, password);

            await smtp.SendMailAsync(message, ct);
            _logger.LogInformation("Alerta por correo enviada correctamente a {To}", toEmail);
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo enviar alerta por correo a {To}", toEmail);
            return (false, "No se pudo conectar con el servidor de correo");
        }
    }

    public async Task<(bool Sent, string? InfoOrError)> SendWhatsAppAsync(
        string destination,
        string title,
        string message,
        string? rucEmpresa = null,
        CancellationToken ct = default)
    {
        var webhookUrl = _configuration["Notifications:WhatsApp:WebhookUrl"];
        if (string.IsNullOrWhiteSpace(webhookUrl))
        {
            _logger.LogInformation("[NOTIF-WHATSAPP-SKIPPED] Webhook no configurado. Destino={Dest} Titulo={Title}", destination, title);
            return (false, "Webhook de WhatsApp no configurado en el servidor");
        }

        try
        {
            var client = _httpClientFactory.CreateClient("SunatOfficial");
            using var req = new HttpRequestMessage(HttpMethod.Post, webhookUrl);

            var apiKey = _configuration["Notifications:WhatsApp:ApiKey"];
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                req.Headers.Add("X-Api-Key", apiKey);
            }

            var payload = JsonSerializer.Serialize(new
            {
                destination,
                title,
                message,
                rucEmpresa,
                timestampUtc = DateTime.UtcNow
            });

            req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var res = await client.SendAsync(req, ct);

            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Webhook WhatsApp devolvió HTTP {Status} para {Dest}", (int)res.StatusCode, destination);
                return (false, "El proveedor de WhatsApp rechazó el envío");
            }

            _logger.LogInformation("Alerta por WhatsApp enviada correctamente a {Dest}", destination);
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error enviando alerta WhatsApp a {Dest}", destination);
            return (false, "No se pudo conectar con el proveedor de WhatsApp");
        }
    }
}
