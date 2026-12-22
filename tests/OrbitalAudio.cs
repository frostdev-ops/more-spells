// SPDX-License-Identifier: MIT
using System.Text.Json;
using MoreSpells;

internal static class OrbitalAudio
{
    public static void PositionalMix()
    {
        var recipe = JsonDocument.Parse(File.ReadAllText("assets/cook.json")).RootElement;
        var cues = recipe.GetProperty("steps").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString());
        var files = JsonDocument.Parse(File.ReadAllText("assets/assets.json")).RootElement
            .GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("file").GetString()).ToHashSet();
        // The two transients need to be ready immediately on the first cast. The body
        // and tail are separate streams so their first reads cannot delay those attacks.
        // The last two are one player's own (OrbitalShow): no place in the world, both ears.
        const int Beam = OrbitalStrike.BeamMs, Impact = OrbitalStrike.ImpactMs;
        var stages = new (string Id, int DurationMs, int StartMs, int Ears)[]
        {
            ("focus", 2250, OrbitalStrike.GateMs, 1), ("fire", 800, Beam, 1), ("lance", 1420, Beam, 1),
            ("fall", 1450, OrbitalStrike.PulseMs, 1), ("break", 990, Impact, 1), ("rolling", 10750, Impact, 1),
            ("ride", 5700, 0, 2), ("front", 2800, Impact + 667, 2)
        };
        var (world, all) = (new double[48000 * 18], new double[48000 * 18]);
        foreach (var (id, duration, start, ears) in stages)
        {
            var name = "orbital-" + id;
            var step = cues[name];
            var cue = step.GetProperty("cue");
            var placed = cue.TryGetProperty("positional", out var range);
            if (cue.GetProperty("scene").GetString() != "Sfx" || placed != (ears == 1) || placed && range.GetProperty("max").GetDouble() != 220 ||
                !files.Contains($"cooked/sound/{name}.cue.bin") || !files.Contains($"cooked/sound/{name}.sound.bin") ||
                files.Contains($"cooked/sound/{name}.qoa") != (duration > 1000))
                throw new InvalidDataException($"Incorrect spatial cue or cooking manifest for {name}");

            // The synthesizer writes canonical 16-bit PCM with no optional chunks.
            var data = File.ReadAllBytes(Path.Combine("assets", step.GetProperty("src").GetString()));
            if (data.Length != 44 + duration * 96 * ears || BitConverter.ToUInt16(data, 20) != 1 ||
                BitConverter.ToUInt16(data, 22) != ears || BitConverter.ToUInt32(data, 24) != 48000 ||
                BitConverter.ToUInt16(data, 34) != 16)
                throw new InvalidDataException($"Incorrect timing or format for {name}");
            var volume = cue.GetProperty("volume").GetDouble();
            double peak = 0;
            for (int i = 0; i < duration * 48; ++i)
            {
                var sample = BitConverter.ToInt16(data, 44 + 2 * i * ears) / 32768d;
                peak = Math.Max(peak, Math.Abs(sample));
                all[start * 48 + i] += sample * volume;
                if (placed) world[start * 48 + i] += sample * volume;
            }
            if (peak is < 0.1 or > 0.83) throw new InvalidDataException($"Check levels on {name}");
        }
        double Loud(int from, int to) => Math.Sqrt(all[(from * 48)..(to * 48)].Average(x => x * x));
        // The last tenth of a second before contact is silent, and nothing is louder than what follows it.
        if (Loud(Impact - 90, Impact - 5) > 1e-6 || Loud(Impact, Impact + 400) < 1.5 * Loud(Beam, Beam + 400))
            throw new InvalidDataException("Contact needs its silence and its weight.");
        if (Loud(3930, 3975) > 0.1 * Loud(3400, 3800)) throw new InvalidDataException("The hush is not quiet.");
        if (world.Max(Math.Abs) >= .95 || all.Max(Math.Abs) >= 1) throw new InvalidDataException("Orbital mix lacks peak headroom.");
    }
}
