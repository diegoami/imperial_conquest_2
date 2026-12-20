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

    /// <summary>Called once by the running game's <c>AppRoot</c>; a check that hosts an <c>AppRoot</c> never calls it.</summary>
    public static void UsePlayerFolder() => _playerFolder = true;

    /// <summary>The player folder: <paramref name="documents"/>\Open Imperial Conquest\saves.</summary>
    public static string PlayerSaves(string documents) => Path.Combine(documents, PlayerFolderName, SavesFolderName);

    /// <summary>The saves directory the screens use.</summary>
    public static string Saves(string documents, string userSaves, bool playerFolder) =>
        playerFolder ? PlayerSaves(documents) : userSaves;
}
