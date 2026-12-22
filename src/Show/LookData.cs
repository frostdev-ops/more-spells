// SPDX-License-Identifier: MIT
// looks/show.json: the part of the spells' recipes that no block can carry, written by tools/looks-blocks.py and embedded in MoreSpells.dll.
// Its form: every spell that wears the library's look has an entry (the entry is the switch: code that draws today's look asks it), with the
// pieces per moment that src/Show/LookShow.cs plays.
using System.Text.Json;
using Kiln;

namespace MoreSpells;

/// <summary>What a class of spell does to the camera and the screen (looks/recipes.json "classes").</summary>
internal sealed record LookClass(float Kick, float Lens, float KickSeconds, float Tint, float TintSeconds, float Near, float Far)
{
    /// <summary>How much of it reaches somebody <paramref name="metres"/> from where it happens: 1 up to Near, nothing from Far.</summary>
    internal float Share(double metres) => double.IsFinite(metres) ? (float)(1 - Math.Clamp((metres - Near) / (Far - Near), 0, 1)) : 0;
}

/// <summary>One line of a recipe the show plays. At, Every and For are milliseconds; Seconds is how long one play is seen (0: the piece
/// loops); Low: it stands on the ground under the place. Side: metres to the right of the way the spell looks. Nth: only for that blow of
/// several (a meteor), 0 for all. Moves: it travels with a zone that travels, from <c>Ahead</c> metres in front at <c>Speed</c> m/s.</summary>
internal sealed record LookPart(string Piece, string? Tint = null, float? Size = null, float? Speed = null, float? Brightness = null, float? Count = null,
    float Up = 0, float Ahead = 0, int At = 0, int Every = 0, int For = 0, float Yaw = 0, float Pitch = 0, float Long = 0, float Seconds = 0,
    float Radius = 0, bool Low = false, float Side = 0, int Nth = 0, (float Speed, float Ahead)? Moves = null)
{
    /// <summary>A mark that lies flat on the ground: a second one on the same spot adds nothing.</summary>
    internal bool Flat => Piece.StartsWith("ground-", StringComparison.Ordinal);
    /// <summary>A line piece: it is 10 m long at scale 1, and its size is its thickness.</summary>
    internal bool Line => Piece.StartsWith("beam-", StringComparison.Ordinal);
    /// <summary>Nothing about it says where it stands: a piece in the hand follows the hand.</summary>
    internal bool Unmoved => Up == 0 && Ahead == 0 && Side == 0 && Yaw == 0 && Pitch == 0;
}

/// <summary>A spell that wears the library's look.</summary>
internal sealed record LookSpell(string Name, string Class, string Tint, string Delivery)
{
    internal string? Kick { get; init; }
    /// <summary>When the kick comes, milliseconds after the release: each of them (Earthquake's three shocks).</summary>
    internal IReadOnlyList<int> Blows { get; init; } = [0];
    /// <summary>Today's looks that stay beside the new ones, by VFX block name.</summary>
    internal IReadOnlyList<string> Keep { get; init; } = [];
    internal float Seconds { get; init; }
    internal float Aim { get; init; }
    internal float Ahead { get; init; }
    internal (float Size, float Speed)? Wave { get; init; }
    internal IReadOnlyList<string> Guids { get; init; } = [];
    internal IReadOnlyList<LookPart> Cast { get; init; } = [];
    internal IReadOnlyList<LookPart> Place { get; init; } = [];
    internal IReadOnlyList<LookPart> Trace { get; init; } = [];
    internal IReadOnlyList<LookPart> Hit { get; init; } = [];
    internal IReadOnlyList<LookPart> Land { get; init; } = [];
    internal IReadOnlyList<LookPart> Fly { get; init; } = [];
    internal IReadOnlyList<LookPart> Wear { get; init; } = [];
    /// <summary>Per status that src/Impacts/CharacterEffects.cs draws: the pieces worn while it lasts.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<LookPart>> Worn { get; init; } = new Dictionary<string, IReadOnlyList<LookPart>>();
}

internal sealed class LookData
{
    internal const string Resource = "looks/show.json";
    internal static readonly LookData None = new(new Dictionary<string, LookSpell>(), new Dictionary<string, LookClass>());

    private static LookData? _mine;
    /// <summary>The mod's own, as <see cref="Load"/> read it; the built-in copy where nothing loaded (the offline tests).</summary>
    internal static LookData Mine => _mine ??= Embedded(out _);
    /// <summary>Why <see cref="Load"/> got nothing: every spell then has no show (its blocks still have their looks).</summary>
    internal static string? Failure { get; private set; }

    /// <summary>Reads looks/show.json among the mod's files, so that switching a spell off changes files and no code. A mod without that file
    /// gets the copy built into it. Call before anything reads <see cref="Mine"/>.</summary>
    internal static void Load(ModFiles files)
    {
        _mine = files.Exists(Resource) ? Read(() => files.Open(Resource), out var failure) : Embedded(out failure);
        Failure = failure;
    }

    internal IReadOnlyDictionary<string, LookSpell> Spells { get; }
    internal IReadOnlyDictionary<string, LookClass> Classes { get; }
    private Dictionary<ItemId, LookSpell>? _byItem;

    private LookData(IReadOnlyDictionary<string, LookSpell> spells, IReadOnlyDictionary<string, LookClass> classes) => (Spells, Classes) = (spells, classes);

    internal bool On(string spell) => Spells.ContainsKey(spell);

    /// <summary>The spell an item is: the plain spell or its Eternal.</summary>
    internal LookSpell? Of(ItemId item)
    {
        if (_byItem == null)
        {
            var all = new Dictionary<ItemId, LookSpell>();
            foreach (var spell in Spells.Values)
                if (spell.Guids.Count > 0)
                    foreach (var guid in spell.Guids) all[new ItemId(BlockIds.Fnv(Guid.Parse(guid)))] = spell;
                else
                    foreach (var block in new[] { spell.Name, spell.Name + "-eternal" }) all[GreaterEvocation.ItemOf(block)] = spell;
            Volatile.Write(ref _byItem, all);
        }
        return _byItem.GetValueOrDefault(item);
    }

    internal static LookData Embedded(out string? failure) =>
        Read(() => typeof(LookData).Assembly.GetManifestResourceStream(Resource) ?? throw new FileNotFoundException($"{Resource} is not in the assembly"), out failure);

    private static LookData Read(Func<Stream> open, out string? failure)
    {
        failure = null;
        try
        {
            using var reader = new StreamReader(open());
            return Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            failure = ex.Message;
            return None;
        }
    }

    internal static LookData Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var classes = doc.RootElement.GetProperty("classes").EnumerateObject().ToDictionary(c => c.Name, c => new LookClass(
            F(c.Value, "kick"), F(c.Value, "lens"), F(c.Value, "kickSeconds"), F(c.Value, "tint"), F(c.Value, "tintSeconds"), F(c.Value, "near"), F(c.Value, "far")));
        var spells = new Dictionary<string, LookSpell>();
        foreach (var entry in doc.RootElement.GetProperty("spells").EnumerateObject())
        {
            var s = entry.Value;
            spells[entry.Name] = new LookSpell(entry.Name, s.GetProperty("class").GetString()!, S(s, "tint") ?? "#ffffff", S(s, "delivery") ?? "self")
            {
                Kick = S(s, "kick"),
                Blows = s.TryGetProperty("blow", out var blow)
                    ? blow.ValueKind == JsonValueKind.Array ? [.. blow.EnumerateArray().Select(b => (int)b.GetSingle())] : [(int)blow.GetSingle()]
                    : [0],
                Keep = s.TryGetProperty("keep", out var keep) ? [.. keep.EnumerateArray().Select(k => k.GetString()!)] : [],
                Seconds = F(s, "seconds"),
                Aim = F(s, "aim"),
                Ahead = F(s, "ahead"),
                Wave = s.TryGetProperty("wave", out var wave) ? (F(wave, "size", 1), F(wave, "speed", 1)) : null,
                Guids = s.TryGetProperty("guid", out var guids) ? [.. guids.EnumerateArray().Select(g => g.GetString()!)] : [],
                Cast = Parts(s, "cast"), Place = Parts(s, "place"), Trace = Parts(s, "trace"), Hit = Parts(s, "hit"),
                Land = Parts(s, "land"), Fly = Parts(s, "fly"), Wear = Parts(s, "wear"),
                Worn = s.TryGetProperty("worn", out var worn)
                    ? worn.EnumerateObject().ToDictionary(w => w.Name, w => (IReadOnlyList<LookPart>)[.. w.Value.EnumerateArray().Select(Part)])
                    : new Dictionary<string, IReadOnlyList<LookPart>>(),
            };
        }
        return new LookData(spells, classes);
    }

    private static IReadOnlyList<LookPart> Parts(JsonElement spell, string moment) =>
        spell.TryGetProperty(moment, out var list) ? [.. list.EnumerateArray().Select(Part)] : [];

    private static LookPart Part(JsonElement p) => new(p.GetProperty("piece").GetString()!, S(p, "tint"), N(p, "size"), N(p, "speed"), N(p, "brightness"),
        N(p, "count"), F(p, "up"), F(p, "ahead"), (int)F(p, "at"), (int)F(p, "every"), (int)F(p, "for"), F(p, "yaw"), F(p, "pitch"), F(p, "long"),
        F(p, "seconds"), F(p, "radius"), p.TryGetProperty("low", out var low) && low.GetBoolean(), F(p, "side"), (int)F(p, "nth"),
        p.TryGetProperty("moves", out var moves) ? (F(moves, "speed"), F(moves, "ahead")) : null);

    private static float F(JsonElement e, string name, float missing = 0) => e.TryGetProperty(name, out var v) ? v.GetSingle() : missing;
    private static float? N(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetSingle() : null;
    private static string? S(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() : null;
}
