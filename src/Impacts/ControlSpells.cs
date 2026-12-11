// SPDX-License-Identifier: MIT
// What the conjuration and transmutation spells do that blocks can't say. Their blocks name these natives with "run".
//
// A native runs inside the effect program: no tick-thread API there. So each one only posts a ControlActionEvent (Events.Enqueue is for any
// thread), and the handlers below do the work on the tick thread. The handlers are static, so the mod must subscribe them once:
//     ControlSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions and the tick handler when the mod unloads, ends its rule sets and action speeds, and a reload starts
// these statics afresh (the mod's own load context).
//
// A status's onExpire is its program's shutdown: it runs however the status ends, by its time, a death or a cure. The handlers rely on it.
using Kiln;

namespace MoreSpells;

/// <summary>What a spell asked for.</summary>
internal enum ControlAction
{
    /// <summary>Goodberry: ten berries into the caster's bags.</summary>
    Goodberry,
    /// <summary>Word of Recall: the countdown ended, jump.</summary>
    Recall,
    /// <summary>Haste began: quicker swings.</summary>
    HasteOn,
    /// <summary>Haste ended.</summary>
    HasteOff,
    /// <summary>Fly began: flight on.</summary>
    FlyOn,
    /// <summary>Fly ended: flight off.</summary>
    FlyOff,
}

/// <summary>A native posts this for the tick thread to handle.</summary>
/// <param name="Action">What was asked.</param>
/// <param name="Who">Whom it is for: the caster, or whoever has the status.</param>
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

    private static Logger? _log;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad: <c>ControlSpells.Register(this);</c> Each one on its own: an
    /// event this game does not produce (a capability that is off) must not take the others with it.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        Subscribe<ControlActionEvent>(OnAction);
        Subscribe<EntityFallEvent>(OnFall);
        Subscribe<PlayerRespawnEvent>(OnRespawn);
        mod.Context.Tick.Pre += CheckFlights;
    }

    private static void Subscribe<T>(Action<T> handler) where T : KilnEvent
    {
        try { Events.On(handler); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {typeof(T).Name} is not available here: {ex.Message}"); }
    }

    // -------------------------------------------------------------------------------------------------- natives -----
    // Each answers true at once and leaves the work to OnAction, a step later.

    /// <summary>Goodberry's effect on the caster.</summary>
    [ImpactNative("GoodberryGive")]
    public static bool GoodberryGive(EntityId caster) => Post(ControlAction.Goodberry, caster);

    /// <summary>The end of Word of Recall's countdown; the status's owner is the target.</summary>
    [ImpactNative("RecallJump")]
    public static bool RecallJump(EntityId target) => Post(ControlAction.Recall, target);

    /// <summary>Haste's status began.</summary>
    [ImpactNative("HasteOn")]
    public static bool HasteOn(EntityId target) => Post(ControlAction.HasteOn, target);

    /// <summary>Haste's status ended.</summary>
    [ImpactNative("HasteOff")]
    public static bool HasteOff(EntityId target) => Post(ControlAction.HasteOff, target);

    /// <summary>Fly's status began.</summary>
    [ImpactNative("FlyOn")]
    public static bool FlyOn(EntityId target) => Post(ControlAction.FlyOn, target);

    /// <summary>Fly's status ended.</summary>
    [ImpactNative("FlyOff")]
    public static bool FlyOff(EntityId target) => Post(ControlAction.FlyOff, target);

    private static bool Post(ControlAction action, EntityId who)
    {
        if (who.IsNone) return false;
        Events.Enqueue(new ControlActionEvent(action, who));
        return true;
    }

    // ------------------------------------------------------------------------------------------------- handlers -----

    /// <summary>The statuses under which a fall does no damage: Feather Fall, Fly itself, and Fly's soft landing.</summary>
    private static readonly string[] FallWards = ["feather-fall-ward", "fly-flight", "fly-landing"];

    private const int GoodberryCount = 10;
    private const double HasteSwing = 1.3;
    private static readonly TimeSpan FlightCheckEvery = TimeSpan.FromSeconds(1);

    // Flight lasts as long as the Fly status does, however long a recast stretches it: FlyOff ends it, and CheckFlights ends one whose
    // status is gone without it. By entity: Kiln ends a player's rule set when they leave, and the check drops what is left.
    private static readonly Dictionary<EntityId, RuleSet> Flights = new();
    // Where each player last respawned this session: Word of Recall's goal. By SteamID64, so a slot's next player is not confused with the last.
    private static readonly Dictionary<ulong, WorldPosition> Woke = new();
    private static HashSet<uint>? _wardIds;
    private static uint _flightId;
    private static TimeSpan _sinceFlightCheck;

    private static void OnAction(ControlActionEvent e)
    {
        try
        {
            switch (e.Action)
            {
                case ControlAction.Goodberry: Goodberry(e.Who); break;
                case ControlAction.Recall: Recall(e.Who); break;
                case ControlAction.HasteOn: Haste(e.Who, true); break;
                case ControlAction.HasteOff: Haste(e.Who, false); break;
                case ControlAction.FlyOn: Fly(e.Who, true); break;
                case ControlAction.FlyOff: Fly(e.Who, false); break;
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {e.Action} for {e.Who}: {ex.Message}");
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

    /// <summary>Remembers where a player respawned, for Word of Recall.</summary>
    private static void OnRespawn(PlayerRespawnEvent e)
    {
        if (FindPlayer(e.Player) is { SteamId: > 0 } player) Woke[player.SteamId] = e.Position;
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

    private static void Goodberry(EntityId caster) => _ = GiveAsync(caster, "goodberry-berry", GoodberryCount);

    private static void Recall(EntityId who)
    {
        var player = FindPlayer(who);
        if (player is { IsDead: true }) return;   // the countdown ended with a death: death stops it
        if (player is not { SteamId: > 0 } || !Woke.TryGetValue(player.SteamId, out var where))
        {
            // Nothing known of where they respawned (a restart wipes it): hand the charge back rather than waste it.
            _log?.Info($"more-spells: Word of Recall for {who}: no respawn place known yet, charge returned");
            _ = GiveAsync(who, "word-of-recall", 1);
            return;
        }
        _ = RecallAsync(who, where);
    }

    private static async Task RecallAsync(EntityId who, WorldPosition where)
    {
        try
        {
            // a respawn place is the game's own landing spot; the ground search still covers a base rebuilt since
            var result = await Teleport.To(who, where, new TeleportOptions { FindGround = true, Checkpoint = true });
            if (result.Moved) return;
            _log?.Info($"more-spells: Word of Recall for {who} did not move them ({result.Reason}), charge returned");
            await GiveAsync(who, "word-of-recall", 1);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Word of Recall for {who}: {ex.Message}");
        }
    }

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

    private static void Fly(EntityId who, bool on)
    {
        if (Flights.Remove(who, out var old)) old.Dispose();
        if (!on) return;
        // Needs "allowCharacterFlight": true in the server's rules.json (off by default) and the flight hooks in the build.
        var flight = Rules.Apply(who, new PlayerRules { CharacterFlight = CharacterFlightMode.Unlimited }, null, "more-spells:fly");
        if (Rules.Of(who).CharacterFlight == CharacterFlightMode.Off)
        {
            flight.Dispose();
            _log?.Info($"more-spells: Fly for {who}: this server does not allow flight, charge returned");
            _ = GiveAsync(who, "fly", 1);
            return;
        }
        Flights[who] = flight;
    }

    /// <summary>Once a second while anyone flies: a flight whose Fly status is gone ends, whether or not its FlyOff came.</summary>
    private static void CheckFlights(in TickInfo tick)
    {
        if (Flights.Count == 0) return;
        _sinceFlightCheck += tick.ClockDeltaTime;
        if (_sinceFlightCheck < FlightCheckEvery) return;
        _sinceFlightCheck = TimeSpan.Zero;
        try
        {
            if (_flightId == 0)
            {
                if (Blocks.Find("fly-flight", ModId) is not { } status) return;
                _flightId = status.Id;
            }
            foreach (var (who, flight) in Flights.ToArray())
            {
                if (flight.Active && Abilities.BuffsOf(who).Any(b => b.Id == _flightId)) continue;
                flight.Dispose();
                Flights.Remove(who);
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: checking flights: {ex.Message}");
        }
    }

    private static Player? FindPlayer(EntityId who)
    {
        try { return Players.Find(who); }
        catch (KilnUnavailableException) { return null; }   // no players service here: Word of Recall then returns its charge
    }

    /// <summary>Gives a block's item (a berry, a spell's charge back) with the game's "+N" popup.</summary>
    private static async Task GiveAsync(EntityId who, string block, int count)
    {
        try
        {
            if (Blocks.Find(block, ModId) is not { } item) return;
            var result = await Items.Give(who, item.GameName, count, null, GiveOptions.Notify);
            if (!result.Ok) _log?.Warn($"more-spells: giving {count} {block} to {who}: {result.Reason}");
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: giving {count} {block} to {who}: {ex.Message}");
        }
    }
}
