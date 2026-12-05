// Runs the mod's VoiceScript.Plan over bubble texts and compares it with the cue list the Python
// side expects (cues() in tools/voice_tts.py). tools/check_static.py builds and calls this.
// Input JSON: { dictionary: { text: clip }, cases: [{ text, expected: [[clip, gap], ...] }] }.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using TakamatsuPet;

// The texts are Chinese; a GBK console would garble them before anyone could read the difference.
Console.OutputEncoding = new UTF8Encoding(false);

var input = JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;
var dictionary = new Dictionary<string, string>();
foreach (var pair in input.GetProperty("dictionary").EnumerateObject())
{
    dictionary[pair.Name] = pair.Value.GetString() ?? "";
}
int total = 0, failed = 0;
var missing = new HashSet<string>();
foreach (var test in input.GetProperty("cases").EnumerateArray())
{
    total++;
    string text = test.GetProperty("text").GetString() ?? "";
    var expected = new List<(string Clip, float Gap)>();
    foreach (var cue in test.GetProperty("expected").EnumerateArray())
    {
        var values = cue.EnumerateArray().ToArray();
        expected.Add((values[0].GetString() ?? "", (float)values[1].GetDouble()));
    }
    List<VoiceScript.Cue> actual = VoiceScript.Plan(text, dictionary, token => missing.Add(token));
    bool same = actual.Count == expected.Count;
    if (same)
    {
        for (int i = 0; i < actual.Count; i++)
        {
            if (!dictionary.TryGetValue(actual[i].Key, out string clip) || clip != expected[i].Clip
                || Math.Abs(actual[i].Gap - expected[i].Gap) > 1e-4)
            {
                same = false;
                break;
            }
        }
    }
    if (!same)
    {
        failed++;
        if (failed <= 10)
        {
            Console.WriteLine("MISMATCH " + text);
            Console.WriteLine("  expected " + string.Join(" | ", expected.Select(e => $"{e.Clip}@{e.Gap:0.00}")));
            Console.WriteLine("  actual   " + string.Join(" | ", actual.Select(c => $"{dictionary.GetValueOrDefault(c.Key, c.Key)}@{c.Gap:0.00}")));
        }
    }
}
Console.WriteLine($"cases {total}, mismatches {failed}, unvoiced tokens {missing.Count}");
return failed == 0 ? 0 : 1;
