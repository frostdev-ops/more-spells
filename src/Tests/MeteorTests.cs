// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class MeteorTests
{
    [KilnTest]
    public void Each_meteor_places_the_custom_descent_and_burst_without_changing_the_game_spell()
    {
        var original = Assert.NotNull(Content.Templates.Get("Explosion_Player_Spell_Meteor_Explosion"));
        var clone = Assert.NotNull(Content.Templates.Get("more-spells.meteor.impact"));
        Assert.True(clone.Guid != original.Guid);
        foreach (var (field, name) in new[] { ("VfxComponentResource.vfx", "meteor-descent"), ("OnDestroy.vfx", "meteor-aftermath") })
        {
            Assert.NotNull(Blocks.Find(name, "more-spells"));
            var effect = VfxId.Named("more-spells", name).Guid;
            Assert.Equal(effect, clone.Get(field).Guid, field);
            Assert.True(original.Get(field).Guid != effect, $"Shroud Meteor still owns its {field}");
        }
        Assert.True(clone.GetNumber("OnDestroy.cameraShake.trauma") is > 0 and < 0.08);
        foreach (var name in new[] { "more-spells.meteor", "more-spells.meteor-eternal" })
        {
            var item = Assert.NotNull(Content.ItemData.Get(name));
            Assert.Equal(clone.Guid, item.Get("equipment.placedEntity").Guid, name);
            var cast = Assert.NotNull(Content.Sequences.Get(item.Get("sequences[0].sequence").Guid));
            Assert.Equal(VfxId.Named("more-spells", "meteor-kindling").Guid, cast.Get("events[VfxNotifierEvent#0].vfx").Guid);
            Assert.True(cast.GetNumber("events[CameraShakeEvent#0].trauma") is > 0 and < 0.08);
            for (var i = 0; i < 10; i++)
            {
                var spawn = $"events[SpawnEntityEvent#{i}]";
                Assert.Equal(Guid.Empty, cast.Get(spawn + ".templateReference").Guid, "the spawn should take the item's template");
                Assert.Equal("Cursor", cast.Get(spawn + ".spawnTransform").Name, "each spawn uses the ground cursor");
            }
        }
    }
}
