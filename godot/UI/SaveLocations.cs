namespace IC2.Slice.UI;

/// <summary>
/// #2162: where the desktop game keeps its saves. The owner's decision of 2026-12-20: the running game
/// writes to <c>Documents\Open Imperial Conquest\saves</c>, not to Godot's <c>user://saves</c> folder, where
/// nobody looks for them. Settings, logs and the original-asset cache stay under <c>user://</c>.
/// Godot-free so the tests can link it.
/// </summary>
/// <remarks>
/// The player folder is switched on by the running game's <c>AppRoot</c> alone. A headless check that hosts
/// the game's screens never switches it on, so its files stay under <c>user://saves</c> and it never writes
/// into the player's Documents.
/// </remarks>
public static class SaveLocations
{
    /// <summary>The folder under the player's Documents that holds the game's saves.</summary>
    public const string PlayerFolderName = "Open Imperial Conquest";

    /// <summary>The saves folder's name, under the player folder and under <c>user://</c> alike.</summary>
    public const string SavesFolderName = "saves";

    private static bool _playerFolder;

    /// <summary>True once the running game has switched the player folder on.</summary>
    public static bool PlayerFolderInUse => _playerFolder;

    /// <summary>
    /// Called once by the running game's <c>AppRoot</c>; a check that hosts an <c>AppRoot</c> never calls it.
    /// Leaves the saves in <c>user://saves</c>, and returns false, when the player folder cannot be written (#2180).
    /// </summary>
    public static bool UsePlayerFolder(string documents) => _playerFolder = CanWrite(documents);

    /// <summary>
    /// True when the player folder exists or can be created, and takes a file. Documents can be missing, on a
    /// drive that is not there, or closed to this program by Windows' Controlled Folder Access, which lets a
    /// folder be seen but not written; so this writes a file and removes it.
    /// </summary>
    private static bool CanWrite(string documents)
    {
        if (string.IsNullOrEmpty(documents))
        {
            return false;
        }

        try
        {
            var folder = PlayerSaves(documents);
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The player folder: <paramref name="documents"/>\Open Imperial Conquest\saves.</summary>
    public static string PlayerSaves(string documents) => Path.Combine(documents, PlayerFolderName, SavesFolderName);

    /// <summary>The saves directory the screens use.</summary>
    public static string Saves(string documents, string userSaves, bool playerFolder) =>
        playerFolder ? PlayerSaves(documents) : userSaves;
}
