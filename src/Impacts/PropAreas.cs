// SPDX-License-Identifier: MIT
// What the area of a spell does to the things of the world (crates, doors, furniture), read from the spell's own block: the shape, how often
// it hits and the wood, stone and metal damage. Only numbers here, nothing of the game: PropBreaking.cs does the work.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>One hit's damage to things. Creatures take none of it.</summary>
internal readonly record struct PropDamage(int Wood, int Stone, int Metal)
{
    internal bool None => Wood <= 0 && Stone <= 0 && Metal <= 0;

    /// <summary>Times an Eternal's factor, rounded as Kiln rounds a block's.</summary>
    internal PropDamage Times(double factor) => new((int)Math.Round(Wood * factor), (int)Math.Round(Stone * factor), (int)Math.Round(Metal * factor));

    internal DamageSetup Setup => new() { Wood = Wood, Stone = Stone, Metal = Metal };

    public static PropDamage operator +(PropDamage a, PropDamage b) => new(a.Wood + b.Wood, a.Stone + b.Stone, a.Metal + b.Metal);
}

internal enum PropShape { Ball, Ring, Cone, Wall }

/// <summary>The area of one spell, or of its Eternal version.</summary>
internal sealed record PropArea
{
    /// <summary>A thing is as wide as this around its origin, in metres, and <see cref="Tall"/> high: the game gives no size of it.</summary>
    internal const float Wide = 0.75f, Tall = 1f;

    /// <summary>The bodies of the feelers in content/core.json, in metres.</summary>
    internal static readonly int[] Feelers = [4, 7, 11, 19, 36];

    /// <summary>A walking area looks again before it has walked out of what its feeler reached: at least this far, in metres.</summary>
    private const float Stride = 2f;

    internal required string Spell { get; init; }
    internal PropShape Shape { get; init; }
    /// <summary>A ball's and a ring's radius, a cone's reach, in metres.</summary>
    internal float Radius { get; init; }
    /// <summary>A ring's hole.</summary>
    internal float Inner { get; init; }
    /// <summary>A cone's whole angle in degrees.</summary>
    internal float Angle { get; init; }
    /// <summary>A wall's from side to side, and through it. It is a line that runs <c>across</c>; the area spells have no other line.</summary>
    internal float Length { get; init; }
    internal float Width { get; init; }
    /// <summary>It moves: with its caster, or by itself.</summary>
    internal bool Walks { get; init; }
    /// <summary>How long it hits, and how often. 0: once.</summary>
    internal double Seconds { get; init; }
    internal double TickEvery { get; init; } = 1;
    /// <summary>What it does as it appears, on top of its first <see cref="Each"/>.</summary>
    internal PropDamage First { get; init; }
    internal PropDamage Each { get; init; }
    /// <summary>It strikes one thing at a time, any of them, as Call Lightning does with creatures.</summary>
    internal bool Strikes { get; init; }
    /// <summary>The most things one hit reaches, the nearest first.</summary>
    internal int Most { get; init; } = 64;

    /// <summary>How often it hits: Kiln's zones hit as they appear and then every <see cref="TickEvery"/> until their time is over.</summary>
    internal int Hits => Seconds <= 0 || TickEvery <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(Seconds / TickEvery - 1e-6));

    internal PropDamage At(int hit) => hit == 0 ? First + Each : Each;

    /// <summary>The middle of the ball that holds all of it.</summary>
    internal WorldPosition Middle(WorldPosition at, Vector3 way) =>
        Shape == PropShape.Cone ? new(at.X + way.X * ConeMiddle, at.Y + way.Y * ConeMiddle, at.Z + way.Z * ConeMiddle) : at;

    private float ConeMiddle => Radius / (2 * MathF.Cos(HalfAngle));
    private float HalfAngle => Math.Clamp(Angle / 2, 1, 45) * MathF.PI / 180;

    /// <summary>The ball that holds all of it, things' own width included.</summary>
    internal float Around => Wide + Shape switch
    {
        PropShape.Cone => ConeMiddle,
        PropShape.Wall => MathF.Sqrt(Length * Length + Width * Width) / 2,
        _ => Radius,
    };

    /// <summary>The smallest feeler that holds it, with room to walk in for one that walks. The largest when none does.</summary>
    internal int Feeler
    {
        get
        {
            var need = Around + (Walks ? Stride : 0);
            foreach (var size in Feelers) if (size >= need) return size;
            return Feelers[^1];
        }
    }

    /// <summary>How far a walking one gets before it has to look again.</summary>
    internal float Room => Math.Max(0.5f, (Feeler - Around) / 2);

    /// <summary>Whether it reaches a thing that stands at <paramref name="thing"/>.</summary>
    /// <param name="at">Where it is: a zone's place, a cone's tip.</param>
    /// <param name="way">Where it faces: a unit vector.</param>
    /// <param name="thing">The thing's origin, which is at its foot.</param>
    internal bool Reaches(WorldPosition at, Vector3 way, WorldPosition thing)
    {
        // from the area to the nearest part of the thing's height
        float x = (float)(thing.X - at.X), z = (float)(thing.Z - at.Z), low = (float)(thing.Y - at.Y), y = low > 0 ? low : Math.Min(0, low + Tall);
        var to = new Vector3(x, y, z);
        var far = to.Length();
        switch (Shape)
        {
            case PropShape.Ring:
                return far <= Radius + Wide && MathF.Sqrt(x * x + z * z) >= Inner - Wide;
            case PropShape.Cone:
                if (far > Radius + Wide) return false;
                if (far <= Wide) return true;
                var off = MathF.Acos(Math.Clamp(Vector3.Dot(to / far, way), -1, 1));
                return off <= Math.Clamp(Angle, 0, 360) * MathF.PI / 360 + MathF.Asin(Wide / far);
            case PropShape.Wall:
                var front = way with { Y = 0 };
                front = front.LengthSquared() > 1e-6f ? Vector3.Normalize(front) : Vector3.UnitZ;
                var through = MathF.Abs(x * front.X + z * front.Z);
                var along = MathF.Abs(x * front.Z - z * front.X);
                // it follows the ground: the farther from its middle, the higher or lower it may stand
                return through <= Width / 2 + Wide && along <= Length / 2 + Wide && MathF.Abs(y) <= 1.5f + 0.6f * along;
            default:
                return far <= Radius + Wide;
        }
    }

    /// <summary>The area a spell's block draws, or null when none of its hits can hurt a thing.</summary>
    /// <param name="spell">The block's name.</param>
    /// <param name="delivery">The spell's delivery.</param>
    /// <param name="eternal">The Eternal version's changes, or null for the plain spell. No Eternal changes a shape or a time.</param>
    internal static PropArea? Of(string spell, IDeliveryBlock? delivery, EternalSpell? eternal)
    {
        PropArea? area = delivery switch
        {
            ZoneBlock z => new()
            {
                Spell = spell,
                Shape = z.Shape switch { AreaShape.Ring => PropShape.Ring, AreaShape.Line => PropShape.Wall, _ => PropShape.Ball },
                Radius = z.Radius, Inner = z.Inner, Length = z.Length, Width = z.Width,
                Walks = z.FollowsCaster || z.Moves != null,
                Seconds = z.Seconds, TickEvery = z.TickEvery,
                Strikes = spell == "call-lightning",
                First = Sum(z.OnStart), Each = Sum(z.Effects),
            },
            AroundBlock a => new() { Spell = spell, Radius = a.Radius, Each = Sum(a.Effects) },
            ConeBlock c => new() { Spell = spell, Shape = PropShape.Cone, Radius = c.Range, Angle = c.Angle, Each = Sum(c.Effects) },
            // a bolt that bursts: the burst. What the bolt itself strikes is the game's own hit.
            ProjectileBlock p when p.OnImpact?.Select(e => e.Inline?.Area).FirstOrDefault(a => a != null && !Sum(a.Effects).None) is { } burst =>
                new() { Spell = spell, Radius = burst.Radius, Each = Sum(burst.Effects) },
            _ => null,
        };
        if (area == null) return null;
        // the Eternal's own kinds take the place of the main hit, a zone's opening one when it has one; a factor counts for every hit
        if (eternal?.Damage?.Kinds is { } kinds)
            area = area.First.None ? area with { Each = Of(kinds) } : area with { First = Of(kinds) };
        else if (eternal?.Damage?.Mul is { } mul)
            area = area with { First = area.First.Times(mul), Each = area.Each.Times(mul) };
        return area.First.None && area.Each.None ? null : area;
    }

    private static PropDamage Of(DamageBlock d) => new(d.Wood, d.Stone, d.Metal);

    private static PropDamage Sum(IReadOnlyList<EffectRef>? effects)
    {
        var sum = default(PropDamage);
        foreach (var effect in effects ?? []) if (effect.Inline?.Damage is { } damage) sum += Of(damage);
        return sum;
    }
}
