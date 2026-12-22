using System.Text.Json;
using Kita.Entries;

namespace Kita.Ideas;

/// <summary>
/// Reads the answer of the AI. It is content from a stranger: strict JSON with exactly the fields of the kind, three drafts, every text within the limits of a person's input, and the finished entry checked by the same
/// <see cref="EntryChecks.Clean"/> as a form. Anything else is no answer at all (null): never a half entry.
/// </summary>
public static class IdeaAnswer
{
    private sealed class Bad : Exception;

    public static List<Idea>? Parse(string answer, IdeaRequest request)
    {
        var (from, to) = KitaWords.DefaultAges(request.Band);
        try
        {
            using var doc = JsonDocument.Parse(Unfenced(answer), new JsonDocumentOptions { MaxDepth = 8 });
            var drafts = Fields(doc.RootElement, "drafts")["drafts"];
            var all = Array(drafts, IdeaRules.Drafts);
            if (all.Count != IdeaRules.Drafts) throw new Bad();
            return [.. all.Select(d => One(d, request, from, to))];
        }
        catch (Exception x) when (x is Bad or JsonException) { return null; }
    }

    // one surrounding code fence is taken off; nothing else around the JSON is allowed
    private static string Unfenced(string answer)
    {
        var s = answer.Trim();
        if (!s.StartsWith("```", StringComparison.Ordinal) || !s.EndsWith("```", StringComparison.Ordinal)) return s;
        var first = s.IndexOf('\n');
        return first < 0 || s.Length - 3 <= first ? s : s[(first + 1)..^3];
    }

    private static Idea One(JsonElement d, IdeaRequest request, int? from, int? to)
    {
        var entryKind = IdeaRules.EntryKind(request.Kind);
        string[] body = entryKind switch { "song" => ["verses"], "fingergame" => ["lines"], _ => ["goal", "material", "steps"] };
        var f = Fields(d, ["kind", "title", "summary", "duration", .. body]);
        if (Text(f["kind"], 20) != request.Kind) throw new Bad();
        var title = Text(f["title"], EntryChecks.MaxTitle);
        var summary = Text(f["summary"], IdeaRules.MaxSummary);
        if (f["duration"].ValueKind != JsonValueKind.Number || !f["duration"].TryGetInt32(out var minutes) || minutes is < 1 or > 480) throw new Bad();

        var entry = new EntryInput(entryKind, title, request.Theme?.ToString("D"), from?.ToString(), to?.ToString(),
            request.Kind switch { "movement" => ["bewegung"], "creative" => ["kreativ"], _ => [] });
        entry = entryKind switch
        {
            "song" => entry with { Chordpro = Song(f["verses"]) },
            "fingergame" => entry with { Form = "finger", Lines = string.Join('\n', Array(f["lines"], EntryChecks.MaxFingerLines).Select(Finger)) },
            _ => entry with
            {
                Duration = minutes.ToString(), Goal = Text(f["goal"], EntryChecks.MaxGoal),
                Material = string.Join('\n', Array(f["material"], EntryChecks.MaxMaterial).Select(m => Text(m, EntryChecks.MaxMaterialLine))),
                Steps = string.Join('\n', Array(f["steps"], EntryChecks.MaxSteps).Select(Step)),
            },
        };
        if (!EntryChecks.Clean(entry).Check.Ok) throw new Bad();
        return new Idea(request.Kind, title, summary, minutes, entry);
    }

    private static string Step(JsonElement e)
    {
        var f = Fields(e, "title", "text");
        // the form reads "title: text", so a colon of the title would cut it at the wrong place
        var title = Text(f["title"], EntryChecks.MaxStepLine).Replace(": ", " – ", StringComparison.Ordinal);
        return title + ": " + Text(f["text"], EntryChecks.MaxStepLine);
    }

    private static string Finger(JsonElement e)
    {
        var f = Fields(e, "text", "movement");
        var text = Text(f["text"], EntryChecks.MaxFingerLine);
        var movement = Text(f["movement"], EntryChecks.MaxFingerLine, mayBeEmpty: true);
        if (text.Contains('|') || movement.Contains('|')) throw new Bad();
        return movement.Length > 0 ? text + " | " + movement : text;
    }

    // verses of plain lyric lines: a bracket, a brace or a leading hash would be read as a chord, a command or a comment of the song format
    private static string Song(JsonElement verses)
    {
        var all = Array(verses, IdeaRules.MaxVerses).Select(v => Array(v, IdeaRules.MaxSongLines).Select(line =>
        {
            var s = Text(line, Songs.ChordPro.MaxLineLength);
            if (s.StartsWith('#') || s.AsSpan().IndexOfAny("[]{}") >= 0) throw new Bad();
            return s;
        }).ToList()).ToList();
        if (all.Sum(v => v.Count) > IdeaRules.MaxSongLines) throw new Bad();
        return string.Join("\n\n", all.Select(v => string.Join('\n', v)));
    }

    // an object with exactly these members, each once
    private static Dictionary<string, JsonElement> Fields(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new Bad();
        var found = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var p in e.EnumerateObject())
            if (!names.Contains(p.Name) || !found.TryAdd(p.Name, p.Value)) throw new Bad();
        return found.Count == names.Length ? found : throw new Bad();
    }

    private static List<JsonElement> Array(JsonElement e, int max)
    {
        if (e.ValueKind != JsonValueKind.Array) throw new Bad();
        var n = e.GetArrayLength();
        return n >= 1 && n <= max ? [.. e.EnumerateArray()] : throw new Bad();
    }

    // one line of text: no line break and no other control character
    private static string Text(JsonElement e, int max, bool mayBeEmpty = false)
    {
        if (e.ValueKind != JsonValueKind.String) throw new Bad();
        var s = e.GetString()!.Trim();
        return (s.Length > 0 || mayBeEmpty) && s.Length <= max && !s.Any(char.IsControl) ? s : throw new Bad();
    }
}
