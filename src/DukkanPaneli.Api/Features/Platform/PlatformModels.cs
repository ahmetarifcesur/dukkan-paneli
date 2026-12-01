namespace DukkanPaneli.Api.Features.Platform;

/// <summary>Platform ekranındaki bir dükkan satırı.</summary>
public sealed record PlatformShopDto(int Id, string Name, string Code, string? OwnerEmail, DateTime CreatedAt, DateTime TrialEndsAt,
    DateTime? SubscriptionEndsAt, bool IsOpen, int UserCount, DateTime? LastActivityAt);

/// <param name="Days">Deneme süresine eklenecek gün (1-365). Süre bitmişse bugünden itibaren eklenir.</param>
public sealed record ExtendTrialRequest(int Days);

/// <param name="Until">Abonelik bitişi (gelecekte bir an). Boşsa abonelik hemen kapatılır.</param>
public sealed record SubscriptionRequest(DateTime? Until);
