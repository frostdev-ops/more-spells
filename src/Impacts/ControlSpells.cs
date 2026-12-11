// SPDX-License-Identifier: MIT
// What the conjuration and transmutation spells do that blocks can't say. Their blocks name these natives with "run".
//
// A native runs inside the effect program: no tick-thread API there. So each one only posts a ControlActionEvent (Events.Enqueue is for any
// thread), and the handlers below do the work on the tick thread. The handlers are static, so the mod must subscribe them once:
//     ControlSpells.Register(this);   // in MoreSpellsMod.OnLoad
using Kiln;

namespace MoreSpells;

/// <summary>What a spell asked for.</summary>
public enum ControlAction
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
public sealed class ControlActionEvent(ControlAction Action, EntityId Who) : KilnEvent
{
    /// <summary>What was asked.</summary>
    public ControlAction Action { get; } = Action;
    /// <summary>Whom it is for.</summary>
    public EntityId Who { get; } = Who;
}

/// <summary>The natives and the handlers of the conjuration and transmutation spells.</summary>
public static class ControlSpells
{
    private const string Mod = "more-spells";

    private static Logger? _log;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad: <c>ControlSpells.Register(this);</c> Each one on its own: an
    /// event this game does not produce (a capability that is off) must not take the others with it.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        Subscribe<ControlActionEvent>(OnAction);
        Subscribe<EntityFallEvent>(OnFall);
        Subscribe<PlayerRespawnEvent>(OnRespawn);
    }

    private static void Subscribe<T>(Action<T> handler) where T : KilnEvent
    {
        try { Events.On(handler); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {typeof(T).Name} is not available here: {ex.Message}"); }
    }

    // -------------------------------------------------------------------------------------------------- natives -----
    // Each answers true at once and leaves the work to OnAction, a step later.

    /// <summary>Goodberry's onCast effect.</summary>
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

    /// <summary>The block names of the buffs that cancel a fall: Feather Fall, and Fly's last ten seconds.</summary>
    private static readonly string[] FallWards = ["feather-fall-ward", "fly-landing"];

    private const int GoodberryCount = 10;
    private const double HasteSwing = 1.3;
    /// <summary>Fly's rule outlasts the status by a second: the status ends it first, by FlyOff.</summary>
    private static readonly TimeSpan FlyRuleTime = TimeSpan.FromSeconds(31);

    private static readonly Dictionary<EntityId, IDisposable> Flights = new();
    // Where each player last woke (their last respawn this session): Word of Recall's goal. By SteamID64, so a slot's next player is not confused with the last.
    private static readonly Dictionary<ulong, WorldPosition> Woke = new();
    private static HashSet<uint>? _wardIds;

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

    /// <summary>Feather Fall and Fly's landing: a fall that finds the buff on the player does no damage.</summary>
    private static void OnFall(EntityFallEvent e)
    {
        if (!e.IsPlayer || e.Canceled) return;
        try
        {
            if (HasWard(e.Entity)) e.Cancel();
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: reading the fall ward of {e.Entity}: {ex.Message}");
        }
    }

    /// <summary>Remembers where a player woke, for Word of Recall.</summary>
    private static void OnRespawn(PlayerRespawnEvent e)
    {
        try
        {
            var player = Players.Find(e.Player);
            if (player is { SteamId: > 0 }) Woke[player.SteamId] = e.Position;
        }
        catch (KilnUnavailableException) { }   // no players service here: Word of Recall then returns its charge
    }

    private static bool HasWard(EntityId entity)
    {
        if (_wardIds == null)
        {
            var ids = new HashSet<uint>();
            foreach (var name in FallWards)
                if (Blocks.Find(name, Mod) is { } block) ids.Add(block.Id);
            if (ids.Count == 0) return false;   // not defined yet: look again at the next fall
            _wardIds = ids;
        }
        foreach (var buff in Abilities.BuffsOf(entity))
            if (_wardIds.Contains(buff.Id)) return true;
        return false;
    }

    private static void Goodberry(EntityId caster)
    {
        var berry = Blocks.Find("goodberry-berry", Mod);
        if (berry == null) return;
        _ = GiveAsync(caster, berry.GameName, GoodberryCount);
    }

    private static async Task GiveAsync(EntityId who, string item, int count)
    {
        var result = await Items.Give(who, item, count);
        if (result.Status != ItemsStatus.Done) _log?.Warn($"more-spells: giving {count} {item} to {who}: {result.Status}");
    }

    private static void Recall(EntityId who)
    {
        Player? player = null;
        try { player = Players.Find(who); }
        catch (KilnUnavailableException) { }
        if (player is not { SteamId: > 0 } || !Woke.TryGetValue(player.SteamId, out var where))
        {
            // Nothing known of where they woke (a restart wipes it): hand the charge back rather than waste it.
            if (Blocks.Find("word-of-recall", Mod) is { } spell) _ = GiveAsync(who, spell.GameName, 1);
            _log?.Info($"more-spells: Word of Recall for {who}: no wake-up place known yet, charge returned");
            return;
        }
        _ = Teleport.To(who, where, new TeleportOptions { FindGround = true });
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
        // Needs "allowCharacterFlight": true in the server's rules.json (off by default) and a Kiln client.
        Flights[who] = Rules.Apply(who, new PlayerRules { CharacterFlight = CharacterFlightMode.Unlimited }, FlyRuleTime, "more-spells:fly");
    }
}
