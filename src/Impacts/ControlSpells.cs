// SPDX-License-Identifier: MIT
// What the conjuration and transmutation spells do that blocks can't say. What is left of it:
//   - Word of Recall's countdown end: the block's status counts the 5 s, and only a countdown that started this session and RAN OUT jumps (a
//     death, a leave or a cure that ends it early does not), and only to a respawn point that is known; otherwise the ammo version's charge
//     comes back. The ammo jump also refunds a later teleport refusal through its onFail block.
//   - Fly's flight, which follows its status through the buff events: on when the status is gained, off when it ends however it ends. On a
//     server that forbids flight the status is taken back and the ammo version's charge comes back.
//   - Which version of Word of Recall, Fly and Resurrection a player cast (SpellEvents.OnCast): an Eternal shares its spell's statuses and
//     effects, so only the cast tells them apart, and an Eternal never gives a charge back. Resurrection (Resurrection.cs) takes its note
//     and uses the refusal line and the give-back below.
//   - Haste's swing speed (two natives named by the blocks with "run").
//   - The fall rule behind Feather Fall and Fly.
//   - Telling the player in chat why Word of Recall or Fly did nothing (0.2.3): before, the only sign was a charge coming back.
//   - Heat Metal's disarm (heat-metal-disarmed, blocks/necromancy.json): a struck creature's Combat feature goes off while the status lasts
//     (CreatureRef.Features, the mod's own layer) and comes back when it ends, however it ends. Its weapon stays in its hand: hiding or
//     dropping a creature's weapon is no Kiln API yet. A player is never disarmed.
// The mod subscribes the handlers once:
//     ControlSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads, ends its rule sets and action speeds, and a reload starts these statics afresh (the mod's
// own load context).
//
// A native runs inside the effect program: no tick-thread API there. So each one only posts a ControlActionEvent (Events.Enqueue is for any
// thread), and the handler does the work on the tick thread. A status's onExpire is its program's shutdown: it runs however the status ends.
using System.Collections.Concurrent;
using Kiln;

namespace MoreSpells;

/// <summary>What a spell asked for.</summary>
internal enum ControlAction
{
    /// <summary>Haste began: quicker swings.</summary>
    HasteOn,
    /// <summary>Haste ended.</summary>
    HasteOff,
    /// <summary>Heat Metal: the weapon is too hot to hold, no attacks.</summary>
    DisarmOn,
    /// <summary>Heat Metal's disarm ended.</summary>
    DisarmOff,
    /// <summary>Word of Recall's teleport home was refused after the jump began (an Eternal, or a cast not seen: nothing to give back).</summary>
    RecallBlocked,
    /// <summary>The same for the ammo version, whose jump gives the charge back.</summary>
    RecallBlockedRefunded,
    /// <summary>Word of Recall's jump could not start (an Eternal, or a cast not seen: nothing to give back).</summary>
    RecallFailed,
    /// <summary>The same for the ammo version, whose charge came back.</summary>
    RecallFailedRefunded,
}

/// <summary>A native posts this for the tick thread to handle.</summary>
/// <param name="Action">What was asked.</param>
/// <param name="Who">Whom it is for: whoever has the status.</param>
internal sealed class ControlActionEvent(ControlAction Action, EntityId Who) : KilnEvent
{
    /// <summary>What was asked.</summary>
    public ControlAction Action { get; } = Action;
    /// <summary>Whom it is for.</summary>
    public EntityId Who { get; } = Who;
}

/// <summary>The natives and the handlers of the conjuration and transmutation spells.</summary>
public static class ControlSpells
{
    private const string ModId = "more-spells";

    /// <summary>The spells that can give a charge back, by block name.</summary>
    internal const string Recall = "word-of-recall", Flight = "fly", Raise = "resurrection";

    private static Logger? _log;
    private static IDisposable? _casts;

    /// <summary>True when the cast handler is on (<see cref="SpellEvents.OnCast"/>): without it no charge ever comes back, since an Eternal's
    /// cast can't be told from its spell's.</summary>
    internal static bool TracksCasts => _casts != null;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad: <c>ControlSpells.Register(this);</c> Each one on its own: an
    /// event this game does not produce (a capability that is off) must not take the others with it.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        // Dedicated hosts can initialize their profile immediately. A client only owns the
        // policy when hosting a world, never at the menu or when joining another host.
        if (Mods.Side == ModSide.Server || Lifecycle.IsServerRunning) InitializeFlightPolicy();
        if (Mods.Side == ModSide.Client) Subscribe<ServerStartingEvent>(_ => InitializeFlightPolicy());
        Subscribe<ControlActionEvent>(OnAction);
        Subscribe<EntityFallEvent>(OnFall);
        Subscribe<BuffGainedEvent>(OnBuffGained);
        Subscribe<BuffEndedEvent>(OnBuffEnded);
        Subscribe<ServerStoppingEvent>(_ => ForgetCasts());
        ResolveSpellItems();
        _casts?.Dispose();
        _casts = null;
        mod.Context.Scheduler.Post(TrackCasts);   // SpellEvents subscribes on the tick thread
    }

    /// <summary>Subscribes the cast handler at the lowest priority: it runs after every other handler, so it sees a release another mod
    /// cancelled. Tick thread.</summary>
    private static void TrackCasts()
    {
        if (_casts != null) return;
        try { _casts = SpellEvents.OnCast(OnCast, int.MinValue); }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException)
        {
            _log?.Warn($"more-spells: spell casts are not reported here, so Word of Recall, Fly and Resurrection give no charge back: {ex.Message}");
        }
    }

    private static void Subscribe<T>(Action<T> handler) where T : KilnEvent
    {
        try { Events.On(handler); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {typeof(T).Name} is not available here: {ex.Message}"); }
    }

    // -------------------------------------------------------------------------------------------------- natives -----
    // Each answers true at once and leaves the work to OnAction, a step later.

    /// <summary>Haste's status began.</summary>
    [ImpactNative("HasteOn")]
    public static bool HasteOn(EntityId target) => Post(ControlAction.HasteOn, target);

    /// <summary>Haste's status ended.</summary>
    [ImpactNative("HasteOff")]
    public static bool HasteOff(EntityId target) => Post(ControlAction.HasteOff, target);

    /// <summary>Heat Metal's disarm began.</summary>
    [ImpactNative("HeatMetalDisarm")]
    public static bool HeatMetalDisarm(EntityId target) => Post(ControlAction.DisarmOn, target);

    /// <summary>Heat Metal's disarm ended.</summary>
    [ImpactNative("HeatMetalRearm")]
    public static bool HeatMetalRearm(EntityId target) => Post(ControlAction.DisarmOff, target);

    /// <summary>Word of Recall's teleport home was refused on the jump that gives nothing back, an Eternal's or a cast not seen
    /// (word-of-recall-jump's onFail). Always true.</summary>
    [ImpactNative("RecallBlocked")]
    public static bool RecallBlocked(EntityId target)
    {
        Post(ControlAction.RecallBlocked, target);
        return true;
    }

    /// <summary>Word of Recall's teleport home was refused (word-of-recall-jump-ammo's onFail). Always true: false would skip the effect's
    /// <c>gives</c>, the charge coming back.</summary>
    [ImpactNative("RecallBlockedAmmo")]
    public static bool RecallBlockedAmmo(EntityId target)
    {
        Post(ControlAction.RecallBlockedRefunded, target);
        return true;
    }

    private static bool Post(ControlAction action, EntityId who)
    {
        if (who.IsNone) return false;
        Events.Enqueue(new ControlActionEvent(action, who));
        return true;
    }

    // ------------------------------------------------------------------------------------------------- handlers -----

    /// <summary>The statuses under which a fall does no damage: Feather Fall, Fly itself, and Fly's soft landing.</summary>
    private static readonly string[] FallWards = ["feather-fall-ward", "fly-flight", "fly-landing"];

    private const double HasteSwing = 1.3;
    private static readonly TimeSpan JumpStatusLength = TimeSpan.FromSeconds(2);

    // Flight lasts as long as the Fly status does, however long a recast stretches it: its end (any end) disposes the rule set. By entity:
    // Kiln ends a player's rule set when they leave, and BuffEndedEvent says TargetGone for the status they had.
    private static readonly Dictionary<EntityId, RuleSet> Flights = new();
    private static HashSet<uint>? _wardIds;
    private static uint _flightId, _channelId, _jumpId, _ammoJumpId;

    /// <summary>A spell's two items: the ammo version (a cast spends a charge) and its Eternal twin (never spent).</summary>
    internal sealed record SpellItems(uint Ammo, uint Eternal);
    private static volatile SpellItems? _recallItems, _flyItems, _raiseItems;

    // Which version of Word of Recall or Fly each player released last: true for the ammo version, false for the Eternal. Written by the cast
    // handler on the game's job threads, taken (read and removed) on the tick thread when the countdown or the flight decides, and dropped
    // when its status ends: one cast, at most one charge back.
    private static readonly ConcurrentDictionary<(EntityId Who, string Spell), bool> LastCast = new();
    // Word of Recall countdowns seen to start this session (BuffGainedEvent), and when. Only these jump: a countdown a player brings back from a
    // save, or one that began before the mod loaded, ends with nothing. Tick thread.
    private static readonly Dictionary<EntityId, long> Countdowns = new();
    // When each player last released Word of Recall: a recast starts the countdown they have again. Written on the job threads.
    private static readonly ConcurrentDictionary<EntityId, long> RecallCasts = new();
    /// <summary>A countdown that has lasted this long ran out, whatever the end says: Kiln before 0.2.0-dev.33.27 calls every status that runs
    /// out "Removed". Its 5 s (blocks/conjuration.json) less a few late steps.</summary>
    internal const int CountdownMs = 4750;

    private static void OnAction(ControlActionEvent e)
    {
        try
        {
            switch (e.Action)
            {
                case ControlAction.HasteOn: Haste(e.Who, true); break;
                case ControlAction.HasteOff: Haste(e.Who, false); break;
                case ControlAction.DisarmOn: Disarm(e.Who, true); break;
                case ControlAction.DisarmOff: Disarm(e.Who, false); break;
                case ControlAction.RecallBlocked or ControlAction.RecallBlockedRefunded:
                    TellRefusal(e.Who, Recall, RecallName, RecallBlockedText, e.Action == ControlAction.RecallBlockedRefunded);
                    break;
                case ControlAction.RecallFailed or ControlAction.RecallFailedRefunded:
                    TellRefusal(e.Who, Recall, RecallName, RecallFailedText, e.Action == ControlAction.RecallFailedRefunded);
                    break;
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {e.Action} for {e.Who}: {ex.Message}");
        }
    }

    // Creatures this mod disarmed, so a rearm only gives back what a disarm took (a player, or a creature the service refused, was never
    // touched). Tick thread.
    private static readonly HashSet<EntityId> Disarmed = new();

    /// <summary>Heat Metal: a creature's attacks off (<paramref name="on"/>) or back. Tick thread.</summary>
    private static void Disarm(EntityId who, bool on)
    {
        if (on)
        {
            if (!Creatures.Available || Players.IsPlayer(who)) return;
            Creatures.Of(who).Features.Disable(EnemyFeatures.Combat);
            Disarmed.Add(who);
        }
        else if (Disarmed.Remove(who) && Creatures.Available)
        {
            Creatures.Of(who).Features.Reset();
        }
    }

    /// <summary>Feather Fall, Fly and its soft landing: a fall that finds one of them on whoever fell (a player or a friend) does no damage.</summary>
    private static void OnFall(EntityFallEvent e)
    {
        if (e.Canceled) return;
        try
        {
            if (HasWard(e.Entity)) e.Cancel();
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: reading the fall ward of {e.Entity}: {ex.Message}");
        }
    }

    /// <summary>Fly's status was gained: the flight rule goes on. Word of Recall's countdown was gained: it may jump when it runs out.</summary>
    private static void OnBuffGained(BuffGainedEvent e)
    {
        try
        {
            ResolveSpellItems();   // blocks defined after OnLoad: found at the first status gained
            var buff = e.Buff.Value;
            if (buff == IdOf("fly-flight", ref _flightId)) Fly(e.Target, true);
            else if (buff == IdOf("word-of-recall-channel", ref _channelId)) CountdownStarted(e.Target, Environment.TickCount64);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {e.Buff} gained on {e.Target}: {ex.Message}");
        }
    }

    /// <summary>Fly's status ended, however: the flight rule goes off. Word of Recall's countdown ended: it jumps when it ran out.</summary>
    private static void OnBuffEnded(BuffEndedEvent e)
    {
        try
        {
            var buff = e.Buff.Value;
            if (buff == IdOf("fly-flight", ref _flightId))
            {
                Fly(e.Target, false);
                LastCast.TryRemove((e.Target, Flight), out _);
            }
            else if (buff == IdOf("word-of-recall-channel", ref _channelId))
            {
                var ammo = TakeAmmoCast(e.Target, Recall);
                if (CountdownRanOut(e.Target, e.Reason, e.Mod, Environment.TickCount64)) RecallNow(e.Target, ammo);
                else if (e.Reason == BuffEndReason.Expired)
                    _log?.Info($"more-spells: Word of Recall for {e.Target}: its countdown did not start this session, no jump");
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {e.Buff} ended on {e.Target}: {ex.Message}");
        }
    }

    /// <summary>Notes which version of Word of Recall, Fly or Resurrection a player released. The game's job threads: it only writes the note.</summary>
    private static void OnCast(ref SpellCastEvent e)
    {
        if (e.IsCanceled || e.IsNpc || e.Caster.IsNone) return;
        NoteCast(e.Caster, e.Spell.Value);
    }

    /// <summary>Notes <paramref name="item"/>'s cast by <paramref name="who"/> when it is one of Word of Recall's, Fly's or Resurrection's two
    /// items; the last cast wins. Any thread.</summary>
    internal static void NoteCast(EntityId who, uint item)
    {
        if (item == 0) return;
        ResolveSpellItems();   // Blocks.Find gives a data file's block only once its plan is applied, after content ready
        Note(who, item, Recall, _recallItems);
        if (_recallItems is { } recall && (item == recall.Ammo || item == recall.Eternal)) RecallReleased(who, Environment.TickCount64);
        Note(who, item, Flight, _flyItems);
        Note(who, item, Raise, _raiseItems);
    }

    private static void Note(EntityId who, uint item, string spell, SpellItems? items)
    {
        if (items == null) return;
        if (item == items.Ammo) LastCast[(who, spell)] = true;
        else if (item == items.Eternal) LastCast[(who, spell)] = false;
    }

    /// <summary>The world stops: no status ends then, and the next world's countdowns are not this one's.</summary>
    internal static void ForgetCasts()
    {
        LastCast.Clear();
        Countdowns.Clear();
        RecallCasts.Clear();
    }

    /// <summary>True once when <paramref name="who"/>'s last cast of <paramref name="spell"/> was its ammo version: the note is taken, so a
    /// second ask gives false. False for an Eternal, and when no cast was seen (an Eternal never gives a charge back, so not knowing is no).</summary>
    internal static bool TakeAmmoCast(EntityId who, string spell) => LastCast.TryRemove((who, spell), out var ammo) && ammo;

    /// <summary>Word of Recall's countdown began on <paramref name="who"/>. Tick thread.</summary>
    internal static void CountdownStarted(EntityId who, long now) => Countdowns[who] = now;

    /// <summary><paramref name="who"/> released Word of Recall: a countdown they have starts again. Any thread.</summary>
    internal static void RecallReleased(EntityId who, long now) => RecallCasts[who] = now;

    /// <summary>Word of Recall's countdown on <paramref name="who"/> ended for <paramref name="reason"/>: true once when it ran out after a
    /// start seen this session, the one case that jumps. Ran out: the end says so, or no mod (<paramref name="mod"/>) took it off and it has
    /// lasted its time since it began and since the last cast (<see cref="CountdownMs"/>). Any end forgets the countdown. Tick thread.</summary>
    internal static bool CountdownRanOut(EntityId who, BuffEndReason reason, string? mod, long now)
    {
        var recast = RecallCasts.TryRemove(who, out var cast) ? cast : long.MinValue;
        if (!Countdowns.Remove(who, out var began)) return false;
        return reason == BuffEndReason.Expired
            || reason == BuffEndReason.Removed && mod == null && now - Math.Max(began, recast) >= CountdownMs;
    }

    /// <summary>Finds the item ids of Word of Recall, Fly and Resurrection and their Eternals, once the blocks are in; until then it finds nothing and
    /// is asked again. Any thread (Blocks.Find is safe on any thread; two threads finding the same ids at once write the same value).</summary>
    private static void ResolveSpellItems()
    {
        _recallItems ??= ItemsOf(Recall);
        _flyItems ??= ItemsOf(Flight);
        _raiseItems ??= ItemsOf(Raise);
    }

    private static SpellItems? ItemsOf(string spell) =>
        Blocks.Find(spell, ModId) is SpellHandle { Eternal: { } twin } handle ? new SpellItems(handle.Id, twin.Id) : null;

    /// <summary>The id of one of the mod's status blocks, kept once found; 0 until the block is defined.</summary>
    private static uint IdOf(string block, ref uint cache)
    {
        if (cache == 0 && Blocks.Find(block, ModId) is { } found) cache = found.Id;
        return cache;
    }

    private static bool HasWard(EntityId entity)
    {
        if (_wardIds == null)
        {
            var ids = new HashSet<uint>();
            foreach (var name in FallWards)
                if (Blocks.Find(name, ModId) is { } block) ids.Add(block.Id);
            if (ids.Count < FallWards.Length) return false;   // not all defined yet: look again at the next fall
            _wardIds = ids;
        }
        foreach (var buff in Abilities.BuffsOf(entity))
            if (_wardIds.Contains(buff.Id)) return true;
        return false;
    }

    // ----------------------------------------------------------------------------------------------- Word of Recall -----

    /// <summary>The countdown ran out. A caster who died has no jump (death takes the status off before its end, and a death on the very step
    /// is checked here). With no respawn point known the ammo version's charge comes back (<paramref name="ammo"/>; an Eternal has none to give);
    /// otherwise the jump status goes on and its own teleport does the rest. Tick thread.</summary>
    private static void RecallNow(EntityId who, bool ammo)
    {
        var player = FindPlayer(who);
        if (player is not { InGame: true } || player.IsDead) return;
        RespawnPoint? home;
        try { home = Players.RespawnPointOf(who); }
        catch (KilnUnavailableException) { home = null; }
        if (home is null)
        {
            _log?.Info($"more-spells: Word of Recall for {who}: no respawn point known{(ammo ? ", charge returned" : "")}");
            TellRefusal(who, Recall, RecallName, RecallNoHomeText, ammo);
            if (ammo) _ = GiveBackAsync(who, _recallItems);
            return;
        }
        var jump = ammo ? IdOf("word-of-recall-jump-ammo", ref _ammoJumpId) : IdOf("word-of-recall-jump", ref _jumpId);
        if (jump == 0)
        {
            _log?.Warn($"more-spells: Word of Recall: the jump status is not defined{(ammo ? ", charge returned" : "")}");
            TellRefusal(who, Recall, RecallName, RecallFailedText, ammo);
            if (ammo) _ = GiveBackAsync(who, _recallItems);
            return;
        }
        _ = ApplyJumpAsync(who, jump, ammo);
    }

    private static async Task ApplyJumpAsync(EntityId who, uint jump, bool ammo)
    {
        try
        {
            await Abilities.ApplyBuffById(who, jump, JumpStatusLength, who);
            SpellSounds.MomentOn("word-of-recall", "landing", who, who);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Word of Recall for {who}: the jump did not start ({ex.Message}){(ammo ? ", charge returned" : "")}");
            // Events.Enqueue works from any thread, and the handler tells the player on the tick thread
            Post(ammo ? ControlAction.RecallFailedRefunded : ControlAction.RecallFailed, who);
            if (ammo) await GiveBackAsync(who, _recallItems);
        }
    }

    // ------------------------------------------------------------------------------------------------------ Haste -----

    private static void Haste(EntityId who, bool on)
    {
        if (!ActionSpeed.Available) return;     // the game's swing timing can't be scaled here: the movement bonus is all of it
        if (on)
        {
            ActionSpeed.Set(who, ActionKind.Melee, HasteSwing);
            ActionSpeed.Set(who, ActionKind.Bow, HasteSwing);
            ActionSpeed.Set(who, ActionKind.Tool, HasteSwing);
        }
        else ActionSpeed.Clear(who);
    }

    // -------------------------------------------------------------------------------------------------------- Fly -----

    // Kiln reads this policy lazily on the first rule request. Use its existing switch
    // so operators can turn flight off while playing, including across mod reloads.
    private static void InitializeFlightPolicy()
    {
        if (Config.Find("rules") != null) return;
        try
        {
            if (SeedFlightPolicy(Config.Directory))
                _log?.Info("more-spells: enabled character flight in new rules.json. Set allowCharacterFlight to false to disable it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.Warn($"more-spells: could not create rules.json for Fly. Set allowCharacterFlight on the host to enable flight. {ex.Message}");
        }
    }

    internal static bool SeedFlightPolicy(string directory)
    {
        var path = Path.Combine(directory, "rules.json");
        if (File.Exists(path)) return false;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temp, """{"allowCharacterFlight": true}""" + Environment.NewLine);
            File.Move(temp, path, overwrite: false);
            return true;
        }
        catch (IOException) when (File.Exists(path)) { return false; }
        finally { File.Delete(temp); }
    }

    /// <summary>How fast Fly climbs (held jump) and sinks (held sneak), in m/s. The game's own is 8 (20 while sprinting), which players found
    /// far too fast for a floating spell. The sprint factor stays the game's (x2.5: 7.5 m/s), so it is left unset.</summary>
    internal const double FlightVerticalSpeed = 3;

    // The game still handles aim, staff charge and casting. Only choose a body pose while this rule
    // owns flight. The dive pose is the fallback when the game lacks the upright idle. Since Kiln 0.2.0-dev.33.23 the rule also slows the
    // climb and the sink; a joined player whose game has an older Kiln keeps the game's 8 m/s (Denied names flightVerticalSpeedUnavailable),
    // and still flies.
    internal static PlayerRules FlightRules(bool levitateAvailable) => new()
    {
        CharacterFlight = CharacterFlightMode.Unlimited,
        FlightPose = levitateAvailable ? FlightPose.Levitate : FlightPose.Superman,
        FlightVerticalSpeed = FlightVerticalSpeed,
    };

    private static void Fly(EntityId who, bool on)
    {
        if (Flights.Remove(who, out var old)) old.Dispose();
        if (!on) return;
        // An existing host policy and the negotiated flight hooks still have the final say.
        var pose = FlightRules(Capabilities.Is("rules.flight_levitate"));
        var flight = Rules.Apply(who, pose, null, "more-spells:fly");
        var now = Rules.Of(who);
        if (now.CharacterFlight == CharacterFlightMode.Off)
        {
            flight.Dispose();
            var ammo = TakeAmmoCast(who, Flight);
            // Denied names "characterFlight" when the host's rules.json is what holds flight off. Otherwise this build has no flight
            // hooks (characterFlightUnavailable) or another rule set turned flight off, and that setting would not change it.
            var hostOff = now.Denied.Contains("characterFlight");
            var off = hostOff ? "this server does not allow flight" : $"flight is off here (denied: {string.Join(", ", now.Denied)})";
            _log?.Info($"more-spells: Fly for {who}: {off}, status taken back{(ammo ? ", charge returned" : "")}");
            TellRefusal(who, Flight, FlyName, hostOff ? FlightOffText : FlightUnavailableText, ammo, hostOff ? FlightOffHint : null);
            _ = Abilities.RemoveBuff(who, _flightId);
            if (ammo) _ = GiveBackAsync(who, _flyItems);
            return;
        }
        LastCast.TryRemove((who, Flight), out _);
        Flights[who] = flight;
        // Never a refusal: a player whose game can't take the slower climb (an older Kiln) flies at the game's own speed.
        if (SlowClimbDenied(now.Denied))
            _log?.Info($"more-spells: Fly for {who}: their game climbs and sinks at its own speed, not {FlightVerticalSpeed} m/s (denied: {string.Join(", ", now.Denied)})");
    }

    /// <summary>Whether the rules in effect hold Fly's slower climb or sink back (a joined player's game with a Kiln older than
    /// 0.2.0-dev.33.23). Fly still flies then.</summary>
    internal static bool SlowClimbDenied(IEnumerable<string> denied) =>
        denied.Any(d => d is "flightVerticalSpeedUnavailable" or "flightVerticalSprintFactorUnavailable");

    // ------------------------------------------------------------------------------------------------- refusals -----

    // The spells' English names; Texts.SpellName gives each player's language. The lines are keys of i18n/en.json (src/Texts.cs).
    internal const string RecallName = "Word of Recall", FlyName = "Fly";
    internal const string RecallNoHomeText = "chat/recall-no-home";
    internal const string RecallFailedText = "chat/recall-failed";
    internal const string RecallBlockedText = "chat/recall-blocked";
    internal const string FlightOffText = "chat/fly-off";
    internal const string FlightOffHint = "chat/fly-off-hint";
    internal const string FlightUnavailableText = "chat/fly-unavailable";
    internal const string RefundedText = "chat/refunded";

    /// <summary>The chat line in <paramref name="language"/> (<see cref="Texts.LanguageFor"/>) that tells a player why
    /// <paramref name="spell"/> (its block name; <paramref name="name"/> in English) did nothing, and whether its charge came back.
    /// <paramref name="why"/> and <paramref name="hint"/> are keys of i18n/en.json.</summary>
    internal static string RefusalText(string language, string spell, string name, string why, bool refunded, string? hint = null) =>
        $"{Texts.SpellName(language, spell, name)} • {Texts.Get(language, why)}"
        + (refunded ? " " + Texts.Get(language, RefundedText) : "") + (hint is null ? "" : " " + Texts.Get(language, hint));

    /// <summary>Tells <paramref name="who"/> in chat, in their game's language, why their spell did nothing. Tick thread; never throws
    /// (a line nobody gets changes nothing else).</summary>
    internal static void TellRefusal(EntityId who, string spell, string name, string why, bool refunded, string? hint = null)
    {
        try
        {
            if (Chat.Available && Players.Available && Players.IsPlayer(who))
                Chat.Tell(who, RefusalText(Texts.LanguageOf(who), spell, name, why, refunded, hint));
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: telling {who} why {spell} did nothing: {ex.Message}");
        }
    }

    private static Player? FindPlayer(EntityId who)
    {
        try { return Players.Find(who); }
        catch (KilnUnavailableException) { return null; }   // no players service here: Word of Recall then does nothing
    }

    /// <summary>Gives one charge of Resurrection's ammo version back (<see cref="GiveBackAsync"/>). Tick thread.</summary>
    internal static Task GiveRaiseBackAsync(EntityId who)
    {
        ResolveSpellItems();
        return GiveBackAsync(who, _raiseItems);
    }

    /// <summary>Gives one charge of a spell's ammo version back, with the game's "+1" popup; with a full inventory it drops at their feet.</summary>
    private static async Task GiveBackAsync(EntityId who, SpellItems? items)
    {
        try
        {
            if (items == null) return;
            var result = await Items.GiveOrDrop(who, new ItemId(items.Ammo), 1, null, GiveOptions.Notify);
            if (!result.Ok) _log?.Warn($"more-spells: giving a charge back to {who}: {result.Reason}");
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: giving a charge back to {who}: {ex.Message}");
        }
    }
}
