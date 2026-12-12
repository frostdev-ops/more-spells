// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class MissileTests
{
    [KilnTest]
    public void Volley_impacts_and_every_channel_release_are_free_of_camera_shake()
    {
        foreach (var volley in GreaterEvocation.Volleys)
        {
            var impact = Assert.NotNull(Content.Templates.Get($"more-spells.{volley.Spell}.impact"));
            Assert.Equal(0.0, impact.Get("OnDestroy.cameraShake.trauma").Number, volley.Spell);
        }

        const string key = "more-spells.magic-missile";
        var cast = Assert.NotNull(Content.Sequences.Get(key + ".cast"));
        foreach (var name in new[] { key, key + "-eternal" })
        {
            var ammo = Assert.NotNull(Content.ItemData.Get(name));
            Assert.Equal(cast.Guid, ammo.Get("sequences[0].sequence").Guid, name);
        }
        // Each of the four launches in the copied Bonestorm loop has a separate CameraShakeEvent.
        for (var i = 0; i < 4; ++i)
            Assert.Equal(0.0, cast.Get($"events[CameraShakeEvent#{i}].trauma").Number, $"Missile release {i}");
    }
}
