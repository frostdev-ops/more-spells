// SPDX-License-Identifier: MIT
using System;
using System.Globalization;
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Keep small wards legible even at full health. Read Kiln's synchronized pool, never the
/// buff timer (which outlives it) or the native bar's transient rising/healing animation.</summary>
internal sealed class WardHud
{
    private readonly string _version = Game.KilnVersion;
    private int _last;
    private string _number = "";

    public static void Register()
    {
        if (Client.Available && Client.IsClient && Render.Available)
            Events.On<RenderFrameEvent>(new WardHud().Draw);
    }

    // The 32.37 shader can hide a full-health shield even though the client advertises the
    // capability. Let newer clients draw their own shield whenever they support this game build.
    internal static bool NeedsFallback(string version, bool drawsShields) =>
        !drawsShields || version == "0.2.0-dev.32.37" ||
        version.StartsWith("0.2.0-dev.32.37+", StringComparison.Ordinal) ||
        version.StartsWith("0.2.0-dev.32.37.", StringComparison.Ordinal);

    // The shield channel exposes a combined pool and the tint of the largest contributor.
    // Leave a bar owned by another mod alone. Match the five "absorbs.color" entries in blocks/.
    internal static bool IsWard(uint rgba) =>
        rgba is 0xf4eedcff or 0x8fd3ffff or 0x9b7bffff or 0x7fe0c8ff or 0x9dffb0ff;

    internal static bool Segment(in PlayerBarAnchor bar, int amount, out float start, out float end)
    {
        start = end = 0;
        if (amount <= 0 || !bar.IsVisible || !bar.HasScreenRect || bar.Max <= 0 ||
            !(bar.ScreenSize.X > 0 && bar.ScreenSize.Y >= 6)) return false;
        var width = bar.ScreenSize.X;
        var fraction = Math.Min(1f, (float)amount / bar.Max);
        start = bar.ScreenPosition.X + width * Math.Clamp((float)bar.Value / bar.Max, 0, 1 - fraction);
        end = start + width * fraction;
        return float.IsFinite(start) && float.IsFinite(end) && float.IsFinite(bar.ScreenPosition.Y);
    }

    private void Draw(RenderFrameEvent frame)
    {
        if (!frame.PlayHudShown || frame.MenuOpen || frame.Capturing) return;
        if (!NeedsFallback(_version, Ui.ShieldBars.Available)) return;
        var me = Client.LocalPlayer;
        if (me.IsNone || !Ui.ShieldBars.TryGet(me, out var amount, out var tint) || amount <= 0 || !IsWard(tint.Rgba)) return;

        var draw = frame.PlayHud;
        var scale = Math.Clamp(frame.Scale, 0.75f, 3f);
        var ink = new Color(17, 20, 32, 230);
        var seen = Ui.PlayerBars.TryGet(PlayerBar.Health, out var bar);
        if (seen && !bar.IsVisible) return;
        // Before the client has measured a bar, keep just the small readout above the action bar.
        var x = frame.Width * 0.5f - 18 * scale;
        var y = frame.Height * 0.82f;
        if (Segment(bar, amount, out var left, out var right) &&
            bar.ScreenPosition.X >= 0 && bar.ScreenPosition.Y >= 0 &&
            bar.ScreenPosition.X + bar.ScreenSize.X <= frame.Width &&
            bar.ScreenPosition.Y + bar.ScreenSize.Y <= frame.Height)
        {
            // A rim inside the actual red bar. Never paint the whole fill over the player's health.
            var bottom = bar.ScreenPosition.Y + bar.ScreenSize.Y;
            var h = Math.Min(4 * scale, bar.ScreenSize.Y * 0.35f);
            draw.FillRect(left - 1, bottom - h - 1, right + 1, bottom, ink);
            draw.FillRect(left, bottom - h, right, bottom - 1, tint);
            x = bar.ScreenPosition.X + bar.ScreenSize.X + 13 * scale;
            y = bottom - bar.ScreenSize.Y * 0.5f;
        }

        if (_last != amount)
        {
            _last = amount;
            _number = amount.ToString(CultureInfo.InvariantCulture);
        }
        // A small split-colour kite shield and the points still usable, including the last point.
        var s = scale;
        x = Math.Clamp(x, 8 * s, Math.Max(8 * s, frame.Width - 54 * s));
        y = Math.Clamp(y, 9 * s, Math.Max(9 * s, frame.Height - 9 * s));
        ReadOnlySpan<Vector2> kite = stackalloc Vector2[]
        {
            new(x, y - 7*s), new(x + 6*s, y - 5*s), new(x + 5*s, y + 2*s),
            new(x, y + 8*s), new(x - 5*s, y + 2*s), new(x - 6*s, y - 5*s)
        };
        draw.FillPolygon(kite, ink);
        draw.Polyline(kite, tint, 1.5f * s, closed: true);
        draw.FillTriangle(new(x, y - 5*s), new(x + 4*s, y - 3*s), new(x, y + 5*s), tint);
        draw.Text(x + 10*s, y, _number, tint, 16*s, style: TextStyle.Outline, middle: true);
    }
}
