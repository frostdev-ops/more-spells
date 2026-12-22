// SPDX-License-Identifier: MIT
// The look of a jump (0.2.3): Blink, Eternal Blink and Dimension Door (its eternal too) zoom to where they land.
//
// The caster's view rushes along the jump. Their game takes the camera its last frame was drawn with (Camera.GetVisual) and slides it,
// turn kept, by the jump's vector, so it keeps its own height over the character: 0.3 s for Blink and Eternal Blink, 0.5 s for
// Dimension Door, easing in and out, while the field of view widens by a quarter at the middle and comes back. Kiln then blends it into
// the game's own camera behind the character (CameraBlend.Out). It is a render-only camera of the caster's own game (Camera.SetLocal):
// the body still teleports at once (CoreSpells.MoveAsync), the input camera and the aim never move, and the path has no collision, so
// for a moment it can pass through terrain.
//
// How the caster's game learns of the jump: the server decides every jump (CoreSpells.JumpNow), and it tells the caster's game as it asks
// the game to move them (Teleport.To). The move happens 2-3 server steps after that call, so the view is already on its way when the body
// goes and the game's camera never shows the landing first. A joined player's game hears it on the channel more-spells:jump (Kiln.Network;
// not required: a game without it joins as before and sees no rush). The host's own player (single player, a co-op host) gets it through
// Client.Post, in the same process. The game can't tell by itself: SpellEvents' handlers never run on a joined game, and TeleportedEvent is
// the server world's (kiln.gameplay). If the game then refuses the move (Teleport's Failed: the caster died, another teleport was in
// flight), a second message ends the rush, which blends back to the game's own view.
//
// Each player may turn the rush off for motion sensitivity: cameraRush in more-spells-client.json (a client config: Kiln's settings show
// it as each player's own). On a game without camera.local_pose or camera.rendered_snapshot, or when the camera is refused (another mod
// holds it), there is no rush: one log line. Without camera.local_fov the view rushes without the wider lens.
//
// Kiln gives a mod one camera. When another spell's kick (LookKick, Orbital Strike's blow) has it as a jump starts, the rush takes it over:
// the kick ends at once. Only the ride into the sky of the player's own Orbital Strike keeps it; the jump ends that ride (OrbitalShow.Step).
//
// Everyone sees a bright streak from where the caster stood to where they landed (blocks/impacts.json: blink-streak), drawn by the server
// once the move happened: the same row of pieces as Disintegrate's and Ray of Frost's rays (DamageSpells.RayPieces), 5 m long, at most 26
// (Dimension Door's 120 m and the slope's slack), each gone within 0.6 s. The flashes at both ends stay where they were (the blocks'
// impact-blink, MoveAsync's game flash).
//
// Dimension Door's doorways (DimensionPortals.MoveAsync) give a player who walks through one the same rush and streak, with Dimension
// Door's time.
//
// Register on both sides from the mod's OnLoad: BlinkLooks.Register(this);
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Each player's own choices (<c>more-spells-client.json</c>, Kiln's settings).</summary>
public sealed class ClientSettings
{
    [Comment("Blink, Eternal Blink and Dimension Door rush your view to where you land, with a short wide-angle stretch. Your own Orbital Strike takes your view up into the sky and down with it, and a strike near you shakes it. Turn it off if fast camera moves bother you.")]
    public bool CameraRush { get; set; } = true;

    [Comment("Orbital Strike lights up your whole screen when it hits. Turn it off if bright flashes bother you: the screen then only dims and clears slowly.")]
    public bool ScreenFlashes { get; set; } = true;
}

/// <summary>Server to the caster's game: their jump from <see cref="From"/> to <see cref="To"/> (the server's feet positions) starts
/// now; rush the view for <see cref="DurationMs"/>.</summary>
internal sealed record RushNote(uint Seq, int DurationMs, WorldPosition From, WorldPosition To) : INetMessage<RushNote>
{
    public void Encode(NetWriter w) => w.UInt32(Seq).Int32(DurationMs).Position(From).Position(To);
    public static RushNote Decode(ref NetReader r) => new(r.UInt32(), r.Int32(), r.Position3(), r.Position3());
}

/// <summary>Server to the caster's game: the jump of note <see cref="Seq"/> did not move them; end its rush.</summary>
internal sealed record RushOff(uint Seq) : INetMessage<RushOff>
{
    public void Encode(NetWriter w) => w.UInt32(Seq);
    public static RushOff Decode(ref NetReader r) => new(r.UInt32());
}

/// <summary>The jump's camera rush (the caster's game) and its streak (everyone).</summary>
public static class BlinkLooks
{
    /// <summary>The channel that tells a joined caster's game of its jump.</summary>
    internal const string Channel = "more-spells:jump";
    /// <summary>How long the view rushes for Blink and Eternal Blink, and for Dimension Door, in milliseconds.</summary>
    internal const int BlinkRushMs = 300, DoorRushMs = 500;
    /// <summary>How much wider the field of view is at the middle of the rush: a quarter.</summary>
    internal const double Widening = 0.25;
    /// <summary>One key of the path at least this often (positions go in straight lines between keys, so the ease needs many).</summary>
    internal const int KeyEveryMs = 20;
    /// <summary>The fade from what is on screen into the path (a frame or two of mouse movement since the frame it starts from).</summary>
    internal const int BlendInMs = 40;
    /// <summary>The share of the rush over which Kiln blends the view into the game's own camera behind the character.</summary>
    internal const double BlendOutShare = 0.3;
    /// <summary>No rush for a jump shorter than this, in metres, or a note whose time is not in this range.</summary>
    internal const double MinRushMetres = 0.5;
    internal const int MinRushMs = 100, MaxRushMs = 2000;   // 100 ms: room for both blends
    private const string PoseRow = "camera.local_pose", FovRow = "camera.local_fov", SnapshotRow = "camera.rendered_snapshot";

    /// <summary>One 5 m piece of the streak (blocks/impacts.json), laid along its up (+y).</summary>
    internal static readonly VfxId StreakPiece = VfxId.Named("more-spells", "blink-streak");
    /// <summary>How long one piece of the streak is, in metres (the look's box): the pieces are at most this far apart.</summary>
    internal const float StreakPieceLength = 5f;
    /// <summary>The most pieces one streak gets: Dimension Door's 120 m, the slope's slack and some.</summary>
    internal const int MaxStreakPieces = 26;
    /// <summary>How far over the feet the streak runs: about the waist.</summary>
    internal const float StreakHeight = 1.1f;
    private static readonly TimeSpan StreakLifetime = TimeSpan.FromSeconds(1);

    /// <summary>A rush this game still holds this long after asking for it is lost (its answer or its end never came): the next jump
    /// may rush again. Longer than any rush, Kiln's 1 s wait for a frame and the blend back.</summary>
    private const int LostAfterMs = 3000;
    /// <summary>How long a rush may wait for the camera of a kick the game has yet to answer, in milliseconds: a frame or two do.</summary>
    private const int WaitMs = 150;

    private static Logger? _log;
    private static NetChannel? _channel;
    private static ModConfig<ClientSettings>? _settings;
    /// <summary>This player's choices, also for the other spells' cameras and screens (Stagecraft).</summary>
    internal static ClientSettings Settings => _settings?.Value ?? new ClientSettings();
    private static uint _seq;
    private static bool _sendOffSaid, _rushOffSaid, _lensOffSaid, _streakOffSaid;

    /// <summary>The rush this game started last (client main thread only): its note, the camera's answer, when it was asked for, until when
    /// it may be asked for again, when it runs out (0 until a frame showed it), whether the server said the move failed, and the end it was
    /// given then.</summary>
    private sealed record RushState(RushNote Note, Task<CameraResult> Task, long AskedAt, long AgainUntil, long EndsAt = 0, bool Cancel = false,
        Task<CameraResult>? Ending = null);
    private static RushState? _rush;
    /// <summary>A jump whose rush waits for a kick's camera, and until when (client main thread only).</summary>
    private static (RushNote Note, long Until)? _waiting;

    /// <summary>Opens the channel (both sides), and on a game client reads the player's settings and watches its rushes. Call once from
    /// the mod's OnLoad: <c>BlinkLooks.Register(this);</c></summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        (_rush, _waiting) = (null, null);
        _sendOffSaid = _rushOffSaid = _lensOffSaid = _streakOffSaid = false;
        try { _channel?.Dispose(); }
        catch (Exception ex) { _log.Info($"more-spells: the old jump channel: {ex.Message}"); }
        _channel = null;
        try
        {
            // the same order on both sides: RushNote is message 0, RushOff 1
            _channel = Network.Channel(Channel, "1", required: false)
                .Register<RushNote>((m, _) => Begin(m), NetDirection.ToClient)
                .Register<RushOff>((m, _) => Cancel(m.Seq), NetDirection.ToClient);
        }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            _log.Info($"more-spells: no camera rush for players joined to this game ({Channel}: {ex.Message})");
        }
        if (!Client.Available || !Client.IsClient) return;   // a dedicated server draws no camera
        try { _settings = Config.Register<ClientSettings>(ConfigKind.Client); }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException or NotSupportedException or ArgumentException or IOException)
        {
            _log.Info($"more-spells: the camera rush stays on, its setting can't be read: {ex.Message}");
        }
        Client.Tick -= Watch;
        Client.Tick += Watch;
    }

    // ------------------------------------------------------------------------------------------------ the server -----

    /// <summary>How long the view rushes for a jump of <paramref name="spell"/>, in milliseconds.</summary>
    internal static int RushMs(CoreSpells.JumpSpell spell) => spell == CoreSpells.DoorJump ? DoorRushMs : BlinkRushMs;

    /// <summary>Server tick thread, as the jump's teleport is asked for: tells <paramref name="caster"/>'s game to rush its view from
    /// <paramref name="from"/> to <paramref name="to"/>. The note's number, for <see cref="CancelRush"/>; 0 when nothing was sent. Never
    /// throws: the jump and its refund go on whatever happens here.</summary>
    internal static uint Rush(EntityId caster, CoreSpells.JumpSpell spell, WorldPosition from, WorldPosition to)
    {
        var seq = ++_seq == 0 ? ++_seq : _seq;   // tick thread only; 0 is "none"
        var note = new RushNote(seq, RushMs(spell), from, to);
        try
        {
            if (Game.IsHostPlayer(caster))
            {
                Client.Post(() => Begin(note));   // the host's own game: same process
                return seq;
            }
            return _channel?.SendTo(caster, note) == true ? seq : 0;
        }
        catch (Exception ex)
        {
            if (!_sendOffSaid) _log?.Info($"more-spells: a jump's camera rush was not sent: {ex.Message}");
            _sendOffSaid = true;
            return 0;
        }
    }

    /// <summary>Server tick thread: the jump of note <paramref name="seq"/> did not move <paramref name="caster"/>; their game ends its
    /// rush. Never throws: the refund follows.</summary>
    internal static void CancelRush(EntityId caster, uint seq)
    {
        if (seq == 0) return;
        try
        {
            if (Game.IsHostPlayer(caster)) Client.Post(() => Cancel(seq));
            else _channel?.SendTo(caster, new RushOff(seq));
        }
        catch (Exception ex)
        {
            if (!_sendOffSaid) _log?.Info($"more-spells: a failed jump's camera rush was not ended: {ex.Message}");
            _sendOffSaid = true;
        }
    }

    /// <summary>Where the streak runs, from the feet where the caster stood to the feet where they landed: at <see cref="StreakHeight"/>
    /// over both.</summary>
    internal static (Vector3 Start, Vector3 End) StreakEnds(WorldPosition from, WorldPosition to) =>
        (from.ToVector3() + new Vector3(0, StreakHeight, 0), to.ToVector3() + new Vector3(0, StreakHeight, 0));

    /// <summary>The streak's pieces: each one's middle and the turn that lays its up along the jump, evenly spaced and at most
    /// <see cref="StreakPieceLength"/> apart; at most <see cref="MaxStreakPieces"/>.</summary>
    internal static List<(Vector3 Mid, Quaternion Turn)> StreakPieces(WorldPosition from, WorldPosition to)
    {
        var (start, end) = StreakEnds(from, to);
        return DamageSpells.RayPieces(start, end, StreakPieceLength, MaxStreakPieces);
    }

    /// <summary>Server tick thread, once the move happened: the streak from <paramref name="from"/> to <paramref name="to"/>, sent to the
    /// Kiln games near each piece.</summary>
    internal static void Streak(WorldPosition from, WorldPosition to)
    {
        try
        {
            if (!Vfx.Available) return;
            foreach (var (mid, turn) in StreakPieces(from, to))
                Vfx.PlayAt(StreakPiece, WorldPosition.From(mid), turn, lifetime: StreakLifetime);
        }
        catch (Exception ex)
        {
            if (!_streakOffSaid) _log?.Info($"more-spells: a jump's streak: {ex.Message}");
            _streakOffSaid = true;
        }
    }

    // ------------------------------------------------------------------------------------------- the caster's game -----

    /// <summary>The ease of the rush: 0 to 1, slow at both ends (smoothstep).</summary>
    internal static double Ease(double u)
    {
        u = Math.Clamp(u, 0, 1);
        return u * u * (3 - 2 * u);
    }

    /// <summary>How far the lens has widened at <paramref name="u"/> (0 to 1 of the rush): 0 at both ends, 1 at the middle, easing up and
    /// back down.</summary>
    internal static double Widen(double u) => u <= 0.5 ? Ease(2 * u) : Ease(2 - 2 * u);

    /// <summary>The field of view at <paramref name="u"/> of the rush, from the view's own <paramref name="fov"/> (degrees): a quarter wider
    /// at the middle, within the 1 to 179 degrees Kiln takes.</summary>
    internal static float FovAt(float fov, double u) => (float)Math.Clamp(fov * (1 + Widening * Widen(u)), 1, 179);

    /// <summary>The camera the player saw just before the jump, from the newest frame's <paramref name="seen"/>: that one, unless the frame
    /// was drawn after the body moved (nearer the landing than the start), then moved back by the jump.</summary>
    internal static CameraPose RushStart(CameraPose seen, WorldPosition from, WorldPosition to) =>
        seen.Position.DistanceTo(to) < seen.Position.DistanceTo(from)
            ? new CameraPose(new WorldPosition(seen.Position.X - (to.X - from.X), seen.Position.Y - (to.Y - from.Y), seen.Position.Z - (to.Z - from.Z)),
                seen.Rotation)
            : seen;

    /// <summary>The rush for a jump from <paramref name="from"/> to <paramref name="to"/>, starting at the view <paramref name="seen"/>
    /// (see <see cref="RushStart"/>): its position slides by the jump with the ease, its turn stays, and with a lens
    /// (<paramref name="fov"/>, degrees; null: none) the field of view widens and comes back. A key every <see cref="KeyEveryMs"/> or
    /// less, the first at 0 and the last at <paramref name="durationMs"/>, then Kiln's blend into the game's own camera. Null for a jump
    /// too short or not finite, or a time out of range.</summary>
    internal static CameraOverride? RushRequest(CameraPose seen, float? fov, WorldPosition from, WorldPosition to, int durationMs)
    {
        if (durationMs is < MinRushMs or > MaxRushMs) return null;
        double dx = to.X - from.X, dy = to.Y - from.Y, dz = to.Z - from.Z;
        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (!double.IsFinite(length) || length < MinRushMetres) return null;
        var start = RushStart(seen, from, to);
        var p = start.Position;
        if (!double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Z)) return null;
        float? lens = fov is { } f && float.IsFinite(f) && f >= 1 && f <= 179 ? f : null;
        var turn = Quaternion.Normalize(start.Rotation);
        var segments = Math.Max(2, (durationMs + KeyEveryMs - 1) / KeyEveryMs);
        var keys = new List<CameraKey>(segments + 1);
        for (var i = 0; i <= segments; i++)
        {
            var u = (double)i / segments;
            var s = Ease(u);
            var at = TimeSpan.FromMilliseconds((long)Math.Round(durationMs * u));
            var pose = new CameraPose(new WorldPosition(p.X + dx * s, p.Y + dy * s, p.Z + dz * s), turn);
            keys.Add(new CameraKey(at, pose, lens is { } b ? FovAt(b, u) : null));
        }
        return new CameraOverride(Path: new CameraPath(keys), Duration: TimeSpan.FromMilliseconds(durationMs),
            Blend: new CameraBlend(TimeSpan.FromMilliseconds(BlendInMs), TimeSpan.FromMilliseconds((long)Math.Round(durationMs * BlendOutShare))));
    }

    /// <summary>Client main thread (the channel's handler, or Client.Post on a host): the jump of <paramref name="note"/> starts; rush
    /// the view unless the player turned it off.</summary>
    internal static void Begin(RushNote note) => Begin(note, Environment.TickCount64 + WaitMs);

    private static void Begin(RushNote note, long until)
    {
        _waiting = null;
        if (_settings?.Value.CameraRush == false) return;   // the player's own choice
        if (OrbitalShow.InTheSky) return;   // from up there the rush would show only sky; the jump ends the ride
        try
        {
            var now = Environment.TickCount64;
            // one at a time: Watch lets the last one go once its camera is free again (its time up, or its end blended back)
            if (_rush is { } last && now - last.AskedAt < last.Note.DurationMs + LostAfterMs) return;
            if (!Capabilities.Is(PoseRow)) { RushOff($"{PoseRow} is off"); return; }
            if (!Capabilities.Is(SnapshotRow)) { RushOff($"{SnapshotRow} is off"); return; }
            var seen = Camera.GetVisual();
            // it never waits: a frame being written that very instant is SnapshotBusy, which a moment later is not
            for (var i = 0; i < 3 && !seen.Ok && seen.ReasonCode == CameraReason.SnapshotBusy; i++)
            {
                Thread.SpinWait(64);
                seen = Camera.GetVisual();
            }
            if (!seen.Ok || seen.Snapshot is not { } frame) { RushOff($"no camera frame to start from ({seen.ReasonCode})"); return; }
            float? lens = null;
            if (Capabilities.Is(FovRow)) lens = frame.FieldOfViewDegrees;
            else if (!_lensOffSaid)
            {
                _lensOffSaid = true;
                _log?.Info($"more-spells: the jump's camera rush: {FovRow} is off, so the view rushes without the wider lens");
            }
            if (RushRequest(frame.Pose, lens, note.From, note.To, note.DurationMs) is not { } request) return;
            var kicked = default(CameraLease);
            if (OrbitalShow.Stage is Stagecraft stage && !stage.HandOver(out kicked))
            {
                if (now < until) _waiting = (note, until);   // Watch asks again
                else RushOff("another spell's camera did not end");
                return;
            }
            _rush = new RushState(note, kicked.Value == 0 ? Camera.SetLocal(request) : Stagecraft.Cut(kicked, request), now, until);
        }
        catch (Exception ex)
        {
            RushOff(ex.Message);
        }
    }

    /// <summary>Client main thread: the jump of note <paramref name="seq"/> did not move the player; its rush ends.</summary>
    internal static void Cancel(uint seq)
    {
        if (_waiting?.Note.Seq == seq) _waiting = null;
        if (_rush is { Ending: null } r && r.Note.Seq == seq) _rush = r with { Cancel = true };
    }

    /// <summary>Client main thread, each step: what the camera said to the last rush. A refusal is said once; a rush whose move failed
    /// (or that may have shown unconfirmed) is ended, which blends back to the game's view. The rush is let go once the camera is free
    /// again, so the next jump's request is not refused as the same mod's.</summary>
    private static void Watch(in TickInfo tick)
    {
        if (_waiting is { } w) Begin(w.Note, w.Until);
        if (_rush is not { } r) return;
        if (r.Ending is { } ending)
        {
            if (ending.IsCompleted) _rush = null;   // blended back to the game's view
            return;
        }
        if (!r.Task.IsCompleted) return;
        CameraResult result;
        if (r.Task.IsCompletedSuccessfully) result = r.Task.Result;   // complete: no wait
        else
        {
            RushOff(r.Task.Exception?.GetBaseException().Message ?? "the camera request was cancelled");
            _rush = null;
            return;
        }
        if (!result.Ok && !result.MayHaveApplied)
        {
            _rush = null;
            if (!r.Cancel && KickEnded(result.ReasonCode) && Environment.TickCount64 < r.AgainUntil)
            {
                Begin(r.Note, r.AgainUntil);
                return;
            }
            RushOff($"the camera was refused ({result.ReasonCode}: {result.Reason})");
            return;
        }
        if (r.Cancel || !result.Ok)
        {
            _rush = End(result.Lease) is { } end ? r with { Ending = end } : null;
            return;
        }
        // Ok comes once a frame showed it, so the lease runs out at most its time from now
        var now = Environment.TickCount64;
        if (r.EndsAt == 0) _rush = r with { EndsAt = now + r.Note.DurationMs };
        else if (now >= r.EndsAt) _rush = null;   // it ran out by itself
    }

    /// <summary>The camera was refused because a kick of this mod ran out just as the rush took it over, or had not quite: asked again, the
    /// rush gets it.</summary>
    internal static bool KickEnded(CameraReason why) => why is CameraReason.UnknownLease or CameraReason.Cancelled or CameraReason.AlreadyOwned;

    /// <summary>Ends a rush's lease: the task that completes once the view blended back, or null when there is nothing to end.</summary>
    private static Task<CameraResult>? End(CameraLease lease)
    {
        if (lease.Value == 0) return null;
        try { return Camera.End(lease); }
        catch (Exception ex)
        {
            RushOff(ex.Message);
            return null;
        }
    }

    /// <summary>Why this game shows no rush: said once.</summary>
    private static void RushOff(string why)
    {
        if (_rushOffSaid) return;
        _rushOffSaid = true;
        _log?.Info($"more-spells: the jump's camera rush: {why}");
    }
}
