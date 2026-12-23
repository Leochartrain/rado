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
    public const int CurrentVersion = 21;

    public required int Version { get; init; }
    public required ulong Rng { get; init; }
    public required double Time { get; init; }
    public required float StartHour { get; init; }
    public required int NextId { get; init; }
    public required int Fainted { get; init; }
    public required float Thirst { get; init; }
    public required float Hunger { get; init; }
    // Version 2: weather, animals, player body, shark, sunken barrels.
    public required float Health { get; init; }
    public required float Breath { get; init; }
    public required float StrikeCooldown { get; init; }
    public required PlayerData Player { get; init; }
    public required SharkData Shark { get; init; }
    public required WeatherData Weather { get; init; }
    public required List<AnimalData> Animals { get; init; }

    // Version 16: how hard the sea is.
    public required Mode Mode { get; init; }

    // Version 15: what a good meal does, and machines with several places.
    public required Perk Perk { get; init; }
    public required float PerkLeft { get; init; }

    // Version 3: Raft-like resources, wind, sea floor, storeys.
    // Version 4: jellyfish, turtle, whale.
    public required float StingIn { get; init; }
    // Version 5: study desk.
    public required List<Item> Studied { get; init; }
    // Version 6: the island.
    public required IslandData Island { get; init; }
    public required SeaData Sea { get; init; }
    // Version 7: goals. None listed: found out from the rest.
    public required List<Goal>? Goals { get; init; }
    // Version 8: kinds of sharks and whales.
    public required float WindAngle { get; init; }
    public required float WindTarget { get; init; }
    public required int ReefSalt { get; init; }
    public required List<TakenData> ReefTaken { get; init; }
    public int Gathered { get; init; }

    // Version 12: a bag with squares, null for an empty one, and what is worn.
    public required List<Pile?> Bag { get; init; }
    public required List<Pile?> Worn { get; init; }
    public required int Hand { get; init; }
    public required RaftData Raft { get; init; }
    // Version 19: animals on board.
    public required HerdData Herd { get; init; }
    // Version 20: abandoned rafts.
    public required StraysData Strays { get; init; }
    public required HookData Hook { get; init; }
    public required List<DebrisData> Debris { get; init; }

    public sealed record RaftData(Vector3 Position, Quaternion Rotation, float Yaw, Vector2 Velocity,
        Vector3 Normal, List<TileData> Tiles, List<PieceData> Pieces, List<FixtureData> Fixtures, int Throttle);
    public sealed record TileData(int Q, int R, int Level, float Health, bool Armored, bool Net, List<DebrisKind> Caught);
    /// <summary>Version 14: things stand where they were put, no longer one per square.</summary>
    public sealed record FixtureData(Station Station, Vector3 At, float Turn, bool Open, float StillWater, float Fuel, List<JobData> Jobs, List<Pile?>? Store);
    public sealed record JobData(Item? What, float Left);
    public sealed record PieceData(Piece Piece, int Q, int R, int Level, int Side);
    public sealed record PlayerData(bool Swimming, bool Ashore, bool Visiting, Vector3 Feet, float FallSpeed, Vector3 Head, Vector3 Velocity, float InWater);
    /// <summary>Beached: seconds left on the beach. Clear: seconds since the raft last touched it.</summary>
    public sealed record IslandData(long Id, Dictionary<int, double> Taken, int Page, float Beached, float Clear, int Way, float Burning);
    /// <summary>The castaway's island, then the islands seen, walked on, and whose chest is open.</summary>
    public sealed record SeaData(Vector2 Home, float Turn, int Seed, IslandKind Kind, List<long> Sighted, List<long> Visited, List<long> Emptied, List<DugData> Dug, Vector2? Course);
    /// <summary>Which: one bit for each box that is out.</summary>
    public sealed record DugData(long Isle, int Which);
    public sealed record TakenData(long Id, float X, float Z);
    public sealed record SharkData(SharkState State, Vector3 Position, Vector3 Velocity, Vector3 Heading, float Angle, float Timer,
        float RaftIn, int Courage, int? TargetQ, int? TargetR, SharkKind Kind, int Life);
    public sealed record WeatherData(WeatherKind Now, WeatherKind Next, float Left, WeatherLook Look);
    public sealed record AnimalData(int Id, AnimalKind Kind, AnimalState State, Vector3 Position, Vector3 Velocity, float Angle,
        float Timer, int? Crate, Vector3 Perch, int Fed, Vector3? Goal, WhaleKind Whale, int Wounds);
    public sealed record HerdData(List<KeptData> All, KeptData? Arms, List<Vector3> Eggs);
    public sealed record KeptData(int Id, AnimalKind Kind, int Coat, Vector3 At, Vector2 Velocity, AnimalState State, float Timer, Vector2 Goal, float Fed, float? Due);
    /// <summary>Squares of the sea: how many rafts have been plundered there, and those that still show an empty one.</summary>
    public sealed record StraysData(List<StrayData> Again, List<StrayData> Plundered);
    public sealed record StrayData(int X, int Z, int Times);
    public sealed record HookData(HookState State, Vector3 Position, Vector3 Velocity, List<int> Caught, bool Reinforced);
    public sealed record DebrisData(int Id, DebrisKind Kind, Vector3 Position, Vector2 Velocity, float Yaw, float YawRate, bool Hooked, float Depth, float Rise, List<Pile>? Content, SharkKind? Shark = null);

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
        [2] = save =>
        {
            save["HasPaddle"] = false;
            (save["WindAngle"], save["WindTarget"]) = (0.2f, 0.2f);
            save["ReefSalt"] = 1;
            save["ReefTaken"] = new JsonArray();
            // The first resources become their nearest equivalent.
            var items = new JsonObject();
            foreach (var (name, n) in save["Items"]!.AsObject())
            {
                string now = name switch { "Wood" => "Plank", "Canvas" => "Leaf", "Brass" => "Scrap", "Cork" => "Plastic", "Biscuit" => "Potato", _ => name };
                items[now] = (int)n! + ((int?)items[now] ?? 0);
            }
            save["Items"] = items;
            foreach (var d in save["Debris"]!.AsArray())
                d!["Kind"] = (string)d["Kind"]! switch { "Wood" => "Plank", "Rope" or "Canvas" => "Leaf", "Crate" => "Barrel", "Barrel" => "SunkBarrel", _ => "Plastic" };
            save["Raft"]!["Pieces"] = new JsonArray();
            foreach (var tile in save["Raft"]!["Tiles"]!.AsArray())
                (tile!["Level"], tile["Armored"], tile["Open"], tile["Turn"], tile["MeltLeft"]) = (0, false, false, 0f, 0f);
        },
        [3] = save =>
        {
            save["StingIn"] = 0f;
            foreach (var a in save["Animals"]!.AsArray()) a!["Goal"] = null;
        },
        [4] = save =>
        {
            var tools = new JsonArray();
            if ((bool)save["HasSpear"]!) tools.Add("Spear");
            if ((bool)save["HasPaddle"]!) tools.Add("Paddle");
            save["Tools"] = tools;
            // What could be made before stays known.
            save["Studied"] = new JsonArray("Brick", "Nail", "MetalIngot", "CopperIngot", "Glass");
            save.Remove("HasSpear");
            save.Remove("HasPaddle");
        },
        [5] = save =>
        {
            save["Player"]!["Ashore"] = false;
            // It rises ahead of the raft.
            float wind = (float)save["WindAngle"]!;
            var at = save["Raft"]!["Position"]!;
            var ahead = new Vector2((float)at["X"]!, (float)at["Z"]!) + new Vector2(MathF.Cos(wind), MathF.Sin(wind)) * World.FirstIsland;
            save["Island"] = new JsonObject
            {
                ["Centre"] = JsonSerializer.SerializeToNode(ahead, Options), ["Turn"] = wind + MathF.PI, ["Seed"] = 1, ["Taken"] = new JsonObject(), ["Page"] = 0, ["Beached"] = 0f, ["Clear"] = 999f, ["Way"] = -1, ["Burning"] = 0f,
            };
        },
        [6] = save => save["Goals"] = null,
        [7] = save =>
        {
            save["Shark"]!["Kind"] = "Blue";
            foreach (var a in save["Animals"]!.AsArray()) a!["Whale"] = "Humpback";
        },
        [8] = save =>
        {
            // One island at a time becomes an open sea. The old islands could not be reached (a bug): the castaway's rises ahead again.
            var isle = save["Island"]!;
            Vector2 Of(JsonNode n, string x, string y) => new((float)n[x]!, (float)n[y]!);
            var centre = Of(isle["Centre"]!, "X", "Y");
            var raft = Of(save["Raft"]!["Position"]!, "X", "Z");
            float turn = (float)isle["Turn"]!, wind = (float)save["WindAngle"]!;
            int seed = (int)isle["Seed"]!;
            var taken = isle["Taken"]!.DeepClone();
            var done = save["Goals"] as JsonArray;
            bool Did(string goal) => done != null && done.Any(g => (string?)g == goal);
            bool opened = seed > 0 && taken["1000"] != null;
            if (Vector2.Distance(centre, raft) > World.SightedAt)
            {
                opened |= Did("Chest");
                (centre, turn, seed) = (raft + new Vector2(MathF.Cos(wind), MathF.Sin(wind)) * World.FirstIsland, wind + MathF.PI, Math.Abs(seed));
                taken = new JsonObject();
                if (opened) taken["1000"] = double.MaxValue;
            }
            save["Island"] = new JsonObject
            {
                ["Id"] = Archipelago.HomeId, ["Taken"] = taken, ["Page"] = (int)isle["Page"]!, ["Beached"] = (float)isle["Beached"]!, ["Clear"] = (float)isle["Clear"]!, ["Way"] = (int)isle["Way"]!, ["Burning"] = (float)isle["Burning"]!,
            };
            long[] home = [Archipelago.HomeId];
            save["Sea"] = JsonSerializer.SerializeToNode(new SeaData(centre, turn, seed, IslandKind.Jungle, [], Did("Ashore") ? [.. home] : [], opened ? [.. home] : [], [], null), Options);
            save["Gathered"] = save["ReefTaken"]!.AsArray().Count;
            save["ReefTaken"] = new JsonArray();
        },
        [9] = save =>
        {
            // Hexagons become squares. The deck and what stands on it stay; the storeys no longer fit and go back to the bag.
            var raft = save["Raft"]!;
            var items = save["Items"]!.AsObject();
            void Refund(IReadOnlyList<(Item item, int n)> cost) { foreach (var (item, n) in cost) items[$"{item}"] = n + ((int?)items[$"{item}"] ?? 0); }
            foreach (var p in raft["Pieces"]!.AsArray()) Refund(Recipes.Cost(Enum.Parse<Piece>((string)p!["Piece"]!)));
            raft["Pieces"] = new JsonArray();
            var deck = new Dictionary<Square, JsonNode>();
            foreach (var t in raft["Tiles"]!.AsArray())
            {
                string station = (string)t!["Station"]!;
                if ((int)t["Level"]! > 0)
                {
                    Refund(Recipes.Cost(Piece.Floor));
                    if (station != "None") Refund(Recipes.Cost(Recipes.Of(Enum.Parse<Station>(station))));
                    continue;
                }
                if (station != "Sail") t["Turn"] = 0f;
                int r = (int)t["R"]!, q = (int)t["Q"]! + (r - (r & 1)) / 2;
                (t["Q"], t["R"]) = (q, r);
                deck[new(q, r)] = t.DeepClone();
            }
            JsonNode Plain(Square s) => new JsonObject
            {
                ["Q"] = s.Q, ["R"] = s.R, ["Level"] = 0, ["Station"] = "None", ["StillWater"] = 0f, ["Health"] = 100f, ["Armored"] = false, ["Open"] = false,
                ["Turn"] = 0f, ["Melting"] = null, ["MeltLeft"] = 0f,
            };
            // Some neighbours of a hexagon are only diagonal now: planks fill the way back to the first tile. Never less than a new raft.
            foreach (var s in deck.Keys.Concat([new(1, 0), new(0, 1), new(1, 1)]).ToList())
                for (var at = s; ; at = at.R != 0 ? at with { R = at.R - Math.Sign(at.R) } : at with { Q = at.Q - Math.Sign(at.Q) })
                {
                    if (!deck.ContainsKey(at)) deck[at] = Plain(at);
                    if (at == default) break;
                }
            raft["Tiles"] = new JsonArray([.. deck.Values]);
            (save["Shark"]!["TargetQ"], save["Shark"]!["TargetR"]) = (null, null);
            if ((bool)save["Player"]!["Swimming"]! || (bool)save["Player"]!["Ashore"]!) return;
            save["Player"]!["Feet"] = JsonSerializer.SerializeToNode(Vector3.Zero, Options);
        },
        [10] = save =>
        {
            // The net leaves the deck to become a piece of the raft: its price goes back to the bag. The hook is back in the hand.
            var items = save["Items"]!.AsObject();
            foreach (var t in save["Raft"]!["Tiles"]!.AsArray())
            {
                (t!["Net"], t["Caught"]) = (false, new JsonArray());
                if ((string)t["Station"]! != "Net") continue;
                t["Station"] = "None";
                foreach (var (item, n) in Recipes.Cost(Piece.Net)) items[$"{item}"] = n + ((int?)items[$"{item}"] ?? 0);
            }
            foreach (var d in save["Debris"]!.AsArray()) (d!["Hooked"], d["Rise"]) = (false, 0f);
            save["Hook"] = JsonSerializer.SerializeToNode(new HookData(HookState.Idle, default, default, [], (bool)save["Hook"]!["Reinforced"]!), Options);
        },
        [11] = save =>
        {
            // Tools become things of the bag, which now has squares. What finds no room goes into chests on the free squares of the deck,
            // then into a bundle beside the raft.
            var worn = new Inventory(4, accepts: (i, square) => Items.WornAt(i) == square);
            var bag = World.Bag(() => false);
            bag.Add((bool)save["Hook"]!["Reinforced"]! ? Item.IronHook : Item.Hook);
            bag.Add(Item.Hammer);
            foreach (var tool in save["Tools"]!.AsArray())
                if (Recipes.Makes(Enum.Parse<Recipe>((string)tool!)) is var (gear, _) && worn.Add(gear) > 0) bag.Add(gear);
            var chests = new List<Inventory>();
            var rest = new List<Pile>();
            var free = new Queue<JsonNode>(save["Raft"]!["Tiles"]!.AsArray().Where(t => (string)t!["Station"]! == "None" && !(bool)t["Net"]! && (int)t["Level"]! == 0 && ((int)t["Q"]! != 0 || (int)t["R"]! != 0)).Select(t => t!));
            foreach (var (name, count) in save["Items"]!.AsObject().OrderByDescending(i => Items.Handy(Enum.Parse<Item>(i.Key))))
            {
                var item = Enum.Parse<Item>(name);
                int left = bag.Add(item, (int)count!);
                foreach (var chest in chests) left = chest.Add(item, left);
                while (left > 0 && free.TryDequeue(out var tile))
                {
                    tile["Station"] = "Chest";
                    chests.Add(new Inventory(Recipes.Room(Station.Chest)));
                    left = chests[^1].Add(item, left);
                    tile["Store"] = chests.Count - 1; // filled in below
                }
                if (left > 0) rest.Add(new(item, left));
            }
            foreach (var t in save["Raft"]!["Tiles"]!.AsArray())
                if (t!["Store"] is { } index) t["Store"] = JsonSerializer.SerializeToNode(chests[(int)index].Save(), Options);
            if (rest.Count > 0)
            {
                var at = save["Raft"]!["Position"].Deserialize<Vector3>(Options) + new Vector3(8, 0, 0);
                save["Debris"]!.AsArray().Add(JsonSerializer.SerializeToNode(new DebrisData((int)save["NextId"]!, DebrisKind.Bundle, at, default, 0, 0, false, 0, 0, rest), Options));
                save["NextId"] = (int)save["NextId"]! + 1;
            }
            (save["Bag"], save["Worn"], save["Hand"]) = (JsonSerializer.SerializeToNode(bag.Save(), Options), JsonSerializer.SerializeToNode(worn.Save(), Options), 0);
            save.Remove("Items");
            save.Remove("Tools");
        },
        // The shark can be killed: it starts unharmed.
        [12] = save => save["Shark"]!["Life"] = SharkTraits.Of(Enum.Parse<SharkKind>((string)save["Shark"]!["Kind"]!)).Life,
        [13] = save =>
        {
            // What a square carried stands on its own, in the same place and the same way round.
            var raft = save["Raft"]!;
            var all = new JsonArray();
            foreach (var t in raft["Tiles"]!.AsArray())
            {
                string name = (string)t!["Station"]!;
                if (name != "None")
                {
                    float turn = (float)t["Turn"]!, lean = Fixture.Lean(Enum.Parse<Station>(name));
                    var at = Rado.Sim.Raft.Middle(new(new((int)t["Q"]!, (int)t["R"]!), (int)t["Level"]!)) + new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn)) * lean;
                    all.Add(new JsonObject
                    {
                        ["Station"] = name, ["At"] = JsonSerializer.SerializeToNode(at, Options), ["Turn"] = turn, ["Open"] = (bool)t["Open"]!, ["StillWater"] = (float)t["StillWater"]!,
                        ["Melting"] = t["Melting"]?.DeepClone(), ["MeltLeft"] = (float)t["MeltLeft"]!, ["Store"] = t["Store"]?.DeepClone(),
                    });
                }
                foreach (string gone in new[] { "Station", "StillWater", "Open", "Turn", "Melting", "MeltLeft", "Store" }) t.AsObject().Remove(gone);
            }
            raft["Fixtures"] = all;
        },
        [14] = save =>
        {
            (save["Perk"], save["PerkLeft"]) = ("None", 0f);
            foreach (var f in save["Raft"]!["Fixtures"]!.AsArray())
            {
                f!["Jobs"] = f["Melting"] is { } what ? new JsonArray(new JsonObject { ["What"] = what.DeepClone(), ["Left"] = (float)f["MeltLeft"]! }) : new JsonArray();
                f.AsObject().Remove("Melting");
                f.AsObject().Remove("MeltLeft");
            }
        },
        [15] = save => save["Mode"] = "Survival",
        [16] = save =>
        {
            save["Raft"]!["Throttle"] = 0;
            foreach (var f in save["Raft"]!["Fixtures"]!.AsArray()) f!["Fuel"] = 0f;
        },
        [20] = save => save["Sea"]!["Dug"] = new JsonArray(),
        [19] = save =>
        {
            save["Strays"] = new JsonObject { ["Again"] = new JsonArray(), ["Plundered"] = new JsonArray() };
            save["Player"]!["Visiting"] = false;
        },
        [18] = save => save["Herd"] = new JsonObject { ["All"] = new JsonArray(), ["Arms"] = null, ["Eggs"] = new JsonArray() },
        [17] = save => { foreach (var a in save["Animals"]!.AsArray()) a!["Wounds"] = 0; },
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
            if (data.Raft?.Tiles is null or { Count: 0 } || data.Raft.Pieces is null || data.Raft.Fixtures is null || data.Herd?.All is null || data.Herd.Eggs is null || data.Strays?.Again is null || data.Strays.Plundered is null || data.ReefTaken is null || data.Hook is null || data.Debris is null || data.Bag is null || data.Worn is null || data.Weather is null || data.Animals is null
                || data.Player is null || data.Island?.Taken is null || data.Sea?.Sighted is null || data.Sea.Visited is null || data.Sea.Emptied is null || data.Sea.Dug is null || data.Shark is null || data.Raft.Tiles.All(t => t is not { Q: 0, R: 0, Level: 0 }))
                throw new SaveException("missing part");
            return data;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or NullReferenceException)
        {
            throw new SaveException("corrupt save", e);
        }
    }
}
