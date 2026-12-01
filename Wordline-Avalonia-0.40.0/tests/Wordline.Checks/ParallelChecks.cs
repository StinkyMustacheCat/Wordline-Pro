using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wordline.Desktop;
using Wordline.Editing;
using Wordline.Engine;

internal static class ParallelChecks
{
    private const string Script = "AQUÍ cerramos la primera prueba.\nVamos a probar el segundo juego.\nEl estreno será mañana.\nTerminamos por hoy.";
    private const string Speech = "aquí cerramos la primera prueba vamos a probar el segundo juego vamos a probar el segundo juego este comentario es improvisado terminamos hoy";
    private static readonly CancellationToken Token = CancellationToken.None;

    public static string Run(string work)
    {
        var transcript = new TranscriptData();
        transcript.words.AddRange(Speech.Split(' ').Select((word, index) => new TranscriptWord
        {
            text = word, start = index * 24000, end = index * 24000 + 16000
        }));
        var report = ParallelWord.Align(Script, transcript, Token);
        Require(report.Lines.Select(row => row.Status).SequenceEqual(new[]
        {
            ParallelStatus.Matched, ParallelStatus.Ambiguous, ParallelStatus.Missing, ParallelStatus.Partial
        }), "coincidencias sin distinguir acentos, tomas alternativas, ausencias y coincidencias parciales");
        var repeated = report.Lines[1];
        Require(repeated.Preferred?.Start == 5 * 24000 &&
                repeated.Alternatives.Any(take => take.Start == 11 * 24000 && take.Similarity == 1) &&
                report.OutsideScript.Any(row => row.Preferred?.Text == "este comentario es improvisado"),
            "el texto improvisado se conserva y cada toma apunta a su propio tiempo");
        var ordered = ParallelWord.Align("Vamos a probar el segundo juego.\nVamos a probar el segundo juego.", transcript, Token);
        Require(ordered.Lines[0].Preferred?.Start == 5 * 24000 && ordered.Lines[1].Preferred?.Start == 11 * 24000,
            "las coincidencias sugeridas respetan orden temporal");
        var cue = new TranscriptData { timing_detail = "cue" };
        cue.words.Add(new TranscriptWord { text = "Bueno aquí cerramos la primera prueba", start = 48000, end = 96000 });
        Require(ParallelWord.Align("aquí cerramos la primera prueba", cue, Token).Lines.Single().Preferred is
            { Start: 48000, End: 96000, ByBlock: true }, "al importar bloques se respetan sus límites");
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            bool cancelled = false;
            try { ParallelWord.Align(Script, transcript, cancel.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Require(cancelled, "comparación cancelable");
        }

        string audio = Path.Combine(work, "narracion.wav");
        using (var process = Tools.Start(Tools.FFmpeg, $"-y -f lavfi -i sine=frequency=380:duration=13 -ar 48000 \"{Path.GetFullPath(audio)}\""))
        {
            string errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new IOException(errors);
        }
        string hash = AudioMedia.Hash(audio, Token);
        var session = new EditingSession();
        session.InsertAudio(EditingSession.PrepareImport(audio, Token), 0);
        foreach (var word in transcript.words)
            session.CreateText(new AudioRange(word.start / 48000d, word.end / 48000d), word.text);
        string project = Path.GetFullPath(Path.Combine(work, "guion.wordline"));
        session.Save(project);
        var comparison = session.CompareScriptAsync(Script, Token).GetAwaiter().GetResult();
        var match = comparison.Report.Lines[1].Preferred!;
        Require(session.GetSpokenRange(comparison, match).Start == 2.5 && !session.HasChanges && session.GetScript() == "",
            "comparar y encontrar tramos no crea ediciones");
        session.SaveScript(Script);
        bool stale = false;
        try { session.GetSpokenRange(comparison, match); } catch (InvalidOperationException) { stale = true; }
        Require(stale, "una correspondencia de una revisión anterior debe recalcularse");
        session.Undo();
        Require(session.GetScript() == "" && !session.HasChanges, "guardar el guion se deshace en un paso");
        session.Redo();
        session.Save(project);
        var reopened = new EditingSession();
        reopened.Open(project);
        Require(reopened.GetScript() == Script && reopened.Duration == 13 && AudioMedia.Hash(audio, Token) == hash &&
            reopened.GetTranscript().words.Count == transcript.words.Count, "reabre el guion sin alterar el medio ni el texto");
        return project;
    }

    public static int Window(string project)
    {
        Program.Build(true).SetupWithoutStarting();
        var session = new EditingSession();
        var window = new MainWindow(session);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        int code = 1;
        Window? inspector = null;
        window.Opened += async (_, _) =>
        {
            try
            {
                await window.OpenPath(project);
                ButtonAt(window, "Parallel Word…").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(() => (inspector = window.OwnedWindows.SingleOrDefault())?.IsVisible == true);
                var dialog = inspector!;
                Require(dialog.GetVisualDescendants().OfType<TextBox>().Single().Text == Script, "Avalonia carga el guion guardado");
                ButtonAt(dialog, "Comparar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var lists = dialog.GetVisualDescendants().OfType<ListBox>().ToArray();
                await Until(() => lists[0].ItemCount > 4);
                lists[0].SelectedIndex = 2;
                Require(!ButtonAt(dialog, "Ir al audio").IsEnabled, "una línea sin coincidencia no selecciona audio");
                lists[0].SelectedIndex = 1;
                Require(lists[1].ItemCount >= 2, "la interfaz muestra tomas alternativas");
                lists[1].SelectedIndex = 1;
                ButtonAt(dialog, "Escuchar tramo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(150);
                ButtonAt(dialog, "Ir al audio").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var view = window.GetVisualDescendants().OfType<WaveformView>().Single();
                await Until(() => view.Selection.HasValue);
                Require(view.Selection is { Start: 5.5 } && !session.HasChanges && session.Duration == 13,
                    "saltar a la segunda toma selecciona su audio sin cambiar el montaje");
                code = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { if (inspector?.IsVisible == true) inspector.Close(); stop.Cancel(); }
        };
        window.Show();
        Dispatcher.UIThread.MainLoop(stop.Token);
        return code;
    }

    private static async Task Until(Func<bool> ready)
    {
        for (int i = 0; i < 160; i++)
        {
            if (ready()) return;
            await Task.Delay(25);
        }
        throw new TimeoutException("La ventana no alcanzó el estado esperado.");
    }

    private static Button ButtonAt(Control root, string text) =>
        root.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, text));

    private static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }
}
