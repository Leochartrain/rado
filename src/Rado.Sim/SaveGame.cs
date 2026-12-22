using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rado.Sim;

/// <summary>The save file cannot be used (corrupt, or written by a newer game).</summary>
public sealed class SaveException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Versioned snapshot of the whole simulation (SPEC 5.12). Any change to these records that alters the
/// file must bump <see cref="CurrentVersion"/> and add a step to <see cref="Migrations"/>.
/// </summary>
public sealed record SaveData
{
    public const int CurrentVersion = 2;

    public required int Version { get; init; }
    public required ulong Rng { get; init; }
    public required double Time { get; init; }
    public required float StartHour { get; init; }
    public required int NextId { get; init; }
    public required float NetCooldown { get; init; }
    public required int Fainted { get; init; }
    public required float Thirst { get; init; }
    public required float Hunger { get; init; }
    // Version 2: weather, animals, player body, shark, sunken barrels.
    public required float Health { get; init; }
    public required float Breath { get; init; }
    public required bool HasSpear { get; init; }
    public required float StrikeCooldown { get; init; }
    public required PlayerData Player { get; init; }
    public required SharkData Shark { get; init; }
    public required WeatherData Weather { get; init; }
    public required List<AnimalData> Animals { get; init; }

    public required Dictionary<Item, int> Items { get; init; }
    public required RaftData Raft { get; init; }
    public required HookData Hook { get; init; }
    public required List<DebrisData> Debris { get; init; }

    public sealed record RaftData(Vector3 Position, Quaternion Rotation, float Yaw, Vector2 Velocity, Vector2 Pull,
        Vector3 Normal, List<TileData> Tiles);
    public sealed record TileData(int Q, int R, Station Station, float StillWater, float Health);
    public sealed record PlayerData(bool Swimming, Vector3 Feet, float FallSpeed, Vector3 Head, Vector3 Velocity, float InWater);
    public sealed record SharkData(SharkState State, Vector3 Position, Vector3 Velocity, Vector3 Heading, float Angle, float Timer,
        float RaftIn, int Courage, int? TargetQ, int? TargetR);
    public sealed record WeatherData(WeatherKind Now, WeatherKind Next, float Left, WeatherLook Look);
    public sealed record AnimalData(int Id, AnimalKind Kind, AnimalState State, Vector3 Position, Vector3 Velocity, float Angle,
        float Timer, int? Crate, Vector3 Perch, int Fed);
    public sealed record HookData(HookState State, Vector3 Position, Vector3 Velocity, int? DebrisId, float Strain,
        float RopeLength, float StrainMax, bool Reinforced);
    public sealed record DebrisData(int Id, DebrisKind Kind, Vector3 Position, Vector2 Velocity, float Yaw, float YawRate, bool Hooked, float Depth);

    /// <summary>Migrations[v] turns a version v file into version v + 1.</summary>
    static readonly Dictionary<int, Action<JsonObject>> Migrations = new()
    {
        [1] = save =>
        {
            var fresh = new World(1);
            save["Health"] = 100f;
            save["Breath"] = 100f;
            save["HasSpear"] = false;
            save["StrikeCooldown"] = 0f;
            save["Player"] = JsonSerializer.SerializeToNode(fresh.Player.Save(), Options);
            save["Shark"] = JsonSerializer.SerializeToNode(fresh.Shark.Save(), Options);
            foreach (var tile in save["Raft"]!["Tiles"]!.AsArray()) tile!["Health"] = 100f;
            save["Animals"] = new JsonArray(); // they come back by themselves
            save["Weather"] = JsonSerializer.SerializeToNode(new WeatherData(WeatherKind.Breeze, WeatherKind.Swell, 300f,
                WeatherLook.Of(WeatherKind.Breeze)), Options);
        },
    };

    static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true, // System.Numerics vectors
        IgnoreReadOnlyProperties = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static SaveData FromJson(string json)
    {
        try
        {
            var node = JsonNode.Parse(json) as JsonObject ?? throw new SaveException("not an object");
            int version = (int?)node["Version"] ?? throw new SaveException("no version");
            if (version > CurrentVersion) throw new SaveException($"version {version} is newer than {CurrentVersion}");
            for (; version < CurrentVersion; version++)
            {
                if (!Migrations.TryGetValue(version, out var migrate)) throw new SaveException($"no migration from {version}");
                migrate(node);
                node["Version"] = version + 1;
            }
            var data = node.Deserialize<SaveData>(Options) ?? throw new SaveException("empty");
            if (data.Raft?.Tiles is null or { Count: 0 } || data.Hook is null || data.Debris is null || data.Items is null || data.Weather is null || data.Animals is null
                || data.Player is null || data.Shark is null || data.Raft.Tiles.All(t => t is not { Q: 0, R: 0 }))
                throw new SaveException("missing part");
            return data;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or NullReferenceException)
        {
            throw new SaveException("corrupt save", e);
        }
    }
}
