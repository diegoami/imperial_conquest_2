using IC2.Slice.UI;
using Xunit;

namespace IC2.Engine.Tests.Ui;

/// <summary>#2162: the first launch after the save folder moved to Documents copies the old saves, once, and loses nothing.</summary>
public sealed class SaveFolderMigrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ic2-save-folder-" + Guid.NewGuid().ToString("N"));
    private string Old => Path.Combine(_root, "user-data", "saves");
    private string New => Path.Combine(_root, "Documents", "Open Imperial Conquest", "saves");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void Every_save_is_copied_and_the_old_folder_is_untouched()
    {
        Write(Path.Combine(Old, "a.json"), "save a");
        Write(Path.Combine(Old, "oldsaves", "b.json"), "save b");
        Write(Path.Combine(Old, "c.sav"), "original save");

        var outcome = SaveFolderMigration.Run(Old, New);

        Assert.True(outcome.Ran);
        Assert.Equal(new[] { "a.json", "c.sav", "oldsaves/b.json" }, outcome.CopiedFiles);
        Assert.Equal("save b", File.ReadAllText(Path.Combine(New, "oldsaves", "b.json")));
        Assert.True(File.Exists(Path.Combine(Old, "a.json")));
        Assert.True(File.Exists(Path.Combine(New, SaveFolderMigration.MarkerFileName)));
    }

    [Fact]
    public void Nothing_already_in_the_new_folder_is_overwritten()
    {
        Write(Path.Combine(Old, "a.json"), "old");
        Write(Path.Combine(New, "a.json"), "new");

        var outcome = SaveFolderMigration.Run(Old, New);

        Assert.Empty(outcome.CopiedFiles);
        Assert.Equal("new", File.ReadAllText(Path.Combine(New, "a.json")));
    }

    [Fact]
    public void It_runs_once_so_a_save_deleted_later_is_not_copied_back()
    {
        Write(Path.Combine(Old, "a.json"), "save a");
        SaveFolderMigration.Run(Old, New);
        File.Delete(Path.Combine(New, "a.json"));

        var second = SaveFolderMigration.Run(Old, New);

        Assert.False(second.Ran);
        Assert.False(File.Exists(Path.Combine(New, "a.json")));
    }

    [Fact]
    public void A_first_install_with_no_old_saves_just_creates_the_folder_and_its_marker()
    {
        var outcome = SaveFolderMigration.Run(Old, New);

        Assert.True(outcome.Ran);
        Assert.Empty(outcome.CopiedFiles);
        Assert.True(Directory.Exists(New));
        Assert.True(File.Exists(Path.Combine(New, SaveFolderMigration.MarkerFileName)));
    }

    [Fact]
    public void The_same_folder_on_both_sides_copies_nothing()
    {
        Write(Path.Combine(New, "a.json"), "save a");

        var outcome = SaveFolderMigration.Run(New, New);

        Assert.True(outcome.Ran);
        Assert.Empty(outcome.CopiedFiles);
        Assert.Equal("save a", File.ReadAllText(Path.Combine(New, "a.json")));
    }
}
