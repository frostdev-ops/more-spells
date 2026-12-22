// SPDX-License-Identifier: MIT
// The camera, the screen and the ears of one player's own game, for a spell that is bigger than its particles.
//
// Nothing here can outlast its spell. Every screen effect and every camera request has a length, and Kiln's native side ends both by
// itself, even if this mod's code never runs again. Drop ends them sooner. The camera is a render-only one: the body, the input camera
// and the aim never move.
//
// What a player allows: ClientSettings.CameraRush (no camera work at all when off) and ClientSettings.ScreenFlashes (no flashes when
// off; FlashGate limits them when on). What the game can't do is left out, with one log line for the camera and one for the screen.
//
// All of it runs on the client's main thread.
using Kiln;

namespace MoreSpells;

/// <summary>What a spell's show needs of a player's game. The game is <see cref="Stagecraft"/>; the tests and the previewer record it.</summary>
internal interface IStage
{
    /// <summary>The player lets spells move their view, and flash their screen.</summary>
    bool MovesCamera { get; }
    bool Flashes { get; }

    /// <summary>Plays a screen effect. A <paramref name="flash"/> needs the player's leave and <see cref="FlashGate"/>'s.</summary>
    ScreenHandle Screen(ScreenEffect effect, bool flash = false);
    void Stop(ScreenHandle h, bool immediate = false);

    /// <summary>Shows a camera in place of the one this has now. False when the player or the game leaves the camera alone.</summary>
    bool Shoot(CameraOverride shot);
    /// <summary>A camera is on screen or on its way; false once it was refused, ran out or gave the view back.</summary>
    bool Filming { get; }
    /// <summary>Gives the view back, blending into the game's own camera.</summary>
    void Release();

    /// <summary>Plays a cue only this player hears.</summary>
    SoundHandle Hear(string cue, double volume = 1);
    void Stop(SoundHandle h);

    /// <summary>Ends everything: the camera blends back, the sounds and the screen fade (at once when <paramref name="immediate"/>).</summary>
    void Drop(bool immediate = false);

    /// <summary>Where the player's body is, when the game can tell.</summary>
    WorldPosition? Body();
    /// <summary>The view on screen now and its field of view in degrees; none when the game can't tell.</summary>
    (CameraPose? Pose, float Fov) Seen();
    /// <summary>The view the player would have now without any override: the game's own camera, which keeps following them.</summary>
    CameraPose? Own();
}

internal sealed class Stagecraft : IStage
{
    internal const string PoseRow = "camera.local_pose", FovRow = "camera.local_fov", ShakeRow = "camera.local_shake", SnapshotRow = "camera.rendered_snapshot";

    // one for every spell of the mod: the limit is the player's, not the spell's
    private static readonly FlashGate Gate = new();

    private readonly Logger _log;
    private readonly Func<ClientSettings> _settings;
    private readonly CameraHold _camera;
    // Kiln plays eight at a time, and nothing says when one is over: the last few are all that can still be stopped
    private const int MostScreens = 16;
    private readonly List<ScreenHandle> _screens = [];
    private readonly List<SoundHandle> _sounds = [];
    private bool _cameraSaid, _screenSaid, _soundSaid;

    internal Stagecraft(Logger log, Func<ClientSettings> settings)
    {
        (_log, _settings) = (log, settings);
        _camera = new CameraHold(Camera.SetLocal, Cut, Camera.End, SayCamera);
    }

    internal static Task<CameraResult> Cut(CameraLease lease, CameraOverride shot) => Capabilities.Is("camera.service")
        ? Camera.Update(lease, shot, CameraUpdateTiming.Restart) : throw new InvalidOperationException("the camera service is off");

    public bool MovesCamera => _settings().CameraRush;
    public bool Flashes => _settings().ScreenFlashes;

    public ScreenHandle Screen(ScreenEffect effect, bool flash = false)
    {
        if (flash && (!Flashes || !Gate.Take(Environment.TickCount64))) return ScreenHandle.None;
        try
        {
            if (!ScreenEffects.Available) { SayScreen("Kiln's screen effects are off"); return ScreenHandle.None; }
            var h = ScreenEffects.Play(effect);   // none when eight are playing already
            if (h != ScreenHandle.None) _screens.Add(h);
            if (_screens.Count > MostScreens) _screens.RemoveAt(0);   // long over
            return h;
        }
        catch (Exception ex) when (Expected(ex)) { SayScreen(ex.Message); return ScreenHandle.None; }
    }

    public void Stop(ScreenHandle h, bool immediate = false)
    {
        if (h == ScreenHandle.None) return;
        _screens.Remove(h);
        try { ScreenEffects.Stop(h, immediate); }
        catch (Exception ex) when (Expected(ex)) { SayScreen(ex.Message); }
    }

    public bool Shoot(CameraOverride shot)
    {
        if (!MovesCamera) return false;
        if (Fit(shot, Capabilities.Is) is not { } fit) { SayCamera("no camera overrides on this game build"); return false; }
        _camera.Shoot(fit, Environment.TickCount64);
        return true;
    }

    public bool Filming => _camera.Busy;

    public void Release() => _camera.Release(Environment.TickCount64);

    /// <summary>A jump's rush (BlinkLooks) takes the view from what this shows: see <see cref="CameraHold.HandOver"/>.</summary>
    internal bool HandOver(out CameraLease lease) => _camera.HandOver(Environment.TickCount64, out lease);

    /// <summary>The parts of <paramref name="shot"/> this game can do; null when nothing is left.</summary>
    internal static CameraOverride? Fit(CameraOverride shot, Func<string, bool> has)
    {
        var path = has(PoseRow) ? shot.Path : null;
        if (path != null && !has(FovRow)) path = new CameraPath([.. path.Keys.Select(k => k with { FieldOfViewDegrees = null })]);
        var fit = shot with { Path = path, Lens = has(FovRow) ? shot.Lens : null, Shake = has(ShakeRow) ? shot.Shake : null };
        return fit.Path == null && fit.Lens == null && fit.Shake == null ? null : fit;
    }

    public SoundHandle Hear(string cue, double volume = 1)
    {
        try
        {
            if (!Sound.Available) return SoundHandle.None;
            var h = Sound.Play2D(SoundId.Named("more-spells", cue), (float)Ease.Clamp(volume), SoundScene.Ambience);
            if (!h.IsNone) _sounds.Add(h);
            return h;
        }
        catch (Exception ex) when (Expected(ex))
        {
            if (!_soundSaid) _log.Info($"more-spells: a spell's own sounds are left out: {ex.Message}");
            _soundSaid = true;
            return SoundHandle.None;
        }
    }

    public void Stop(SoundHandle h)
    {
        if (h.IsNone) return;
        _sounds.Remove(h);
        try { Sound.Stop(h, TimeSpan.FromMilliseconds(250)); }
        catch (Exception ex) when (Expected(ex)) { }
    }

    public void Drop(bool immediate = false)
    {
        foreach (var h in _screens.ToArray()) Stop(h, immediate);
        foreach (var h in _sounds.ToArray()) Stop(h);
        Release();
    }

    /// <summary>Each client step.</summary>
    internal void Step() => _camera.Step(Environment.TickCount64);

    /// <summary>The world is gone.</summary>
    internal void Forget()
    {
        Drop(true);
        _camera.Forget();
    }

    public WorldPosition? Body()
    {
        try { return Client.HasLocalPlayer && Client.LocalPlayer is { IsNone: false } me ? World.Position(me) : null; }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }

    public (CameraPose? Pose, float Fov) Seen()
    {
        try
        {
            if (!Capabilities.Is(SnapshotRow)) { SayCamera($"{SnapshotRow} is off"); return default; }
            var seen = Camera.GetVisual();
            // a frame being written that very instant is SnapshotBusy, which a moment later is not
            for (var i = 0; i < 3 && !seen.Ok && seen.ReasonCode == CameraReason.SnapshotBusy; i++)
            {
                Thread.SpinWait(64);
                seen = Camera.GetVisual();
            }
            if (seen is { Ok: true, Snapshot: { } frame }) return (frame.Pose, frame.FieldOfViewDegrees);
            SayCamera($"no camera frame to start from ({seen.ReasonCode})");
        }
        catch (Exception ex) when (Expected(ex)) { SayCamera(ex.Message); }
        return default;
    }

    public CameraPose? Own()
    {
        try
        {
            return Render.Available && Render.CameraAvailable && Render.Camera is { Valid: true, AgeMs: < 250 } own
                ? new CameraPose(own.Position, own.Rotation) : null;
        }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }

    private static bool Expected(Exception ex) => ex is KilnUnavailableException or InvalidOperationException or ArgumentException;

    private void SayCamera(string why)
    {
        if (!_cameraSaid) _log.Info($"more-spells: a spell's camera is left out: {why}");
        _cameraSaid = true;
    }

    private void SayScreen(string why)
    {
        if (!_screenSaid) _log.Info($"more-spells: a spell's screen effects are left out: {why}");
        _screenSaid = true;
    }
}
