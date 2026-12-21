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

        // Magic Missile and its four elemental darts (0.3.0) each copy Bonestorm's held channel, and both tiers of each play it.
        foreach (var spell in new[] { "magic-missile", "fire-darts", "frost-darts", "shocking-darts", "venom-darts" })
        {
            var key = $"more-spells.{spell}";
            var impact = Assert.NotNull(Content.Templates.Get(key + ".impact"), $"{spell}: its impact");
            Assert.Equal(0.0, impact.Get("OnDestroy.cameraShake.trauma").Number, $"{spell}: a dart that stops is quiet");
            var cast = Assert.NotNull(Content.Sequences.Get(key + ".cast"), $"{spell}: its copied channel");
            foreach (var name in new[] { key, key + "-eternal" })
            {
                var ammo = Assert.NotNull(Content.ItemData.Get(name));
                Assert.Equal(cast.Guid, ammo.Get("sequences[0].sequence").Guid, name);
            }
            // Each of the four launches in the copied Bonestorm loop has a separate CameraShakeEvent.
            for (var i = 0; i < 4; ++i)
                Assert.Equal(0.0, cast.Get($"events[CameraShakeEvent#{i}].trauma").Number, $"{spell} release {i}");
        }
    }
}
