#nullable enable
using System.Text.RegularExpressions;

namespace Wordline.Editing;

public enum ParallelStatus { Matched, Partial, Ambiguous, Missing, OutsideScript }

public sealed record SpokenMatch(long Start, long End, string Text, double Similarity, bool ByBlock, bool Uncertain);
public sealed record ParallelRow(int? Line, string Script, ParallelStatus Status, SpokenMatch? Preferred, IReadOnlyList<SpokenMatch> Alternatives);
public sealed record ParallelReport(IReadOnlyList<ParallelRow> Lines, IReadOnlyList<ParallelRow> OutsideScript, bool Limited);

/// <summary>Aligns script lines to existing timed text. It never changes the project.</summary>
public static partial class ParallelWord
{
    private sealed record Token(string Text, TranscriptWord Word);
    private sealed record ScriptLine(int Number, string Text, IReadOnlyList<string> Terms);
    private sealed record Candidate(int Start, int End, double Score);
    private sealed record Link(double Weight, int Line, Candidate Candidate, Link? Previous);
    private readonly record struct Cell(int Cost, int Hits);

    [GeneratedRegex(@"(?<=[.!?…])\s+(?=[¿¡\p{Lu}])")]
    private static partial Regex SentenceBoundary();

    public static ParallelReport Align(string script, TranscriptData transcript, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var lines = ReadLines(script).ToArray();
        if (lines.Length == 0) throw new ArgumentException("Pega un guion con texto para comparar.");
        if (lines.Length > 1500) throw new ArgumentException("Compara hasta 1.500 líneas o fragmentos por vez.");

        var words = transcript.words.Where(word => word.end > word.start).OrderBy(word => word.start).ToArray();
        var tokens = words.SelectMany(word => WordFinderIndex.Terms(word.text).Select(term => new Token(term, word))).ToArray();
        if (tokens.Length == 0) throw new InvalidOperationException("Analiza el audio o importa la transcripción antes de comparar el guion.");
        var positions = new Dictionary<string, List<int>>();
        for (int i = 0; i < tokens.Length; i++)
        {
            if (!positions.TryGetValue(tokens[i].Text, out var list)) positions.Add(tokens[i].Text, list = []);
            list.Add(i);
        }

        bool limited = false;
        var candidates = new Candidate[lines.Length][];
        var index = new Link?[tokens.Length + 2];
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            candidates[i] = Find(lines[i].Terms, tokens, positions, token, ref limited);
            var next = new List<Link>();
            foreach (var match in candidates[i])
            {
                var previous = BestEndingAt(index, match.Start);
                next.Add(new Link((previous?.Weight ?? 0) + match.Score - .43, i, match, previous));
            }
            // Publish a line together so that two candidates from it cannot follow each other.
            foreach (var match in next) Remember(index, match);
        }

        var chosen = new Candidate?[lines.Length];
        for (var link = BestEndingAt(index, tokens.Length); link != null; link = link.Previous)
            chosen[link.Line] = link.Candidate;

        var covered = new bool[tokens.Length];
        var rows = new List<ParallelRow>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var line = lines[i];
            var match = chosen[i];
            var available = candidates[i];
            if (match != null) Cover(covered, match);
            foreach (var alternative in available.Where(item => item.Score >= .9)) Cover(covered, alternative);
            var preferred = match == null ? null : Describe(match, tokens, transcript.timing_detail == "cue");
            var alternatives = available.Where(item => item != match)
                .Select(item => Describe(item, tokens, transcript.timing_detail == "cue"))
                .Where(item => preferred == null || item.Start != preferred.Start || item.End != preferred.End)
                .DistinctBy(item => (item.Start, item.End)).ToArray();

            ParallelStatus status;
            if (match == null)
                status = alternatives.Length == 0 ? ParallelStatus.Missing : ParallelStatus.Ambiguous;
            else if (alternatives.Any(item => item.Similarity >= Math.Max(.7, match.Score - .08)))
                status = ParallelStatus.Ambiguous;
            else
                status = match.Score > .999 ? ParallelStatus.Matched : ParallelStatus.Partial;

            rows.Add(new ParallelRow(line.Number, line.Text, status, preferred, alternatives));
        }

        // Work with whole timed items. An unmatched word inside a cue does not get invented times.
        var usedWords = tokens.Where((item, i) => covered[i]).Select(item => item.Word).ToHashSet();
        return new ParallelReport(rows, GroupUnmatched(words, usedWords, transcript.timing_detail == "cue"), limited);
    }

    private static IEnumerable<ScriptLine> ReadLines(string script)
    {
        if (script == null || script.Length > 180_000) throw new ArgumentException("El guion debe tener menos de 180.000 caracteres.");
        var source = script.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < source.Length; i++)
        {
            foreach (string sentence in SentenceBoundary().Split(source[i].Trim()))
            {
                var terms = WordFinderIndex.Terms(sentence);
                if (terms.Count == 0) continue;
                if (terms.Count > 64)
                    throw new ArgumentException($"Divide la línea {i + 1} en frases de hasta 64 palabras.");
                yield return new ScriptLine(i + 1, sentence, terms);
            }
        }
    }

    private static Candidate[] Find(IReadOnlyList<string> terms, Token[] tokens, Dictionary<string, List<int>> positions,
        CancellationToken token, ref bool limited)
    {
        var anchors = Enumerable.Range(0, terms.Count).Where(i => positions.ContainsKey(terms[i]))
            .OrderBy(i => positions[terms[i]].Count).Take(10).ToArray();
        var votes = new Dictionary<int, int>();
        foreach (int anchor in anchors)
        {
            var list = positions[terms[anchor]];
            int stride = Math.Max(1, (list.Count + 599) / 600);
            if (stride != 1) limited = true;
            for (int i = 0; i < list.Count; i += stride)
            {
                int start = list[i] - anchor;
                // Offsets absorb a small word insertion or omission before an anchor.
                int radius = terms.Count < 3 ? 0 : 2;
                for (int offset = -radius; offset <= radius; offset++)
                {
                    int value = start + offset;
                    if (value >= 0 && value < tokens.Length)
                        votes[value] = votes.GetValueOrDefault(value) + (offset == 0 ? 3 : 1);
                }
            }
        }
        if (votes.Count > 260) limited = true;
        var found = new List<Candidate>();
        foreach (var start in votes.OrderByDescending(item => item.Value).ThenBy(item => item.Key).Take(260))
        {
            token.ThrowIfCancellationRequested();
            var candidate = Evaluate(terms, tokens, start.Key);
            if (candidate != null) found.Add(candidate);
        }

        var distinct = new List<Candidate>();
        foreach (var match in found.OrderByDescending(item => item.Score).ThenBy(item => item.Start))
        {
            if (distinct.Any(item =>
                Math.Min(match.End, item.End) - Math.Max(match.Start, item.Start) >= .55 * Math.Min(match.End - match.Start, item.End - item.Start)))
                continue;
            if (distinct.Count >= 32) { limited = true; break; }
            distinct.Add(match);
        }
        return distinct.ToArray();
    }

    private static Candidate? Evaluate(IReadOnlyList<string> terms, Token[] tokens, int start)
    {
        int length = terms.Count;
        if (length < 3)
        {
            if (start + length > tokens.Length) return null;
            for (int i = 0; i < length; i++) if (terms[i] != tokens[start + i].Text) return null;
            return new Candidate(start, start + length, 1);
        }

        int tolerance = Math.Min(12, Math.Max(2, length / 3));
        int window = Math.Min(tokens.Length - start, length + tolerance);
        var last = new Cell[window + 1];
        var next = new Cell[window + 1];
        for (int j = 0; j <= window; j++) last[j] = new Cell(j, 0);
        for (int i = 1; i <= length; i++)
        {
            next[0] = new Cell(i, 0);
            for (int j = 1; j <= window; j++)
            {
                bool hit = terms[i - 1] == tokens[start + j - 1].Text;
                var substitution = new Cell(last[j - 1].Cost + (hit ? 0 : 1), last[j - 1].Hits + (hit ? 1 : 0));
                next[j] = Best(substitution, Best(new Cell(last[j].Cost + 1, last[j].Hits),
                    new Cell(next[j - 1].Cost + 1, next[j - 1].Hits)));
            }
            (last, next) = (next, last);
        }

        Candidate? best = null;
        for (int j = Math.Max(2, length - tolerance); j <= window; j++)
        {
            var cell = last[j];
            double score = 1 - cell.Cost / (double)Math.Max(length, j);
            if (score < .55 || cell.Hits < Math.Max(2, (int)Math.Ceiling(length * .5))) continue;
            // Avoid placing an unrelated lead-in or tail inside a proposed range.
            if (!terms.Contains(tokens[start].Text) || !terms.Contains(tokens[start + j - 1].Text))
                continue;
            if (best == null || score > best.Score) best = new Candidate(start, start + j, score);
        }
        return best;
    }

    private static Cell Best(Cell left, Cell right) =>
        left.Cost < right.Cost || (left.Cost == right.Cost && left.Hits >= right.Hits) ? left : right;

    private static Link? BestEndingAt(Link?[] tree, int token)
    {
        Link? best = null;
        for (int i = token + 1; i > 0; i -= i & -i)
            if (Better(tree[i], best)) best = tree[i];
        return best;
    }

    private static void Remember(Link?[] tree, Link link)
    {
        for (int i = link.Candidate.End + 1; i < tree.Length; i += i & -i)
            if (Better(link, tree[i])) tree[i] = link;
    }

    private static bool Better(Link? candidate, Link? existing) => candidate != null &&
        (existing == null || candidate.Weight > existing.Weight + .000001 ||
         (Math.Abs(candidate.Weight - existing.Weight) <= .000001 && candidate.Candidate.End < existing.Candidate.End));

    private static void Cover(bool[] coverage, Candidate match) =>
        Array.Fill(coverage, true, match.Start, match.End - match.Start);

    private static SpokenMatch Describe(Candidate match, Token[] tokens, bool byBlock)
    {
        var words = tokens.Skip(match.Start).Take(match.End - match.Start).Select(value => value.Word).Distinct().ToArray();
        return DescribeWords(words, match.Score, byBlock);
    }

    private static SpokenMatch DescribeWords(IReadOnlyList<TranscriptWord> words, double score, bool byBlock) =>
        new(words.Min(word => word.start), words.Max(word => word.end), string.Join(" ", words.Select(word => word.text)),
            score, byBlock, words.Any(word => word.timing_uncertain));

    private static ParallelRow[] GroupUnmatched(TranscriptWord[] words, HashSet<TranscriptWord> covered, bool byBlock)
    {
        List<ParallelRow> rows = [];
        List<TranscriptWord> group = [];
        void Flush()
        {
            if (group.Count == 0) return;
            rows.Add(new ParallelRow(null, "", ParallelStatus.OutsideScript, DescribeWords(group, 0, byBlock), []));
            group.Clear();
        }

        foreach (var word in words)
        {
            if (covered.Contains(word)) { Flush(); continue; }
            if (group.Count >= 12 || (group.Count > 0 && word.start - group[^1].end > 36000)) Flush();
            group.Add(word);
        }
        Flush();
        return rows.ToArray();
    }
}
