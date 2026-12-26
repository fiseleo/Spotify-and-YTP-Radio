using Xunit;

namespace SpotifyAndYTPRadio.Tests;

public class RadioTests
{
    [Fact]
    public void Spotify_Url_And_Uri_Conversion_Works()
    {
        Assert.Equal(
            "spotify:playlist:37i9dQZF1DXcBWIGoYBM5M",
            RadioUrlHelper.NormalizeSpotifyContextUri("https://open.spotify.com/playlist/37i9dQZF1DXcBWIGoYBM5M?si=abc"));

        Assert.Equal(
            "spotify:playlist:abc123",
            RadioUrlHelper.NormalizeSpotifyContextUri("https://open.spotify.com/intl-zh/playlist/abc123"));

        Assert.Equal(
            "spotify:album:xyz789",
            RadioUrlHelper.NormalizeSpotifyContextUri("spotify:album:xyz789"));

        Assert.Equal(
            "https://open.spotify.com/playlist/abc123",
            RadioUrlHelper.ToSpotifyWebUrl("spotify:playlist:abc123"));
    }

    [Fact]
    public void Url_Safety_Validation_Works()
    {
        Assert.True(RadioUrlHelper.IsSafeHttpUrl("https://music.youtube.com/playlist?list=PL123"));
        Assert.True(RadioUrlHelper.IsSafeHttpUrl("http://127.0.0.1:27915/callback"));
        Assert.False(RadioUrlHelper.IsSafeHttpUrl("javascript:alert(1)"));
        Assert.False(RadioUrlHelper.IsSafeHttpUrl("file:///C:/windows/system32/cmd.exe"));
        Assert.False(RadioUrlHelper.IsSafeHttpUrl(""));
    }

    [Fact]
    public void Pkce_Verifier_And_Challenge_Are_Base64Url()
    {
        var verifier = RadioUrlHelper.GenerateCodeVerifier();
        var challenge = RadioUrlHelper.ComputeCodeChallenge(verifier);

        Assert.True(verifier.Length >= 43);
        Assert.False(string.IsNullOrEmpty(challenge));
        Assert.DoesNotContain("+", challenge);
        Assert.DoesNotContain("/", challenge);
        Assert.DoesNotContain("=", challenge);
        Assert.Equal(challenge, RadioUrlHelper.ComputeCodeChallenge(verifier));
    }

    [Fact]
    public void SimpleJson_Parses_Spotify_And_Gsmtc_Payloads()
    {
        var sample = @"{
          ""is_playing"": true,
          ""progress_ms"": 45000,
          ""sp"": { ""active"": true, ""playing"": false, ""title"": ""Night Drive"", ""artist"": ""Synth Wave"", ""album"": ""City 2088"" },
          ""items"": [
            { ""id"": ""pl1"", ""name"": ""Focus Flow"", ""tracks"": { ""total"": 42 } }
          ]
        }";

        var root = SimpleJson.AsObject(SimpleJson.Parse(sample));
        Assert.NotNull(root);
        Assert.True(SimpleJson.GetBool(root, "is_playing"));
        Assert.Equal(45000L, SimpleJson.GetLong(root, "progress_ms"));

        var sp = SimpleJson.GetObject(root, "sp");
        Assert.Equal("Night Drive", SimpleJson.GetString(sp, "title"));
        Assert.Equal("Synth Wave", SimpleJson.GetString(sp, "artist"));

        var items = SimpleJson.GetArray(root, "items");
        Assert.Single(items);
        var pl = SimpleJson.AsObject(items[0]);
        Assert.Equal("Focus Flow", SimpleJson.GetString(pl, "name"));
        Assert.Equal(42, SimpleJson.GetInt(SimpleJson.GetObject(pl, "tracks"), "total"));
    }

    [Fact]
    public void SimpleJson_Decodes_Ascii_Unicode_Escapes_For_CJK_Titles()
    {
        var payload = @"{""sp"":{""active"":true,""playing"":true,""title"":""\u4f60\u662f\u6211\u7684\u773c"",""artist"":""\u856d\u714c\u5947"",""art"":""data:image/jpeg;base64,/9j/4AAQ""}}";
        var root = SimpleJson.AsObject(SimpleJson.Parse(payload));
        var sp = SimpleJson.GetObject(root, "sp");

        Assert.Equal("你是我的眼", SimpleJson.GetString(sp, "title"));
        Assert.Equal("蕭煌奇", SimpleJson.GetString(sp, "artist"));
        Assert.Equal("data:image/jpeg;base64,/9j/4AAQ", SimpleJson.GetString(sp, "art"));
    }

    [Fact]
    public void OnRadioVolumeChanged_Does_Not_Sync_Back_To_Native_Radio()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        string sourcePath = null;
        while (dir != null)
        {
            var candidate = System.IO.Path.Combine(dir.FullName, "Code", "Systems", "StreamingRadioControllerSystem.cs");
            if (System.IO.File.Exists(candidate))
            {
                sourcePath = candidate;
                break;
            }
            dir = dir.Parent;
        }

        Assert.NotNull(sourcePath);
        var source = System.IO.File.ReadAllText(sourcePath);
        Assert.Contains("_suppressNativeVolumeCallback", source);

        var start = source.IndexOf("private void OnRadioVolumeChanged(", System.StringComparison.Ordinal);
        Assert.True(start >= 0, "OnRadioVolumeChanged method must exist.");
        var end = source.IndexOf('}', start);
        Assert.True(end > start, "OnRadioVolumeChanged closing brace not found.");

        var methodBody = source.Substring(start, end - start + 1);
        Assert.Contains("if (_suppressNativeVolumeCallback) return;", methodBody);
        Assert.Contains("SetVolume(clamped, syncToNativeRadio: false);", methodBody);
        Assert.DoesNotContain("SetVolume(vol);", methodBody);
    }
}
