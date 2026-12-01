using Wordline.Editing;

namespace Wordline.Engine;

public sealed record JoinSetting(int Samples, JoinSide Side, JoinCurve Curve)
{
    public double Milliseconds => Samples * 1000d / JoinTransitions.Rate;
}

public sealed record JoinWave(JoinSide Side, float[] Outgoing, float[] Incoming);
public sealed record JoinDraft(string ProjectId, int Revision, long CutFrom, long CutUntil, int Before, int After,
    JoinSetting? Existing, JoinSetting? Suggested, string Reason, IReadOnlyList<JoinWave> Waves);

public sealed partial class EditingSession
{
    public IReadOnlyList<double> GetJoinPositions()
    {
        var project = editor.Project;
        return JoinTransitions.Read(project.Active)
            .Select(item => project.Active.clips.Single(clip => clip.id == item.right).timeline_start.Seconds).ToArray();
    }

    public async Task<JoinDraft> ProposeJoin(AudioRange? selection, double playhead, CancellationToken token)
    {
        var current = editor.Project;
        return await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var scratch = new Editor();
            scratch.Reset(Store.Copy(current));
            long from, until;
            if (selection is AudioRange range && range.End > range.Start)
            {
                from = JoinTransitions.Sample(range.Start);
                until = JoinTransitions.Sample(range.End);
                if (from <= 0 || until <= from || until >= JoinTransitions.Sample(scratch.Project.Active.Length))
                    throw new ArgumentException("Deja audio a ambos lados de la selección.");
                WaveformEditing.DeleteRange(scratch, JoinTransitions.Time(from), JoinTransitions.Time(until));
            }
            else
            {
                var ends = scratch.Project.Active.clips.Where(clip => clip.enabled)
                    .Select(clip => (clip.track_id, Sample: JoinTransitions.Sample(clip.End))).ToHashSet();
                var closest = scratch.Project.Active.clips.Where(clip => clip.enabled)
                    .Select(clip => (clip.track_id, Sample: JoinTransitions.Sample(clip.timeline_start.Seconds)))
                    .Where(ends.Contains).OrderBy(edge => Math.Abs(JoinTransitions.Time(edge.Sample) - playhead)).FirstOrDefault();
                if (closest.Sample == 0 || Math.Abs(JoinTransitions.Time(closest.Sample) - playhead) > .3)
                    throw new InvalidOperationException("Selecciona el tramo a eliminar o coloca el lector a menos de 300 ms de un empalme.");
                from = until = closest.Sample;
            }

            var project = scratch.Project;
            var edges = JoinTransitions.At(project, from);
            var existing = JoinTransitions.Read(project.Active).FirstOrDefault(item => item.right == edges.Right.id);
            var saved = existing == null ? null : new JoinSetting(existing.samples, existing.side, existing.curve);
            var transcript = TranscriptStore.Read(current);
            var waves = new List<JoinWave>();
            var candidates = new List<(JoinSetting Setting, double Score)>();
            foreach (var (side, max) in new[] { (JoinSide.Before, edges.Before), (JoinSide.After, edges.After) })
            {
                if (max < 96) continue;
                long left = JoinTransitions.Sample(edges.Left.source_in.Seconds + edges.Left.duration.Seconds);
                long right = JoinTransitions.Sample(edges.Right.source_in.Seconds);
                var outgoing = JoinProbe.Read(project, edges.Left, side == JoinSide.Before ? left - max : left, max, token);
                var incoming = JoinProbe.Read(project, edges.Right, side == JoinSide.Before ? right - max : right, max, token);
                if (outgoing.Length != max || incoming.Length != max) continue;
                waves.Add(new JoinWave(side, outgoing, incoming));
                foreach (int size in new[] { 192, 384, 720, 1152, 1728 }.Where(n => n <= max))
                {
                    long a = side == JoinSide.Before ? from - size : from;
                    long b = side == JoinSide.Before ? until - size : until;
                    if (Protected(transcript, a, a + size) || Protected(transcript, b, b + size)) continue;

                    int offset = side == JoinSide.Before ? max - size : 0;
                    double xx = 0, yy = 0, xy = 0;
                    for (int i = offset; i < offset + size; i++)
                    {
                        double x = outgoing[i], y = incoming[i];
                        xx += x * x; yy += y * y; xy += x * y;
                    }
                    double energy = Math.Max(Math.Sqrt(xx / size), Math.Sqrt(yy / size));
                    if (energy > .045) continue;
                    double correlation = xx > 0 && yy > 0 ? xy / Math.Sqrt(xx * yy) : 0;
                    var curve = correlation > .6 || energy < .005 ? JoinCurve.Linear : JoinCurve.EqualPower;
                    // Prefer quiet material and modest fades, avoiding highly anti-correlated room tone.
                    double score = energy + .012 * Math.Max(0, -correlation) + .00001 * Math.Abs(size - 384);
                    candidates.Add((new JoinSetting(size, side, curve), score));
                }
            }

            var selected = candidates.OrderBy(candidate => candidate.Score).Select(candidate => candidate.Setting).FirstOrDefault();
            string reason = selected != null ? "Propuesta sobre audio de baja energía. Escucha antes de aplicar." :
                waves.Count == 0 ? "No hay margen válido para el fundido. Prueba con otros bordes o usa corte directo." :
                "Hay voz o energía cerca de los bordes. Compara el corte directo con un fundido manual.";
            return new JoinDraft(current.id, current.revision, from, until, edges.Before, edges.After, saved, selected, reason, waves);
        }, token);
    }

    private static bool Protected(TranscriptData transcript, long start, long end) =>
        transcript.words.Any(word => word.start < end && word.end > start) ||
        transcript.reviews.Any(item => !item.resolved && (item.label is "Posible voz" or "Voz ininteligible") && item.start < end && item.end > start);

    private void CheckDraft(JoinDraft draft)
    {
        if (draft.ProjectId != editor.Project.id || draft.Revision != editor.Project.revision)
            throw new InvalidOperationException("El proyecto cambió. Abre de nuevo Smart Join.");
    }

    private static void ApplyDraft(Editor target, JoinDraft draft, JoinSetting? setting) =>
        WaveformEditing.ApplyJoin(target, draft.CutFrom, draft.CutUntil, setting?.Samples ?? 0,
            setting?.Side ?? JoinSide.Before, setting?.Curve ?? JoinCurve.Linear);

    public AudioPlayback PreviewJoin(JoinDraft draft, JoinSetting? setting)
    {
        CheckDraft(draft);
        var scratch = new Editor();
        scratch.Reset(Store.Copy(editor.Project));
        ApplyDraft(scratch, draft, setting);
        double seam = JoinTransitions.Time(draft.CutFrom);
        return new AudioPlayback(scratch.Project, Math.Max(0, seam - 1.2), Math.Min(scratch.Project.Active.Length, seam + 1.2));
    }

    public void ApplySmartJoin(JoinDraft draft, JoinSetting? setting)
    {
        CheckDraft(draft);
        ApplyDraft(editor, draft, setting);
    }

    public Task ExportWaveAsync(string path, CancellationToken token)
    {
        string destination = Path.GetFullPath(path);
        var snapshot = editor.Project;
        if (!destination.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
            snapshot.assets.Any(asset => string.Equals(Path.GetFullPath(asset.locator.path), destination, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Elige un WAV de salida distinto de los originales.");
        return Task.Run(() => AudioRender.Export(snapshot, destination, 0, token), token);
    }
}
