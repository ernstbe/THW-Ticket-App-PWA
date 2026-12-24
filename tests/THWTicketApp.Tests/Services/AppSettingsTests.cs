using THWTicketApp.Shared.Services;

namespace THWTicketApp.Tests.Services;

public class AppSettingsTests
{
    [Fact]
    public void IsConfigured_DefaultEmpty_ReturnsFalse()
    {
        var settings = new AppSettings();
        Assert.False(settings.IsConfigured);
    }

    [Fact]
    public void IsConfigured_WithUrl_ReturnsTrue()
    {
        var settings = new AppSettings { ApiBaseUrl = "https://example.com/api/v2" };
        Assert.True(settings.IsConfigured);
    }

    [Fact]
    public void IsConfigured_Whitespace_ReturnsFalse()
    {
        var settings = new AppSettings { ApiBaseUrl = "   " };
        Assert.False(settings.IsConfigured);
    }

    [Theory]
    [InlineData("https://host.test/api/v1", "https://host.test/api/v2")]
    [InlineData(" https://host.test/api/v1/ ", "https://host.test/api/v2")]
    [InlineData("https://host.test/api/v2/", "https://host.test/api/v2")]
    [InlineData("https://host.test", "https://host.test")]
    [InlineData(null, "")]
    public void NormalizeApiUrl_liftsV1ToV2(string? stored, string expected)
        => Assert.Equal(expected, AppSettings.NormalizeApiUrl(stored));

    [Fact]
    public void DefaultTimeout_Is30Seconds()
    {
        var settings = new AppSettings();
        Assert.Equal(30, settings.ConnectionTimeoutSeconds);
    }
}
