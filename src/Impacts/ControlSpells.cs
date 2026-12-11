// SPDX-License-Identifier: MIT
// What the conjuration and transmutation spells do that blocks can't say. Four things are left of it:
//   - Word of Recall's countdown end: the block's status counts the 5 s, and only a countdown that RAN OUT jumps (a death or a cure that ends it
//     early does not), and only to a respawn point that is known; otherwise the charge comes back. The jump itself is the block's own
//     teleport to the respawn point (blocks/conjuration.json: word-of-recall-jump).
//   - Fly's flight, which follows its status through the buff events: on when the status is gained, off when it ends however it ends.
//   - Haste's swing speed (two natives named by the blocks with "run").
//   - The fall rule behind Feather Fall and Fly.
// The mod subscribes the handlers once:
//     ControlSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads, ends its rule sets and action speeds, and a reload starts these statics afresh (the mod's
// own load context).
//
// A native runs inside the effect program: no tick-thread API there. So each one only posts a ControlActionEvent (Events.Enqueue is for any
// thread), and the handler does the work on the tick thread. A status's onExpire is its program's shutdown: it runs however the status ends.
using Kiln;

namespace MoreSpells;

/// <summary>What a spell asked for.</summary>
internal enum ControlAction
{
    /// <summary>Haste began: quicker swings.</summary>
    HasteOn,
    /// <summary>Haste ended.</summary>
    HasteOff,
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

    private static Logger? _log;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad: <c>ControlSpells.Register(this);</c> Each one on its own: an
    /// event this game does not produce (a capability that is off) must not take the others with it.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        Subscribe<ControlActionEvent>(OnAction);
        Subscribe<EntityFallEvent>(OnFall);
        Subscribe<BuffGainedEvent>(OnBuffGained);
        Subscribe<BuffEndedEvent>(OnBuffEnded);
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
    private static uint _flightId, _channelId, _jumpId;

    private static void OnAction(ControlActionEvent e)
    {
        try
        {
            switch (e.Action)
            {
                case ControlAction.HasteOn: Haste(e.Who, true); break;
                case ControlAction.HasteOff: Haste(e.Who, false); break;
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

    /// <summary>Fly's status was gained: the flight rule goes on.</summary>
    private static void OnBuffGained(BuffGainedEvent e)
    {
        try
        {
            if (e.Buff.Value != IdOf("fly-flight", ref _flightId)) return;
            Fly(e.Target, true);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Fly gained on {e.Target}: {ex.Message}");
        }
    }

    /// <summary>Fly's status ended, however: the flight rule goes off. Word of Recall's countdown ended: it jumps when it ran out.</summary>
    private static void OnBuffEnded(BuffEndedEvent e)
    {
        try
        {
            var buff = e.Buff.Value;
            if (buff == IdOf("fly-flight", ref _flightId)) Fly(e.Target, false);
            else if (buff == IdOf("word-of-recall-channel", ref _channelId) && e.Reason == BuffEndReason.Expired) Recall(e.Target);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {e.Buff} ended on {e.Target}: {ex.Message}");
        }
    }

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
    /// is checked here). With no respawn point known the charge comes back; otherwise the jump status goes on and its own teleport does the rest.</summary>
    private static void Recall(EntityId who)
    {
        var player = FindPlayer(who);
        if (player is not { InGame: true } || player.IsDead) return;
        RespawnPoint? home;
        try { home = Players.RespawnPointOf(who); }
        catch (KilnUnavailableException) { home = null; }
        if (home is null)
        {
            _log?.Info($"more-spells: Word of Recall for {who}: no respawn point known, charge returned");
            _ = GiveAsync(who, "word-of-recall", 1);
            return;
        }
        if (IdOf("word-of-recall-jump", ref _jumpId) == 0)
        {
            _log?.Warn("more-spells: Word of Recall: the jump status is not defined, charge returned");
            _ = GiveAsync(who, "word-of-recall", 1);
            return;
        }
        _ = ApplyJumpAsync(who);
    }

    private static async Task ApplyJumpAsync(EntityId who)
    {
        try
        {
            await Abilities.ApplyBuffById(who, _jumpId, JumpStatusLength);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Word of Recall for {who}: the jump did not start ({ex.Message}), charge returned");
            await GiveAsync(who, "word-of-recall", 1);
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

    private static void Fly(EntityId who, bool on)
    {
        if (Flights.Remove(who, out var old)) old.Dispose();
        if (!on) return;
        // Needs "allowCharacterFlight": true in the server's rules.json (off by default) and the flight hooks in the build.
        var flight = Rules.Apply(who, new PlayerRules { CharacterFlight = CharacterFlightMode.Unlimited }, null, "more-spells:fly");
        if (Rules.Of(who).CharacterFlight == CharacterFlightMode.Off)
        {
            flight.Dispose();
            _log?.Info($"more-spells: Fly for {who}: this server does not allow flight, status taken back, charge returned");
            _ = Abilities.RemoveBuff(who, _flightId);
            _ = GiveAsync(who, "fly", 1);
            return;
        }
        Flights[who] = flight;
    }

    private static Player? FindPlayer(EntityId who)
    {
        try { return Players.Find(who); }
        catch (KilnUnavailableException) { return null; }   // no players service here: Word of Recall then does nothing
    }

    /// <summary>Gives a block's item (a spell's charge back) with the game's "+N" popup.</summary>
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
