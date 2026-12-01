using System.Collections.Concurrent;
using DukkanPaneli.Api.Infrastructure;

namespace DukkanPaneli.Tests.Support;

/// <summary>Gönderilen e-postaları bellekte tutar (testler bağlantıyı buradan okur).</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    public sealed record Mail(string To, string Subject, string Body);

    public ConcurrentQueue<Mail> Sent { get; } = new();

    /// <summary>true ise SMTP sunucusu çökmüş gibi hata fırlatır.</summary>
    public bool Fail { get; set; }

    /// <summary>E-posta arka planda gönderildiği için gelene kadar bekler (en fazla 10 sn).</summary>
    public async Task<Mail> WaitForAsync(int count = 1)
    {
        for (var i = 0; i < 200 && Sent.Count < count; i++) await Task.Delay(50);
        Assert.True(Sent.Count >= count, $"{count} e-posta bekleniyordu, {Sent.Count} geldi.");
        return Sent.ElementAt(count - 1);
    }

    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        if (Fail) throw new InvalidOperationException("SMTP sunucusuna ulaşılamadı (test).");
        Sent.Enqueue(new Mail(to, subject, body));
        return Task.CompletedTask;
    }
}
