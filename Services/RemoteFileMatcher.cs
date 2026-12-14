using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EasySCP.Services;

public sealed record RemoteFileEntry(string Name, DateTimeOffset LastWriteTimeUtc, long Length);

public static class RemoteFileMatcher
{
    private static readonly Regex PlaceholderRegex = new(@"\{([^{}]+)\}", RegexOptions.Compiled);
    private static readonly ConcurrentDictionary<string, Regex> GlobCache = new(StringComparer.Ordinal);

    public static string ExpandDatePlaceholders(string pattern, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return string.Empty;
        }

        return PlaceholderRegex.Replace(pattern, match =>
        {
            var format = match.Groups[1].Value;
            try
            {
                return now.ToString(format, CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                return match.Value;
            }
        });
    }

    public static bool ContainsWildcard(string pattern)
    {
        return pattern.IndexOfAny(['*', '?']) >= 0;
    }

    public static bool Matches(string pattern, string fileName)
    {
        if (string.IsNullOrEmpty(pattern) || string.IsNullOrEmpty(fileName))
        {
            return false;
        }

        if (!ContainsWildcard(pattern))
        {
            return string.Equals(pattern, fileName, StringComparison.Ordinal);
        }

        var regex = GlobCache.GetOrAdd(pattern, static value => new Regex(
            GlobToRegex(value),
            RegexOptions.Compiled | RegexOptions.CultureInvariant));

        return regex.IsMatch(fileName);
    }

    public static IReadOnlyList<RemoteFileEntry> FindMatches(
        string pattern,
        IEnumerable<RemoteFileEntry> files)
    {
        return files
            .Where(file => Matches(pattern, file.Name))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenBy(file => file.Name, StringComparer.Ordinal)
            .ToList();
    }

    public static RemoteFileEntry? FindBestMatch(string pattern, IEnumerable<RemoteFileEntry> files)
    {
        return FindMatches(pattern, files).FirstOrDefault();
    }

    private static string GlobToRegex(string glob)
    {
        var builder = new StringBuilder("^");
        foreach (var character in glob)
        {
            switch (character)
            {
                case '*':
                    builder.Append(".*");
                    break;
                case '?':
                    builder.Append('.');
                    break;
                default:
                    builder.Append(Regex.Escape(character.ToString()));
                    break;
            }
        }

        builder.Append('$');
        return builder.ToString();
    }
}
