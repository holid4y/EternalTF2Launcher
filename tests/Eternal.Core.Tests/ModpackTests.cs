using Eternal.Core.Engine;
using Eternal.Core.GameBanana;
using Eternal.Core.Mods;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class ModpackTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("eternal-packs-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static ModEntry Entry(string name, string? source, ModKind kind = ModKind.Addon) => new() { Name = name, Kind = kind, Source = source };

    [Fact]
    public void A_pack_from_the_library_keeps_only_mods_someone_else_can_download()
    {
        var pack = Modpack.FromLibrary("  Clean look ", [
            Entry("Skybox", "gamebanana:100:7"),
            Entry("Own HUD", null),
            Entry("Skybox copy", "gamebanana:100:7"),
            Entry("Medic voice", "gamebanana-sound:55:9"),
            Entry("Odd", "https://example.com/x"),
        ]);

        Assert.Equal("Clean look", pack.Name);
        Assert.Equal(["Skybox", "Medic voice"], pack.Mods.Select(m => m.Name));
    }

    [Fact]
    public void A_shared_code_and_its_json_bring_back_the_same_pack()
    {
        var pack = Modpack.FromLibrary("Hitsounds", [Entry("Ding", "gamebanana-sound:55:9"), Entry("Unusuals", "gamebanana:12:3", ModKind.Particle)]);

        var code = ModpackCodec.Encode(pack);
        var back = ModpackCodec.Decode(" " + code[..10] + "\n" + code[10..]);

        Assert.StartsWith(ModpackCodec.Prefix, code);
        Assert.Equal(ModpackCodec.ToJson(pack), ModpackCodec.ToJson(back));
        Assert.Equal(ModKind.Particle, back.Mods[1].Kind);
    }

    [Theory]
    [InlineData("""{"format": "eternal-profile", "name": "x", "mods": [{"name": "a", "source": "gamebanana:1:2"}]}""")]
    [InlineData("""{"format": "eternal-modpack", "name": "", "mods": [{"name": "a", "source": "gamebanana:1:2"}]}""")]
    [InlineData("""{"format": "eternal-modpack", "name": "x", "mods": []}""")]
    [InlineData("""{"format": "eternal-modpack", "name": "x", "mods": [{"name": "a", "source": "file:C:/evil"}]}""")]
    [InlineData("""{"format": "eternal-modpack", "name": "x", "mods": [null]}""")]
    [InlineData("not json")]
    public void An_untrusted_pack_that_breaks_the_rules_is_refused(string json) =>
        Assert.Throws<InvalidDataException>(() => ModpackCodec.FromJson(json));

    [Fact]
    public void A_profile_code_is_not_taken_for_a_pack() =>
        Assert.Contains("modpack code", Assert.Throws<InvalidDataException>(() => ModpackCodec.Decode("ETERNAL1:abc")).Message);

    [Fact]
    public void Uninstalling_a_pack_finds_its_mods_even_on_a_newer_file()
    {
        var pack = Modpack.FromLibrary("p", [Entry("Skybox", "gamebanana:100:7"), Entry("Ding", "gamebanana-sound:55:9")]);
        var library = new[] { Entry("Skybox", "gamebanana:100:8"), Entry("Other", "gamebanana:1000:7"), Entry("Ding", "gamebanana:55:9"), Entry("Mine", null) };

        Assert.Equal(["Skybox"], pack.InstalledFrom(library).Select(e => e.Name));
    }

    [Fact]
    public void Packs_are_saved_and_a_list_that_could_not_be_read_is_not_overwritten()
    {
        var file = Path.Combine(_dir, "modpacks.json");
        var store = new ModpackStore(file);
        store.Packs.Add(Modpack.FromLibrary("p", [Entry("Skybox", "gamebanana:100:7")]));
        store.Save();
        Assert.Equal("p", Assert.Single(new ModpackStore(file).Packs).Name);

        var before = File.ReadAllText(file);
        ModpackStore locked;
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            locked = new ModpackStore(file);
        Assert.Throws<IOException>(locked.Save);
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public void Collections_skip_private_and_hidden_ones_and_ignore_the_placeholder_cover()
    {
        const string json = """
            {"_aMetadata": {"_nRecordCount": 30}, "_aRecords": [
              {"_idRow": 4806, "_sName": "Visual pack", "_aSubmitter": {"_sName": "Kp"}, "_nItemCount": 446, "_nLikeCount": 3, "_tsDateUpdated": 1764671339,
               "_sInitialVisibility": "show",
               "_aPreviewMedia": {"_aImages": [{"_sType": "placeholder", "_sFile": "Collection.jpg", "_sBaseUrl": "https://images.gamebanana.com/static/img/DefaultEmbeddables"}]}},
              {"_idRow": 5, "_sName": "Covered", "_aPreviewMedia": {"_aImages": [{"_sType": "screenshot", "_sFile": "a.jpg", "_sBaseUrl": "https://images.gamebanana.com/img/ss/mods"}]}},
              {"_idRow": 6, "_sName": "Secret", "_bIsPrivate": true},
              {"_idRow": 7, "_sName": "Withheld", "_sInitialVisibility": "warn"},
              {"_idRow": "8", "_sName": "Bad id"}
            ]}
            """;

        var page = GameBananaClient.ParseCollections(json, page: 9);

        Assert.Equal(["Visual pack", "Covered"], page.Items.Select(c => c.Name));
        Assert.Null(page.Items[0].Thumbnail);
        Assert.Equal("https://images.gamebanana.com/img/ss/mods/a.jpg", page.Items[1].Thumbnail);
        Assert.Equal((446, "Kp", "https://gamebanana.com/collections/4806"), (page.Items[0].ItemCount, page.Items[0].Author, page.Items[0].Url));
        Assert.Equal((2, 2), (page.Page, page.PageCount));
    }

    [Fact]
    public void Collection_items_keep_mods_and_sounds_only()
    {
        const string json = """
            {"_aMetadata": {"_nRecordCount": 446}, "_aRecords": [
              {"_idRow": 60766, "_sModelName": "Sound", "_sName": "Voice for Soldier", "_sInitialVisibility": "show"},
              {"_idRow": 12, "_sModelName": "Mod", "_sName": "Skybox", "_bHasContentRatings": true},
              {"_idRow": 13, "_sModelName": "Wip", "_sName": "Unfinished"},
              {"_idRow": 14, "_sModelName": "Tool", "_sName": "Editor"}
            ]}
            """;

        var (items, records, total) = GameBananaClient.ParseCollectionItems(json);

        Assert.Equal([(Section.Sounds, "Voice for Soldier", false), (Section.Mods, "Skybox", true)], items.Select(i => (i.Section, i.Name, i.Adult)));
        Assert.Equal((4, 446), (records, total));
        Assert.Equal("gamebanana-sound:60766:", items[0].SourcePrefix);
    }

    [Fact]
    public void The_collection_search_is_cleaned_and_scoped_to_the_game()
    {
        var url = GameBananaClient.CollectionsUrl(" hud, & more ", BrowseSort.MostLiked, page: 0, gameId: 297);

        Assert.Equal("https://gamebanana.com/apiv11/Collection/Index?_nPage=1&_nPerpage=24&_aFilters%5BGeneric_Game%5D=297"
            + "&_aFilters%5BGeneric_Name%5D=contains%2Chud%20%26%20more&_sSort=Generic_MostLiked", url);
    }

    [Fact]
    public void The_newest_installable_file_is_picked()
    {
        var at = DateTimeOffset.UnixEpoch;
        SubmissionFile File(long id, string name, int days, FileScan scan = FileScan.Clean) => new(id, name, 10, null, at.AddDays(days), 0, null, scan);

        Assert.Equal(2, new[] { File(1, "a.zip", 1), File(2, "b.vpk", 2), File(3, "c.zip", 3, FileScan.Pending), File(4, "d.exe", 4) }.Newest()?.Id);
        Assert.Null(new[] { File(4, "d.exe", 4) }.Newest());
    }
}
