using Wordline.Editing;

namespace Wordline.Engine;

public sealed record CleanupDraft(string ProjectId, int Revision, IReadOnlyList<CleanupSuggestion> Suggestions);

public sealed partial class EditingSession
{
    public TranscriptData GetTranscript() => TranscriptStore.Read(editor.Project);

    public async Task AnalyzeAsync(AudioRange? selection, string language, CancellationToken token)
    {
        var snapshot = editor.Project;
        var range = selection ?? new AudioRange(0, snapshot.Active.Length);
        if (range.Start < 0 || range.End > snapshot.Active.Length || range.End - range.Start < .2)
            throw new ArgumentException("Selecciona al menos 0,2 segundos de audio para analizar.");

        var recognized = await Task.Run(() => VoiceAnalysis.Run(snapshot, range.Start, range.End, language, token), token);
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(snapshot, editor.Project)) throw new InvalidOperationException("El proyecto cambió durante el análisis.");
        TranscriptStore.ApplyAnalysis(editor, recognized, range.Start, range.End, selection is null);
    }

    public void CorrectText(string id, string replacement) => TranscriptStore.Correct(editor, id, replacement);
    public void RemoveText(string id) => TranscriptStore.RemoveWord(editor, id);
    public void CreateText(AudioRange range, string text) => TranscriptStore.CreateWord(editor, range.Start, range.End, text);
    public void PlaceText(string id, AudioRange range) => TranscriptStore.PlaceWord(editor, id, range.Start, range.End, false);
    public void SplitText(string id, double time) => TranscriptStore.SplitWord(editor, id, time);
    public void ResolveReview(string id, string label) => TranscriptStore.SetReview(editor, id, label, label is "Revisado" or "Pausa");

    public void ImportTranscript(string path)
    {
        var imported = TranscriptImport.Parse(File.ReadAllText(path), Path.GetExtension(path), Duration);
        TranscriptStore.Replace(editor, imported);
    }

    public static EmbeddedSubtitleScan ScanEmbedded(Asset asset, CancellationToken token) =>
        EmbeddedSubtitleImport.Scan(asset.locator.path, asset.streams[0].duration.Seconds, token);

    public static void ReadEmbedded(Asset asset, EmbeddedSubtitleOption option, CancellationToken token)
    {
        var transcript = EmbeddedSubtitleImport.Read(asset.locator.path, option, asset.streams[0].duration.Seconds, token);
        AssetTranscripts.Write(asset, transcript);
    }

    public async Task<CleanupDraft> FindCleanupAsync(CancellationToken token)
    {
        var snapshot = editor.Project;
        return await Task.Run(() =>
        {
            var transcript = TranscriptStore.Read(snapshot);
            var suggestions = CleanupPlanner.TextSuggestions(transcript);
            suggestions.AddRange(AudioCleanup.Silence(snapshot, transcript, token));
            token.ThrowIfCancellationRequested();
            return new CleanupDraft(snapshot.id, snapshot.revision, suggestions.OrderBy(item => item.Start).ToArray());
        }, token);
    }

    public int ApplyCleanup(CleanupDraft draft, IEnumerable<CleanupSuggestion> chosen)
    {
        var snapshot = editor.Project;
        if (draft.ProjectId != snapshot.id || draft.Revision != snapshot.revision)
            throw new InvalidOperationException("El proyecto cambió. Vuelve a buscar sugerencias.");
        return WaveformEditing.DeleteAssisted(editor, chosen);
    }

    public WordFinderIndex CreateSearchIndex() => WordFinderIndex.Build(editor.Project);

    public AudioRange? FindInMontage(WordFinderHit hit) =>
        WordFinderIndex.TryMapToMontage(editor.Project, hit, out double start, out double end)
            ? new AudioRange(start, Math.Min(Duration, end)) : null;

    public AudioPlayback ListenToHit(WordFinderHit hit)
    {
        if (hit.montage) return Play(new AudioRange(hit.start, Math.Min(Duration, hit.end)));
        var asset = editor.Project.assets.Find(x => x.id == hit.asset_id)
            ?? throw new InvalidOperationException("El medio ya no está en este proyecto.");
        var source = Store.NewAudio();
        AudioMedia.Insert(source, asset, source.Active.tracks[0].id, 0);
        return new AudioPlayback(source, hit.start, Math.Min(source.Active.Length, hit.end));
    }
}
