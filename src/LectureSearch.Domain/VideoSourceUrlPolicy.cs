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
}
