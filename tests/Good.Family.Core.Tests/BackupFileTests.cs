using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Good.Family.Core;

namespace Good.Family.Core.Tests;

public class BackupFileTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>A synthetic 1x1 PNG.</summary>
    private static readonly byte[] Photo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static FamilyBackup Sample()
    {
        var kid = Guid.Parse("11111111-1111-4111-8111-111111111111");
        return new FamilyBackup("0099", StartupBehavior.AlwaysShowPicker, kid,
        [
            new BackupProfile(kid, "Kid", AvatarKind.Photo, "fox", "0012", AutoLockDelay.Never, false, new WeeklyAllowance(TimeSpan.FromHours(2), null),
                new Dictionary<string, GamePolicy> { ["never-heard-of-it"] = new(true, new WeeklyAllowance(TimeSpan.Zero, TimeSpan.FromMinutes(45))) }) { Photo = Photo },
            new BackupProfile(Guid.Parse("22222222-2222-4222-8222-222222222222"), "Old", AvatarKind.Illustration, "owl", null, AutoLockDelay.FiveMinutes, true,
                WeeklyAllowance.Unlimited, new Dictionary<string, GamePolicy>()),
        ]);
    }

    private static async Task<MemoryStream> WriteAsync(FamilyBackup? backup = null)
    {
        var stream = new MemoryStream();
        await BackupFile.WriteAsync(backup ?? Sample(), stream, DateTimeOffset.UnixEpoch, Ct);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task Round_trip_keeps_ids_pins_photos_archive_state_and_unknown_games()
    {
        var read = await BackupFile.ReadAsync(await WriteAsync(), Ct);
        Assert.Equal(("0099", StartupBehavior.AlwaysShowPicker, read.Profiles[0].Id), (read.FamilyPin, read.Startup, read.DefaultProfileId!.Value));
        Assert.Equal("0012", read.Profiles[0].Pin);
        Assert.Equal(Photo, read.Profiles[0].Photo);
        Assert.Equal(Sample().Profiles[0].Games["never-heard-of-it"], read.Profiles[0].Games["never-heard-of-it"]);
        Assert.Equal(new WeeklyAllowance(TimeSpan.FromHours(2), null), read.Profiles[0].Combined);
        Assert.True(read.Profiles[1].Archived);
    }

    [Fact]
    public async Task Pins_are_readable_by_design()
    {
        using var zip = new ZipArchive(await WriteAsync());
        using var reader = new StreamReader(zip.GetEntry("family.json")!.Open());
        Assert.Contains("\"0012\"", await reader.ReadToEndAsync(Ct));
    }

    [Fact]
    public async Task Truncated_and_random_files_are_rejected()
    {
        var bytes = (await WriteAsync()).ToArray();
        await Assert.ThrowsAsync<BackupFormatException>(() => BackupFile.ReadAsync(new MemoryStream(bytes[..(bytes.Length / 2)]), Ct));
        await Assert.ThrowsAsync<BackupFormatException>(() => BackupFile.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes("not a zip")), Ct));
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("/family.json")]
    [InlineData("photos/../x")]
    [InlineData("photos/not-a-guid")]
    [InlineData("extra.txt")]
    public async Task Unexpected_paths_are_rejected(string path) =>
        await RejectAsync(zip => Write(zip, path, "x"));

    [Fact]
    public async Task Repeated_entries_are_rejected() => await RejectAsync(zip => Write(zip, "family.json", "{}"));

    [Fact]
    public async Task Future_version_has_an_actionable_message()
    {
        var ex = await RejectAsync(zip => EditJson(zip, "manifest.json", j => j["version"] = 2));
        Assert.Contains("newer version", ex.Message);
    }

    [Fact]
    public async Task Changed_content_fails_the_checksum() =>
        await RejectAsync(zip => EditJson(zip, "family.json", j => j["familyPin"] = "1"));

    [Theory]
    [InlineData("\"pin\": \"0012\"", "\"pin\": \"12ab\"")]
    [InlineData("\"pin\": \"0012\"", "\"pin\": 12")]
    [InlineData("22222222-2222-4222-8222-222222222222", "11111111-1111-4111-8111-111111111111")]
    [InlineData("22222222-2222-4222-8222-222222222222", "00000000-0000-0000-0000-000000000000")]
    [InlineData("\"name\": \"Old\"", "\"name\": \"  \"")]
    [InlineData("\"name\": \"Old\"", "\"name\": null")]
    [InlineData("never-heard-of-it", "Bad Id")]
    [InlineData("\"weekday\": \"02:00:00\"", "\"weekday\": \"-02:00:00\"")]
    [InlineData("\"weekday\": \"02:00:00\"", "\"weekday\": \"2.00:00:00\"")]
    [InlineData("\"defaultProfileId\": \"11111111", "\"defaultProfileId\": \"31111111")]
    [InlineData("\"hasPhoto\": true", "\"hasPhoto\": false")]
    [InlineData("\"autoLock\": \"Never\"", "\"autoLock\": \"Sometimes\"")]
    public async Task Invalid_family_data_with_a_correct_checksum_is_rejected(string find, string replace) =>
        await RejectAsync(zip =>
        {
            var text = Read(zip, "family.json");
            Assert.Contains(find, text);
            var changed = text.Replace(find, replace);
            zip.GetEntry("family.json")!.Delete();
            Write(zip, "family.json", changed);
            var bytes = Encoding.UTF8.GetBytes(changed);
            EditJson(zip, "manifest.json", j =>
            {
                var entry = j["entries"]!.AsArray().Single(e => (string)e!["path"]! == "family.json")!;
                entry["length"] = bytes.Length;
                entry["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes));
            });
        });

    [Fact]
    public async Task Decompression_bombs_are_bounded() => await RejectAsync(zip =>
    {
        zip.GetEntry("manifest.json")!.Delete();
        Write(zip, "manifest.json", new string(' ', 20_000_000));
    });

    private static async Task<BackupFormatException> RejectAsync(Action<ZipArchive> change)
    {
        var stream = await WriteAsync();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            change(zip);
        }

        stream.Position = 0;
        return await Assert.ThrowsAsync<BackupFormatException>(() => BackupFile.ReadAsync(stream, Ct));
    }

    private static string Read(ZipArchive zip, string path)
    {
        using var reader = new StreamReader(zip.GetEntry(path)!.Open());
        return reader.ReadToEnd();
    }

    private static void Write(ZipArchive zip, string path, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(path).Open());
        writer.Write(text);
    }

    private static void EditJson(ZipArchive zip, string path, Action<JsonNode> edit)
    {
        var json = JsonNode.Parse(Read(zip, path))!;
        edit(json);
        zip.GetEntry(path)!.Delete();
        Write(zip, path, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }
}
