// Run the game-independent subset of the same [KilnTest] methods that ship with the mod.
using MoreSpells;

var core = new CoreTests();
var damage = new DamageTests();
var conjuration = new GreaterConjurationTests();
var evocation = new GreaterEvocationTests();
Action[] tests =
[
    SpellCatalog.IconsAndRecipes,
    SpellCatalog.LootAndTiers,
    new SpellLootTests().Guide_matches_an_Eternal_and_a_display_name_to_the_base_spell,
    new SpellLootTests().Loot_uses_the_level_of_the_source_and_one_chance_for_the_whole_table,
    new SpellLootTests().Ordinary_enemies_storage_and_special_chests_keep_their_loot,
    SpellCatalog.RecallRefund,
    conjuration.Jumping_inside_a_door_does_not_rearm_it,
    new SupportTests().Hold_Person_places_five_panes_around_the_target,
    conjuration.Blade_Barriers_ring_turns_level_and_slowly,
    new ControlTests().Word_of_Recall_jumps_only_when_a_countdown_it_saw_start_runs_out_and_only_once,
    core.Each_jump_has_its_own_reach_and_gives_back_only_its_own_ammo,
    core.The_jump_lands_on_the_ringed_spot_of_its_own_cast,
    core.Drain_Life_heals_a_quarter_of_the_health_it_takes_and_small_hits_add_up,
    core.What_is_kept_for_an_entity_goes_when_it_dies_or_leaves,
    core.Blink_never_lands_past_its_reach,
    core.Ice_Beam_freezes_a_foe_after_three_seconds_of_hits,
    core.Drain_Lifes_heal_glows_at_most_once_every_six_tenths_of_a_second,
    damage.Disintegrate_never_digs_in_or_near_a_base_or_while_the_bases_are_unknown,
    damage.Prismatic_Spray_moves_the_whole_hit_onto_one_element_and_only_its_status_follows,
    damage.A_Disintegrate_kill_is_its_casters_kill_of_what_it_struck_once,
    evocation.The_meteors_fall_at_a_slant_with_their_trail_behind_them,
    evocation.The_volley_bonus_preserves_cancellations_and_other_bonus_projectiles,
    evocation.A_zone_signature_is_decided_once_for_the_zone,
    evocation.Call_Lightning_strikes_the_picked_foe_once_a_tick_and_forks_once,
    evocation.Call_Lightning_picks_at_random_and_never_twice,
    evocation.The_meteors_fall_on_the_aim_point_and_a_ring_around_it,
];

int failed = 0;
foreach (var test in tests)
{
    try { test(); }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"{test.Method.Name}: {ex}");
        failed++;
    }
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} offline spell tests passed.");
return failed == 0 ? 0 : 1;
