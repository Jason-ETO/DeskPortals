using DeskPortals.Core.Html;
using Xunit;

namespace DeskPortals.Core.Tests;

public class HtmlSourceTests
{
    [Theory]
    [InlineData(@"C:\pages\clock.html", "file:///C:/pages/clock.html")]
    [InlineData(@"""C:\my pages\a.html""", "file:///C:/my%20pages/a.html")]
    [InlineData(@"\\server\share\a.html", "file://server/share/a.html")]
    [InlineData("file:///C:/pages/a.html", "file:///C:/pages/a.html")]
    [InlineData("https://example.com/x?y=1", "https://example.com/x?y=1")]
    [InlineData("http://localhost:8080/", "http://localhost:8080/")]
    [InlineData("example.com/news", "https://example.com/news")]
    [InlineData("localhost:8080", "https://localhost:8080/")]
    public void ToUri_Accepts(string source, string expected) => Assert.Equal(expected, HtmlSource.ToUri(source));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("pages/clock.html")]
    [InlineData("ftp://example.com/a.html")]
    [InlineData("javascript:alert(1)")]
    [InlineData("just words")]
    public void ToUri_Rejects(string? source) => Assert.Null(HtmlSource.ToUri(source));

    [Theory]
    [InlineData("file:///C:/my%20pages/clock.html", "clock.html")]
    [InlineData("https://example.com/news", "example.com")]
    public void DisplayName_FileNameOrHost(string uri, string expected) => Assert.Equal(expected, HtmlSource.DisplayName(uri));

    [Theory]
    [InlineData("file:///C:/pages/usage.hta", true)]
    [InlineData("file:///C:/pages/USAGE.HTA", true)]
    [InlineData("file://server/share/usage.hta", true)]
    [InlineData("file:///C:/pages/usage.html", false)]
    [InlineData("https://example.com/usage.hta", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsHta_OnlyLocalHtaFiles(string? uri, bool expected) => Assert.Equal(expected, HtmlSource.IsHta(uri));

    [Theory]
    [InlineData("https://query1.finance.yahoo.com/v8/finance/chart/AUDCNY=X?interval=1h&range=7d", true)]
    [InlineData("https://query2.finance.yahoo.com/v8/finance/chart/AUDCNY=X", true)]
    [InlineData("http://query1.finance.yahoo.com/v8/finance/chart/AUDCNY=X", false)]
    [InlineData("https://query1.finance.yahoo.com/v7/finance/quote", false)]
    [InlineData("https://finance.yahoo.com/v8/finance/chart/AUDCNY=X", false)]
    [InlineData("https://evil.example/query1.finance.yahoo.com/v8/finance/chart/", false)]
    [InlineData("file:///C:/pages/a.html", false)]
    [InlineData(null, false)]
    public void IsAllowedWebData_OnlyYahooChartData(string? uri, bool expected) => Assert.Equal(expected, HtmlSource.IsAllowedWebData(uri));

    [Fact]
    public void Title_CustomTitleWins() => Assert.Equal("Mine", HtmlSource.Title("Mine", "Page", "https://example.com/"));

    [Fact]
    public void Title_PageTitle() => Assert.Equal("World clock", HtmlSource.Title(null, "World clock", "https://example.com/clock"));

    [Theory]
    [InlineData("", "https://example.com/clock", "example.com")]
    [InlineData("example.com/clock", "https://example.com/clock", "example.com")]
    [InlineData("clock.html", "file:///C:/pages/clock.html", "clock.html")]
    [InlineData("C:/pages/clock.html", "file:///C:/pages/clock.html", "clock.html")]
    public void Title_PageWithoutTitle_UsesFileNameOrHost(string documentTitle, string uri, string expected) =>
        Assert.Equal(expected, HtmlSource.Title("", documentTitle, uri));
}
