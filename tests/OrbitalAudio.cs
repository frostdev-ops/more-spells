// SPDX-License-Identifier: MIT
using System.Text.Json;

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
        var stages = new (string Id, int DurationMs, int StartMs)[]
        {
            ("focus", 2250, 0), ("fire", 800, 2250), ("lance", 4650, 2250),
            ("fall", 2440, 4350), ("break", 990, 6900), ("rolling", 10750, 6900)
        };
        var mix = new double[48000 * 18];
        foreach (var (id, duration, start) in stages)
        {
            var name = "orbital-" + id;
            var step = cues[name];
            var cue = step.GetProperty("cue");
            var range = cue.GetProperty("positional");
            if (cue.GetProperty("scene").GetString() != "Sfx" || range.GetProperty("max").GetDouble() != 220 ||
                !files.Contains($"cooked/sound/{name}.cue.bin") || !files.Contains($"cooked/sound/{name}.sound.bin") ||
                files.Contains($"cooked/sound/{name}.qoa") != (duration > 1000))
                throw new InvalidDataException($"Incorrect spatial cue or cooking manifest for {name}");

            // The synthesizer writes canonical 16-bit mono PCM with no optional chunks.
            var data = File.ReadAllBytes(Path.Combine("assets", step.GetProperty("src").GetString()));
            if (data.Length != 44 + duration * 96 || BitConverter.ToUInt16(data, 20) != 1 ||
                BitConverter.ToUInt16(data, 22) != 1 || BitConverter.ToUInt32(data, 24) != 48000 ||
                BitConverter.ToUInt16(data, 34) != 16)
                throw new InvalidDataException($"Incorrect timing or format for {name}");
            var volume = cue.GetProperty("volume").GetDouble();
            double peak = 0;
            for (int i = 0; i < duration * 48; ++i)
            {
                var sample = BitConverter.ToInt16(data, 44 + 2 * i) / 32768d;
                peak = Math.Max(peak, Math.Abs(sample));
                mix[start * 48 + i] += sample * volume;
            }
            if (peak is < 0.1 or > 0.83) throw new InvalidDataException($"Check levels on {name}");
        }
        if (mix.Max(x => Math.Abs(x)) >= .95) throw new InvalidDataException("Orbital mix lacks peak headroom.");
    }
}
