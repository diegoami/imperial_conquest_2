using IC2.Slice.UI;
using Xunit;

namespace IC2.Engine.Tests.Ui;

/// <summary>#2162: the running game's saves go under Documents; a headless check keeps user://saves.</summary>
public sealed class SaveLocationsTests
{
    [Fact]
    public void The_player_folder_is_Open_Imperial_Conquest_saves_under_Documents() =>
        Assert.Equal(
            Path.Combine("C:\\Users\\p", "Documents", "Open Imperial Conquest", "saves"),
            SaveLocations.PlayerSaves(Path.Combine("C:\\Users\\p", "Documents")));

    [Fact]
    public void A_check_that_never_switched_the_player_folder_on_keeps_user_saves() =>
        Assert.Equal("user-saves", SaveLocations.Saves("documents", "user-saves", playerFolder: false));

    [Fact]
    public void The_running_game_writes_to_the_player_folder() =>
        Assert.Equal(SaveLocations.PlayerSaves("documents"), SaveLocations.Saves("documents", "user-saves", playerFolder: true));

    [Fact]
    public void The_switch_is_off_until_the_running_game_turns_it_on()
    {
        Assert.False(SaveLocations.PlayerFolderInUse);

        var documents = Directory.CreateTempSubdirectory("ic2-documents-").FullName;
        try
        {
            // #2180: no Documents folder, or one that cannot hold a folder, keeps the saves in user://saves.
            var blocked = Path.Combine(documents, "a-file");
            File.WriteAllText(blocked, string.Empty);
            foreach (var unusable in new[] { string.Empty, blocked })
            {
                Assert.False(SaveLocations.UsePlayerFolder(unusable));
                Assert.False(SaveLocations.PlayerFolderInUse);
            }

            Assert.True(SaveLocations.UsePlayerFolder(documents));
            Assert.True(SaveLocations.PlayerFolderInUse);
            Assert.Empty(Directory.GetFileSystemEntries(SaveLocations.PlayerSaves(documents)));
        }
        finally
        {
            Directory.Delete(documents, recursive: true);
        }
    }
}
