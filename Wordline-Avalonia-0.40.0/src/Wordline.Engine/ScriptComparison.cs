using Wordline.Editing;

namespace Wordline.Engine;

public sealed record ScriptComparison(string ProjectId, int Revision, ParallelReport Report);

public sealed partial class EditingSession
{
    private const string ScriptKey = "wordline.voice.script";

    public string GetScript() => ReadScript(editor.Project);

    private static string ReadScript(Project project)
    {
        var item = project.extensions.FirstOrDefault(extension => extension.@namespace == ScriptKey);
        return item != null && item.payload.TryGetValue("text", out var value) && value is string script ? script : "";
    }

    public void SaveScript(string script)
    {
        if (script.Length > 180_000) throw new ArgumentException("El guion supera el límite de 180.000 caracteres.");
        if (script == GetScript()) return;
        editor.Commit(project =>
        {
            project.extensions.RemoveAll(item => item.@namespace == ScriptKey);
            if (script.Length > 0)
                project.extensions.Add(new Extension { @namespace = ScriptKey, version = "1", payload = new() { ["text"] = script } });
        });
    }

    public Task<ScriptComparison> CompareScriptAsync(string script, CancellationToken token)
    {
        var source = editor.Project;
        return Task.Run(() => new ScriptComparison(source.id, source.revision,
            ParallelWord.Align(script, TranscriptStore.Read(source), token)), token);
    }

    public AudioRange GetSpokenRange(ScriptComparison comparison, SpokenMatch match)
    {
        var source = editor.Project;
        if (comparison.ProjectId != source.id || comparison.Revision != source.revision)
            throw new InvalidOperationException("El proyecto cambió. Vuelve a comparar el guion.");
        var range = new AudioRange(Math.Max(0, match.Start / 48000d), Math.Min(Duration, match.End / 48000d));
        if (range.End <= range.Start) throw new InvalidOperationException("El tramo no está disponible en el montaje.");
        return range;
    }
}
