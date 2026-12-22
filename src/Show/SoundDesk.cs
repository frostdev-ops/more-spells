// SPDX-License-Identifier: MIT
// What sounds when, for the moments the game's data cannot carry itself: the table (SpellSounds.json, generated from
// tools/spell-sounds.json) and the rules that play it. No game calls here: the world and the speakers are two interfaces, so the tests
// drive every rule offline. SpellSounds.cs feeds it from the game.
//
// A loop ends, whatever happens first: its zone is gone or its time is up; its status is off; its channel is let go; its caster dies,
// leaves or changes world; the mod unloads or the world stops (Reset). Each has a time limit too, so a missed event cannot leave one on.
//
// A charge's swell ends the same way: with the release it leads up to, or faded when the cast is broken off, which the game does not
// tell: the caster's action changes, or the release does not come in time.
//
// Not thread safe: everything here runs on the server's tick thread.
using System.Numerics;
using System.Text.Json;
using Kiln;

namespace MoreSpells;

/// <summary>One cue of a moment. <paramref name="At"/> ms after the moment; <paramref name="Repeat"/> its volume per repeat;
/// <paramref name="EndBy"/> ms after the cast at which its tail must be gone (0: it rings out); <paramref name="Lead"/> ms before the
/// release at which a charge's layer starts.</summary>
internal sealed record SoundLayer(Guid Cue, string Name, float Radius, int At, float[] Repeat, int EndBy, int Lead, bool Loop);

/// <summary>One moment of a spell (tools/spell-sounds.py says what each <paramref name="Play"/> means). Times in ms;
/// <paramref name="Ahead"/> is metres in front of the caster.</summary>
internal sealed record SoundMoment(string Play, int Once, int Delay, int Every, int Max, int[] Stagger, int[] Times, float Ahead, double Seconds,
    int Fade, string Status, int Merge, bool AtAim, SoundLayer[] Layers);

/// <summary>Where a sound plays: a place, or with <paramref name="Follow"/> on that thing as it moves.</summary>
internal readonly record struct SoundSpot(WorldPosition At, EntityId Follow = default);

/// <summary>The speakers. Neither call throws.</summary>
internal interface ISoundOut
{
    /// <summary>The sound started, or null when it did not.</summary>
    object? Play(Guid cue, SoundSpot at, float volume, float radius);
    void Stop(object sound, TimeSpan fade);
}

/// <summary>What the desk asks the world. None of these throws.</summary>
internal interface ISoundWorld
{
    bool Exists(EntityId thing);
    /// <summary>The action sequence the actor is in and when it started, or null when that cannot be said.</summary>
    (uint Sequence, long Started)? ActionOf(EntityId actor);
    /// <summary>Whether the status is on the thing, or null when that cannot be said.</summary>
    bool? HasStatus(EntityId thing, string status);
    /// <summary>The place <paramref name="metres"/> in front of someone, or null when that cannot be said.</summary>
    WorldPosition? Ahead(EntityId who, float metres);
}

/// <summary>The spells' moments, read from SpellSounds.json.</summary>
internal sealed class SoundTable
{
    internal int FadeOutMs { get; private init; }
    internal Dictionary<string, Dictionary<string, SoundMoment>> Spells { get; } = new(StringComparer.Ordinal);

    internal SoundMoment? Moment(string spell, string moment) =>
        Spells.TryGetValue(spell, out var moments) && moments.TryGetValue(moment, out var found) ? found : null;

    internal static SoundTable Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var table = new SoundTable { FadeOutMs = doc.RootElement.GetProperty("fadeOutMs").GetInt32() };
        foreach (var spell in doc.RootElement.GetProperty("spells").EnumerateObject())
        {
            var moments = table.Spells[spell.Name] = new(StringComparer.Ordinal);
            foreach (var moment in spell.Value.EnumerateObject())
                moments[moment.Name] = Read(moment.Value);
        }
        return table;
    }

    private static SoundMoment Read(JsonElement m)
    {
        int Int(string name) => m.TryGetProperty(name, out var v) ? v.GetInt32() : 0;
        int[] Ints(string name) => m.TryGetProperty(name, out var v) ? v.EnumerateArray().Select(x => x.GetInt32()).ToArray() : [];
        var layers = m.GetProperty("layers").EnumerateArray().Select(l => new SoundLayer(
            l.GetProperty("cue").GetGuid(), l.GetProperty("name").GetString()!, l.GetProperty("radius").GetSingle(),
            l.TryGetProperty("at", out var at) ? at.GetInt32() : 0,
            l.TryGetProperty("repeat", out var r) ? r.EnumerateArray().Select(x => x.GetSingle()).ToArray() : [],
            l.TryGetProperty("endBy", out var end) ? end.GetInt32() : 0,
            l.TryGetProperty("lead", out var lead) ? lead.GetInt32() : 0,
            l.TryGetProperty("loop", out var loop) && loop.GetBoolean())).ToArray();
        return new SoundMoment(m.GetProperty("play").GetString()!, Int("once"), Int("delay"), Int("every"), Int("max"), Ints("stagger"), Ints("times"),
            m.TryGetProperty("ahead", out var ahead) ? ahead.GetSingle() : 0,
            m.TryGetProperty("seconds", out var seconds) ? seconds.GetDouble() : 0, Int("fade"),
            m.TryGetProperty("status", out var status) ? status.GetString()! : "", Int("merge"),
            m.TryGetProperty("spot", out var spot) && spot.GetString() == "aim", layers);
    }
}

/// <summary>Plays the table: told what happens, it starts, spaces and ends the sounds.</summary>
internal sealed class SoundDesk(SoundTable table, ISoundOut speakers, ISoundWorld world, Timeline timeline, Action<Exception> failed)
{
    /// <summary>How often the loops are checked against the world.</summary>
    internal const int CheckEveryMs = 250;
    /// <summary>One cast of a spell by one caster counts as one for this long, unless the moment says otherwise.</summary>
    internal const int OnceMs = 600;
    /// <summary>How long a cast is remembered: its hits and late moments.</summary>
    internal const int CastLifeMs = 60_000;
    /// <summary>The longest a channelled loop lasts when nothing says it ended.</summary>
    internal const int BeamLimitMs = 60_000;
    /// <summary>The longest a status loop lasts when the game gives the status no time.</summary>
    internal const int StatusLimitMs = 600_000;
    /// <summary>How long a delivery that has sounded stays silent.</summary>
    internal const int HeardMs = 5000;
    /// <summary>The shortest a layer with an end time plays, however late it starts.</summary>
    internal const int ShortestCutMs = 2000;
    /// <summary>When a loop that has ended is told to stop again, in ms: a player whose connection hung for a while loses messages, and
    /// for a loop nothing else would ever end it there. A game that has stopped it already ignores the repeat.</summary>
    internal static readonly int[] StopAgainMs = [3000, 10_000, 30_000];
    /// <summary>From a full charge to the release, in the game's staff cast (Attack_Player_Staff_FixedAnim_IceBolt_fast, every charging
    /// spell's): the charge holds it before 0.4 s, and it spawns the spell at 0.65 s.</summary>
    internal const int ReleaseMs = 250;
    /// <summary>A release this much later than expected does not come any more: the cast was broken off.</summary>
    internal const int LateMs = 400;
    /// <summary>How long after its start a caster is sure to be in the cast's own action.</summary>
    internal const int SettleMs = 200;

    private sealed class Cast
    {
        internal required EntityId Caster { get; init; }
        internal required string Spell { get; init; }
        internal required long At { get; init; }
        /// <summary>A release made it. One that a late hit made (its cast is forgotten) holds back no new cast.</summary>
        internal bool Released { get; init; }
        internal int Heard;
        internal readonly HashSet<EntityId> Struck = [];
        internal long? LastHeard;
        internal bool Placed, Looped;
        internal readonly Dictionary<string, int> Reps = new(StringComparer.Ordinal);
    }

    private sealed class Loop
    {
        internal required string Spell { get; init; }
        internal required EntityId Caster { get; init; }
        /// <summary>The zone, or the one with the status, or the channelling caster.</summary>
        internal required EntityId On { get; init; }
        internal required long Until { get; set; }
        internal required int Fade { get; init; }
        internal string Play = "";
        internal string Status = "";
        internal uint Sequence;
        internal long? Started;
        internal readonly List<object> Sounds = [];
    }

    /// <summary>A spell being charged, and the sounds that swell with it; <c>Cut</c>: started too late to be over by itself.</summary>
    private sealed class Charge
    {
        internal required string Spell { get; init; }
        internal required long At { get; init; }
        /// <summary>No release by then: broken off.</summary>
        internal required long Until { get; init; }
        internal required int Fade { get; init; }
        internal uint Sequence;
        internal readonly List<(object Sound, bool Cut)> Sounds = [];
    }

    /// <summary>A zone that has blows still to come.</summary>
    private sealed class Stay
    {
        internal required string Spell { get; init; }
        internal required EntityId Caster { get; init; }
        internal required EntityId Zone { get; init; }
        /// <summary>Its last blow: from then on it may end as it likes.</summary>
        internal required long Until { get; init; }
        internal required int Fade { get; init; }
        internal readonly List<object> Sounds = [];
    }

    private readonly Dictionary<(EntityId Caster, string Spell), Cast> _casts = [];
    private readonly Dictionary<EntityId, Charge> _charges = [];
    private readonly List<Stay> _stays = [];
    private readonly Dictionary<EntityId, object> _owners = [];
    private readonly List<Loop> _loops = [];
    /// <summary>Deliveries already heard, with when.</summary>
    private readonly Dictionary<(string Spell, EntityId Delivery), long> _heard = [];
    private readonly Dictionary<(string Spell, string Moment, EntityId Thing), long> _last = [];
    private long _checked, _now;

    internal int Loops => _loops.Count;
    /// <summary>Whether anything must be watched: it needs its <see cref="Tick"/>.</summary>
    internal bool Watches => _loops.Count > 0 || _charges.Count > 0 || _stays.Count > 0;
    internal int Pending => timeline.Count;
    /// <summary>What it remembers, all in all: this must not grow with the time a server runs.</summary>
    internal int Remembered => _casts.Count + _owners.Count + _heard.Count + _last.Count + _charges.Count + _stays.Count;

    // ------------------------------------------------------------------------------------------------------ what happens -----

    /// <summary>A player's staff begins to charge a spell, for <paramref name="chargeMs"/>. Each layer starts its lead before the release,
    /// so that it is loudest there; one that would have had to start sooner starts now, and fades when the release comes.</summary>
    internal void Charging(long now, string spell, EntityId caster, WorldPosition casterAt, int chargeMs)
    {
        // A staff charges one spell at a time: whatever they charged before is over.
        BreakOff(caster);
        if (!table.Spells.TryGetValue(spell, out var moments)) return;
        if (moments.Values.FirstOrDefault(m => m.Play == "charge") is not { } swell) return;
        var release = now + chargeMs + ReleaseMs;
        var charge = _charges[caster] = new Charge { Spell = spell, At = now, Until = release + LateMs, Fade = swell.Fade };
        foreach (var layer in swell.Layers)
        {
            var due = release - layer.Lead;
            void Play()
            {
                if (speakers.Play(layer.Cue, new SoundSpot(casterAt, caster), 1f, layer.Radius) is { } sound) charge.Sounds.Add((sound, due < now));
            }
            if (due <= now) Play();
            else timeline.At(due, Play, charge);
        }
    }

    /// <summary>A player released a spell: its sequence is <paramref name="sequence"/>.</summary>
    internal void Released(long now, string spell, EntityId caster, WorldPosition casterAt, uint sequence, Func<WorldPosition?> aim)
    {
        if (_charges.TryGetValue(caster, out var charge) && charge.Spell == spell) Discharge(caster, charge, broken: false);
        if (!table.Spells.TryGetValue(spell, out var moments)) return;
        var release = moments.GetValueOrDefault("cast");
        var once = release is { Once: > 0 } ? release.Once : OnceMs;
        if (!_casts.TryGetValue((caster, spell), out var before) || !before.Released || now - before.At >= once)
        {
            var cast = _casts[(caster, spell)] = new Cast { Caster = caster, Spell = spell, At = now, Released = true };
            var owner = Owner(caster);
            if (release is { Play: "release" })
                Layers(now, release, new SoundSpot(casterAt, caster), 0, cast, owner);
            foreach (var moment in moments.Values)
                if (moment.Play == "after")
                {
                    var place = moment.Ahead > 0 ? world.Ahead(caster, moment.Ahead) : null;
                    Later(now, moment, new SoundSpot(place ?? casterAt), cast, owner);
                }
                else if (moment.AtAim && aim() is { } spot)
                    Later(now, moment, new SoundSpot(spot), cast, owner);
        }

        // The channel's own loop is not held back by the "once" window: a channel let go and taken up again at once has one.
        if (moments.GetValueOrDefault("loop") is not { Play: "beam" } channel) return;
        if (_loops.Find(l => l.Play == "beam" && l.Caster == caster && l.Spell == spell) is { } held)
        {
            var action = world.ActionOf(caster);
            if (action is { } a && a.Sequence == held.Sequence && (held.Started == null || held.Started == a.Started)) return;
            End(held, held.Fade);
        }
        var loop = new Loop
        {
            Spell = spell, Caster = caster, On = caster, Play = "beam", Sequence = sequence,
            Until = now + BeamLimitMs, Fade = channel.Fade,
        };
        Start(now, loop, channel, new SoundSpot(casterAt, caster));
    }

    /// <summary>A zone or a summon of <paramref name="caster"/>'s spell appeared.</summary>
    internal void Zone(long now, string spell, EntityId caster, EntityId zone, WorldPosition at)
    {
        if (!table.Spells.TryGetValue(spell, out var moments)) return;
        var cast = CastOf(now, caster, spell);
        if (!cast.Placed)
        {
            cast.Placed = true;
            foreach (var (name, moment) in moments)
                if (moment.Play == "zone" && name != "loop")
                    Later(now, moment, new SoundSpot(at), cast, Owner(caster));
            foreach (var old in _stays.FindAll(s => s.Caster == caster && s.Spell == spell)) Leave(old);
            foreach (var moment in moments.Values)
                if (moment.Play == "during") Blows(now, spell, moment, caster, zone, at, cast);
        }
        if (!cast.Looped && moments.GetValueOrDefault("loop") is { Play: "zone" } over)
        {
            cast.Looped = true;
            // A recast replaces the zone before it: its loop goes too.
            foreach (var old in _loops.FindAll(l => l.Play == "zone" && l.Caster == caster && l.Spell == spell)) End(old, old.Fade);
            var loop = new Loop
            {
                Spell = spell, Caster = caster, On = zone, Play = "zone",
                Until = now + (long)(over.Seconds * 1000), Fade = over.Fade,
            };
            Start(now, loop, over, new SoundSpot(at, world.Exists(zone) ? zone : default));
        }
    }

    /// <summary>Something a spell launched hit or landed. <paramref name="at"/> is where.</summary>
    internal void Impact(long now, string spell, EntityId caster, EntityId delivery, EntityId target, SpellImpactKind kind, WorldPosition at)
    {
        var moment = table.Moment(spell, "hit");
        if (moment == null) return;
        switch (moment.Play)
        {
            case "impact":
            {
                // A delivery sounds once, however many it hits. Not for good: the game gives an id that is free again to another.
                if (_heard.TryGetValue((spell, delivery), out var before) && now - before < HeardMs) return;
                _heard[(spell, delivery)] = now;
                var cast = CastOf(now, caster, spell);
                if (moment.Merge > 0 && cast.LastHeard is { } last && now - last < moment.Merge) return;
                cast.LastHeard = now;
                var rep = cast.Heard++;
                Layers(now + moment.Delay + Step(moment.Stagger, rep), moment, new SoundSpot(at), rep, cast, this, now);
                break;
            }
            case "struck":
            {
                if (kind != SpellImpactKind.Hit || target.IsNone) return;
                var cast = CastOf(now, caster, spell);
                if (cast.Struck.Count >= moment.Max || !cast.Struck.Add(target)) return;
                var rep = cast.Struck.Count - 1;
                Layers(now + Step(moment.Stagger, rep), moment, new SoundSpot(at), rep, cast, this, now);
                break;
            }
            case "tick":
            {
                if (kind == SpellImpactKind.Landed) return;
                if (!Due(now, spell, "hit", delivery, moment.Every)) return;
                Layers(now, moment, new SoundSpot(at), 0, CastOf(now, caster, spell), this, now);
                break;
            }
        }
    }

    /// <summary>The spell's own code says a moment happened. Without <paramref name="rep"/> the repeats of one cast count up.</summary>
    internal void Event(long now, string spell, string name, EntityId caster, WorldPosition at, EntityId follow = default, int rep = -1)
    {
        var moment = table.Moment(spell, name);
        if (moment is not { Play: "event" or "launch" }) return;
        if (moment.Every > 0 && !Due(now, spell, name, caster, moment.Every)) return;
        var cast = CastOf(now, caster, spell);
        if (rep < 0)
        {
            rep = cast.Reps.GetValueOrDefault(name);
            cast.Reps[name] = rep + 1;
        }
        Layers(now + moment.Delay, moment, new SoundSpot(at, follow), rep, cast, this, now);
    }

    /// <summary>A status of the mod went on <paramref name="target"/> for <paramref name="remaining"/>.</summary>
    internal void StatusOn(long now, string status, EntityId target, TimeSpan? remaining, WorldPosition at)
    {
        foreach (var (spell, moments) in table.Spells)
        foreach (var moment in moments.Values)
        {
            if (moment.Play != "status" || moment.Status != status) continue;
            var until = now + (remaining is { } r ? (long)r.TotalMilliseconds + 2000 : StatusLimitMs);
            if (_loops.Find(l => l.Play == "status" && l.On == target && l.Spell == spell) is { } on)
            {
                on.Until = until;
                continue;
            }
            var loop = new Loop
            {
                Spell = spell, Caster = target, On = target, Play = "status", Status = status, Until = until, Fade = moment.Fade,
            };
            Start(now, loop, moment, new SoundSpot(at, target));
        }
    }

    internal void StatusOff(string status, EntityId target)
    {
        foreach (var loop in _loops.FindAll(l => l.Play == "status" && l.Status == status && l.On == target)) End(loop, loop.Fade);
    }

    /// <summary>They died, left or changed world: their loops end and what their casts had still to sound is dropped.</summary>
    internal void Gone(EntityId who)
    {
        foreach (var loop in _loops.FindAll(l => l.Caster == who || l.On == who)) End(loop, loop.Fade);
        foreach (var stay in _stays.FindAll(s => s.Caster == who || s.Zone == who)) Leave(stay);
        BreakOff(who);
        if (_owners.Remove(who, out var owner)) timeline.Cancel(owner);
        foreach (var key in _casts.Keys.Where(k => k.Caster == who).ToList()) _casts.Remove(key);
    }

    /// <summary>Runs what is due, and every <see cref="CheckEveryMs"/> ends the loops the world no longer has a reason for.</summary>
    internal void Tick(long now)
    {
        _now = now;
        if (_charges.Count > 0)
            foreach (var (caster, charge) in _charges.ToList())
                if (now >= charge.Until || !world.Exists(caster) || LetGo(now, caster, charge)) BreakOff(caster);
        timeline.Run(now, failed);
        if (now - _checked < CheckEveryMs) return;
        _checked = now;
        if (_loops.Count > 0)
            foreach (var loop in _loops.ToList())
                if (Over(now, loop)) End(loop, loop.Fade);
        if (_stays.Count > 0)
            foreach (var stay in _stays.ToList())
                if (now > stay.Until) _stays.Remove(stay);
                else if (!world.Exists(stay.Zone) || !world.Exists(stay.Caster)) Leave(stay);
        Forget(now);
    }

    /// <summary>Everything off: the world stops or the mod unloads. Only the desk's own entries leave the timeline.</summary>
    internal void Reset()
    {
        foreach (var loop in _loops.ToList()) End(loop, 0);
        foreach (var stay in _stays.ToList()) Leave(stay);
        foreach (var caster in _charges.Keys.ToList()) BreakOff(caster);
        foreach (var owner in _owners.Values) timeline.Cancel(owner);
        timeline.Cancel(this);
        _owners.Clear();
        _casts.Clear();
        _heard.Clear();
        _last.Clear();
    }

    // ---------------------------------------------------------------------------------------------------------- playing -----

    private bool Over(long now, Loop loop)
    {
        if (!world.Exists(loop.On) || !world.Exists(loop.Caster)) return true;
        // A status that is still on keeps its loop, renewed or not; its time only counts when the status cannot be read.
        if (loop.Play == "status" && world.HasStatus(loop.On, loop.Status) is { } on) return !on;
        if (now >= loop.Until - loop.Fade) return true;
        if (loop.Play != "beam") return false;
        // Held for as long as the caster is in the sequence that released it. When that cannot be read the channel counts as let
        // go: a short loop is a small fault, one left on is the worst.
        if (world.ActionOf(loop.Caster) is not { } action || action.Sequence != loop.Sequence)
        {
            // Never found in it: a tap, or the game not telling (then every beam's loop is cut short; the log says so once).
            if (loop.Started == null) failed(new InvalidOperationException($"{loop.Spell}: its caster was not found holding the cast, so its loop ended at once"));
            return true;
        }
        loop.Started ??= action.Started;
        return action.Started != loop.Started;
    }

    /// <summary>Whether the caster is no longer in the action they began to charge in. When that cannot be read, only the time tells.</summary>
    private bool LetGo(long now, EntityId caster, Charge charge)
    {
        var action = world.ActionOf(caster)?.Sequence;
        if (now - charge.At >= SettleMs) return charge.Sequence != 0 && action is { } other && other != charge.Sequence;
        if (action is { } own and not 0) charge.Sequence = own;
        return false;
    }

    private void BreakOff(EntityId caster)
    {
        if (_charges.TryGetValue(caster, out var charge)) Discharge(caster, charge, broken: true);
    }

    /// <summary>The charge is over. At its release a swell that peaked there rings out under the burst, as approved.</summary>
    private void Discharge(EntityId caster, Charge charge, bool broken)
    {
        _charges.Remove(caster);
        timeline.Cancel(charge);
        foreach (var (sound, cut) in charge.Sounds)
            if (broken || cut) speakers.Stop(sound, TimeSpan.FromMilliseconds(charge.Fade));
    }

    /// <summary>The blows of a zone that come while it stands.</summary>
    private void Blows(long now, string spell, SoundMoment moment, EntityId caster, EntityId zone, WorldPosition at, Cast cast)
    {
        var stay = new Stay
        {
            Spell = spell, Caster = caster, Zone = zone, Fade = moment.Fade,
            Until = now + moment.Times.Max() + moment.Layers.Max(l => l.At),
        };
        _stays.Add(stay);
        for (var rep = 0; rep < moment.Times.Length; rep++)
            foreach (var layer in moment.Layers)
            {
                var due = now + moment.Times[rep] + layer.At;
                var nth = rep;
                timeline.At(due, () =>
                {
                    if (!world.Exists(zone)) Leave(stay);
                    else if (Layer(due, layer, new SoundSpot(at), nth, cast) is { } sound) stay.Sounds.Add(sound);
                }, stay);
            }
    }

    /// <summary>The zone ended before its last blow: no more of them, and the one still sounding fades.</summary>
    private void Leave(Stay stay)
    {
        if (!_stays.Remove(stay)) return;
        timeline.Cancel(stay);
        foreach (var sound in stay.Sounds) speakers.Stop(sound, TimeSpan.FromMilliseconds(stay.Fade));
    }

    private void Start(long now, Loop loop, SoundMoment moment, SoundSpot spot)
    {
        _now = now;
        _loops.Add(loop);
        void Play()
        {
            foreach (var layer in moment.Layers)
                if (speakers.Play(layer.Cue, spot, 1f, layer.Radius) is { } sound) loop.Sounds.Add(sound);
        }
        if (moment.Delay > 0) timeline.At(now + moment.Delay, Play, loop);
        else Play();
    }

    private void End(Loop loop, int fade)
    {
        if (!_loops.Remove(loop)) return;
        timeline.Cancel(loop);
        var length = TimeSpan.FromMilliseconds(fade);
        foreach (var sound in loop.Sounds)
        {
            speakers.Stop(sound, length);
            foreach (var again in StopAgainMs) timeline.At(_now + again, () => speakers.Stop(sound, length), this);
        }
        loop.Sounds.Clear();
    }

    /// <summary>A moment's layers after its own delay; a caster who is gone takes them with them.</summary>
    private void Later(long now, SoundMoment moment, SoundSpot spot, Cast cast, object owner) =>
        Layers(now + moment.Delay, moment, spot, 0, cast, owner, now);

    /// <summary>Plays a moment's layers from <paramref name="start"/> on. <paramref name="owner"/> is what takes them back.</summary>
    private void Layers(long start, SoundMoment moment, SoundSpot spot, int rep, Cast cast, object owner, long? now = null)
    {
        var at = now ?? start;
        foreach (var layer in moment.Layers)
        {
            var due = start + layer.At;
            if (due <= at) Layer(at, layer, spot, rep, cast);
            else timeline.At(due, () => Layer(due, layer, spot, rep, cast), owner);
        }
    }

    private object? Layer(long now, SoundLayer layer, SoundSpot spot, int rep, Cast cast)
    {
        var volume = layer.Repeat.Length > 0 ? layer.Repeat[rep % layer.Repeat.Length] : 1f;
        // A thing that has gone since this was set up: the sound stays where it was.
        if (!spot.Follow.IsNone && !world.Exists(spot.Follow)) spot = spot with { Follow = default };
        var sound = speakers.Play(layer.Cue, spot, volume, layer.Radius);
        if (sound == null || layer.EndBy <= 0) return sound;
        var fade = TimeSpan.FromMilliseconds(table.FadeOutMs);
        var stop = Math.Max(cast.At + layer.EndBy, now + ShortestCutMs) - table.FadeOutMs;
        timeline.At(stop, () => speakers.Stop(sound, fade), this);
        return sound;
    }

    private Cast CastOf(long now, EntityId caster, string spell)
    {
        if (!_casts.TryGetValue((caster, spell), out var cast))
            cast = _casts[(caster, spell)] = new Cast { Caster = caster, Spell = spell, At = now };
        return cast;
    }

    /// <summary>What a caster's late sounds are queued under, to take them back when the caster is gone.</summary>
    private object Owner(EntityId caster)
    {
        if (!_owners.TryGetValue(caster, out var owner)) owner = _owners[caster] = new object();
        return owner;
    }

    private static int Step(int[] stagger, int rep) => stagger.Length == 0 ? 0 : stagger[Math.Min(rep, stagger.Length - 1)];

    private bool Due(long now, string spell, string moment, EntityId thing, int every)
    {
        if (_last.TryGetValue((spell, moment, thing), out var last) && now - last < every) return false;
        _last[(spell, moment, thing)] = now;
        return true;
    }

    private void Forget(long now)
    {
        if (_casts.Count > 0)
            foreach (var key in _casts.Where(c => now - c.Value.At > CastLifeMs).Select(c => c.Key).ToList()) _casts.Remove(key);
        // Whoever has no cast left has no late sound waiting either.
        if (_owners.Count > 0)
            foreach (var who in _owners.Keys.Except(_casts.Keys.Select(k => k.Caster)).ToList()) _owners.Remove(who);
        if (_heard.Count > 0)
            foreach (var key in _heard.Where(h => now - h.Value > CastLifeMs).Select(h => h.Key).ToList()) _heard.Remove(key);
        if (_last.Count > 0)
            foreach (var key in _last.Where(l => now - l.Value > CastLifeMs).Select(l => l.Key).ToList()) _last.Remove(key);
    }
}
