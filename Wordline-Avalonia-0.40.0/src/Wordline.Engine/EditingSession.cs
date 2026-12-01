using Wordline.Editing;

namespace Wordline.Engine;

public readonly record struct AudioRange(double Start, double End)
{
    public bool Overlaps(AudioRange other) =>
        Math.Round(Start * 48000) < Math.Round(other.End * 48000) &&
        Math.Round(other.Start * 48000) < Math.Round(End * 48000);
}
public sealed record WaveformSource(string Id, float[] Peaks, float[] Rms);
public sealed record TimelineClip(double Start, double End, double SourceStart, double Speed, double SourceDuration, string SourceId);
public sealed record TimelineView(double Duration, IReadOnlyList<TimelineClip> Clips);

/// <summary>Project operations for desktop, command line and future automation hosts.</summary>
public sealed partial class EditingSession
{
    private readonly Editor editor = new();
    private int savedRevision;
    private bool repairedPaths;

    public string? ProjectPath { get; private set; }
    public string Name => editor.Project.name;
    public bool HasChanges => repairedPaths || editor.Project.revision != savedRevision;
    public double Duration => editor.Project.Active.Length;

    public static void ConfigureRuntime(string directory) => Tools.Root = Path.GetFullPath(directory);

    public TimelineView GetTimeline()
    {
        var project = editor.Project;
        var assets = project.assets.ToDictionary(asset => asset.id);
        var clips = project.Active.clips
            .Where(clip => clip.enabled && project.Active.tracks.Any(track => track.id == clip.track_id && track.enabled))
            .OrderBy(clip => clip.timeline_start.Seconds)
            .Select(clip => new TimelineClip(clip.timeline_start.Seconds, clip.End, clip.source_in.Seconds,
                clip.speed.Seconds, assets[clip.asset_id].streams.Single(x => x.id == clip.stream_id).duration.Seconds,
                clip.asset_id)).ToArray();
        return new TimelineView(Duration, clips);
    }

    public void Open(string path, IReadOnlyDictionary<string, string>? replacementMedia = null)
    {
        string full = Path.GetFullPath(path);
        var candidate = Store.Load(full);
        bool relocated = false;
        var usedIds = candidate.Active.clips.Select(clip => clip.asset_id).ToHashSet();
        foreach (var asset in candidate.assets.Where(asset => usedIds.Contains(asset.id)))
        {
            if (File.Exists(asset.locator.path)) continue;
            if (replacementMedia == null || !replacementMedia.TryGetValue(asset.id, out var replacement))
                throw new MissingMediaException(asset.id, asset.name);
            if (AudioMedia.Hash(replacement, CancellationToken.None) != asset.sha256)
                throw new IOException("El archivo elegido no coincide con el original: " + asset.name);
            asset.locator.path = Path.GetFullPath(replacement);
            relocated = true;
        }
        editor.Reset(candidate);
        ProjectPath = full;
        savedRevision = candidate.revision;
        repairedPaths = relocated;
    }

    public void New()
    {
        editor.Reset(Store.NewAudio());
        ProjectPath = null;
        savedRevision = editor.Project.revision;
        repairedPaths = false;
    }

    public void Save(string path)
    {
        string full = Path.GetFullPath(path);
        if (!full.EndsWith(".wordline", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Guarda el proyecto con la extensión .wordline.", nameof(path));
        if (editor.Project.assets.Any(asset => string.Equals(asset.locator.path, full, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("El proyecto no puede reemplazar un archivo de audio original.");
        Store.Save(editor.Project, full);
        ProjectPath = full;
        savedRevision = editor.Project.revision;
        repairedPaths = false;
    }

    // Preparation performs blocking disk and FFmpeg work on the caller's worker thread.
    public static Asset PrepareImport(string path, CancellationToken token) => AudioMedia.Inspect(path, token);

    public string InsertAudio(Asset source, double position) => WaveformEditing.Insert(editor, source, position);

    public IReadOnlyList<Asset> GetWaveformInputs()
    {
        var ids = editor.Project.Active.clips.Select(clip => clip.asset_id).ToHashSet();
        return editor.Project.assets.Where(asset => ids.Contains(asset.id)).ToArray();
    }

    public static WaveformSource ReadWaveform(Asset asset, CancellationToken token)
    {
        double length = asset.streams.Single().duration.Seconds;
        var shape = AudioWaveform.Detail(asset, (int)Math.Clamp(length * 300, 1200, 300000), token);
        return new WaveformSource(asset.id, shape.Peak, shape.Rms);
    }

    public bool Cut(AudioRange range) => WaveformEditing.DeleteRange(editor, range.Start, range.End);
    public void Undo() => editor.Undo();
    public void Redo() => editor.Redo();

    public AudioPlayback Play(AudioRange range)
    {
        if (range.Start < 0 || range.Start >= range.End || range.End > Duration)
            throw new ArgumentOutOfRangeException(nameof(range), "Selecciona un intervalo válido para escuchar.");
        return new AudioPlayback(editor.Project, range.Start, range.End);
    }
}

public sealed class MissingMediaException(string assetId, string assetName)
    : IOException("Falta el audio original: " + assetName)
{
    public string AssetId { get; } = assetId;
    public string AssetName { get; } = assetName;
}
