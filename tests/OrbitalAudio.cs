// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Text.Json;
using MoreSpells;

/// <summary>The sound files against their recipe, their manifest and the spell's beats. How they sound together is checked where
/// they are made, in tools/orbital-audio.py.</summary>
internal static class OrbitalAudio
{
    public static void PositionalMix()
    {
        var recipe = JsonDocument.Parse(File.ReadAllText("assets/cook.json")).RootElement;
        // The "gs." cues are the other spells' (tests/SpellSoundChecks.cs).
        var steps = recipe.GetProperty("steps").EnumerateArray().Where(c => !c.GetProperty("name").GetString()!.StartsWith("gs.", StringComparison.Ordinal))
            .ToDictionary(c => c.GetProperty("name").GetString()!);
        var files = JsonDocument.Parse(File.ReadAllText("assets/assets.json")).RootElement
            .GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("file").GetString()).ToHashSet();
        const int Beam = OrbitalStrike.BeamMs, Impact = OrbitalStrike.ImpactMs, Dark = Impact - OrbitalShow.BlackBeforeMs;
        // Each blow is two files: its first second plays at once, the rest is streamed and may start late.
        // The ones with two ears are one player's own (OrbitalShow): no place in the world.
        var stages = new (string Id, int DurationMs, int StartMs, int Ears)[]
        {
            ("focus", 2500, OrbitalStrike.GateMs, 1), ("fire", 960, Beam, 1), ("lance", 2500, Beam, 1),
            ("fall", 1460, OrbitalStrike.PulseMs, 1), ("break", 960, Impact, 1), ("rolling", 11390, Impact, 1),
            ("ride", 5710, 0, 2), ("blow", 960, Impact, 2), ("front", 10790, Impact + 600, 2)
        };
        foreach (var (id, duration, start, ears) in stages)
        {
            var name = "orbital-" + id;
            var step = steps[name];
            var cue = step.GetProperty("cue");
            Cue(name, cue, ears == 1 ? OrbitalStrike.SoundRange : null);
            Clip(name, step, duration, ears);
            if (start < Impact && start + duration > Dark) throw new InvalidDataException($"{name} runs into the silence before contact");
        }
        var stones = steps["orbital-stone"];
        Cue("orbital-stone", stones, OrbitalStrike.StoneRange);
        var takes = stones.GetProperty("sounds").EnumerateArray().Select(s => s.GetString()!).ToList();
        foreach (var take in takes) Clip(take, steps[take], 860, 1);
        if (takes.Distinct().Count() != 6 || steps.Count != stages.Length + takes.Count + 1)
            throw new InvalidDataException("Every step of the recipe belongs to a beat or to the stones.");

        void Cue(string name, JsonElement cue, float? range)
        {
            var placed = cue.TryGetProperty("positional", out var distance);
            if (cue.GetProperty("scene").GetString() != "Sfx" || placed != range.HasValue ||
                placed && distance.GetProperty("max").GetSingle() != range || !files.Contains($"cooked/sound/{name}.cue.bin"))
                throw new InvalidDataException($"Incorrect cue or cooking manifest for {name}");
        }

        void Clip(string name, JsonElement step, int duration, int ears)
        {
            var streamed = duration > 1000;
            var data = File.ReadAllBytes(Path.Combine("assets", step.GetProperty("src").GetString()!));
            var ok = streamed
                // FLAC: after the marker, one block's header and the block and frame sizes come 20 bits of rate, 3 of
                // channels - 1, 5 of bits - 1 and 36 of samples.
                ? data.AsSpan(0, 4).SequenceEqual("fLaC"u8) &&
                    BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(18)) == (48000UL << 44 | (ulong)(ears - 1) << 41 | 15UL << 36 | (ulong)duration * 48)
                // WAV: canonical 16-bit PCM, no optional chunks.
                : data.Length == 44 + duration * 96 * ears && BitConverter.ToUInt16(data, 20) == 1 && BitConverter.ToUInt16(data, 22) == ears &&
                    BitConverter.ToUInt32(data, 24) == 48000 && BitConverter.ToUInt16(data, 34) == 16;
            if (!ok) throw new InvalidDataException($"Incorrect timing or format for {name}");
            if (step.GetProperty("channels").GetString() != (ears == 1 ? "mono" : "stereo") ||
                !files.Contains($"cooked/sound/{name}.sound.bin") || files.Contains($"cooked/sound/{name}.qoa") != streamed)
                throw new InvalidDataException($"Incorrect channels or cooking manifest for {name}");
            if (streamed) return;
            double peak = 0;
            for (var i = 44; i < data.Length; i += 2) peak = Math.Max(peak, Math.Abs(BitConverter.ToInt16(data, i) / 32768d));
            if (peak is < 0.1 or > 0.83) throw new InvalidDataException($"Check levels on {name}");
        }
    }
}
