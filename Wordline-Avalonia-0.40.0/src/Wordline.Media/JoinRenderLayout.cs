namespace Wordline.Editing;

internal sealed record JoinRenderSection(Clip Clip, double AudibleStart, double RenderStart, double End, string Filters);

internal static class JoinRenderLayout
{
    private sealed record Fade(long Start, int Length, JoinCurve Curve, bool Incoming);

    public static IEnumerable<JoinRenderSection> Create(Sequence sequence, double seek, double stop)
    {
        var joins = JoinTransitions.Read(sequence);
        var tracks = sequence.tracks.Where(track => track.enabled).Select(track => track.id).ToHashSet();
        var clips = sequence.clips.ToDictionary(clip => clip.id);
        var incoming = joins.ToDictionary(join => join.right);
        var outgoing = joins.ToDictionary(join => join.left);
        foreach (var clip in sequence.clips.OrderBy(clip => clip.timeline_start.Seconds))
        {
            if (!clip.enabled || !tracks.Contains(clip.track_id)) continue;
            var fades = new List<Fade>(2);
            double start = clip.timeline_start.Seconds, end = clip.End;
            if (incoming.TryGetValue(clip.id, out var entry))
            {
                long seam = JoinTransitions.Sample(start);
                long fadeStart = entry.side == JoinSide.Before ? seam - entry.samples : seam;
                fades.Add(new Fade(fadeStart, entry.samples, entry.curve, true));
                start = JoinTransitions.Time(fadeStart);
            }
            if (outgoing.TryGetValue(clip.id, out var exit))
            {
                long seam = JoinTransitions.Sample(clips[exit.right].timeline_start.Seconds);
                long fadeStart = exit.side == JoinSide.Before ? seam - exit.samples : seam;
                fades.Add(new Fade(fadeStart, exit.samples, exit.curve, false));
                end = JoinTransitions.Time(fadeStart + exit.samples);
            }
            double audibleStart = Math.Max(start, seek);
            double audibleEnd = Math.Min(end, stop);
            if (audibleEnd <= audibleStart) continue;

            long firstSample = JoinTransitions.Sample(audibleStart);
            long lastSample = JoinTransitions.Sample(audibleEnd);
            var active = fades.Where(fade => fade.Start < lastSample && fade.Start + fade.Length > firstSample).ToArray();
            long renderSample = active.Length == 0 ? firstSample : Math.Min(firstSample, active.Min(fade => fade.Start));
            string filters = string.Concat(active.Select(fade =>
                ",afade=t=" + (fade.Incoming ? "in" : "out") + ":ss=" + (fade.Start - renderSample) + ":ns=" + fade.Length +
                ":curve=" + (fade.Curve == JoinCurve.EqualPower ? "qsin" : "tri")));
            if (renderSample < firstSample)
                filters += ",atrim=start_sample=" + (firstSample - renderSample) + ",asetpts=PTS-STARTPTS";
            yield return new JoinRenderSection(clip, audibleStart,
                renderSample == firstSample ? audibleStart : JoinTransitions.Time(renderSample), audibleEnd, filters);
        }
    }
}
