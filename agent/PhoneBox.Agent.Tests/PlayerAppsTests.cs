using Xunit;

namespace PhoneBox.Agent.Tests;

/// <summary>The Music player widget follows only the app it is set to.</summary>
public sealed class PlayerAppsTests
{
    [Theory]
    [InlineData("Spotify.exe")]
    [InlineData(@"C:\Users\someone\AppData\Roaming\Spotify\Spotify.exe")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify")]
    public void The_Spotify_app_is_Spotify(string id) => Assert.True(PlayerApps.Matches("spotify", id));

    [Theory]
    [InlineData("Brave")]
    [InlineData("Chrome")]
    [InlineData("MSEdge")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic")]
    public void Other_players_are_not(string id) => Assert.False(PlayerApps.Matches("spotify", id));

    [Fact]
    public void Only_listed_apps_can_be_asked_for()
    {
        Assert.True(PlayerApps.Known("spotify"));
        Assert.False(PlayerApps.Known("chrome"));
        Assert.False(PlayerApps.Known(null));
        Assert.False(PlayerApps.Matches("chrome", "Chrome"));
    }
}
