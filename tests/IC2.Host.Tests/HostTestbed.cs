using System.Text.Json.Nodes;
using IC2.Engine.Serialization;

namespace IC2.Host.Tests;

internal static class HostTestbed
{
    public const string NorthToken = "north-seat-token-0123456789abcdef";
    public const string SouthToken = "south-seat-token-0123456789abcdef";

    private static readonly Lazy<GameDataRepository> LazyRepository = new(() => GameDataRepository.Load(DataRoot));

    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static string DataRoot => Path.Combine(RepositoryRoot, "data");

    public static GameDataRepository Repository => LazyRepository.Value;

    public static JsonObject Args(params (string Name, JsonNode? Value)[] pairs)
    {
        var arguments = new JsonObject();
        foreach (var (name, value) in pairs)
        {
            arguments[name] = value;
        }

        return arguments;
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "IC2.sln")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("No directory holding IC2.sln was found above the test binary.");
    }
}
