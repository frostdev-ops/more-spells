// SPDX-License-Identifier: MIT
// The other spells' sounds (Orbital Strike's are OrbitalAudio): the approved data is what ships, every moment plays it, and no loop
// outlives its spell. The sound rules run here against a made-up world and made-up speakers.
using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kiln;
using MoreSpells;

internal static class SpellSoundChecks
{
    /// <summary>The digest of the approved sound of the 73 spells (tools/spell-sounds.json). Change it only with a change the owner
    /// has heard. Since the approval (497581F06A44B457) no cue, take, volume or pitch changed, only when they play: a burst is loudest as
    /// its look is brightest, and nine casts' swells come while the staff charges, before the burst as on the approved page. Earthquake's
    /// second and third shock and Void Hunger's collapse, which had a look and no sound, play layers of their own opening at 0.6.</summary>
    private const string Approved = "947520ABB76387D1";

    /// <summary>Orbital Strike's cue volumes, a quarter down from the first build of them ("you can lower it's volume a little").</summary>
    private static readonly (string Cue, double Was)[] Orbital =
    [
        ("focus", 0.511), ("fire", 0.816), ("lance", 0.373), ("fall", 0.553), ("break", 0.957), ("rolling", 0.615), ("ride", 0.472),
        ("blow", 0.49), ("front", 0.7), ("stone", 0.211),
    ];

    private static SoundTable Table() => SoundTable.Parse(File.ReadAllText("src/Show/SpellSounds.json"));
    private static JsonElement Json(string path) => JsonDocument.Parse(File.ReadAllText(path)).RootElement;
    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidDataException(what);
    }

    // ------------------------------------------------------------------------------------------------------------ files -----

    public static void TheApprovedDataIsWhatShips()
    {
        var data = Json("tools/spell-sounds.json");
        var spells = data.GetProperty("spells").EnumerateObject().Select(s => s.Name).ToHashSet();
        var defined = SpellCatalog.Spells().Where(s => s != "orbital-strike").ToHashSet();
        Check(defined.SetEquals(spells), "spells without a sound, or sounds without a spell: " +
            string.Join(", ", defined.Except(spells).Concat(spells.Except(defined))));
        Check(spells.Count == 73, $"{spells.Count} spells, not 73");

        // Moments, layers, delays, repeats, end times, and each cue's takes, volume, pitch and loop.
        var seen = new StringBuilder();
        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Object)
                foreach (var p in e.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    seen.Append(p.Name).Append(':');
                    Walk(p.Value);
                }
            else if (e.ValueKind == JsonValueKind.Array)
                foreach (var x in e.EnumerateArray()) Walk(x);
            else seen.Append(e.GetRawText()).Append(';');
        }
        Walk(data.GetProperty("cues"));
        Walk(data.GetProperty("spells"));
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seen.ToString())))[..16];
        Check(digest == Approved, $"the approved sound data changed: its digest is now {digest}");

        var cook = Json("assets/cook.json").GetProperty("steps").EnumerateArray()
            .Where(s => s.TryGetProperty("name", out var n) && n.GetString()!.StartsWith("orbital-", StringComparison.Ordinal))
            .ToDictionary(s => s.GetProperty("name").GetString()!);
        foreach (var (cue, was) in Orbital)
        {
            var step = cook["orbital-" + cue];
            var volume = step.TryGetProperty("cue", out var inner) ? inner.GetProperty("volume") : step.GetProperty("volume");
            Check(Math.Abs(volume.GetDouble() - was * 0.75) < 0.0006, $"orbital-{cue} is {volume}, not three quarters of {was}");
        }
    }

    public static void TheGeneratedFilesMatchTheData()
    {
        Process run;
        try
        {
            run = Process.Start(new ProcessStartInfo("python3", "-I tools/spell-sounds.py --check")
                { RedirectStandardError = true, RedirectStandardOutput = true })!;
        }
        catch (System.ComponentModel.Win32Exception) { Console.WriteLine("no python3 here: tools/spell-sounds.py --check was not run"); return; }
        var said = run.StandardError.ReadToEnd() + run.StandardOutput.ReadToEnd();
        run.WaitForExit();
        Check(run.ExitCode == 0, said);
        Check(SpellSounds.ReadTable() == File.ReadAllText("src/Show/SpellSounds.json"), "the mod holds another table than the file's");
    }

    public static void EveryCueIsCookedAndUsed()
    {
        var cues = Json("assets/cook.json").GetProperty("steps").EnumerateArray()
            .Where(s => s.GetProperty("name").GetString()!.StartsWith("gs.", StringComparison.Ordinal))
            .ToDictionary(s => s.GetProperty("name").GetString()!);
        var space = Json("assets/cook.json").GetProperty("guidNamespace").GetString()!;
        var byGuid = cues.ToDictionary(c => Guid5(space, "cue:" + c.Key), c => c.Value);
        var used = new HashSet<Guid>();

        var table = Table();
        foreach (var (spell, moments) in table.Spells)
        foreach (var (name, moment) in moments)
        foreach (var layer in moment.Layers)
        {
            Check(byGuid.TryGetValue(layer.Cue, out var cue), $"{spell} {name}: {layer.Name} is not cooked");
            Check(cue.GetProperty("positional").GetProperty("max").GetSingle() == layer.Radius, $"{layer.Name}: its radius");
            var loops = cue.GetProperty("loop").GetBoolean();
            // A loop is only ever started where something ends it.
            Check(loops == layer.Loop && loops == (name is "loop" or "worn"), $"{spell} {name}: {layer.Name} loops: {loops}");
            used.Add(layer.Cue);
        }

        var pack = Json("content/spell-sounds.json");
        foreach (var kind in new[] { "sequences", "templates" })
        foreach (var rule in pack.GetProperty(kind).EnumerateObject())
        {
            // Only the mod's own copies: the game's Fireball cast, which eight spells used to borrow, stays as it is.
            Check(rule.Name.StartsWith("more-spells.", StringComparison.Ordinal), $"{rule.Name} is not the mod's own");
            foreach (var field in rule.Value.EnumerateObject())
            {
                var value = field.Value.GetString()!;
                if (value == "none") continue;
                var guid = Guid.Parse(value);
                Check(byGuid.TryGetValue(guid, out var cue), $"{rule.Name}: {value} is not cooked");
                Check(!cue.GetProperty("loop").GetBoolean(), $"{rule.Name}: a loop in the game's data would end with nothing");
                used.Add(guid);
            }
        }
        var idle = byGuid.Keys.Except(used).Count();
        Check(idle == 0, $"{idle} cooked cues nothing plays");
    }

    public static void TheBorrowedSoundsAreSilent()
    {
        var pack = Json("content/spell-sounds.json");
        var sequences = pack.GetProperty("sequences");
        var templates = pack.GetProperty("templates");
        var data = Json("tools/spell-sounds.json").GetProperty("spells");
        string[] own = ["magic-missile", "fire-darts", "frost-darts", "shocking-darts", "venom-darts", "fire-breath", "ice-beam", "drain-life"];
        foreach (var spell in data.EnumerateObject().Select(s => s.Name).Append("orbital-strike"))
            if (!own.Contains(spell))
                Check(sequences.TryGetProperty($"more-spells.{spell}.cast", out _), $"{spell}: its cast keeps the borrowed sound");
        var shot = 0;
        foreach (var file in Directory.GetFiles("blocks", "*.json"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!doc.RootElement.TryGetProperty("spells", out var spells)) continue;
            foreach (var spell in spells.EnumerateObject())
            {
                if (!data.TryGetProperty(spell.Name, out _) || !spell.Value.TryGetProperty("delivery", out var delivery) ||
                    !delivery.TryGetProperty("type", out var type) || type.GetString() != "projectile") continue;
                shot++;
                Check(templates.GetProperty($"more-spells.{spell.Name}.projectile").TryGetProperty("AudioResourceComponent.soundContainer", out _),
                    $"{spell.Name}: its flight");
                var impact = templates.GetProperty($"more-spells.{spell.Name}.impact");
                Check(impact.GetProperty("OnDestroy.sfx").GetString() == "none" && impact.GetProperty("OnDestroy.notifier").GetString() == "none",
                    $"{spell.Name}: its impact keeps the borrowed sound");
            }
        }
        Check(shot >= 15, $"only {shot} projectile spells found");
        Check(templates.GetProperty("more-spells.meteor.impact").GetProperty("OnDestroy.sfx").GetString() == "none", "Meteor's burst");
    }

    /// <summary>With a game at hand the cook writes each take's unpitched length, and Kiln then stops a one-shot there: most cues of
    /// a low pitch would lose their end. The package is cooked with --no-game.</summary>
    public static void NoCookedGameCueHasALength()
    {
        if (!File.Exists("assets/cooked/audio.json")) return;
        foreach (var cue in Json("assets/cooked/audio.json").GetProperty("cues").EnumerateObject())
            Check(!cue.Name.StartsWith("gs.", StringComparison.Ordinal) || cue.Value.GetProperty("durationMs").ValueKind == JsonValueKind.Null,
                $"{cue.Name} has a durationMs: cook with --no-game, or Kiln cuts low-pitched cues short");
    }

    public static void EveryMomentHasSomeoneWhoSaysIt()
    {
        var blocks = string.Concat(Directory.GetFiles("blocks", "*.json").Select(File.ReadAllText));
        var code = Directory.GetFiles("src/Impacts", "*.cs").ToDictionary(f => Path.GetFileName(f), File.ReadAllText);
        // The moments the spell's own code or blocks must say, and where.
        var said = new Dictionary<(string, string), (string File, string Text)>
        {
            [("call-lightning", "hit")] = ("GreaterEvocation.cs", "\"call-lightning\", \"hit\""),
            [("meteor-swarm", "flight")] = ("GreaterEvocation.cs", "\"meteor-swarm\", \"flight\""),
            [("meteor-swarm", "landing")] = ("GreaterEvocation.cs", "\"meteor-swarm\", \"landing\""),
            [("blink", "landing")] = ("CoreSpells.cs", "\"landing\""),
            [("dimension-door", "landing")] = ("CoreSpells.cs", "\"landing\""),
            [("ice-beam", "hit")] = ("CoreSpells.cs", "\"ice-beam\", \"hit\""),
            [("word-of-recall", "landing")] = ("ControlSpells.cs", "\"word-of-recall\", \"landing\""),
            [("resurrection", "hit")] = ("Resurrection.cs", "\"resurrection\", \"hit\""),
            [("armor-of-agathys", "hit")] = ("", "more-spells.AgathysSound"),
            [("searing-strike", "hit")] = ("", "more-spells.SearingSound"),
            [("thunder-strike", "hit")] = ("", "more-spells.ThunderSound"),
            [("spirit-guardians", "hit")] = ("", "more-spells.SpiritSound"),
            [("shape-earth", "landing")] = ("", "more-spells.ShapeEarthSound"),
        };
        var table = Table();
        foreach (var (spell, moments) in table.Spells)
        foreach (var (name, moment) in moments)
        {
            if (moment.Play is not ("event" or "launch") || moment.AtAim) continue;
            Check(said.TryGetValue((spell, name), out var by), $"{spell} {name}: nobody says when");
            Check((by.File.Length == 0 ? blocks : code[by.File]).Contains(by.Text), $"{spell} {name}: {by.Text} is not in {by.File}");
        }
        foreach (var file in Directory.GetFiles("blocks", "*.json"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!doc.RootElement.TryGetProperty("spells", out var spells)) continue;
            foreach (var spell in spells.EnumerateObject())
                if (table.Spells.TryGetValue(spell.Name, out var moments) && moments.Values.Any(m => m.Play == "zone"))
                    Check(spell.Value.TryGetProperty("onCast", out var on) && on.EnumerateArray().Any(e =>
                        e.TryGetProperty("run", out var run) && run.GetString() == "more-spells.SoundZone"), $"{spell.Name}: its zone is not heard of");
        }
    }

    // ------------------------------------------------------------------------------------------------------------ rules -----

    private static readonly EntityId Caster = new(7), Zone = new(100), Shot = new(200), Foe = new(300);
    private static readonly WorldPosition Here = new(10, 20, 30), There = new(14, 20, 30);
    private const uint Sequence = 0x5E9;

    private sealed class Played
    {
        public required Guid Cue { get; init; }
        public required SoundSpot At { get; init; }
        public required float Volume { get; init; }
        public required long When { get; init; }
        public long? Stopped;
        public double Fade;
        public int Stops;
    }

    private sealed class Rig : ISoundOut, ISoundWorld
    {
        public readonly List<Played> Log = [];
        public readonly HashSet<EntityId> Gone = [];
        public readonly Dictionary<EntityId, (uint, long)> Actions = [];
        public readonly HashSet<(EntityId, string)> Statuses = [];
        public bool StatusesUnreadable;
        public readonly Timeline Timeline = new();
        public readonly SoundDesk Desk;
        public long Now = 1000;

        /// <summary>What the desk had to say instead of throwing.</summary>
        public readonly List<string> Said = [];

        public Rig(SoundTable table) => Desk = new SoundDesk(table, this, this, Timeline, ex => Said.Add(ex.Message));

        public object Play(Guid cue, SoundSpot at, float volume, float radius)
        {
            var played = new Played { Cue = cue, At = at, Volume = volume, When = Now };
            Log.Add(played);
            return played;
        }
        public void Stop(object sound, TimeSpan fade)
        {
            var played = (Played)sound;
            if (played.Stopped == null) (played.Stopped, played.Fade) = (Now, fade.TotalMilliseconds);
            played.Stops++;
        }
        public WorldPosition? Ahead(EntityId who, float metres) => Facing is { } way ? SpellSounds.InFront(Here, way, metres) : null;
        public Quaternion? Facing = Quaternion.Identity;
        public bool Exists(EntityId thing) => !Gone.Contains(thing);
        public (uint Sequence, long Started)? ActionOf(EntityId actor) => Actions.TryGetValue(actor, out var a) ? a : null;
        public bool? HasStatus(EntityId thing, string status) => StatusesUnreadable ? null : Statuses.Contains((thing, status));

        public void Run(long ms)
        {
            for (var end = Now + ms; Now < end;)
            {
                Now += 10;
                Desk.Tick(Now);
            }
        }

        /// <summary>The staff starts to charge: from the next step on the caster is in the cast's action.</summary>
        public void Charge(string spell, int ms)
        {
            Actions[Caster] = (Sequence, Now);
            Desk.Charging(Now, spell, Caster, Here, ms);
        }

        public void Release(string spell)
        {
            Actions[Caster] = (Sequence, Now);
            Desk.Released(Now, spell, Caster, Here, Sequence, () => There);
        }
    }

    private const int LongChargeMs = 4000;

    /// <summary>Makes the moment happen and returns the delay the rules owe it before its layers.</summary>
    private static int Trigger(Rig rig, string spell, string name, SoundMoment m)
    {
        var first = m.Stagger.Length > 0 ? m.Stagger[0] : 0;
        switch (m.Play)
        {
            case "release": rig.Release(spell); return 0;
            // long enough for every layer's lead
            case "charge": rig.Charge(spell, LongChargeMs); return LongChargeMs + SoundDesk.ReleaseMs;
            case "during": rig.Desk.Zone(rig.Now, spell, Caster, Zone, There); return m.Times[0];
            case "after": rig.Release(spell); return m.Delay;
            case "beam": rig.Release(spell); return m.Delay;
            case "event" when m.AtAim: rig.Release(spell); return m.Delay;
            case "event" or "launch":
                rig.Desk.Event(rig.Now, spell, name, Caster, There);
                return m.Delay;
            case "impact": rig.Desk.Impact(rig.Now, spell, Caster, Shot, Foe, SpellImpactKind.Hit, There); return m.Delay + first;
            case "struck": rig.Desk.Impact(rig.Now, spell, Caster, Shot, Foe, SpellImpactKind.Hit, There); return first;
            case "tick": rig.Desk.Impact(rig.Now, spell, Caster, Zone, Foe, SpellImpactKind.Hit, There); return 0;
            case "zone": rig.Desk.Zone(rig.Now, spell, Caster, Zone, There); return m.Delay;
            case "status":
                rig.Statuses.Add((Caster, m.Status));
                rig.Desk.StatusOn(rig.Now, m.Status, Caster, TimeSpan.FromSeconds(30), Here);
                return m.Delay;
            default: throw new InvalidDataException($"{spell} {name}: no rule plays \"{m.Play}\"");
        }
    }

    public static void EveryMomentPlaysItsLayers()
    {
        var table = Table();
        var moments = 0;
        foreach (var (spell, all) in table.Spells)
        foreach (var (name, moment) in all)
        {
            var rig = new Rig(table);
            var start = rig.Now;
            var delay = Trigger(rig, spell, name, moment);
            rig.Run(delay + moment.Layers.Max(l => l.At) + 100);
            foreach (var layer in moment.Layers)
            {
                var due = start + delay + layer.At - layer.Lead;
                var volume = layer.Repeat.Length > 0 ? layer.Repeat[0] : 1f;
                Check(rig.Log.Any(p => p.Cue == layer.Cue && p.Volume == volume && p.When >= due && p.When <= due + 20),
                    $"{spell} {name}: {layer.Name} at {due - start} ms, volume {volume}: not played so");
            }
            Check(rig.Said.Count == 0, $"{spell} {name}: {rig.Said.FirstOrDefault()}");
            moments++;
        }
        Check(moments == 135, $"{moments} moments are played by the mod, not 135");
    }

    public static void EveryLoopEndsEveryWayItsSpellCan()
    {
        var table = Table();
        var loops = 0;
        foreach (var (spell, all) in table.Spells)
        foreach (var (name, moment) in all)
        {
            if (name is not ("loop" or "worn")) continue;
            loops++;
            var common = new (string How, Action<Rig> End)[]
            {
                ("its caster dies or leaves", r => r.Desk.Gone(Caster)),
                ("its caster is no longer there", r => r.Gone.Add(Caster)),
                ("the world stops or the mod unloads", r => r.Desk.Reset()),
            };
            var own = moment.Play switch
            {
                "zone" => new (string, Action<Rig>)[]
                {
                    ("its zone goes early", r => r.Gone.Add(Zone)),
                    ("its zone's time is up", r => r.Run((long)(moment.Seconds * 1000))),
                },
                "status" =>
                [
                    ("its status is taken off", r => { r.Statuses.Clear(); r.Desk.StatusOff(moment.Status, Caster); }),
                    ("its status ends unreported", r => r.Statuses.Clear()),
                    ("its status's time passes, unreadable", r => { r.StatusesUnreadable = true; r.Run(32_000); }),
                ],
                "beam" =>
                [
                    ("the channel is let go", r => r.Actions.Remove(Caster)),
                    ("the caster does something else", r => r.Actions[Caster] = (Sequence + 1, r.Now)),
                    ("the channel runs on past any mana", r => r.Run(SoundDesk.BeamLimitMs)),
                ],
                _ => throw new InvalidDataException($"{spell} {name}: a loop of play \"{moment.Play}\""),
            };
            foreach (var (how, end) in common.Concat(own))
            foreach (var after in new long[] { 0, 2000 })
            {
                var rig = new Rig(table);
                Trigger(rig, spell, name, moment);
                rig.Run(after);
                var looping = moment.Layers.Select(l => l.Cue).ToHashSet();
                end(rig);
                var ended = rig.Now;
                rig.Run(SoundDesk.CheckEveryMs + 20);
                Check(rig.Desk.Loops == 0, $"{spell}: its loop outlives {how}");
                Check(rig.Log.Where(p => looping.Contains(p.Cue)).All(p => p.Stopped != null), $"{spell}: a loop sounds on after {how}");
                var count = rig.Log.Count(p => looping.Contains(p.Cue));
                rig.Run(3000);
                Check(rig.Log.Count(p => looping.Contains(p.Cue)) == count, $"{spell}: its loop starts after {how}");
                if (after == 0 && moment.Delay > 20) Check(count == 0 || ended - 1000 >= moment.Delay, $"{spell}: it started though {how}");
            }
            if (moment.Play == "status")
            {
                var renewed = new Rig(table);
                Trigger(renewed, spell, name, moment);
                renewed.Run(45_000);
                Check(renewed.Desk.Loops == 1, $"{spell}: its loop ends while its status, renewed, is still on");
            }
            // A second cast takes the first one's loop over: never two.
            var again = new Rig(table);
            Trigger(again, spell, name, moment);
            again.Run(1500);
            Trigger(again, spell, name, moment);
            again.Run(1500);
            Check(again.Log.Count(p => moment.Layers.Any(l => l.Cue == p.Cue) && p.Stopped == null) == moment.Layers.Length,
                $"{spell}: a recast leaves more than one loop on");
        }
        Check(loops == 18, $"{loops} looping moments, not 18");
    }

    public static void ACancelledCastPlaysNothingMore()
    {
        var table = Table();
        var cut = 0;
        foreach (var (spell, all) in table.Spells)
        {
            if (!all.Values.Any(m => m.Play is "release" or "after" or "beam" || m.AtAim)) continue;
            var rig = new Rig(table);
            rig.Release(spell);
            var atOnce = rig.Log.Count;
            rig.Desk.Gone(Caster);
            rig.Run(5000);
            Check(rig.Log.Count == atOnce, $"{spell}: {rig.Log.Count - atOnce} late sounds of a cast that was cancelled");
            if (all.Values.Any(m => m.Delay > 0 || m.Layers.Any(l => l.At > 0))) cut++;
        }
        Check(cut > 10, $"only {cut} spells have late sounds to cancel");
    }

    public static void RepeatsAreSpacedAndCounted()
    {
        var table = Table();
        int Plays(Rig r, string spell, string moment) => r.Log.Count(p => p.Cue == table.Moment(spell, moment).Layers[0].Cue);

        var rig = new Rig(table);
        rig.Release("fly");
        rig.Run(100);
        rig.Release("fly");
        Check(Plays(rig, "fly", "cast") == 1, "one cast, heard twice");
        rig.Run(600);
        rig.Release("fly");
        Check(Plays(rig, "fly", "cast") == 2, "a second cast unheard");

        // A held dart stream shoots four times a second: every dart is heard leaving.
        rig = new Rig(table);
        for (var dart = 0; dart < 4; dart++)
        {
            rig.Release("fire-darts");
            rig.Run(250);
        }
        Check(Plays(rig, "fire-darts", "cast") == 4, "darts leave unheard");

        // The ten meteors of one Meteor come within half a second: one cast, one burst.
        rig = new Rig(table);
        for (var meteor = 0; meteor < 10; meteor++)
        {
            rig.Release("meteor");
            rig.Run(40);
        }
        rig.Run(2000);
        Check(Plays(rig, "meteor", "cast") == 1 && Plays(rig, "meteor", "landing") == 1, "one Meteor is heard more than once");

        // Three rays of one cast: each once, one after another. A ray that hits twice sounds once.
        rig = new Rig(table);
        foreach (var ray in new uint[] { 1, 2, 3, 3 }) rig.Desk.Impact(rig.Now, "scorching-ray", Caster, new(ray), Foe, SpellImpactKind.Hit, There);
        rig.Run(500);
        var first = table.Moment("scorching-ray", "hit").Layers[0].Cue;
        Check(rig.Log.Where(p => p.Cue == first).Select(p => p.When - 1000).Order().Select(t => t / 90).SequenceEqual([0L, 1, 2]),
            "Scorching Ray's three hits are not spaced");

        // The shard lands and its burst hits in the same moment: one sound.
        rig = new Rig(table);
        rig.Desk.Impact(rig.Now, "frost-shard", Caster, Shot, default, SpellImpactKind.Landed, There);
        rig.Desk.Impact(rig.Now + 16, "frost-shard", Caster, Zone, Foe, SpellImpactKind.Hit, There);
        Check(Plays(rig, "frost-shard", "hit") == 1, "Frost Shard bursts twice");

        rig = new Rig(table);
        for (uint foe = 1; foe <= 6; foe++) rig.Desk.Impact(rig.Now, "cone-of-cold", Caster, Shot, new(foe), SpellImpactKind.Hit, There);
        rig.Run(600);
        Check(Plays(rig, "cone-of-cold", "hit") == 3, "Cone of Cold strikes more than three");

        // The next cast strikes the same foes again, and a delivery's id given to another is heard.
        rig.Run(3000);
        rig.Release("cone-of-cold");
        for (uint foe = 1; foe <= 3; foe++) rig.Desk.Impact(rig.Now, "cone-of-cold", Caster, new(9), new(foe), SpellImpactKind.Hit, There);
        rig.Run(600);
        Check(Plays(rig, "cone-of-cold", "hit") == 6, "a second Cone of Cold strikes in silence");
        rig = new Rig(table);
        rig.Desk.Impact(rig.Now, "chill-touch", Caster, Shot, Foe, SpellImpactKind.Hit, There);
        rig.Desk.Impact(rig.Now + 100, "chill-touch", Caster, Shot, Zone, SpellImpactKind.Hit, There);
        rig.Desk.Impact(rig.Now + SoundDesk.HeardMs, "chill-touch", Caster, Shot, Foe, SpellImpactKind.Hit, There);
        rig.Run(SoundDesk.HeardMs + 500);
        Check(Plays(rig, "chill-touch", "hit") == 2, "a delivery sounds twice, or its id's next owner not at all");

        rig = new Rig(table);
        for (var i = 0; i < 20; i++)
        {
            rig.Desk.Impact(rig.Now, "blade-barrier", Caster, Zone, new((uint)i), SpellImpactKind.Hit, There);
            rig.Run(100);
        }
        Check(Plays(rig, "blade-barrier", "hit") == 4, "a zone's hits are heard more than twice a second");

        // Each bolt of one storm a little quieter, and no thunder past 13 s after the cast.
        rig = new Rig(table);
        rig.Release("call-lightning");
        rig.Desk.Zone(rig.Now, "call-lightning", Caster, Zone, There);
        for (var bolt = 0; bolt < 8; bolt++)
        {
            rig.Desk.Event(rig.Now, "call-lightning", "hit", Caster, There);
            rig.Run(1500);
        }
        rig.Run(3000);
        var crack = table.Moment("call-lightning", "hit").Layers[0];
        Check(rig.Log.Where(p => p.Cue == crack.Cue).Take(4).Select(p => p.Volume).SequenceEqual(
            [crack.Repeat[0], crack.Repeat[1], crack.Repeat[2], crack.Repeat[0]]), "the bolts' volumes");
        foreach (var layer in table.Spells["call-lightning"].Values.SelectMany(m => m.Layers).Where(l => l.EndBy > 0))
            Check(rig.Log.Where(p => p.Cue == layer.Cue && p.When - 1000 < layer.EndBy - 2000)
                .All(p => p.Stopped != null && p.Stopped - 1000 <= layer.EndBy - 600), $"{layer.Name}: its tail is not faded out in time");

        // A raise is heard with the burst of light on the one who gets up, not over the cast's own sound.
        rig = new Rig(table);
        rig.Release("resurrection");
        var before = rig.Log.Count;
        rig.Desk.Event(rig.Now, "resurrection", "hit", Caster, There);
        rig.Run(1800);
        Check(rig.Log.Count == before, "Resurrection's return comes over its cast");
        rig.Run(200);
        Check(rig.Log.Count > before, "Resurrection's return is lost");

        // Where they are heard: a cast on its caster, a hit where it hit.
        rig = new Rig(table);
        rig.Release("fly");
        Check(rig.Log.All(p => p.At.Follow == Caster), "a cast sound that stays behind");
    }

    /// <summary>The nine casts that swell before their burst: how long before the release each layer starts with the staff's own charge of
    /// a second. Less than its lead: there is no time for all of it.</summary>
    private static readonly (string Spell, string Moment, int[] Before)[] Swells =
    [
        ("thunderclap", "cast", [400]), ("thunderwave", "cast", [720]), ("sunburst", "cast", [900]), ("circle-of-death", "cast", [1250, 900]),
        ("prismatic-spray", "cast", [400]), ("bless", "charge", [800]), ("lesser-restoration", "cast", [1250]),
        ("mass-healing-word", "cast", [1250]), ("mass-cure-wounds", "cast", [1250]),
    ];

    /// <summary>The swell is heard while the staff charges, once, and it is over or past its loudest when the burst comes.</summary>
    public static void ASwellIsHeardWhileTheStaffCharges()
    {
        var table = Table();
        var sequences = Json("content/spell-sounds.json").GetProperty("sequences");
        Check(table.Spells.Where(s => s.Value.Values.Any(m => m.Play == "charge")).Select(s => s.Key).ToHashSet()
            .SetEquals(Swells.Select(s => s.Spell)), "other spells swell than the nine");
        foreach (var (spell, name, before) in Swells)
        {
            Check(sequences.GetProperty($"more-spells.{spell}.cast").GetProperty("events[SfxNotifierEvent#0].sound").GetString() == "none",
                $"{spell}: the game's data plays its swell a second time");
            var moment = table.Moment(spell, name)!;
            foreach (var charge in new[] { 1000, 300, 0 })
            {
                var rig = new Rig(table);
                var release = rig.Now + charge + SoundDesk.ReleaseMs;
                rig.Charge(spell, charge);
                rig.Run(release - rig.Now);
                rig.Release(spell);
                rig.Run(250);
                rig.Release(spell);   // a second shot of the same cast
                rig.Run(6000);
                foreach (var (layer, lead) in moment.Layers.Zip(before))
                {
                    var played = rig.Log.Where(p => p.Cue == layer.Cue).ToList();
                    Check(played.Count == 1, $"{spell}: {layer.Name} heard {played.Count} times in one cast");
                    var due = release - Math.Min(lead, charge + SoundDesk.ReleaseMs);
                    Check(Math.Abs(played[0].When - due) <= 10, $"{spell}: {layer.Name} at {played[0].When - 1000} ms of a {charge} ms charge, not {due - 1000}");
                    Check(played[0].At.Follow == Caster, $"{spell}: its swell stays behind");
                    var cut = layer.Lead > charge + SoundDesk.ReleaseMs;
                    Check(cut ? played[0].Stopped == release && played[0].Fade == moment.Fade && moment.Fade is >= 200 and <= 400 : played[0].Stopped == null,
                        $"{spell}: {layer.Name} {(cut ? "runs into the burst" : "is cut off")} after a {charge} ms charge");
                }
                Check(rig.Desk is { Watches: false, Pending: 0 } || table.Moment(spell, "loop") != null, $"{spell}: its charge is never over");
            }

            // A button held on: every charge has its own.
            var held = new Rig(table);
            for (var cast = 0; cast < 3; cast++)
            {
                held.Charge(spell, 1000);
                held.Run(1250);
                held.Release(spell);
                held.Run(800);
            }
            foreach (var layer in moment.Layers)
                Check(held.Log.Count(p => p.Cue == layer.Cue) == 3, $"{spell}: three casts of a held button swell {held.Log.Count(p => p.Cue == layer.Cue)} times");
        }
    }

    /// <summary>However a cast is broken off, its swell fades soon and nothing of it starts later.</summary>
    public static void ABrokenOffCastLeavesNoSwell()
    {
        var table = Table();
        var ways = new (string How, Action<Rig> End, int Within)[]
        {
            ("the button is let go", r => r.Actions[Caster] = (0, 0), 20),
            ("the caster does something else", r => r.Actions[Caster] = (Sequence + 1, r.Now), 20),
            ("the caster dies or leaves", r => r.Desk.Gone(Caster), 0),
            ("the caster is no longer there", r => r.Gone.Add(Caster), 20),
            ("the world stops or the mod unloads", r => r.Desk.Reset(), 0),
            ("another spell is charged", r => r.Desk.Charging(r.Now, "fire-bolt", Caster, Here, 1000), 0),
            // the action cannot be read: the release that does not come tells
            ("nobody says so", r => r.Actions.Remove(Caster), 1000 + SoundDesk.ReleaseMs + SoundDesk.LateMs),
        };
        foreach (var (spell, name, _) in Swells)
        foreach (var (how, end, within) in ways)
        foreach (var after in new[] { 0, 100, 600, 1000 })
        {
            var rig = new Rig(table);
            var cues = table.Moment(spell, name)!.Layers.Select(l => l.Cue).ToHashSet();
            rig.Charge(spell, 1000);
            // the game puts the caster in the cast's action a moment later: what they did before is not the cast broken off
            rig.Actions[Caster] = (Sequence + 7, 0);
            rig.Desk.Tick(rig.Now);
            rig.Actions[Caster] = (Sequence, rig.Now);
            rig.Run(after);
            var early = after < SoundDesk.SettleMs;
            end(rig);
            var ended = rig.Now;
            rig.Run((early ? SoundDesk.SettleMs + SoundDesk.LateMs + 1000 + SoundDesk.ReleaseMs : within) + 20);
            var sounded = rig.Log.Where(p => cues.Contains(p.Cue)).ToList();
            Check(sounded.All(p => p.Stopped != null), $"{spell}: its swell hangs on after {after} ms when {how}");
            if (!early) Check(sounded.All(p => p.Stopped <= ended + within + 20), $"{spell}: its swell fades late when {how}");
            rig.Run(5000);
            Check(rig.Log.Count(p => cues.Contains(p.Cue)) == sounded.Count, $"{spell}: it swells after {how}");
            Check(rig.Desk is { Watches: false, Pending: 0 }, $"{spell}: something is kept when {how}");
        }

        // A new cast at once: the first one's swell gives way to its own.
        var again = new Rig(table);
        again.Charge("mass-cure-wounds", 1000);
        again.Run(500);
        again.Charge("mass-cure-wounds", 1000);
        again.Run(500);
        Check(again.Log.Count == 2 && again.Log[0].Stopped != null && again.Log[1].Stopped == null, "a new cast swells over the one broken off");
    }

    /// <summary>Earthquake's later shocks and Void Hunger's collapse: when they are seen, quieter than the opening, and only while the zone
    /// stands.</summary>
    public static void AZonesLaterBlowsNeedTheZone()
    {
        var table = Table();
        foreach (var (spell, name, times) in new (string, string, int[])[] { ("earthquake", "shocks", [4000, 8000]), ("void-hunger", "collapse", [9800]) })
        {
            var moment = table.Moment(spell, name)!;
            var opening = table.Moment(spell, "place")!.Layers.Select(l => l.Cue).ToHashSet();
            Check(moment.Layers.All(l => opening.Contains(l.Cue) && l.Repeat is [< 0.7f]), $"{spell} {name}: not a quieter part of its opening");
            List<Played> Blows(Rig r) => [.. r.Log.Where(p => p.Volume < 1 && moment.Layers.Any(l => l.Cue == p.Cue))];

            var rig = new Rig(table);
            rig.Desk.Zone(rig.Now, spell, Caster, Zone, There);
            rig.Run(10_000);
            rig.Gone.Add(Zone);
            rig.Run(40_000);
            Check(Blows(rig).Select(p => p.When - 1000).Order().SequenceEqual(times.SelectMany(t => moment.Layers.Select(l => (long)t + l.At)).Order()),
                $"{spell} {name}: heard at {string.Join(", ", Blows(rig).Select(p => p.When - 1000))} ms");
            Check(Blows(rig).All(p => p.Stopped == null && p.At.Follow.IsNone && p.At.At == There), $"{spell} {name}: cut off by the zone's own end, or elsewhere");
            Check(rig.Desk is { Watches: false, Pending: 0 }, $"{spell} {name}: something is kept");

            foreach (var (how, end) in new (string, Action<Rig>)[]
            {
                ("the zone ends", r => r.Gone.Add(Zone)), ("the caster dies", r => r.Desk.Gone(Caster)), ("the world stops", r => r.Desk.Reset()),
            })
            foreach (var at in times)
            {
                rig = new Rig(table);
                rig.Desk.Zone(rig.Now, spell, Caster, Zone, There);
                rig.Run(at - 20);
                end(rig);
                var before = Blows(rig).Count;
                rig.Run(12_000);
                Check(Blows(rig).Count == before, $"{spell} {name}: heard though {how} just before {at} ms");
                Check(Blows(rig).All(p => p.Stopped != null), $"{spell} {name}: the last one rings on when {how}");
            }

            // A recast takes the zone's place: only the new one's blows.
            rig = new Rig(table);
            rig.Release(spell);
            rig.Desk.Zone(rig.Now, spell, Caster, Zone, There);
            rig.Run(2000);
            rig.Release(spell);
            rig.Desk.Zone(rig.Now, spell, Caster, new(101), There);
            rig.Run(20_000);
            Check(Blows(rig).Count == times.Length * moment.Layers.Length && Blows(rig).Min(p => p.When) >= 3000 + times[0], $"{spell} {name}: a recast has the old zone's too");
        }
    }

    /// <summary>The burst of a spell that happens at its release is heard as it is seen, not when the approval page's film had it.</summary>
    public static void ABurstIsHeardAsItIsSeen()
    {
        var table = Table();
        foreach (var spell in new[] { "thunderclap", "thunderwave", "sunburst", "circle-of-death", "prismatic-spray", "burning-hands",
                     "gust-of-wind", "bless", "mass-cure-wounds" })
        {
            var rig = new Rig(table);
            rig.Release(spell);
            var first = table.Moment(spell, "hit")!.Layers.First(l => l.At == 0).Cue;
            Check(rig.Log.Any(p => p.Cue == first), $"{spell}: its burst is heard after it is seen");
        }
        Check(table.Moment("sunburst", "loop")!.Delay == 700, "Sunburst's glow no longer follows its burst by 0.7 s");
        // With the wave as it passes, and loudest (its sounds take 0.2 s to swell) on the white flash 0.8 to 1 s after the release.
        Check(table.Moment("mass-healing-word", "hit")!.Delay == 50, "Mass Healing Word no longer swells with its wave");
        Check(table.Moment("lesser-restoration", "hit")!.Delay == 650, "Lesser Restoration is not loudest on its flash");
    }

    /// <summary>A summon is heard where it appears, as far ahead of its caster as its block puts it.</summary>
    public static void ASummonIsHeardWhereItStands()
    {
        var table = Table();
        foreach (var (spell, metres) in new[] { ("spiritual-weapon", 2), ("conjure-animals", 3) })
        {
            var cues = table.Moment(spell, "place")!.Layers.Select(l => l.Cue).ToHashSet();
            // turned a quarter to +x, and looking down: the summon stands on the caster's level
            var rig = new Rig(table) { Facing = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2, 0.7f, 0) };
            rig.Release(spell);
            rig.Run(200);
            var at = rig.Log.Where(p => cues.Contains(p.Cue)).Select(p => p.At).ToList();
            Check(at.Count == cues.Count && at.All(a => a.Follow.IsNone && Math.Abs(a.At.X - Here.X - metres) < 0.01 &&
                a.At.Y == Here.Y && Math.Abs(a.At.Z - Here.Z) < 0.01), $"{spell}: heard at {at.FirstOrDefault().At}, not {metres} m ahead");
            rig = new Rig(table) { Facing = null };
            rig.Release(spell);
            rig.Run(200);
            Check(rig.Log.Where(p => cues.Contains(p.Cue)).All(p => p.At.At == Here), $"{spell}: unheard when its caster's way cannot be read");
        }
        Check(SpellSounds.InFront(Here, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), 3) == Here, "straight down has no way ahead");
    }

    /// <summary>An ice ward that is struck minutes after its cast (long forgotten): the hit is heard, and so is a new cast right after.</summary>
    public static void AHitLongAfterItsCastHoldsNoNewCastBack()
    {
        var table = Table();
        var cast = table.Moment("armor-of-agathys", "cast")!.Layers[0].Cue;
        var hit = table.Moment("armor-of-agathys", "hit")!.Layers[0].Cue;
        var rig = new Rig(table);
        rig.Release("armor-of-agathys");
        rig.Run(SoundDesk.CastLifeMs + 1000);
        rig.Desk.Event(rig.Now, "armor-of-agathys", "hit", Caster, There);
        rig.Run(100);
        rig.Release("armor-of-agathys");
        Check(rig.Log.Count(p => p.Cue == hit) == 1, "the late hit is unheard");
        Check(rig.Log.Count(p => p.Cue == cast) == 2, "a late hit swallows the next cast");
    }

    /// <summary>A player whose connection hung misses the message that ends a loop: it is said again, and never after the desk is reset.</summary>
    public static void ALoopIsToldToStopMoreThanOnce()
    {
        var table = Table();
        var rig = new Rig(table);
        rig.Desk.Zone(rig.Now, "healing-grove", Caster, Zone, There);
        rig.Run(1000);
        var loops = rig.Log.Where(p => table.Moment("healing-grove", "loop")!.Layers.Any(l => l.Cue == p.Cue)).ToList();
        rig.Gone.Add(Zone);
        rig.Run(300);
        Check(loops.Count > 0 && loops.All(p => p.Stops == 1), "the loop is not stopped once at once");
        rig.Run(31_000);
        Check(loops.All(p => p.Stops == 1 + SoundDesk.StopAgainMs.Length), $"the loop is told to stop {loops[0].Stops} times");
        Check(rig.Desk.Pending == 0, "something waits for ever");

        rig = new Rig(table);
        rig.Desk.Zone(rig.Now, "healing-grove", Caster, Zone, There);
        rig.Run(1000);
        rig.Desk.Gone(Caster);
        rig.Desk.Reset();
        Check(rig.Desk.Pending == 0, "a stopped world still has sounds waiting");
    }

    /// <summary>A server that runs for days remembers nothing of a caster who has long stopped casting.</summary>
    public static void NothingIsRememberedForEver()
    {
        var table = Table();
        var rig = new Rig(table);
        for (uint who = 1; who <= 50; who++)
            foreach (var spell in new[] { "sunburst", "blade-barrier", "chill-touch", "flaming-sphere", "resurrection", "earthquake" })
            {
                var caster = new EntityId(1000 + who);
                rig.Desk.Charging(rig.Now, spell, caster, Here, 1000);
                rig.Desk.Released(rig.Now, spell, caster, Here, Sequence, () => There);
                rig.Desk.Charging(rig.Now, spell, caster, Here, 1000);
                rig.Desk.Zone(rig.Now, spell, caster, new(2000 + who), There);
                rig.Desk.Impact(rig.Now, spell, caster, new(3000 + who), Foe, SpellImpactKind.Hit, There);
                rig.Desk.Event(rig.Now, spell, "hit", caster, There);
            }
        Check(rig.Desk.Remembered > 200, "nothing was cast");
        rig.Run(SoundDesk.CastLifeMs + 1000);
        Check(rig.Desk is { Remembered: 0, Loops: 0, Pending: 0 }, $"{rig.Desk.Remembered} things, {rig.Desk.Loops} loops and {rig.Desk.Pending} late sounds are kept");
    }

    private static Guid Guid5(string space, string name)
    {
        var bytes = Convert.FromHexString(space.Replace("-", "")).Concat(Encoding.UTF8.GetBytes(name)).ToArray();
        var hash = SHA1.HashData(bytes)[..16];
        hash[6] = (byte)(hash[6] & 0x0F | 0x50);
        hash[8] = (byte)(hash[8] & 0x3F | 0x80);
        return new Guid(hash, bigEndian: true);
    }
}
