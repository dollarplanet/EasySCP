using EasySCP.Services;

namespace EasySCP.Tests;

public sealed class RemoteFileMatcherTests
{
    private static readonly DateTimeOffset Reference =
        new(2026, 12, 14, 9, 30, 0, TimeSpan.FromHours(7));

    [Theory]
    [InlineData("export_{yyyy-MM-dd}.tar.gz", "export_2026-12-14.tar.gz")]
    [InlineData("log_{yyyy}_{MM}_{dd}.txt", "log_2026_12_14.txt")]
    [InlineData("app-{HH}{mm}{ss}.log", "app-093000.log")]
    [InlineData("no-placeholder.csv", "no-placeholder.csv")]
    public void ExpandDatePlaceholders_ReplacesSupportedTokens(string pattern, string expected)
    {
        Assert.Equal(expected, RemoteFileMatcher.ExpandDatePlaceholders(pattern, Reference));
    }

    [Fact]
    public void ExpandDatePlaceholders_LeavesInvalidFormatIntact()
    {
        Assert.Equal("file_{yyyy%}.bin",
            RemoteFileMatcher.ExpandDatePlaceholders("file_{yyyy%}.bin", Reference));
    }

    [Theory]
    [InlineData("access_*.log", "access_2026-12-14.log", true)]
    [InlineData("access_*.log", "error_2026-12-14.log", false)]
    [InlineData("app_?.zip", "app_1.zip", true)]
    [InlineData("app_?.zip", "app_12.zip", false)]
    [InlineData("report.csv", "report.csv", true)]
    [InlineData("report.csv", "report.csv.bak", false)]
    public void Matches_HandlesWildcardsAndExactNames(string pattern, string fileName, bool expected)
    {
        Assert.Equal(expected, RemoteFileMatcher.Matches(pattern, fileName));
    }

    [Fact]
    public void FindMatches_ReturnsAllMatchingFilesNewestFirst()
    {
        var files = new[]
        {
            new RemoteFileEntry("app_1.zip", Reference.AddDays(-2), 10),
            new RemoteFileEntry("app_2.zip", Reference.AddDays(-1), 20),
            new RemoteFileEntry("app_3.zip", Reference.AddDays(-3), 30),
            new RemoteFileEntry("other.zip", Reference, 40)
        };

        var matches = RemoteFileMatcher.FindMatches("app_*.zip", files);

        Assert.Equal(new[] { "app_2.zip", "app_1.zip", "app_3.zip" }, matches.Select(match => match.Name));
    }

    [Fact]
    public void FindBestMatch_SelectsNewestMatchingFile()
    {
        var files = new[]
        {
            new RemoteFileEntry("app_1.zip", Reference.AddDays(-2), 10),
            new RemoteFileEntry("app_2.zip", Reference.AddDays(-1), 20),
            new RemoteFileEntry("app_3.zip", Reference.AddDays(-3), 30),
            new RemoteFileEntry("other.zip", Reference, 40)
        };

        var match = RemoteFileMatcher.FindBestMatch("app_*.zip", files);

        Assert.NotNull(match);
        Assert.Equal("app_2.zip", match!.Name);
    }

    [Fact]
    public void FindBestMatch_ReturnsNullWhenNothingMatches()
    {
        var files = new[] { new RemoteFileEntry("report.csv", Reference, 10) };

        Assert.Null(RemoteFileMatcher.FindBestMatch("app_*.zip", files));
    }
}
