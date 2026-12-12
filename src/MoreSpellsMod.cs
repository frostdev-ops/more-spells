using Kiln;

namespace MoreSpells;

/// <summary>More Spells. The spells are data: blocks/*.json, one file per school, statuses and VFX they share in blocks/shared.json.
/// SpellLoot chooses which spell table to roll. The [ImpactNative] handlers in src/Impacts/ implement custom effects.</summary>
public sealed class MoreSpellsMod : Mod
{
    public override void OnLoad()
    {
        SpellLoot.Register(this);
        SpellGuide.Register(this);
        OrbitalStrike.Register(this);
        WardHud.Register();
        CharacterEffects.Register(this);
        HealingModifiers.Register(this);
        ControlSpells.Register(this);
        SupportSpells.Register(this);
        DamageSpells.Register(this);
        CoreSpells.Register(this);
        GreaterEvocation.Register(this);
        GreaterConjuration.Register(this);
        DimensionPortals.Register(this);
        SpellTrace.Register(this);
        HoldBindings.Register(this);
    }
}
