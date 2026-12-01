namespace Wordline.Editing;

public enum JoinSide { Before, After }
public enum JoinCurve { Linear, EqualPower }

public sealed class JoinTransition
{
    public string left = "";
    public string right = "";
    public long left_source_end;
    public long right_source_start;
    public int samples;
    public JoinSide side;
    public JoinCurve curve;
}

public sealed record JoinEdges(Clip Left, Clip Right, long Seam, int Before, int After);

public static class JoinTransitions
{
    private const string Key = "wordline.audio.join";
    public const int Rate = 48000;
    public const int Maximum = Rate / 10;

    public static long Sample(double seconds) => checked((long)Math.Round(seconds * Rate));
    public static double Time(long sample) => sample / (double)Rate;

    public static IReadOnlyList<JoinTransition> Read(Sequence sequence)
    {
        var extension = sequence.extensions.SingleOrDefault(item => item.@namespace == Key);
        if (extension == null) return [];
        if (extension.version != "1" || !extension.payload.TryGetValue("items", out var value) || value is not string json)
            throw new InvalidDataException("Transiciones Smart Join incompatibles.");
        return Store.Json().Deserialize<List<JoinTransition>>(json)
            ?? throw new InvalidDataException("Transiciones Smart Join dañadas.");
    }

    private static void Write(Sequence sequence, IReadOnlyList<JoinTransition> joins)
    {
        sequence.extensions.RemoveAll(item => item.@namespace == Key);
        if (joins.Count == 0) return;
        sequence.extensions.Add(new Extension
        {
            @namespace = Key, version = "1",
            payload = new Dictionary<string, object> { ["items"] = Store.Json().Serialize(joins) }
        });
    }

    private static long MediaLength(Project project, Clip clip) =>
        Sample(project.assets.Single(asset => asset.id == clip.asset_id).streams.Single(stream => stream.id == clip.stream_id).duration.Seconds);

    public static JoinEdges At(Project project, long seam)
    {
        var sequence = project.Active;
        var track = sequence.tracks.SingleOrDefault(item => item.kind == "audio" && item.enabled && !item.locked);
        if (track == null) throw new InvalidOperationException("Selecciona una pista de audio activa y desbloqueada.");
        var left = sequence.clips.SingleOrDefault(clip => clip.enabled && clip.track_id == track.id && Sample(clip.End) == seam);
        var right = sequence.clips.SingleOrDefault(clip => clip.enabled && clip.track_id == track.id && Sample(clip.timeline_start.Seconds) == seam);
        if (left == null || right == null) throw new InvalidOperationException("Coloca el lector cerca de un corte entre dos fragmentos contiguos.");
        return Edges(project, left, right);
    }

    private static JoinEdges Edges(Project project, Clip left, Clip right)
    {
        var seam = Sample(right.timeline_start.Seconds);
        long limit = Math.Min(Maximum, Math.Min(Sample(left.duration.Seconds) / 2, Sample(right.duration.Seconds) / 2));
        // A blend uses real source material. Restrict this first version to normal-speed clips.
        if (left.speed.Seconds != 1 || right.speed.Seconds != 1 || left.effects.Any(effect => effect.enabled) || right.effects.Any(effect => effect.enabled))
            return new JoinEdges(left, right, seam, 0, 0);
        int before = (int)Math.Clamp(Sample(right.source_in.Seconds), 0, limit);
        int after = (int)Math.Clamp(MediaLength(project, left) - Sample(left.source_in.Seconds + left.duration.Seconds), 0, limit);
        return new JoinEdges(left, right, seam, before, after);
    }

    public static void Set(Project project, long seam, int samples, JoinSide side, JoinCurve curve)
    {
        var edges = At(project, seam);
        var joins = Read(project.Active).Where(item => item.left != edges.Left.id || item.right != edges.Right.id).ToList();
        if (samples > 0)
        {
            if (!Enum.IsDefined(side) || !Enum.IsDefined(curve) || samples > (side == JoinSide.Before ? edges.Before : edges.After))
                throw new ArgumentException("El fundido excede el audio disponible alrededor del corte.");
            joins.Add(new JoinTransition
            {
                left = edges.Left.id, right = edges.Right.id,
                left_source_end = Sample(edges.Left.source_in.Seconds + edges.Left.duration.Seconds),
                right_source_start = Sample(edges.Right.source_in.Seconds), side = side, curve = curve, samples = samples
            });
        }
        Write(project.Active, joins);
    }

    private static bool Matches(Project project, Sequence sequence, JoinTransition item)
    {
        if (item == null || item.samples <= 0 || !Enum.IsDefined(item.side) || !Enum.IsDefined(item.curve)) return false;
        var left = sequence.clips.Find(clip => clip.id == item.left);
        var right = sequence.clips.Find(clip => clip.id == item.right);
        if (left == null || right == null || !left.enabled || !right.enabled || left.track_id != right.track_id ||
            Sample(left.End) != Sample(right.timeline_start.Seconds)) return false;
        var edges = Edges(project, left, right);
        return item.left_source_end == Sample(left.source_in.Seconds + left.duration.Seconds) &&
               item.right_source_start == Sample(right.source_in.Seconds) &&
               item.samples <= (item.side == JoinSide.Before ? edges.Before : edges.After);
    }

    public static void Validate(Project project, Sequence sequence)
    {
        var joins = Read(sequence);
        if (joins.Any(item => !Matches(project, sequence, item)) ||
            joins.GroupBy(item => item.left).Any(group => group.Count() != 1) ||
            joins.GroupBy(item => item.right).Any(group => group.Count() != 1))
            throw new InvalidDataException("Una transición Smart Join ya no coincide con su corte.");
    }

    public static void Prune(Project project)
    {
        foreach (var sequence in project.sequences)
        {
            var original = Read(sequence);
            var valid = original.Where(item => Matches(project, sequence, item)).ToArray();
            if (valid.Length != original.Count) Write(sequence, valid);
        }
    }
}
