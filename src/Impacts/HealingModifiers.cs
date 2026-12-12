// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

// On 32.37 naming Kiln's public healing stat in a block permanently adds an Attributes window to the backpack, even at +0%.
// Both spells use Kiln's additive healing shares instead. Other mods keep their own stats and healing bonuses.
internal static class HealingModifiers
{
    internal const double WitheredShare = -0.5;
    internal static BuffId Withered { get; private set; }

    public static void Register(Mod mod)
    {
        // A buff may be refreshed, cleansed or dispelled. Kiln reads its presence once per heal and owns the
        // registration until unload. Wait for the status block on the server tick, including on a hosted client.
        mod.Context.Tick.Pre += BindWithered;
        void BindWithered(in TickInfo _)
        {
            if (Blocks.Find("chill-touch-withered", "more-spells") is not BlockHandle<StatusBlock> status) return;
            mod.Context.Tick.Pre -= BindWithered;
            var id = BuffId.Of(status.Guid);
            Abilities.AddHealingReceivedWhile(id, WitheredShare);
            Withered = id;
        }

        // The perk is active while its enhanced Eternal is selected, independently of eating a berry.
        var marker = Attributes.Define("wild-bounty", new ModAttributeOptions
        {
            DisplayName = "Wild Bounty",
            Shown = false, Replicated = false, Min = 0, Max = 0.25,
        });
        var shares = new WildBounty(Combat.AddHealingReceived);
        Events.On<ModAttributeChangedEvent>(e =>
        {
            if (e.Attribute == marker && Players.Available && Players.IsPlayer(e.Entity))
                shares.Update(e.Entity, e.Value);
        });
        Events.On<PlayerJoinedEvent>(e => shares.Update(e.Player.Entity, marker.Get(e.Player.Entity)));
        Events.On<PlayerLeftEvent>(e => shares.Remove(e.Player.Entity));
        Events.On<ServerStoppingEvent>(_ => shares.Clear());

        // A hot reload keeps the equipped perk but doesn't repeat the join or attribute-change events.
        mod.Context.Scheduler.Post(() =>
        {
            if (!Players.Available) return;
            foreach (var p in Players.All) shares.Update(p.Entity, marker.Get(p.Entity));
        });
    }

    internal sealed class WildBounty(Func<EntityId, double, IDisposable> add)
    {
        private readonly Dictionary<EntityId, IDisposable> _active = new();

        public void Update(EntityId player, double value)
        {
            if (player.IsNone) return;
            if (value <= 0) Remove(player);
            else if (!_active.ContainsKey(player)) _active.Add(player, add(player, value));
        }

        public void Remove(EntityId player)
        {
            if (_active.Remove(player, out var share)) share.Dispose();
        }

        public void Clear()
        {
            foreach (var share in _active.Values) share.Dispose();
            _active.Clear();
        }
    }
}
