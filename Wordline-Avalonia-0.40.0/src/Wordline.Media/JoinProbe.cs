using System.Buffers.Binary;

namespace Wordline.Editing;

public static class JoinProbe
{
    public static float[] Read(Project project, Clip clip, long start, int samples, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var asset = project.assets.Single(item => item.id == clip.asset_id);
        var stream = asset.streams.Single(item => item.id == clip.stream_id);
        var track = project.Active.tracks.Single(item => item.id == clip.track_id);
        long lead = stream.codec == "mp3" ? Math.Min(start, 16800) : 0;
        var arguments = "-hide_banner -loglevel error -nostdin -ss " + Tools.N(JoinTransitions.Time(start - lead)) +
            " -i " + Tools.Q(asset.locator.path) + " -map 0:" + stream.ordinal +
            " -af \"aresample=48000,atrim=start_sample=" + lead + ":end_sample=" + (lead + samples) +
            "\" -ac 1 -f f32le pipe:1";
        using var process = Tools.Start(Tools.FFmpeg, arguments);
        var errors = process.StandardError.ReadToEndAsync();
        using var registration = token.Register(() => { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } });
        using var data = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(data);
        process.WaitForExit();
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new IOException(errors.GetAwaiter().GetResult());
        byte[] bytes = data.ToArray();
        var gain = Math.Pow(10, (clip.gain_db + track.gain_db) / 20);
        var frames = new float[bytes.Length / sizeof(float)];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = (float)(gain * BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * sizeof(float), sizeof(float))));
        return frames;
    }
}
