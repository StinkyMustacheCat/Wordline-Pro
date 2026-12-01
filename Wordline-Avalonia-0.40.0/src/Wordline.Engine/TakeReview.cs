using Wordline.Editing;

namespace Wordline.Engine;

public enum TakeKind { Complete, Partial, Restart }
public sealed record TakeAttempt(AudioRange Range, string Text, TakeKind Kind, double? Similarity,
    bool TimingUncertain, double? WordsPerSecond, double? PauseLevel, bool HasReview);
public sealed record TakeGroup(string Title, bool FromScript, IReadOnlyList<TakeAttempt> Attempts);
public sealed record UntranscribedVoice(AudioRange Range, string Label);

internal static class TakeReview
{
    private const double Rate = 48000;
    private sealed record Word(TranscriptWord Item, string Term);

    public static IReadOnlyList<UntranscribedVoice> FindUntranscribed(TranscriptData transcript, double duration, CancellationToken token)
    {
        var known = new List<AudioRange>();
        foreach (var word in transcript.words.Where(word => word.end > word.start && !string.IsNullOrWhiteSpace(word.text))
                     .OrderBy(word => word.start))
        {
            token.ThrowIfCancellationRequested();
            var range = new AudioRange(word.start / Rate, word.end / Rate);
            if (known.Count > 0 && range.Start <= known[^1].End)
                known[^1] = known[^1] with { End = Math.Max(known[^1].End, range.End) };
            else known.Add(range);
        }

        var result = new List<UntranscribedVoice>();
        foreach (var review in transcript.reviews.Where(item => !item.resolved &&
                     item.label is "Posible voz" or "Voz ininteligible").OrderBy(item => item.start))
        {
            token.ThrowIfCancellationRequested();
            double start = Math.Clamp(review.start / Rate, 0, duration), end = Math.Clamp(review.end / Rate, 0, duration);
            int index = known.BinarySearch(new AudioRange(0, start), Comparer<AudioRange>.Create((a, b) => a.End.CompareTo(b.End)));
            if (index < 0) index = ~index;
            void Add(double until)
            {
                if (until - start >= .18) result.Add(new UntranscribedVoice(new AudioRange(start, until), review.label));
            }
            for (; index < known.Count && start < end && known[index].Start < end; index++)
            {
                Add(known[index].Start);
                start = Math.Max(start, known[index].End);
            }
            Add(end);
        }
        return result.Distinct().OrderBy(item => item.Range.Start).ToArray();
    }

    public static IReadOnlyList<TakeGroup> FindTakes(TranscriptData transcript, string script,
        double duration, IReadOnlyList<double> levels, CancellationToken token)
    {
        var words = transcript.words.Where(item => item.end > item.start && item.start >= 0 && item.end / Rate <= duration)
            .OrderBy(item => item.start).ToArray();
        var results = new List<TakeGroup>();
        if (words.Length == 0) return results;

        var reviews = transcript.reviews.Where(item => !item.resolved).OrderBy(item => item.start).ToArray();
        TakeAttempt Describe(AudioRange range, string text, TakeKind kind, double? similarity, bool uncertain, bool byBlock)
        {
            double? pace = byBlock ? null : WordFinderIndex.Terms(text).Count / (range.End - range.Start);
            var quiet = new List<double>();
            if (!byBlock)
            {
                int first = FirstWordEndingAfter(words, range.Start);
                double previous = range.Start;
                for (int i = first; i < words.Length && words[i].start / Rate < range.End; i++)
                {
                    double start = Math.Min(range.End, words[i].start / Rate);
                    int left = Math.Max(0, (int)Math.Ceiling(previous * 10));
                    int right = Math.Min(levels.Count, (int)Math.Floor(start * 10));
                    for (int bin = left; bin < right; bin++) quiet.Add(levels[bin]);
                    previous = Math.Max(previous, words[i].end / Rate);
                }
            }
            double? pauseLevel = quiet.Count == 0 ? null : 20 * Math.Log10(Math.Max(.00001, quiet.Average()));
            bool hasReview = reviews.Any(item => item.start / Rate < range.End && item.end / Rate > range.Start);
            return new TakeAttempt(range, text, kind, similarity, uncertain || byBlock, pace, pauseLevel, hasReview);
        }

        ParallelReport? report = null;
        if (!string.IsNullOrWhiteSpace(script) && words.Any(item => WordFinderIndex.Terms(item.text).Count > 0))
        {
            try { report = ParallelWord.Align(script, transcript, token); }
            catch (ArgumentException) { /* An optional script can be too long or contain only punctuation. */ }
        }
        if (report != null)
        {
            var preferred = report.Lines.Where(row => row.Preferred != null).Select(row => (Row: row, Range: MatchRange(row.Preferred!))).ToArray();
            foreach (var row in report.Lines)
            {
                token.ThrowIfCancellationRequested();
                if (row.Preferred is not SpokenMatch primary || WordFinderIndex.Terms(row.Script).Count < 3) continue;
                var attempts = new List<SpokenMatch> { primary };
                foreach (var candidate in row.Alternatives.Where(match => match.Similarity >= .7))
                {
                    var range = MatchRange(candidate);
                    if (Math.Abs(range.Start - primary.Start / Rate) > 20 ||
                        preferred.Any(other => !ReferenceEquals(other.Row, row) && other.Range.Overlaps(range)) ||
                        attempts.Any(other => MatchRange(other).Overlaps(range))) continue;
                    attempts.Add(candidate);
                }
                if (attempts.Count < 2) continue;
                var options = attempts.Where(match => Valid(MatchRange(match), duration)).OrderBy(match => match.Start)
                    .Select(match => Describe(MatchRange(match), match.Text,
                        match.Similarity >= .999 ? TakeKind.Complete : TakeKind.Partial,
                        match.Similarity, match.Uncertain, match.ByBlock)).ToArray();
                if (options.Length >= 2) results.Add(new TakeGroup(row.Script, true, options));
            }
        }

        if (transcript.timing_detail == "cue") return Ordered(results);
        var terms = words.Select(word => new Word(word, NormalTerm(word.text))).ToArray();
        var occupied = new bool[terms.Length];
        var scriptLines = report?.Lines.Where(row => row.Preferred is { Similarity: >= .999 })
            .Select(row => MatchRange(row.Preferred!)).ToArray() ?? [];

        AudioRange Range(int start, int count) => new(terms[start].Item.start / Rate, terms[start + count - 1].Item.end / Rate);
        TakeAttempt Attempt(int start, int count, TakeKind kind)
        {
            var items = terms.AsSpan(start, count).ToArray().Select(word => word.Item).ToArray();
            return Describe(Range(start, count), string.Join(" ", items.Select(item => item.text)), kind, null,
                items.Any(item => item.timing_uncertain), false);
        }

        for (int i = 0; i + 5 < terms.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (occupied[i] || terms[i].Term.Length == 0) continue;
            for (int j = i + 3; j + 2 < terms.Length && j - i <= 80 && (words[j].start - words[i].end) / Rate <= 18; j++)
            {
                if (occupied[j] || terms[j].Term != terms[i].Term) continue;
                if (i > 0 && !Boundary(words, i) && !Boundary(words, j) && terms[i - 1].Term == terms[j - 1].Term) continue;
                int length = MatchPrefix(terms, occupied, i, j);
                if (length < (Boundary(words, i) || Boundary(words, j) ? 3 : 4)) continue;
                int first = length, second = length;
                bool restart = Boundary(words, i + length) && !Boundary(words, j + length);
                if (restart)
                    while (second < 24 && j + second < words.Length && !occupied[j + second] &&
                           !Boundary(words, j + second)) second++;
                if (!Valid(Range(i, first), duration) || !Valid(Range(j, second), duration) ||
                    Range(i, first).Overlaps(Range(j, second))) continue;
                var firstRange = Range(i, first);
                var secondRange = Range(j, second);
                if (scriptLines.Any(firstRange.Overlaps) && scriptLines.Any(secondRange.Overlaps) &&
                    !results.Any(group => group.Attempts.Any(take => take.Range.Overlaps(firstRange)) &&
                                          group.Attempts.Any(take => take.Range.Overlaps(secondRange)))) continue;
                var options = new List<TakeAttempt> { Attempt(i, first, restart ? TakeKind.Restart : TakeKind.Complete), Attempt(j, second, TakeKind.Complete) };
                for (int k = j + second; k + second <= words.Length && k - j <= 80 && (words[k].start - words[j].end) / Rate <= 18; k++)
                {
                    if (terms[k].Term != terms[j].Term || MatchPrefix(terms, occupied, j, k) != second ||
                        Range(k, second).Overlaps(options[^1].Range) || !Valid(Range(k, second), duration) ||
                        scriptLines.Any(Range(k, second).Overlaps)) continue;
                    options.Add(Attempt(k, second, TakeKind.Complete));
                    k += second - 1;
                }
                foreach (var take in options)
                    for (int at = FirstWordEndingAfter(words, take.Range.Start); at < words.Length && words[at].start / Rate < take.Range.End; at++)
                        occupied[at] = true;
                var matching = results.Where(group => group.FromScript &&
                    group.Attempts.Any(take => options.Any(option => option.Range.Overlaps(take.Range)))).ToArray();
                if (matching.Length == 0) results.Add(new TakeGroup(options[1].Text, false, options));
                else if (matching.Length == 1)
                {
                    var group = matching[0];
                    var additions = options.Where(option => !group.Attempts.Any(take => take.Range.Overlaps(option.Range)) &&
                        !scriptLines.Any(option.Range.Overlaps));
                    results[results.IndexOf(group)] = group with { Attempts = group.Attempts.Concat(additions)
                        .OrderBy(take => take.Range.Start).ToArray() };
                }
                break;
            }
        }
        return Ordered(results);
    }

    private static int MatchPrefix(Word[] words, bool[] occupied, int i, int j)
    {
        int length = 0;
        while (length < 24 && i + length < j && j + length < words.Length && !occupied[i + length] &&
               !occupied[j + length] && words[i + length].Term.Length > 0 && words[i + length].Term == words[j + length].Term)
        {
            if (length > 0 && (words[i + length].Item.start - words[i + length - 1].Item.end > .8 * Rate ||
                words[j + length].Item.start - words[j + length - 1].Item.end > .8 * Rate ||
                words[i + length - 1].Item.text.TrimEnd().EndsWithAnySentenceMark() ||
                words[j + length - 1].Item.text.TrimEnd().EndsWithAnySentenceMark())) break;
            length++;
        }
        return length;
    }

    private static bool Boundary(TranscriptWord[] words, int index) => index == 0 || index >= words.Length ||
        words[index].start - words[index - 1].end >= .28 * Rate ||
        words[index - 1].text.TrimEnd().EndsWithAnySentenceMark();

    private static bool EndsWithAnySentenceMark(this string text) => text.Length > 0 && ".!?…".Contains(text[^1]);
    private static string NormalTerm(string text)
    {
        var terms = WordFinderIndex.Terms(text);
        return terms.Count == 1 ? terms[0] : "";
    }

    private static int FirstWordEndingAfter(TranscriptWord[] words, double time)
    {
        // Starts are sorted. Look up by start, then include words overlapping that boundary.
        int left = 0, right = words.Length;
        while (left < right)
        {
            int middle = left + (right - left) / 2;
            if (words[middle].start / Rate < time) left = middle + 1;
            else right = middle;
        }
        while (left > 0 && words[left - 1].end / Rate > time) left--;
        return left;
    }

    private static AudioRange MatchRange(SpokenMatch match) => new(match.Start / Rate, match.End / Rate);
    private static bool Valid(AudioRange range, double duration) => range.Start >= 0 && range.End <= duration && range.End > range.Start;
    private static TakeGroup[] Ordered(List<TakeGroup> groups) => groups.OrderBy(group => group.Attempts[0].Range.Start).ToArray();
}
