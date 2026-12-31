using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Data;

namespace HyperBoostX.App;

public sealed record LanguageOption(string Code, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed record RouteTextEntry(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("detail")] string Detail);

public sealed record RouteLocalizationPack(
    [property: JsonPropertyName("groups")] Dictionary<string, string> Groups,
    [property: JsonPropertyName("routes")] Dictionary<string, RouteTextEntry> Routes,
    [property: JsonPropertyName("features")] Dictionary<string, string> Features);

public sealed class LocalizationService : INotifyPropertyChanged
{
    private static readonly LanguageOption[] Options =
    [
        new("id-ID", "Bahasa Indonesia"),
        new("en-US", "English"),
        new("es-ES", "Español"),
        new("pt-BR", "Português (Brasil)"),
        new("ja-JP", "日本語"),
        new("zh-CN", "简体中文")
    ];

    private readonly IReadOnlyDictionary<string, string> _fallback = Load("en-US");
    private readonly Dictionary<string, RouteLocalizationPack> _routeCache = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<string, string> _strings = new Dictionary<string, string>();
    private RouteLocalizationPack? _routePack;

    public static LocalizationService? Current { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public static IReadOnlyList<LanguageOption> Languages { get; } = Array.AsReadOnly(Options);
    public string Language { get; private set; } = "id-ID";

    public string this[string key] =>
        _strings.TryGetValue(key, out var value) ? value :
        _fallback.TryGetValue(key, out value) ? value : $"[{key}]";

    public LocalizationService(string language = "id-ID")
    {
        Current = this;
        SetLanguage(language);
    }

    public void SetLanguage(string language)
    {
        var option = Options.SingleOrDefault(item =>
            string.Equals(item.Code, language, StringComparison.OrdinalIgnoreCase));
        if (option is null)
            throw new ArgumentException($"Unsupported language '{language}'.", nameof(language));

        var strings = option.Code == "en-US" ? _fallback : Load(option.Code);
        var missing = _fallback.Keys.Except(strings.Keys, StringComparer.Ordinal).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException(
                $"The {option.Code} language pack is incomplete. Missing: {string.Join(", ", missing)}.");

        _strings = strings;
        Language = option.Code;
        _routePack = LoadRoutePackCached(option.Code);
        Current = this;
        var culture = CultureInfo.GetCultureInfo(option.Code);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        OnPropertyChanged(nameof(Language));
    }

    public string RouteTitle(string routeName) =>
        _routePack is not null && _routePack.Routes.TryGetValue(routeName, out var e) && !string.IsNullOrWhiteSpace(e.Title)
            ? e.Title : routeName;

    public string RouteDescription(string routeName, string fallback) =>
        _routePack is not null && _routePack.Routes.TryGetValue(routeName, out var e) && !string.IsNullOrWhiteSpace(e.Description)
            ? e.Description : fallback;

    public string RouteDetail(string routeName, string fallback) =>
        _routePack is not null && _routePack.Routes.TryGetValue(routeName, out var e) && !string.IsNullOrWhiteSpace(e.Detail)
            ? e.Detail : fallback;

    public string GroupName(string group) =>
        _routePack is not null && _routePack.Groups.TryGetValue(group, out var val) && !string.IsNullOrWhiteSpace(val)
            ? val : group;

    public string FeatureChip(string feature) =>
        _routePack is not null && _routePack.Features.TryGetValue(feature, out var val) && !string.IsNullOrWhiteSpace(val)
            ? val : feature;

    private RouteLocalizationPack LoadRoutePackCached(string language)
    {
        if (_routeCache.TryGetValue(language, out var cached)) return cached;
        var pack = LoadRoutePack(language);
        _routeCache[language] = pack;
        return pack;
    }

    private static RouteLocalizationPack LoadRoutePack(string language)
    {
        var suffix = $".Assets.Localization.Routes.routes-{language}.json";
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(suffix, StringComparison.Ordinal));
        if (resource is null)
            throw new InvalidOperationException($"The embedded route localization pack '{language}' is missing.");

        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The embedded route localization pack '{language}' could not be opened.");
        return JsonSerializer.Deserialize<RouteLocalizationPack>(stream)
            ?? throw new InvalidOperationException($"The embedded route localization pack '{language}' is empty.");
    }

    private static IReadOnlyDictionary<string, string> Load(string language)
    {
        var suffix = $".Assets.Localization.{language}.json";
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(suffix, StringComparison.Ordinal));
        if (resource is null)
            throw new InvalidOperationException($"The embedded {language} language pack is missing.");

        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The embedded {language} language pack could not be opened.");
        var strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"The embedded {language} language pack is empty.");
        return strings;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class RouteTitleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string name && LocalizationService.Current is { } loc ? loc.RouteTitle(name) : value;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
}

public sealed class GroupTitleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string name && LocalizationService.Current is { } loc ? loc.GroupName(name) : value;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
}
