using System.Text.Json.Serialization;

namespace Ktv.Core.Reelo;

#pragma warning disable CS1591 // DTO контракта Reelo: смысл полей — в docs/reelo-contract.md.

/// <summary>Манифест <c>reeloPlugin: 2</c>.</summary>
public sealed record ManifestV2
{
    public int ReeloPlugin { get; init; } = 2;
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public string? Version { get; init; }
    public string? Author { get; init; }
    public string? Homepage { get; init; }
    public string? Icon { get; init; }
    public bool Kids { get; init; }
    public string Runtime { get; init; } = "http";
    public int Ttl { get; init; } = 3600;
    /// <summary>
    /// <c>content-source</c> | <c>extension</c>. В схеме v2 нет (там <c>catalog.primaryCandidate</c>), но живая
    /// страница reelo.ru/developers выбирает тип плагина по <c>kind</c>; схема допускает доп. поля.
    /// </summary>
    // TODO: verify spec — без kind v2-плагин не попал в «Профиль → Источник по умолчанию» (ТВ, 2026-12-04).
    public string? Kind { get; init; }
    public AuthDto? Auth { get; init; }
    public IReadOnlyList<SettingDto>? Settings { get; init; }
    public required CapabilitiesDto Capabilities { get; init; }
}

/// <summary>Манифест <c>reeloSource: 1</c> (запасной; формат живой страницы reelo.ru/developers).</summary>
public sealed record ManifestV1
{
    public int ReeloSource { get; init; } = 1;
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Version { get; init; }
    public string? Homepage { get; init; }
    public string? Icon { get; init; }
    public int Ttl { get; init; } = 3600;
    public bool Kids { get; init; }
    public string Kind { get; init; } = "content-source";
    public IReadOnlyList<RowDto>? Rows { get; init; }
    public IReadOnlyList<SectionDto>? Catalog { get; init; }
    public string? Search { get; init; }
    public string? Item { get; init; }
    public bool? FreshStreams { get; init; }
    public AuthDto? Auth { get; init; }
}

public sealed record AuthDto(string Start, string Poll)
{
    public string Type { get; init; } = "device-code";
}

public sealed record SettingDto(string Key, string Type, string Title)
{
    public string? Hint { get; init; }
    public bool? Required { get; init; }
    public object? Default { get; init; }
    public IReadOnlyList<OptionDto>? Options { get; init; }
}

public sealed record OptionDto(string Id, string Title);

public sealed record CapabilitiesDto
{
    public CatalogCapabilityDto? Catalog { get; init; }
}

public sealed record CatalogCapabilityDto
{
    public bool PrimaryCandidate { get; init; }
    public IReadOnlyList<RowDto>? Rows { get; init; }
    public IReadOnlyList<SectionDto>? Sections { get; init; }
    public string? Search { get; init; }
    public string? Item { get; init; }
    public bool? FreshStreams { get; init; }
}

public sealed record RowDto(string Id, string Title, string Items)
{
    public string? Home { get; init; }
    public string? Card { get; init; }
}

public sealed record SectionDto(string Id, string Title, string Url)
{
    public string? Type { get; init; }
    public string? Icon { get; init; }
    /// <summary>URL справочника фильтров (строка) — массив не используем, чтобы манифест был лёгким.</summary>
    public string? Filters { get; init; }
}

public sealed record ListResponse(IReadOnlyList<ItemDto> Items, bool HasNext);

public sealed record FiltersResponse(IReadOnlyList<FilterDto> Filters);

public sealed record FilterDto(string Key, string Title, IReadOnlyList<OptionDto> Options)
{
    public YearRangeDto? Year { get; init; }
}

public sealed record YearRangeDto(int Min, int Max);

public sealed record ItemDto
{
    public required string Id { get; init; }
    public required string Type { get; init; }
    public required string Title { get; init; }
    public string? OriginalTitle { get; init; }
    public string? Description { get; init; }
    public int? Year { get; init; }
    public IReadOnlyList<string>? Genres { get; init; }
    public IReadOnlyList<string>? Countries { get; init; }
    public IReadOnlyList<PersonDto>? Director { get; init; }
    public IReadOnlyList<PersonDto>? Cast { get; init; }
    public string? Poster { get; init; }
    public string? Backdrop { get; init; }
    public string? ImdbId { get; init; }
    public double? KinopoiskRating { get; init; }
    public double? ImdbRating { get; init; }
    public int? Age { get; init; }
    public string? Quality { get; init; }
    public int? Duration { get; init; }
    public IReadOnlyList<StreamDto>? Streams { get; init; }
    public IReadOnlyList<SeasonDto>? Seasons { get; init; }
    public bool? DetailsPending { get; init; }
}

public sealed record PersonDto(string Name)
{
    public string? Role { get; init; }
    public string? Photo { get; init; }
}

public sealed record StreamDto(string Url, string Format)
{
    public int? Height { get; init; }
    public string? Label { get; init; }
    public AudioDto? Audio { get; init; }
}

public sealed record AudioDto(string Id, string Label)
{
    public string? Lang { get; init; }
}

public sealed record SeasonDto(int Number, IReadOnlyList<EpisodeDto> Episodes)
{
    public string? Title { get; init; }
}

public sealed record EpisodeDto(int Number, IReadOnlyList<StreamDto> Streams)
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public int? Duration { get; init; }
    public string? Thumbnail { get; init; }
}

public sealed record AuthStartRequest
{
    public DeviceDto? Device { get; init; }
}

public sealed record DeviceDto(string? Model, string? Platform, string? Os);

public sealed record AuthStartResponse(string Code, string Url, int Interval, int ExpiresIn, string Session);

public sealed record AuthPollRequest(string? Session);

public sealed record AuthPollResponse(string Status)
{
    public string? Token { get; init; }
}

#pragma warning restore CS1591
