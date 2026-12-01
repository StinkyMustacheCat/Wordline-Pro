using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wordline.Desktop;
using Wordline.Editing;
using Wordline.Engine;

internal static class TakeChecks
{
    private const string Script = "Ahora vamos a probar el juego.";
    private static readonly CancellationToken Token = CancellationToken.None;

    public static string Run(string work)
    {
        var audio = Path.GetFullPath(Path.Combine(work, "tomas.wav"));
        using (var process = Tools.Start(Tools.FFmpeg, $"-y -f lavfi -i sine=frequency=360:duration=10 -ar 48000 \"{audio}\""))
        {
            string errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new IOException(errors);
        }
        string hash = AudioMedia.Hash(audio, Token);
        var session = new EditingSession();
        session.InsertAudio(EditingSession.PrepareImport(audio, Token), 0);
        string transcript = Path.Combine(work, "tomas.txt");
        File.WriteAllText(transcript, """
            UNIDAD: segundos (precisión de milisegundos)
            FORMATO: inicio fin contenido
            0.500 0.630 Ahora
            0.690 0.820 vamos
            0.900 1.030 a
            1.600 1.750 Ahora
            1.820 1.970 vamos
            2.040 2.190 a
            2.420 2.560 probar
            2.600 2.730 el
            2.790 2.950 juego.
            3.600 3.740 Ahora
            3.810 3.960 vamos
            4.020 4.160 a
            4.220 4.360 probar
            4.420 4.540 el
            4.610 4.770 juego.
            5.500 5.850 [POSIBLE VOZ 0.350]
            6.100 6.300 eh
            6.450 6.650 esta
            6.730 6.950 parte
            7.010 7.170 queda.
            """);
        session.ImportTranscript(transcript);
        var basic = Draft(session).Groups.Single();
        Require(!basic.FromScript && basic.Attempts.Count == 3 && basic.Attempts[0].Kind == TakeKind.Restart &&
                basic.Attempts[1].PauseLevel is not null, "agrupa un arranque y dos tomas completas, con nivel medido entre palabras");
        session.SaveScript(Script + "\n" + Script);
        Require(Draft(session).Groups.All(group => !group.Attempts.Any(take => take.Range.Start == 1.6) ||
            !group.Attempts.Any(take => take.Range.Start == 3.6)), "dos líneas iguales del guion conservan sus correspondencias distintas");
        session.SaveScript(Script);
        var fixture = Path.GetFullPath(Path.Combine(work, "tomas.wordline"));
        session.Save(fixture);
        var draft = Draft(session);
        var group = draft.Groups.Single();
        Require(group.FromScript && group.Attempts.Count == 3 && group.Attempts[0].Kind == TakeKind.Restart &&
            group.Attempts.Count(take => take.Similarity == 1) == 2, "el guion añade evidencia sin perder el arranque");
        Require(draft.Voice.Single().Range == new AudioRange(5.5, 5.85) && !session.HasChanges,
            "separa la voz sin texto y preserva el estado del proyecto");

        var start = group.Attempts[0].Range;
        var first = group.Attempts[1].Range;
        var second = group.Attempts[2].Range;
        Refuse(() => session.ApplyCleanup(draft, [Cut(first), Cut(second)]), "el lote protege la última toma completa");
        Refuse(() => session.ApplyCleanup(draft, [Cut(first)], [first]), "el lote protege una toma conservada");
        Refuse(() => session.ApplyCleanup(draft, [Cut(new AudioRange(5.4, 5.9))]), "voz sin texto queda pendiente de revisión");
        Refuse(() => session.ApplyCleanup(draft, [Cut(start), Cut(new AudioRange(.9, 1.2))]), "rechaza cortes solapados");
        using (var player = session.PreviewCleanup(start))
        {
            Require(SpinWait.SpinUntil(() => player.HasStarted || player.IsFinished, 4000) &&
                player.HasStarted && !session.HasChanges, "preescucha el empalme por la salida de Windows");
        }
        var slightlyWider = new AudioRange(.48, 1.06);
        var filler = draft.Suggestions.Single(item => item.Kind == "Muletilla");
        Require(session.ApplyCleanup(draft, [Cut(slightlyWider), filler], [second]) == 2 &&
            Math.Abs(session.Duration - 9.22) < .0001 && session.GetCleanupMarkers().Count == 2,
            "aplica dos cortes ajustados en un lote con marcas");
        Refuse(() => session.ApplyCleanup(draft, [filler]), "rechaza un lote sobre una revisión anterior");
        string saved = Path.Combine(work, "tomas-cortadas.wordline");
        session.Save(saved);
        var reopened = new EditingSession();
        reopened.Open(saved);
        Require(reopened.GetCleanupMarkers().Select(marker => marker.Time).SequenceEqual(new[] { .48, 5.52 }) &&
            AudioMedia.Hash(audio, Token) == hash, "las marcas se desplazan, se guardan y el medio original permanece intacto");
        session.Undo();
        Require(session.Duration == 10 && session.GetCleanupMarkers().Count == 0 && session.GetTranscript().words.Count == 19,
            "un deshacer restaura los dos cortes y sus marcas");
        return fixture;
    }

    public static int Window(string path)
    {
        Program.Build(true).SetupWithoutStarting();
        var session = new EditingSession();
        var main = new MainWindow(session);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        int code = 1;
        Window? dialog = null;
        main.Opened += async (_, _) =>
        {
            try
            {
                await main.OpenPath(path);
                Click(main, "Limpieza…");
                for (int i = 0; i < 200 && dialog == null; i++)
                {
                    await Task.Delay(25);
                    dialog = main.OwnedWindows.SingleOrDefault();
                }
                if (dialog == null) throw new TimeoutException("La ventana de limpieza no abrió.");
                Require(dialog.IsVisible, "Limpieza abre con tomas agrupadas en Avalonia");
                var lists = dialog.GetVisualDescendants().OfType<ListBox>().ToArray();
                Require(lists[1].ItemCount == 3, "muestra las dos tomas y el arranque");
                Click(dialog, "Conservar toma");
                Require(!ButtonAt(dialog, "Añadir corte").IsEnabled, "la toma conservada no se añade a cortes");
                lists[1].SelectedIndex = 2;
                Click(dialog, "Escuchar en contexto");
                await Task.Delay(80);
                Click(dialog, "Añadir corte");
                Require(lists[2].ItemCount == 1 && !session.HasChanges, "preparar un corte preserva audio y transcripción");
                Click(dialog, "Ajustar corte…");
                var adjustment = dialog.OwnedWindows.Single();
                var values = adjustment.GetVisualDescendants().OfType<NumericUpDown>().ToArray();
                values[0].Value = .48m;
                values[1].Value = 1.06m;
                Click(adjustment, "Guardar ajuste");
                await Task.Delay(60);
                Click(dialog, "Aplicar lote (1)");
                await Task.Delay(80);
                Require(session.GetCleanupMarkers().Single().Time == .48 && Math.Abs(session.Duration - 9.42) < .0001,
                    "la interfaz aplica los límites ajustados y marca el corte");
                code = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { if (dialog?.IsVisible == true) dialog.Close(); stop.Cancel(); }
        };
        main.Show();
        Dispatcher.UIThread.MainLoop(stop.Token);
        return code;
    }

    private static CleanupDraft Draft(EditingSession session) => session.FindCleanupAsync(Token).GetAwaiter().GetResult();
    private static CleanupSuggestion Cut(AudioRange range) =>
        new() { Start = range.Start, End = range.End, Kind = "Toma descartada", Description = "Prueba" };
    private static Button ButtonAt(Control root, string title) => root.GetVisualDescendants().OfType<Button>()
        .First(button => Equals(button.Content, title) && button.IsVisible);
    private static void Click(Control root, string title) => ButtonAt(root, title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Refuse(Action action, string message)
    {
        bool rejected = false;
        try { action(); }
        catch (Exception) { rejected = true; }
        Require(rejected, message);
    }
    private static void Require(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }
}
