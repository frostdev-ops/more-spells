using Kiln;

namespace MoreSpells;

/// <summary>More Spells. The spells are data: blocks/*.json, one file per school, statuses and VFX they share in blocks/shared.json.
/// SpellLoot chooses which spell table to roll. The [ImpactNative] handlers in src/Impacts/ implement custom effects.</summary>
public sealed class MoreSpellsMod : Mod
{
    public override void OnLoad()
    {
        // Kiln 32.38 shares one projected floor between hits, visuals and the opening effects.
        // Automatic JSON can compile on first lookup, so opt in before any registration touches it.
        GroundRim.SelectGroundZones(this);
        LookData.Load(Context.Files); // before anything asks which spells wear the library's look
        SpellLoot.Register(this);
        GroundRim.Register(this);
        SpellGuide.Register(this);
        SpellMenu.Register(this);
        OrbitalStrike.Register(this);
        WardHud.Register();
        CharacterEffects.Register(this);
        HealingModifiers.Register(this);
        ControlSpells.Register(this);
        SupportSpells.Register(this);
        Resurrection.Register(this);
        DamageSpells.Register(this);
        CoreSpells.Register(this);
        BlinkLooks.Register(this);
        OrbitalShow.Register(this);
        LookGame.Register(this);
        GreaterEvocation.Register(this);
        GreaterConjuration.Register(this);
        DimensionPortals.Register(this);
        SpellTrace.Register(this);
        HoldBindings.Register(this);
        SpellSounds.Register(this);
        PropBreaking.Register(this);
    }

    // A loop left playing by an unloaded mod would never end.
    public override void OnUnload()
    {
        LookGame.Unload();
        SpellSounds.Unload();
    }
}
