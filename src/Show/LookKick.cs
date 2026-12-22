// SPDX-License-Identifier: MIT
// The kick of the camera and the breath of colour of a strong or an event spell, in one player's own game, so CameraRush, ScreenFlashes and
// FlashGate's three flashes a second hold for every spell. One at a time; none for a spell that comes within 0.7 s of the last; none while
// Orbital Strike's show has the screen. The numbers are those tools/looks.py films with. Client main thread.
using Kiln;

namespace MoreSpells;

internal sealed class LookKick(IStage stage, Func<long> clock)
{
    internal const int ApartMs = 700;
    internal const float ShakeHz = 17;
    internal const uint ShakeSeed = 7;

    private static LookKick? _here;
    private long _heard = long.MinValue / 2, _until;

    internal static void Hear(LookNote note)
    {
        if (!Client.Available || !Client.InGame || OrbitalShow.Playing || OrbitalShow.Stage is not { } stage) return;
        if (_here?.Stage != stage) _here = new LookKick(stage, () => Environment.TickCount64);
        var data = LookData.Mine;
        if (data.Spells.TryGetValue(note.Spell, out var spell) && data.Classes.TryGetValue(spell.Class, out var cls))
            _here.Play(spell, cls, note.Near / 255f);
    }

    private IStage Stage => stage;

    internal void Play(LookSpell spell, LookClass cls, float near)
    {
        var now = clock();
        var soon = now - _heard < ApartMs;
        _heard = now;
        if (soon || now < _until || near <= 0) return;
        _until = now + (long)(cls.KickSeconds * 1000);
        if (stage.MovesCamera) stage.Shoot(Shot(cls, near, stage.Seen().Fov));
        if (spell.Tint.Length == 7) stage.Screen(Breath(spell.Tint, cls, near), flash: true);
    }

    internal static CameraOverride Shot(LookClass cls, float near, float fov)
    {
        var length = TimeSpan.FromSeconds(cls.KickSeconds);
        return new CameraOverride(
            Lens: fov > 0 ? new CameraLens(Math.Clamp(fov + cls.Lens * near, 1, 170)) : null,
            Shake: new CameraShake(cls.Kick * near, ShakeHz, length, ShakeSeed),
            Duration: length, Blend: new CameraBlend(TimeSpan.Zero, length / 2));
    }

    internal static ScreenEffect Breath(string tint, LookClass cls, float near) => new()
    {
        Order = 0, Strength = near, Seconds = 0.03f, FadeOut = cls.TintSeconds, Exposure = 0.35f * near,
        Fill = new ScreenColor(tint, cls.Tint * 0.5f),
    };
}
