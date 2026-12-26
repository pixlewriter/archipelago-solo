namespace ArchipelagoSolo.Tests;

public sealed class SteamFoldersTests : IDisposable
{
    private readonly TempFolder dir = new();
    public void Dispose() => dir.Dispose();
    private static string Vdf(params string[] libraries) => "\"libraryfolders\"\n{\n" + string.Concat(libraries.Select((l, i) =>
        $"\t\"{i}\"\n\t{{\n\t\t\"path\"\t\t\"{l.Replace("\\", "\\\\")}\"\n\t\t\"apps\"\n\t\t{{\n\t\t\t\"105600\"\t\t\"1\"\n\t\t}}\n\t}}\n")) + "}\n";

    [Fact] public void FindsAGameOnAnotherDrive()
    {
        dir.Put("Steam/steamapps/libraryfolders.vdf", Vdf(dir["Steam"], dir["Ünï drive/Lib"]));
        dir.Put("Ünï drive/Lib/steamapps/common/Balatro/Balatro.exe");
        dir.Put("Ünï drive/Lib/steamapps/workshop/content/1281930/7/x");
        var s = new SteamFolders(dir["Steam"]);
        Assert.Equal(dir["Ünï drive/Lib/steamapps/common/Balatro"], s.Game("Balatro"));
        Assert.Equal(dir["Ünï drive/Lib/steamapps/workshop/content/1281930"], s.Workshop(1281930));
        Assert.Null(s.Game("Stardew Valley"));
    }

    [Fact] public void TheMainLibraryNeedsNoList()
    {
        dir.Put("Steam/steamapps/common/Balatro/Balatro.exe");
        Assert.Equal(dir["Steam/steamapps/common/Balatro"], new SteamFolders(dir["Steam"]).Game("Balatro"));
    }

    [Fact] public void ReadsPathsWithEscapedSlashes() =>
        Assert.Equal([@"D:\Games\Steam", @"E:\S"], SteamFolders.LibraryPaths(Vdf(@"D:\Games\Steam", @"E:\S")));

    /// A folder Steam left behind after an uninstall isn't an installed game, so any library with the wanted file wins.
    [Fact] public void AnEmptyFolderLeftBehindIsPassedOver()
    {
        dir.Put("Steam/steamapps/libraryfolders.vdf", Vdf(dir["Steam"], dir["D"]));
        Directory.CreateDirectory(dir["Steam/steamapps/common/Balatro"]);
        dir.Put("D/steamapps/common/Balatro/Balatro.exe");
        Assert.Equal(dir["D/steamapps/common/Balatro"], new SteamFolders(dir["Steam"]).Game("Balatro", "Balatro.exe"));
    }

    [Fact] public void NoSteamMeansNoGames()
    {
        foreach (var s in new[] { new SteamFolders(null), new SteamFolders(dir["nowhere"]) })
        {
            Assert.Null(s.Game("Balatro"));
            Assert.Null(s.Workshop(1));
            Assert.Null(GameArt.Header(GameKind.Balatro, s.ArtCache));
        }
    }

    [Theory]
    [InlineData(GameKind.Terraria, "105600/logo.png 105600/header.jpg", "105600/header.jpg")]
    [InlineData(GameKind.Hitman, "1659040/aa/library_hero.jpg 1659040/bb/library_header.jpg", "1659040/bb/library_header.jpg")]
    [InlineData(GameKind.Shapez, "105600/header.jpg 1318690/logo.png", null)]
    public void PicturesComeFromTheRightGame(GameKind k, string files, string? expected)
    {
        foreach (var f in files.Split(' ')) dir.Put("Steam/appcache/librarycache/" + f);
        Assert.Equal(expected is null ? null : dir["Steam/appcache/librarycache/" + expected], GameArt.Header(k, new SteamFolders(dir["Steam"]).ArtCache));
    }
}
