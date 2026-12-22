// SPDX-License-Identifier: MIT
// Resurrection (0.3.0, blocks/healing.json): raises a downed ally with Kiln's Players.Revive (Kiln 0.2.0-dev.33.23), the game's own revive
// with no hold: half their maximum health, and the caster's Shroud time, body heat and oxygen, as when a friend finishes holding revive.
// Then Second Wind ("resurrection-second-wind": half damage for 6 s) on each one raised.
//
// Why code and not the blocks' "revives" effect: the spell raises the NEAREST downed ally (an area "revives" raises all in range), puts Second
// Wind on the ones raised (an effect's other parts never reach a downed player), and with nobody in reach says why in chat and gives the ammo
// version's charge back, like Fly and Word of Recall (ControlSpells: the refusal line, the give-back, and which version was cast).
//
// The native runs inside the effect program, where no tick-thread API is allowed: it reads the Eternal's signature (Mass Revival, code 16) at
// once, so a spell swapped after the release can't change it, and posts a ResurrectionEvent. The handler does the rest on the tick thread.
// The mod subscribes it once:
//     Resurrection.Register(this);   // in MoreSpellsMod.OnLoad
using Kiln;

namespace MoreSpells;

/// <summary>A Resurrection was cast: the tick thread finds whom it raises.</summary>
/// <param name="Caster">Who cast it.</param>
/// <param name="Mass">Mass Revival was in force at the cast: every downed ally in reach, not only the nearest.</param>
internal sealed class ResurrectionEvent(EntityId Caster, bool Mass) : KilnEvent
{
    /// <summary>Who cast it.</summary>
    public EntityId Caster { get; } = Caster;
    /// <summary>Every downed ally in reach (Mass Revival), not only the nearest.</summary>
    public bool Mass { get; } = Mass;
}

/// <summary>Resurrection's native and handler.</summary>
public static class Resurrection
{
    private const string Mod = "more-spells";
    internal const string Name = "Resurrection";
    /// <summary>The status each raised ally gets (blocks/healing.json).</summary>
    internal const string SecondWind = "resurrection-second-wind";

    /// <summary>How far from the caster a downed ally can be, in metres: the "30 m" of the spell's texts.</summary>
    public const double Reach = 30;
    /// <summary>The share of their maximum health a raised ally gets back: the "half" of the texts.</summary>
    public const float HealthShare = 0.5f;
    /// <summary>Mass Revival raises at most this many at once (Enshrouded worlds hold 16 players; 8 is more than any fight downs at once).</summary>
    public const int MassMost = 8;

    // Why nobody was raised: keys of i18n/en.json, said in each caster's language (src/Texts.cs).
    internal const string NoneInReachText = "chat/raise-none";
    internal const string UnavailableText = "chat/raise-unavailable";
    internal const string AlreadyUpText = "chat/raise-already-up";
    internal const string FailedText = "chat/raise-failed";

    private static Logger? _log;
    private static IDisposable? _subscription;

    /// <summary>Subscribes the handler. Call once from the mod's OnLoad: <c>Resurrection.Register(this);</c> A second call replaces the first.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _subscription?.Dispose();
        _subscription = null;
        _secondWind = Guid.Empty;
        try { _subscription = Events.On<ResurrectionEvent>(OnCast); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: Resurrection is off here: {ex.Message}"); }
    }

    /// <summary>Resurrection's effect on its caster. Reads Mass Revival now and leaves the work to the tick thread, a step later.</summary>
    [ImpactNative("Resurrect")]
    public static bool Resurrect(EntityId caster)
    {
        if (caster.IsNone) return false;
        Events.Enqueue(new ResurrectionEvent(caster, SupportSpells.InForce(SupportSpells.SignatureOf(caster), SupportSpells.MassRevivalCode)));
        return true;
    }

    /// <summary>Whom a cast raises, from the downed allies and their distances to the caster: the nearest within <see cref="Reach"/>, or with
    /// <paramref name="mass"/> all of them within it, nearest first, at most <see cref="MassMost"/>. Empty when none is in reach. Pure.</summary>
    internal static IReadOnlyList<EntityId> Pick(IEnumerable<(EntityId Player, double Distance)> downed, bool mass) =>
        downed.Where(d => !d.Player.IsNone && double.IsFinite(d.Distance) && d.Distance <= Reach)
              .OrderBy(d => d.Distance)
              .Take(mass ? MassMost : 1)
              .Select(d => d.Player)
              .ToList();

    /// <summary>The straight-line distance between two points, in metres. Pure.</summary>
    internal static double Distance(WorldPosition a, WorldPosition b)
    {
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }

    private static Guid _secondWind;

    // Tick thread. The cast note is taken first, whatever happens next, so a later cast never finds an old one.
    private static void OnCast(ResurrectionEvent e)
    {
        var ammo = ControlSpells.TakeAmmoCast(e.Caster, ControlSpells.Raise);
        try
        {
            if (World.Position(e.Caster) is not { } from) return;   // the caster is gone: nobody to tell or give back to
            var downed = new List<(EntityId, double)>();
            foreach (var p in Players.All)
            {
                if (p.Entity == e.Caster || !p.InGame || !Players.IsDowned(p.Entity)) continue;
                if (World.Position(p.Entity) is { } at) downed.Add((p.Entity, Distance(from, at)));
            }
            var targets = Pick(downed, e.Mass);
            if (targets.Count == 0)
            {
                Refuse(e.Caster, NoneInReachText, ammo);
                return;
            }
            // Each revive starts on its own: one that can't start never refunds the ones already on their way (a partial Mass Revival).
            var raising = new List<(EntityId Player, Task<PlayerReviveResult> Revive)>(targets.Count);
            foreach (var t in targets)
            {
                try { raising.Add((t, Players.Revive(t, HealthShare, e.Caster))); }
                catch (Exception ex)
                {
                    _log?.Info($"more-spells: Resurrection for {e.Caster} on {t}: {ex.Message}");
                }
            }
            if (raising.Count > 0) _ = FinishAsync(e.Caster, raising, ammo);
            else Refuse(e.Caster, UnavailableText, ammo);
        }
        catch (KilnUnavailableException ex)
        {
            _log?.Info($"more-spells: Resurrection for {e.Caster}: {ex.Message}");
            Refuse(e.Caster, UnavailableText, ammo);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Resurrection for {e.Caster}: {ex.Message}");
            Refuse(e.Caster, UnavailableText, ammo);
        }
    }

    // The revives answer about two steps later. A plain await from tick-thread code comes back on the tick thread (the mod's context).
    // Nobody raised: the charge comes back once, with the reason. An ally still downed means the revive itself failed, not that they got up.
    private static async Task FinishAsync(EntityId caster, List<(EntityId Player, Task<PlayerReviveResult> Revive)> raising, bool ammo)
    {
        var raised = 0;
        var stillDown = false;
        foreach (var (player, task) in raising)
        {
            PlayerReviveResult result;
            try { result = await task; }
            catch (Exception ex)
            {
                _log?.Warn($"more-spells: Resurrection for {caster} on {player}: {ex.Message}");
                stillDown |= StillDowned(player);
                continue;
            }
            if (!result.Ok)
            {
                _log?.Info($"more-spells: Resurrection for {caster}: {result}");
                stillDown |= StillDowned(player);
                continue;
            }
            raised++;
            if (LookGame.Spell("resurrection") is { } look) LookGame.Show?.Raised(look, caster, result.Player);
            SpellSounds.MomentOn("resurrection", "hit", caster, result.Player);
            await GiveSecondWindAsync(caster, result.Player);
        }
        if (raised == 0) Refuse(caster, stillDown ? FailedText : AlreadyUpText, ammo);
    }

    private static bool StillDowned(EntityId player)
    {
        try { return Players.IsDowned(player); }
        catch (Exception) { return false; }   // can't tell: say they got up, the likelier reason
    }

    private static async Task GiveSecondWindAsync(EntityId caster, EntityId player)
    {
        try
        {
            if (_secondWind == Guid.Empty) _secondWind = Blocks.Find(SecondWind, Mod)?.Guid ?? Guid.Empty;
            if (_secondWind == Guid.Empty) return;
            await Abilities.ApplyBuff(player, _secondWind, null, caster);
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: Second Wind on {player}: {ex.Message}");
        }
    }

    private static void Refuse(EntityId caster, string why, bool ammo)
    {
        ControlSpells.TellRefusal(caster, ControlSpells.Raise, Name, why, ammo);
        if (ammo) _ = ControlSpells.GiveRaiseBackAsync(caster);
    }
}
