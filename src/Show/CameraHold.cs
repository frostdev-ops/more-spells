// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

/// <summary>One mod's hold on the player's render camera (Camera.SetLocal), for a sequence of shots. Kiln gives a mod one lease and
/// answers a request a frame or more later, so a shot that comes while one is still being answered waits, and the newest wins.
/// <para>The view always comes back: every request has a length after which Kiln itself blends it out, <see cref="Release"/> ends it
/// sooner, and a camera another mod holds is left alone. Client main thread; call <see cref="Step"/> each client step.</para></summary>
internal sealed class CameraHold(Func<CameraOverride, Task<CameraResult>> set, Func<CameraLease, CameraOverride, Task<CameraResult>> update,
    Func<CameraLease, Task<CameraResult>> end, Action<string> refused)
{
    private Task<CameraResult>? _asked, _ending;
    private CameraOverride? _next;
    private CameraLease _lease;
    private TimeSpan _length;
    private long _until;
    private bool _held, _release;

    /// <summary>A shot is on screen, on its way or still blending out.</summary>
    internal bool Busy => _held || _asked != null || _ending != null || _next != null;

    /// <summary>Shows <paramref name="shot"/> in place of the one on screen.</summary>
    internal void Shoot(CameraOverride shot, long now)
    {
        (_next, _release) = (shot, false);
        Step(now);
    }

    /// <summary>Gives the view back: Kiln blends from what is on screen to the game's own camera.</summary>
    internal void Release(long now)
    {
        (_next, _release) = (null, _held || _asked != null);
        Step(now);
    }

    /// <summary>Another camera of this mod takes the view now: this lets go of its shot, and <paramref name="lease"/> is what holds the view
    /// (none: the view is free), to be given the new request with Camera.Update. False while the game has yet to answer a shot or blends the
    /// view back: ask again in the next step.</summary>
    internal bool HandOver(long now, out CameraLease lease)
    {
        _next = null;
        Step(now);
        lease = default;
        if (_asked != null || _ending != null) return false;
        if (_held) lease = _lease;
        _held = false;
        return true;
    }

    /// <summary>The world is gone, and its leases with it.</summary>
    internal void Forget() => (_asked, _ending, _next, _held, _release) = (null, null, null, false, false);

    internal void Step(long now)
    {
        if (_ending is { IsCompleted: false }) return;
        _ending = null;
        if (_asked is { } asked)
        {
            if (!asked.IsCompleted) return;
            _asked = null;
            Heard(asked, now);
        }
        if (_held && now >= _until) _held = false;   // it ran out by itself
        try
        {
            if (_release)
            {
                _release = false;
                if (_held) _ending = end(_lease);
                _held = false;
            }
            else if (_next is { } next)
            {
                _next = null;
                _length = next.Duration;
                _asked = _held ? update(_lease, next) : set(next);
            }
        }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException or ArgumentException)
        {
            _held = false;
            refused(ex.Message);
        }
    }

    private void Heard(Task<CameraResult> asked, long now)
    {
        if (!asked.IsCompletedSuccessfully)
        {
            refused(asked.Exception?.GetBaseException().Message ?? "the request was cancelled");
            return;
        }
        var answer = asked.Result;
        if (answer.Ok) (_held, _lease, _until) = (true, answer.Lease, now + (long)_length.TotalMilliseconds);
        else
        {
            // it may have shown for a frame: end it rather than wonder
            if (answer.MayHaveApplied) (_held, _lease, _until, _release) = (true, answer.Lease, long.MaxValue, true);
            else if (answer.ReasonCode is CameraReason.UnknownLease or CameraReason.StaleWorld) _held = false;
            refused($"{answer.ReasonCode}: {answer.Reason}");
        }
    }
}
