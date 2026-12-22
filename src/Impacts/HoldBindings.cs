// SPDX-License-Identifier: MIT
// A single PlayOn follows the captive and is independent of the ground seal.
using Kiln;

namespace MoreSpells;

/// <summary>Posted by Hold Person's status natives: the hold on <see cref="Who"/> began (<see cref="On"/>) or ended.</summary>
/// <param name="Who">Whoever is held.</param>
/// <param name="On">True as the hold starts, false as it ends.</param>
public sealed class HoldBindingEvent(EntityId Who, bool On) : KilnEvent
{
    /// <summary>Whoever is held.</summary>
    public EntityId Who { get; } = Who;
    /// <summary>True as the hold starts, false as it ends.</summary>
    public bool On { get; } = On;
}

/// <summary>Tethers the crossed bands of Hold Person for the life of the status.</summary>
public static class HoldBindings
{
    private const string Mod = "more-spells";

    private static readonly VfxId Bonds = VfxId.Named(Mod, "hold-bonds");
    internal const int MaxSeconds = 6;

    private static Logger? _log;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly Dictionary<EntityId, (VfxHandle Handle, long Since)> Active = new();
    private static bool _failSaid;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad (tick thread): <c>HoldBindings.Register(this);</c> A second call
    /// replaces the first, so no handler runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        Active.Clear();
        _failSaid = false;
        Subscribe<HoldBindingEvent>(OnHold);
        Subscribe<EntityDeathEvent>(e => Active.Remove(e.Victim));   // the attachment dies with its holder
    }

    private static void Subscribe<T>(Action<T> handler) where T : KilnEvent
    {
        try { Subscriptions.Add(Events.On(handler)); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {typeof(T).Name} is not available here: {ex.Message}"); }
    }

    // ------------------------------------------------------------------------------------------------- the status's natives -----
    // A native runs inside the effect program: no tick-thread API there, so each only posts.

    /// <summary>The "hold-person-held" status began; its owner is the target.</summary>
    [ImpactNative("HoldPersonOn")]
    public static bool HoldPersonOn(EntityId target) => Post(target, true);

    /// <summary>The "hold-person-held" status ended: its seconds ran out, or it was taken off.</summary>
    [ImpactNative("HoldPersonOff")]
    public static bool HoldPersonOff(EntityId target) => Post(target, false);

    private static bool Post(EntityId who, bool on)
    {
        if (who.IsNone) return false;
        Events.Enqueue(new HoldBindingEvent(who, on));
        return true;
    }

    private static void OnHold(HoldBindingEvent e)
    {
        try
        {
            if (e.On) Encase(e.Who);
            else Release(e.Who);
        }
        catch (Exception ex)
        {
            if (_failSaid) return;
            _failSaid = true;
            _log?.Warn($"more-spells: Hold Person's bindings could not be drawn: {ex.Message}");
        }
    }

    /// <summary>Hold Person with its new look: the status block carries what is worn, so nothing is tied on from here.</summary>
    internal static bool Worn(LookData looks) => looks.Spells.TryGetValue("hold-person", out var look) && !look.Keep.Contains("hold-bonds");

    private static void Encase(EntityId who)
    {
        if (Worn(LookData.Mine)) return;
        var now = Environment.TickCount64;
        if (Active.TryGetValue(who, out var play))
        {
            if (now - play.Since < (MaxSeconds - 4) * 1000L) return;
            Release(who);
        }
        if (!Vfx.Available) return;
        var handle = Vfx.PlayOn(Bonds, who, Slot.Root, new Offset(new System.Numerics.Vector3(0, 1, 0)),
            lifetime: TimeSpan.FromSeconds(MaxSeconds));
        if (!handle.IsNone) Active[who] = (handle, now);
    }

    private static void Release(EntityId who)
    {
        if (Active.Remove(who, out var play)) Vfx.Stop(play.Handle, immediate: true);
    }
}
