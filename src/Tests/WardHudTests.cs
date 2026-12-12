// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class WardHudTests
{
    private static PlayerBarAnchor Health(int hp) => new()
    {
        WasSeen = true, IsVisible = true, HasScreenRect = true,
        ScreenPosition = new(60, 32), ScreenSize = new(400, 18), Max = 1000, Value = hp
    };

    [KilnTest]
    public void Flight_overrides_speed_trails_but_leaves_torso_wards_alone()
    {
        var movement = new[] { "ward-flight", "ward-feather", "ward-haste", "ward-stride" };
        var looks = CharacterEffects.Looks.Select(l => l.Fx).Distinct();
        var sorted = looks.Where(fx => CharacterEffects.MovementPriority(fx) > 0)
            .OrderByDescending(CharacterEffects.MovementPriority);
        Assert.True(movement.SequenceEqual(sorted));
        Assert.Equal(4, movement.Select(CharacterEffects.MovementPriority).Distinct().Count());
    }

    [KilnTest]
    public void Prefer_the_fixed_native_shield_bar_when_supported()
    {
        Assert.True(WardHud.NeedsFallback("0.2.0-dev.32.37+20261212.2d27fcc", true));
        Assert.True(WardHud.NeedsFallback("0.2.0-dev.32.37", true));
        Assert.True(WardHud.NeedsFallback("0.2.0-dev.32.38", false));
        Assert.True(!WardHud.NeedsFallback("0.2.0-dev.32.38+local", true));
        Assert.True(!WardHud.NeedsFallback("0.2.0", true));
    }

    [KilnTest]
    public void False_Life_stays_visible_at_full_health_and_tracks_the_remaining_absorb()
    {
        // A zero native trail is exactly when we still want to show the real pool.
        Assert.True(WardHud.Segment(Health(1000), 30, out var start, out var end));
        Assert.InRange(start, 447.99, 448.01);
        Assert.InRange(end, 459.99, 460.01);
        Assert.True(WardHud.Segment(Health(500), 10, out start, out end));
        Assert.InRange(start, 259.99, 260.01);
        Assert.InRange(end, 263.99, 264.01);
        Assert.True(!WardHud.Segment(Health(500), 0, out _, out _));
    }

    [KilnTest]
    public void The_ward_marker_stays_inside_the_bar_and_never_uses_stale_coordinates()
    {
        Assert.True(WardHud.Segment(Health(990), 70, out var start, out var end));
        Assert.InRange(start, 431.99, 432.01);
        Assert.InRange(end, 459.99, 460.01);
        Assert.True(WardHud.Segment(Health(500), 2000, out start, out end));
        Assert.InRange(start, 59.99, 60.01);
        Assert.InRange(end, 459.99, 460.01);
        Assert.True(!WardHud.Segment(Health(500) with { IsVisible = false }, 30, out _, out _));
        Assert.True(!WardHud.Segment(Health(500) with { HasScreenRect = false }, 30, out _, out _));
        Assert.True(!WardHud.Segment(Health(500) with { Max = 0 }, 30, out _, out _));
    }

    [KilnTest(TimeoutSeconds = 30)]
    public async Task Wards_follow_the_actual_buffs_and_hide_during_invisibility(TestContext t)
    {
        var armor = Assert.NotNull(Blocks.Find("mage-armor-ward", "more-spells"));
        var ward = Assert.NotNull(Blocks.Find("elemental-ward-resist", "more-spells"));
        var veil = Assert.NotNull(Blocks.Find("greater-invisibility-veil", "more-spells"));
        var looks = new CharacterEffects.Bindings();
        var target = await Spawn.Entity("Enemy_Scavenger_Melee03", new WorldPosition(3865.8, 833, 1433.8), 0,
            new SpawnOptions { Tag = "more-spells-test", Flags = SpawnFlags.Transient });
        try
        {
            await t.Ticks(5);
            await Abilities.ApplyBuff(target, armor.Guid, null, target);
            await Abilities.ApplyBuff(target, ward.Guid, null, target);
            await Abilities.ApplyBuff(target, armor.Guid, null, target);
            await t.Until(() => looks.VisibleOn(target).Select(l => l.Fx).Order()
                .SequenceEqual(new[] { "ward-elements", "ward-mage" }), TimeSpan.FromSeconds(3), "two distinct ward attachments");
            await Abilities.ApplyBuff(target, veil.Guid, null, target);
            await t.Until(() => !looks.VisibleOn(target).Any(), TimeSpan.FromSeconds(2), "veil suppresses other attachments");
            Assert.True((await Abilities.RemoveBuff(target, ward.Guid)).Ok);
            Assert.True((await Abilities.RemoveBuff(target, veil.Guid)).Ok);
            await t.Until(() => looks.VisibleOn(target).Select(l => l.Fx).SequenceEqual(new[] { "ward-mage" }),
                TimeSpan.FromSeconds(2), "only active armor returns");
        }
        finally { Spawn.Destroy(target); }
    }

    [KilnTest(TimeoutSeconds = 30)]
    public async Task False_Life_publishes_its_actual_pool_and_Withered_modifies_healing_without_a_visible_stat(TestContext t)
    {
        var shield = Assert.NotNull(Blocks.Find("false-life-ward", "more-spells"));
        var cold = Assert.NotNull(Blocks.Find("chill-touch-withered", "more-spells"));
        var target = await Spawn.Entity("Enemy_Scavenger_Melee03", new WorldPosition(3865.8, 833, 1433.8), 0,
            new SpawnOptions { Tag = "more-spells-test", Flags = SpawnFlags.Transient });
        try
        {
            await t.Ticks(5);
            var baseline = Combat.HealingReceivedOf(target);
            await Abilities.ApplyBuff(target, cold.Guid, null, EntityId.None);
            await Abilities.ApplyBuff(target, shield.Guid, null, target);
            await t.Until(() => Blocks.StatusOn(target, shield)?.ShieldLeft == 30,
                TimeSpan.FromSeconds(5), "False Life starts with 30 points");
            Assert.True(Ui.ShieldBars.TryGet(target, out var pool, out var tint) && pool == 30 && WardHud.IsWard(tint.Rgba),
                "the HUD gets the real pool and recognizes its tint");
            var looks = new CharacterEffects.Bindings();
            Assert.True(looks.VisibleOn(target).Any(l => l.Fx == "ward-life"), "a live shield displays its aura");
            Assert.InRange(Combat.HealingReceivedOf(target), baseline - 0.501, baseline - 0.499, "Withered halves ordinary healing");
            _ = await Abilities.RemoveBuff(target, shield.Guid);
            _ = await Abilities.RemoveBuff(target, cold.Guid);
            await t.Until(() => Ui.ShieldBars.Get(target) == 0, TimeSpan.FromSeconds(5), "the HUD clears");
            Assert.True(!looks.VisibleOn(target).Any(), "the physical ward clears with its pool");
            Assert.InRange(Combat.HealingReceivedOf(target), baseline - 0.001, baseline + 0.001, "the healing penalty clears");
        }
        finally
        {
            Spawn.Destroy(target);
        }
    }
}
