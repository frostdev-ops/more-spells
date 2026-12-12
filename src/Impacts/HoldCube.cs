// SPDX-License-Identifier: MIT
// Hold Person's crystal cube: the held one is sealed in a solid cube of red crystal, 2.2 m on a side, standing on the ground around them.
//
// Kiln's particles are flat cards, and a card that doesn't face the camera lies in its effect's own XY plane, turned with the effect. So the
// cube is five effects of one card each ("hold-cube-face" in blocks/looks.json): the four sides and the top, each played on the held one's
// root with its own offset (Vfx.PlayOn's Offset: where, in the root's axes, and its own rotation). A camera-facing card can't do this: it
// would cut through the body, and the half of the body in front of it would draw over the crystal. The cards are opaque, so what is inside
// is hidden.
//
// The status "hold-person-held" (blocks/transmutation.json) runs HoldPersonOn as it starts and HoldPersonOff as it ends; each only posts a
// HoldCubeEvent, and the faces are put up and taken down on the tick thread. A hold refreshed while its cube stands keeps it; a cube is
// never kept past 6 s (the faces' own lifetime too), so one whose end was missed goes anyway. The hold's glints and red light are the
// status's own look. A look only: where VFX can't play, the hold holds the same, with one log line.
//
// The handlers are static, so the mod must register this class once:
//     HoldCube.Register(this);   // in MoreSpellsMod.OnLoad
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Posted by Hold Person's status natives: the hold on <see cref="Who"/> began (<see cref="On"/>) or ended.</summary>
/// <param name="Who">Whoever is held.</param>
/// <param name="On">True as the hold starts, false as it ends.</param>
public sealed class HoldCubeEvent(EntityId Who, bool On) : KilnEvent
{
    /// <summary>Whoever is held.</summary>
    public EntityId Who { get; } = Who;
    /// <summary>True as the hold starts, false as it ends.</summary>
    public bool On { get; } = On;
}

/// <summary>Puts Hold Person's crystal cube up around the held one and takes it down when the hold ends.</summary>
public static class HoldCube
{
    private const string Mod = "more-spells";

    /// <summary>One face of the cube, a Kiln VFX block of this mod.</summary>
    internal static readonly VfxId Face = VfxId.Named(Mod, "hold-cube-face");

    /// <summary>The cube's side in metres: the face card's <c>size</c> in blocks/looks.json, which this must equal.</summary>
    public const float Side = 2.2f;

    /// <summary>The longest a cube stands, in seconds: past any hold of this mod (4 s), and the face card's lifetime.</summary>
    public const int MaxSeconds = 6;

    private static Logger? _log;
    private static readonly List<IDisposable> Subscriptions = [];
    // Tick thread only: each held one's faces, and when they went up (Environment.TickCount64).
    private static readonly Dictionary<EntityId, (VfxHandle[] Faces, long Since)> Cubes = new();
    private static bool _failSaid;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad (tick thread): <c>HoldCube.Register(this);</c> A second call
    /// replaces the first, so no handler runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        Cubes.Clear();
        _failSaid = false;
        Subscribe<HoldCubeEvent>(OnHold);
        Subscribe<EntityDeathEvent>(e => Cubes.Remove(e.Victim));   // its faces end with it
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
        Events.Enqueue(new HoldCubeEvent(who, on));
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------ the cube -----

    /// <summary>The cube's five faces as offsets from the held one's root (its feet), in the root's axes: where each face card's middle
    /// goes and how it is turned. A face card lies in its effect's XY plane, so the front and back stay as they are, the two sides turn a
    /// quarter about up, and the top tips a quarter about x to lie flat. The cube stands on the ground: its middle is half a side up.</summary>
    internal static IReadOnlyList<Offset> Faces()
    {
        const float h = Side / 2;
        var side = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var flat = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        return
        [
            new(new Vector3(0, h, h), default, Quaternion.Identity),
            new(new Vector3(0, h, -h), default, Quaternion.Identity),
            new(new Vector3(h, h, 0), default, side),
            new(new Vector3(-h, h, 0), default, side),
            new(new Vector3(0, Side, 0), default, flat),
        ];
    }

    private static void OnHold(HoldCubeEvent e)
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
            _log?.Warn($"more-spells: Hold Person's crystal can't be shown (the hold holds the same): {ex.Message}");
        }
    }

    private static void Encase(EntityId who)
    {
        var now = Environment.TickCount64;
        if (Cubes.TryGetValue(who, out var cube))
        {
            // a hold refreshed while its cube stands: keep it while it has time left, else put up a fresh one
            if (now - cube.Since < (MaxSeconds - 4) * 1000L) return;
            Release(who);
        }
        if (!Vfx.Available) return;
        var faces = Faces().Select(o => Vfx.PlayOn(Face, who, Slot.Root, o, lifetime: TimeSpan.FromSeconds(MaxSeconds))).ToArray();
        Cubes[who] = (faces, now);
    }

    private static void Release(EntityId who)
    {
        if (!Cubes.Remove(who, out var cube)) return;
        foreach (var face in cube.Faces)
            if (!face.IsNone) Vfx.Stop(face, immediate: true);
    }
}
