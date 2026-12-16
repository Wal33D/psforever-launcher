using System.IO;
using PSForeverLauncher.Helpers;
using PSForeverLauncher.Models;
using PSForeverLauncher.Services;
using Xunit;

namespace PSForeverLauncher.Tests;

public sealed class ParsingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "psfl-tests-" + Guid.NewGuid().ToString("N"));

    public ParsingTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void IniParser_ReadsSectionsAndSkipsComments()
    {
        var path = Path.Combine(_dir, "test.ini");
        File.WriteAllText(path, "; comment\r\n# other\r\ntop=1\r\n[ Network ]\r\nlogin0 = play.psforever.net:51000\r\nbad\r\n=novalue\r\n");

        var ini = IniFileParser.Parse(path);

        Assert.Equal("1", ini[""]["top"]);
        Assert.Equal("play.psforever.net:51000", ini["network"]["LOGIN0"]);
        Assert.Single(ini["Network"]);
    }

    [Fact]
    public void IniParser_MissingFileIsEmpty() =>
        Assert.Empty(IniFileParser.Parse(Path.Combine(_dir, "nope.ini")));

    [Fact]
    public void ClientIni_RoundTrips()
    {
        var service = new ClientIniService();
        service.WriteClientIni(_dir, "play.psforever.net", 51000);

        Assert.Equal("[network]\r\nlogin0=play.psforever.net:51000\r\n", File.ReadAllText(Path.Combine(_dir, "client.ini")));
        Assert.Equal(("play.psforever.net", 51000), service.ReadClientIni(_dir)!.Value);
    }

    [Fact]
    public void ClientIni_MissingFileIsNull() => Assert.Null(new ClientIniService().ReadClientIni(_dir));

    [Fact]
    public void ServerEntry_DefaultIdIsEightChars() => Assert.Equal(8, new ServerEntry().Id.Length);

    [Fact]
    public void ParseResponse_CountsFactions()
    {
        var status = ServerQueryService.ParseResponse(
            "{\"count\":3,\"players\":[{\"name\":\"a\",\"faction\":\"TR\",\"char_id\":1},{\"name\":\"b\",\"faction\":\"nc\",\"char_id\":2},{\"name\":\"c\",\"faction\":\"VS\",\"char_id\":3}]}");

        Assert.Equal(ServerConnectionState.Online, status.State);
        Assert.Equal(3, status.PlayerCount);
        Assert.Equal((1, 1, 1), (status.TRCount, status.NCCount, status.VSCount));
        Assert.Equal("b", status.Players[1].Name);
    }

    [Fact]
    public void ParseResponse_EmptyIsOffline() =>
        Assert.Equal(ServerConnectionState.Offline, ServerQueryService.ParseResponse("").State);

    [Fact]
    public void ParseResponse_NonJsonIsOnlineWithError()
    {
        var status = ServerQueryService.ParseResponse("hello");
        Assert.Equal(ServerConnectionState.Online, status.State);
        Assert.Equal("Unexpected response format", status.ErrorMessage);
    }

    [Fact]
    public void Settings_JsonRoundTripsInitProperties()
    {
        var settings = new LauncherSettings { GamePath = @"C:\Games\PlanetSide", FirstRun = false };
        settings.Servers.Add(LauncherSettings.DefaultServer);

        var json = System.Text.Json.JsonSerializer.Serialize(settings, SettingsService.JsonOptions);
        var back = System.Text.Json.JsonSerializer.Deserialize<LauncherSettings>(json, SettingsService.JsonOptions)!;

        Assert.Contains("\"gamePath\"", json);
        Assert.Equal(@"C:\Games\PlanetSide", back.GamePath);
        Assert.False(back.FirstRun);
        Assert.Equal("play.psforever.net", back.Servers[0].Host);
        Assert.Equal(51000, back.Servers[0].LoginPort);
        Assert.Equal("psforever", back.Servers[0].Id);
        Assert.True(double.IsNaN(back.WindowLeft));
    }

    [Fact]
    public async Task Compat_FileTextRoundTripsWithoutBom()
    {
        var path = Path.Combine(_dir, "settings.json");
        await Compat.WriteAllTextAsync(path, "{\"name\":\"Ünïcode\"}");

        Assert.Equal((byte)'{', File.ReadAllBytes(path)[0]);
        Assert.Equal("{\"name\":\"Ünïcode\"}", await Compat.ReadAllTextAsync(path));
    }
}
