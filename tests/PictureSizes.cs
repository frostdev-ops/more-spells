// Every effect picture has the size tools/picture-sizes.json gives it. The game has little memory for effect pictures, and the scripts that
// make ours write them larger: tools/shrink.py brings them down.
using System.Buffers.Binary;
using System.Text.Json;

internal static class PictureSizes
{
    internal static void AsListed()
    {
        var listed = JsonSerializer.Deserialize<Dictionary<string, int[]>>(File.ReadAllText("tools/picture-sizes.json"))!;
        var there = Directory.GetFiles("vfx", "*.png").ToDictionary(f => "vfx/" + Path.GetFileName(f), f =>
        {
            var head = File.ReadAllBytes(f).AsSpan(16, 8);
            return (W: BinaryPrimitives.ReadInt32BigEndian(head), H: BinaryPrimitives.ReadInt32BigEndian(head[4..]));
        });
        var wrong = there.Keys.Union(listed.Keys).Where(n => !there.TryGetValue(n, out var s) || !listed.TryGetValue(n, out var l) || (s.W, s.H) != (l[0], l[1])).Order().ToList();
        if (wrong.Count > 0) throw new Exception("not the size in tools/picture-sizes.json (python3 -I tools/shrink.py): " + string.Join(", ", wrong));
    }
}
