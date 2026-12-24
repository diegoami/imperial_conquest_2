namespace IC2.Slice.UI;

/// <summary>
/// #2162: the first launch after the default save folder moved to Documents copies the saves from the old
/// <c>user://saves</c> folder. Copy, never move or delete: the old folder is left exactly as it was, so a
/// downgrade still finds its data. Nothing already in the new folder is overwritten. A marker file records
/// that the migration ran, so a save the player later deletes is not copied back. Godot-free so the tests
/// can link it.
/// </summary>
public static class SaveFolderMigration
{
    /// <summary>Written into the new saves folder once the migration has run.</summary>
    public const string MarkerFileName = ".migrated-from-user-data";

    /// <summary>What one run did.</summary>
    /// <param name="Ran">False when the marker was already there.</param>
    /// <param name="CopiedFiles">The files copied, relative to the saves folder.</param>
    public sealed record Outcome(bool Ran, IReadOnlyList<string> CopiedFiles);

    /// <summary>
    /// Copies every file under <paramref name="oldSaves"/> into <paramref name="newSaves"/> when the marker
    /// is absent, skipping any file that already exists there, then writes the marker. Never throws: a
    /// failure leaves the game starting with what the new folder has, and the next launch tries again.
    /// </summary>
    public static Outcome Run(string oldSaves, string newSaves)
    {
        var copied = new List<string>();
        try
        {
            var marker = Path.Combine(newSaves, MarkerFileName);
            if (File.Exists(marker))
            {
                return new Outcome(false, copied);
            }

            if (Directory.Exists(oldSaves)
                && !string.Equals(Path.GetFullPath(oldSaves), Path.GetFullPath(newSaves), StringComparison.Ordinal))
            {
                foreach (var file in Directory.EnumerateFiles(oldSaves, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    var relative = Path.GetRelativePath(oldSaves, file);
                    var destination = Path.Combine(newSaves, relative);
                    if (File.Exists(destination))
                    {
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(file, destination, overwrite: false);
                    copied.Add(relative.Replace('\\', '/'));
                }
            }

            Directory.CreateDirectory(newSaves);
            File.WriteAllText(marker, $"Copied {copied.Count} file(s) from {oldSaves}.\n");
            return new Outcome(true, copied);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new Outcome(false, copied);
        }
    }
}
