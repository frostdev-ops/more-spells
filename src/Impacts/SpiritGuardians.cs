// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace MoreSpells;

// One orbit per visible player. The status owns damage and healing even when VFX are unavailable.
internal sealed class SpiritGuardians
{
    private static readonly VfxId Spirit = VfxId.Named("more-spells", "spirit-sentinel");
    private readonly VfxHandle[] _wings = new VfxHandle[3];
    private readonly bool _moving = Vfx.MoveAvailable;
    private ulong _lastMove;

    internal static Vector3 OffsetAt(int i, double seconds)
    {
        var phase = i * Math.Tau / 3;
        var angle = seconds * Math.Tau / 7 + phase;
        return new((float)(3.25 * Math.Cos(angle)), (float)(1.18 + 0.3 * Math.Sin(seconds * 2.5 + phase)),
            (float)(3.25 * Math.Sin(angle)));
    }

    private static WorldPosition At(WorldPosition feet, Vector3 p) => new(feet.X + p.X, feet.Y + p.Y, feet.Z + p.Z);

    internal void Start(EntityId who, ulong clock, TimeSpan lifetime)
    {
        var feet = World.Position(who);
        for (var i = 0; i < _wings.Length; ++i)
        {
            var offset = OffsetAt(i, clock / 60.0);
            _wings[i] = _moving && feet is { } at ? Vfx.PlayAt(Spirit, At(at, offset), lifetime: lifetime)
                : Vfx.PlayOn(Spirit, who, Slot.Root, new Offset(offset), lifetime: lifetime);
        }
    }

    internal bool Advance(EntityId who, ulong clock)
    {
        // One move per figure per two 60 Hz game ticks at most. Keep the same phase across renewals.
        if (!_moving || clock - _lastMove < 2) return true;
        if (World.Position(who) is not { } feet) return false;
        _lastMove = clock;
        for (var i = 0; i < _wings.Length; ++i)
        {
            var result = Vfx.Move(_wings[i], At(feet, OffsetAt(i, clock / 60.0)));
            if (result is not (VfxMoveResult.Moved or VfxMoveResult.Sent)) return false;
        }
        return true;
    }

    internal void Stop()
    {
        foreach (var wing in _wings)
            if (!wing.IsNone) Vfx.Stop(wing, immediate: true);
    }
}
