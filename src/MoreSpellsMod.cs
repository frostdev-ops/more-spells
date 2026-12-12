using Kiln;

namespace MoreSpells;

/// <summary>More Spells. The spells are data: blocks/*.json, one file per school, statuses and VFX they share in blocks/shared.json.
/// Code here is only what a block can't say yet: the [ImpactNative] handlers in src/Impacts/ that spells name with "run".</summary>
public sealed class MoreSpellsMod : Mod
{
    public override void OnLoad()
    {
        ControlSpells.Register(this);
        SupportSpells.Register(this);
        DamageSpells.Register(this);
        CoreSpells.Register(this);
        GreaterEvocation.Register(this);
        GreaterConjuration.Register(this);
        DimensionPortals.Register(this);
        SpellTrace.Register(this);
        HoldCube.Register(this);
    }
}
