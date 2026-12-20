using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Ui;

namespace ClipMcp.Service;

/// <summary>
/// Reads and changes the settings for the settings page: validates, saves config.json, and applies
/// what can change while running (history size, size limit, empty sessions, notifications, language, autostart). A new port
/// needs a host restart. Settings fixed by an environment variable cannot be changed here.
/// </summary>
public sealed class SettingsService(
    HostOptions options, ClipService service, IAutostartSwitch autostart, Func<string, string?> getEnvironmentVariable)
{
    public const int MaxEntriesLimit = 100_000;
    public const long MinEntryBytes = 64 * 1024;
    public const long MaxEntryBytesLimit = 1024L * 1024 * 1024;
    public const int MinPort = 1024;

    private readonly Lock _lock = new();

    /// <summary>Raised after the settings changed, e.g. to rebuild the tray menu in another language.</summary>
    public event Action? Changed;

    /// <summary>The configured language ("en", "de") or null for automatic.</summary>
    public string? Language => Effective().Language;

    /// <summary>Whether to show a desktop notification when an agent copies something.</summary>
    public bool Notifications => Effective().Notifications;

    public SettingsResponse Get()
    {
        var effective = Effective();
        return new SettingsResponse(
            effective.MaxEntries,
            effective.MaxEntryBytes,
            effective.UiPort,
            options.Port,
            effective.Language,
            autostart.IsEnabled,
            AppConfig.OverriddenByEnvironment(getEnvironmentVariable),
            options.ConfigPath,
            RestartRequired: effective.UiPort is { } port && port != options.Port,
            effective.EmptySessionDays,
            effective.Notifications,
            global::ClipMcp.Notifications.DesktopNotifierFactory.IsSupported);
    }

    /// <exception cref="ArgumentException">A value is out of range.</exception>
    public SettingsResponse Update(SettingsRequest request)
    {
        Validate(request);

        lock (_lock)
        {
            var locked = AppConfig.OverriddenByEnvironment(getEnvironmentVariable);
            var file = AppConfig.ReadFile(options.ConfigPath);
            var updated = file with
            {
                MaxEntries = locked.Contains("maxEntries") ? file.MaxEntries : request.MaxEntries,
                MaxEntryBytes = locked.Contains("maxEntryBytes") ? file.MaxEntryBytes : request.MaxEntryBytes,
                UiPort = locked.Contains("uiPort") ? file.UiPort : request.UiPort,
                Language = locked.Contains("language") ? file.Language : AppConfig.NormalizeLanguage(request.Language),
                EmptySessionDays = locked.Contains("emptySessionDays") ? file.EmptySessionDays : request.EmptySessionDays,
                Notifications = locked.Contains("notifications") ? file.Notifications : request.Notifications,
            };

            if (updated != file)
            {
                AppConfig.Save(options.ConfigPath, updated);
            }

            var effective = AppConfig.ApplyEnvironment(updated, getEnvironmentVariable);
            service.Store.MaxEntries = effective.MaxEntries;
            service.Store.EmptySessionRetention = AppConfig.EmptySessionRetention(effective.EmptySessionDays);
            service.Store.Prune(); // also sweeps empty sessions with the new retention
            service.MaxEntryBytes = effective.MaxEntryBytes;
            autostart.Set(request.Autostart);
        }

        Changed?.Invoke();
        return Get();
    }

    internal static void Validate(SettingsRequest request)
    {
        if (request.MaxEntries is < 1 or > MaxEntriesLimit)
        {
            throw new ArgumentException($"The number of entries must be between 1 and {MaxEntriesLimit:N0}.");
        }

        if (request.MaxEntryBytes < MinEntryBytes || request.MaxEntryBytes > MaxEntryBytesLimit)
        {
            throw new ArgumentException("The size limit must be between 64 KiB and 1 GiB.");
        }

        if (request.UiPort is < MinPort or > 65535)
        {
            throw new ArgumentException($"The port must be between {MinPort} and 65535, or empty for automatic.");
        }

        if (!AppConfig.IsValidEmptySessionDays(request.EmptySessionDays))
        {
            throw new ArgumentException($"Empty sessions are kept between 0 and {AppConfig.MaxEmptySessionDays} days, or -1 for never.");
        }

        if (request.Language is not null && AppConfig.NormalizeLanguage(request.Language) is null)
        {
            throw new ArgumentException($"Unsupported language '{request.Language}'.");
        }
    }

    private AppConfig Effective() =>
        AppConfig.ApplyEnvironment(AppConfig.ReadFile(options.ConfigPath), getEnvironmentVariable);
}
