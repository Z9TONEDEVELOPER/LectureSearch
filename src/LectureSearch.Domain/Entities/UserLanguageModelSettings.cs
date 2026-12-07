namespace LectureSearch.Domain.Entities;

public sealed class UserLanguageModelSettings
{
    public Guid OwnerId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string Model { get; private set; } = string.Empty;
    public string ProtectedApiKey { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private UserLanguageModelSettings() { }

    public UserLanguageModelSettings(Guid ownerId, string provider, string model, string protectedApiKey)
    {
        if (ownerId == Guid.Empty) throw new ArgumentException("Owner is required", nameof(ownerId));
        OwnerId = ownerId;
        Update(provider, model, protectedApiKey);
    }

    public void Update(string provider, string model, string protectedApiKey)
    {
        if (string.IsNullOrWhiteSpace(provider)) throw new ArgumentException("Provider is required", nameof(provider));
        if (string.IsNullOrWhiteSpace(model)) throw new ArgumentException("Model is required", nameof(model));
        if (string.IsNullOrWhiteSpace(protectedApiKey)) throw new ArgumentException("Protected API key is required", nameof(protectedApiKey));

        Provider = provider.Trim();
        Model = model.Trim();
        ProtectedApiKey = protectedApiKey;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
