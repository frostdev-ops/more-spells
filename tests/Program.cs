// Run the game-independent subset of the same [KilnTest] methods that ship with the mod.
using MoreSpells;

var core = new CoreTests();
var damage = new DamageTests();
var conjuration = new GreaterConjurationTests();
var evocation = new GreaterEvocationTests();
var blink = new BlinkLookTests();
var raise = new ResurrectionTests();
var texts = new TextsTests();
var show = new OrbitalShowTests();
var looks = new LookShowTests();
// For tools/vfx-preview: what each player's camera and screen do, written down from the code itself.
if (args is ["score", var scoreTo]) { OrbitalScore.Write(scoreTo); return 0; }
Action[] tests =
[
    SpellCatalog.IconsAndRecipes,
    SpellCatalog.ManaBudgets,
    SpellCatalog.SustainedDamage,
    new ControlTests().Fly_defaults_on_for_fresh_hosts_and_preserves_existing_rules,
    new ControlTests().Fly_uses_Levitate_when_available_and_never_requests_swimming,
    SpellVisuals.AllSpellsHaveEffects,
    GroundZoneChecks.Targeting,
    FieldVolumes.GroundedFields,
    GasFields.MaxHealthShares,
    AuraSpells.Sunburst,
    AuraSpells.Strikes,
    GroveVisuals.RestorationVolumes,
    GroveVisuals.IntelligenceHeal,
    MissileVisuals.RapidFireAndGroundEffects,
    MeteorVisuals.NativeMeteor,
    OrbitalAudio.PositionalMix,
    new GroundRimTests().Perimeters_project_independently_and_skip_missing_or_buried_surfaces,
    new GroundRimTests().Only_stationary_zone_carriers_start_a_bounded_rim,
    new OrbitalStrikeTests().Sky_requires_every_in_world_cell_to_be_loaded_and_clear,
    new OrbitalStrikeTests().Rockfall_follows_the_blast_and_returns_outside_the_crater,
    new OrbitalStrikeTests().Pulse_accelerates_down_the_fixed_beam_and_stops_at_the_surface,
    show.Beats_run_once_and_in_order_however_late_the_tick_is,
    show.Eases_start_and_end_where_they_should_and_never_turn_back,
    show.No_second_ever_holds_more_than_three_flashes,
    show.It_fades_with_distance_and_the_front_arrives_later_further_out,
    show.The_ride_starts_at_the_players_own_view_and_follows_the_star_without_a_jolt,
    show.The_whole_show_gives_everything_back_by_itself,
    show.Everyone_hears_the_blow_at_contact_and_the_front_as_it_arrives,
    show.A_strike_that_stops_gives_the_view_back_at_once,
    show.A_teleport_or_a_refused_camera_ends_the_ride,
    show.Each_player_can_turn_off_the_camera_and_the_flashes,
    show.The_player_lands_looking_at_the_blast,
    show.The_camera_is_asked_for_one_shot_at_a_time_and_always_handed_back,
    show.A_game_without_a_part_of_the_camera_gets_the_rest,
    show.The_note_crosses_the_wire_unchanged,
    looks.The_cone_lays_its_ground_after_the_breath_ahead_of_where_the_caster_looks,
    looks.A_caster_who_dies_or_leaves_and_a_world_that_stops_play_nothing_late,
    looks.A_stream_of_darts_glows_once_in_the_hand_and_scorches_a_spot_once,
    looks.Each_strike_of_the_storm_brings_its_bolt_from_the_sky_its_dust_and_its_kick,
    looks.The_ground_is_asked_again_when_the_game_is_busy,
    looks.Every_piece_of_the_show_exists_and_what_loops_has_a_length,
    looks.The_kick_follows_the_players_settings_and_never_flashes_more_than_allowed,
    looks.Pieces_are_turned_as_the_previewer_turns_them,
    looks.A_swarm_kicks_and_lands_each_meteor_with_that_blows_own_pieces,
    looks.A_quake_kicks_at_each_of_its_blows,
    looks.A_cloud_that_travels_is_played_again_where_it_has_got_to_and_a_piece_to_the_side_stands_there,
    looks.Resurrections_look_is_where_the_ally_gets_up,
    looks.A_blow_struck_with_the_status_on_brings_the_pieces_no_block_can,
    looks.What_the_code_draws_today_gives_way_spell_by_spell,
    looks.The_rolling_balls_fire_is_dropped_along_its_way_from_the_first_foe_it_touches,
    looks.What_plays_once_as_a_status_appears_does_not_come_back,
    looks.A_zone_that_says_where_it_is_places_its_pieces_there_and_then,
    looks.The_games_meteor_kicks_as_it_bursts,
    () => OrbitalShowTests.Each_ring_breaks_as_the_star_passes_it(File.ReadAllText("blocks/orbital-strike.json")),
    new OrbitalCraterTests().Sear_and_detonation_have_distinct_depths_and_circular_rims,
    new OrbitalCraterTests().Terrain_edits_preserve_blocks_air_and_partial_cells,
    new OrbitalCraterTests().Full_crater_must_fit_the_world_before_either_phase,
    new OrbitalCraterTests().Base_guard_covers_the_whole_rim_regardless_of_height,
    new OrbitalCraterTests().Both_jobs_keep_protections_and_a_bounded_budget,
    new WardHudTests().Prefer_the_fixed_native_shield_bar_when_supported,
    new WardHudTests().False_Life_stays_visible_at_full_health_and_tracks_the_remaining_absorb,
    new WardHudTests().The_ward_marker_stays_inside_the_bar_and_never_uses_stale_coordinates,
    new WolfPackTests().The_wolves_retry_only_against_living_enemies_in_reach,
    new WolfPackTests().The_bite_rule_keeps_the_games_attacks_and_waits_between_retries,
    SpellVisuals.AttachedEffects,
    new WardHudTests().Flight_overrides_speed_trails_but_leaves_torso_wards_alone,
    damage.Wild_Bounty_never_stacks_and_ends_on_switch_leave_or_world_change,
    SpellCatalog.LootAndTiers,
    new SpellMenuTests().Each_spell_has_one_school_heading_with_its_charges_beside_its_Eternal,
    () => SpellMenuTests.Headings_follow_the_README(File.ReadAllText("README.md")),
    () => SpellMenuTests.Headings_hold_every_spell_the_mod_defines(SpellCatalog.Spells()),
    new SpellLootTests().Guide_matches_an_Eternal_and_a_display_name_to_the_base_spell,
    new SpellLootTests().Loot_uses_the_level_of_the_source_and_one_chance_for_the_whole_table,
    new SpellLootTests().Ordinary_enemies_storage_and_special_chests_keep_their_loot,
    SpellCatalog.RecallRefund,
    conjuration.Portal_openings_face_each_other_and_stay_upright,
    conjuration.Jumping_inside_a_door_does_not_rearm_it,
    SpellVisuals.SpellVolumes,
    new ControlTests().Word_of_Recall_jumps_only_when_a_countdown_it_saw_start_runs_out_and_only_once,
    core.Blink_remembers_only_a_checked_ground_ring,
    core.Each_jump_has_its_own_reach_and_gives_back_only_its_own_ammo,
    core.Blink_does_not_lock_the_first_marker_while_charging,
    core.Losing_a_marker_clears_Blink_but_leaves_Dimension_Door_fixed,
    core.The_jump_lands_on_the_ringed_spot_of_its_own_cast,
    core.Drain_Life_heals_a_quarter_of_the_health_it_takes_and_small_hits_add_up,
    core.What_is_kept_for_an_entity_goes_when_it_dies_or_leaves,
    core.Blink_never_lands_past_its_reach,
    core.Ice_Beam_freezes_a_foe_after_three_seconds_of_hits,
    core.Drain_Lifes_heal_glows_at_most_once_every_six_tenths_of_a_second,
    blink.Each_jump_rushes_the_view_for_its_own_time,
    blink.The_rush_slides_the_view_by_the_jump_and_keeps_its_turn,
    blink.The_rush_widens_the_view_by_a_quarter_at_its_middle,
    blink.The_streak_runs_from_where_they_stood_to_where_they_landed,
    blink.The_rush_note_crosses_the_wire_unchanged,
    () => BlinkLookTests.The_streak_look_fits_its_pieces(File.ReadAllText("blocks/impacts.json")),
    damage.Disintegrate_never_digs_in_or_near_a_base_or_while_the_bases_are_unknown,
    damage.Prismatic_Spray_moves_the_whole_hit_onto_one_element_and_only_its_status_follows,
    damage.A_Disintegrate_kill_is_its_casters_kill_of_what_it_struck_once,
    evocation.The_meteors_fall_at_a_slant_with_their_trail_behind_them,
    evocation.The_volley_bonus_preserves_cancellations_and_other_bonus_projectiles,
    evocation.A_zone_signature_is_decided_once_for_the_zone,
    evocation.Call_Lightning_strikes_the_picked_foe_once_a_tick_and_forks_once,
    evocation.Call_Lightning_defers_only_unloaded_sky,
    evocation.Call_Lightning_picks_at_random_and_never_twice,
    evocation.The_meteors_fall_on_the_aim_point_and_a_ring_around_it,
    raise.Resurrection_raises_only_the_nearest_downed_ally_within_thirty_metres,
    raise.Mass_Revival_raises_every_downed_ally_in_reach_nearest_first_at_most_eight,
    raise.With_nobody_to_raise_the_caster_is_told_why_and_only_an_ammo_cast_is_told_its_charge_came_back,
    raise.Hallowed_Ground_stays_with_its_circle_for_every_pulse,
    SpellCatalog.NewSpellsOfThreeOh,
    Translations.Complete,
    texts.Chat_lines_go_out_in_the_players_language,
    texts.The_guide_finds_a_spell_by_its_name_in_each_language,
    texts.Every_line_of_the_code_has_its_French_and_German,
    new SpellMenuTests().The_headings_go_into_a_Spells_tab_named_in_each_language,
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
