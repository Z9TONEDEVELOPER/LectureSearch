namespace LectureSearch.Domain;

public static class VideoSourceUrlPolicy
{
    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "youtu.be",
        "vimeo.com", "www.vimeo.com", "player.vimeo.com",
        "dailymotion.com", "www.dailymotion.com", "dai.ly",
        "rutube.ru", "www.rutube.ru", "vk.com", "www.vk.com", "vkvideo.ru", "www.vkvideo.ru"
    };

    public static bool TryParse(string? value, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2048 ||
            !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed) ||
            parsed.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(parsed.UserInfo) ||
            parsed.Port != 443 ||
            string.IsNullOrWhiteSpace(parsed.Host))
            return false;

        var host = parsed.IdnHost.TrimEnd('.');
        if (!AllowedHosts.Contains(host))
            return false;

        uri = parsed;
        return true;
    }

    public static bool TryCreateEmbedUrl(string? value, out string? embedUrl)
    {
        embedUrl = null;
        if (!TryParse(value, out var uri)) return false;

        var host = uri!.IdnHost.TrimEnd('.').ToLowerInvariant();
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? id = null;

        if (host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com" or "youtu.be")
        {
            id = host == "youtu.be"
                ? segments.FirstOrDefault()
                : GetQueryParameter(uri, "v") ?? GetSegmentAfter(segments, "embed")
                    ?? GetSegmentAfter(segments, "shorts") ?? GetSegmentAfter(segments, "live");
            if (!IsSafeEmbedId(id)) return false;
            embedUrl = $"https://www.youtube-nocookie.com/embed/{id}?enablejsapi=1";
            return true;
        }

        if (host is "vimeo.com" or "www.vimeo.com" or "player.vimeo.com")
        {
            id = segments.LastOrDefault(IsNumericId);
            if (!IsNumericId(id)) return false;
            embedUrl = $"https://player.vimeo.com/video/{id}";
            return true;
        }

        if (host is "dailymotion.com" or "www.dailymotion.com" or "dai.ly")
        {
            id = host == "dai.ly" ? segments.FirstOrDefault() : GetSegmentAfter(segments, "video");
            id = id?.Split('_', 2)[0];
            if (!IsSafeEmbedId(id)) return false;
            embedUrl = $"https://www.dailymotion.com/embed/video/{id}";
            return true;
        }

        if (host is "rutube.ru" or "www.rutube.ru")
        {
            id = GetSegmentAfter(segments, "video") ?? GetSegmentAfter(segments, "embed");
            if (!IsSafeEmbedId(id)) return false;
            embedUrl = $"https://rutube.ru/play/embed/{id}";
            return true;
        }

        return false;
    }

    private static string? GetQueryParameter(Uri uri, string name) =>
        uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .FirstOrDefault(parts => parts.Length == 2 &&
                                     Uri.UnescapeDataString(parts[0]).Equals(name, StringComparison.OrdinalIgnoreCase))
            ?.ElementAtOrDefault(1) is { } value
            ? Uri.UnescapeDataString(value)
            : null;

    private static string? GetSegmentAfter(string[] segments, string segment)
    {
        var index = Array.FindIndex(segments, value => value.Equals(segment, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < segments.Length ? segments[index + 1] : null;
    }

    private static bool IsSafeEmbedId(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 128 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool IsNumericId(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 20 && value.All(char.IsAsciiDigit);
}
