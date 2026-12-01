using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wordline.Desktop;
using Wordline.Editing;
using Wordline.Engine;

internal static class Checks
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 3) throw new ArgumentException("Raíz del runtime, proyecto 0.35 y carpeta de pruebas.");
        EditingSession.ConfigureRuntime(args[0]);
        if (args[1] == "--takes")
        {
            Directory.CreateDirectory(args[2]);
            var project = TakeChecks.Run(args[2]);
            return args.Length > 3 ? TakeChecks.Window(project) : 0;
        }
        if (args[1] == "--parallel")
        {
            Directory.CreateDirectory(args[2]);
            string project = ParallelChecks.Run(args[2]);
            return args.Length > 3 ? ParallelChecks.Window(project) : 0;
        }
        if (args[1] == "--join")
        {
            Directory.CreateDirectory(args[2]);
            JoinChecks.Run(args[2]);
            if (args.Length > 3) return JoinChecks.Window(args[2]);
            return 0;
        }
        string sample = Path.GetFullPath(args[1]);
        string work = Path.GetFullPath(args[2]);
        Directory.CreateDirectory(work);
        var expected = CheckEngine(sample, work);
        string? voice = args.Length > 4 ? Path.GetFullPath(args[4]) : null;
        string? voiceProject = voice == null ? null : CheckVoiceEditing(voice, work);
        if (args.Length > 3) return CheckWindow(sample, work, expected, args[3] == "software", voiceProject);
        return 0;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    private static bool Near(double left, double right) => Math.Abs(left - right) < .0001;

    private static (double Duration, long WordEnd, long Marker) CheckEngine(string sample, string work)
    {
        var dependencyNames = new[] { typeof(Store).Assembly, typeof(AudioMedia).Assembly, typeof(EditingSession).Assembly }
            .SelectMany(assembly => assembly.GetReferencedAssemblies()).Select(x => x.Name ?? "");
        Require(!dependencyNames.Any(name => name.StartsWith("Avalonia") || name == "System.Windows.Forms"), "motor sin bibliotecas gráficas");
        string originalDocument = File.ReadAllText(sample);
        var legacy = Store.Load(sample);
        var source = legacy.assets.Single(x => File.Exists(x.locator.path));
        string originalHash = AudioMedia.Hash(source.locator.path, CancellationToken.None);
        long wordEnd = TranscriptStore.Read(legacy).words.Single().end;
        long marker = MarkerStore.List(legacy).Single().Sample;

        var session = new EditingSession();
        session.Open(sample);
        double duration = session.Duration;
        Require(!session.HasChanges && duration > 290, "abre proyecto 0.35.0 con su medio real");
        var wave = EditingSession.ReadWaveform(session.GetWaveformInputs().Single(), CancellationToken.None);
        Require(wave.Peaks.Length > 1000 && wave.Peaks.Max() > .02, "forma de onda por CPU con señal");
        Require(session.Cut(new AudioRange(5, 6)) && Near(session.Duration, duration - 1), "corte no destructivo sin interfaz");
        session.Undo();
        Require(!session.HasChanges && Near(session.Duration, duration), "deshacer recupera revisión guardada");
        session.Redo();
        string destination = Path.Combine(work, "motor.wordline");
        session.Save(destination);
        var copy = Store.Load(destination);
        Require(Near(copy.Active.Length, duration - 1) && TranscriptStore.Read(copy).words.Single().end == wordEnd - 48000 &&
                MarkerStore.List(copy).Single().Sample == marker - 48000 && copy.Active.clips.Any(c => c.gain_db != 0),
            "copia reabierta conserva audio, ganancia, texto y marcas desplazadas");
        Require(File.ReadAllText(sample) == originalDocument && AudioMedia.Hash(source.locator.path, CancellationToken.None) == originalHash,
            "documento y medio de origen intactos");

        var imported = new EditingSession();
        var asset = EditingSession.PrepareImport(source.locator.path, CancellationToken.None);
        imported.InsertAudio(asset, 0);
        Require(Near(imported.Duration, asset.streams[0].duration.Seconds), "importa un MP3 en un proyecto nuevo");
        return (duration - 1, wordEnd - 48000, marker - 48000);
    }

    private static string CheckVoiceEditing(string fixture, string work)
    {
        var session = new EditingSession();
        session.InsertAudio(EditingSession.PrepareImport(fixture, CancellationToken.None), 0);
        string clean = Path.Combine(work, "voz-sin-analizar.wordline");
        session.Save(clean);
        session.AnalyzeAsync(null, "es", CancellationToken.None).GetAwaiter().GetResult();
        var words = session.GetTranscript().words;
        Require(words.Count >= 5 && words.All(w => w.start < w.end), "CPU transcribe voz en español con tiempos");
        var first = words.First();
        session.CorrectText(first.id, "verificación");
        session.AnalyzeAsync(new AudioRange(0, Math.Min(session.Duration, 2)), "es", CancellationToken.None).GetAwaiter().GetResult();
        Require(session.GetTranscript().words.Any(w => w.id == first.id && w.text == "verificación"), "reanálisis conserva una corrección manual");
        var hit = session.CreateSearchIndex().Search("VERIFICACION").Single();
        Require(session.FindInMontage(hit)?.Start == first.start / 48000d, "WordFinder encuentra la corrección y su tiempo");
        double duration = session.Duration;
        session.RemoveText(first.id);
        Require(session.Duration == duration && !session.GetTranscript().words.Any(w => w.id == first.id), "eliminar texto conserva toda la pista de audio");
        session.Undo();
        var srt = Path.Combine(work, "cuñas.srt");
        File.WriteAllText(srt, "1\n00:00:00,100 --> 00:00:00,800\neh\n\n");
        session.ImportTranscript(srt);
        Require(!TranscriptStore.HasWordTiming(session.GetTranscript()), "importar SRT conserva precisión por bloques");
        var draft = session.FindCleanupAsync(CancellationToken.None).GetAwaiter().GetResult();
        var filler = draft.Suggestions.Single(x => x.Kind == "Muletilla");
        Require(session.ApplyCleanup(draft, [filler]) == 1 && Near(session.Duration, duration - .7), "la limpieza corta la propuesta seleccionada");
        session.Undo();
        Require(Near(session.Duration, duration), "deshacer restaura la limpieza como un lote");
        return clean;
    }

    private static int CheckWindow(string sample, string work, (double Duration, long WordEnd, long Marker) expected, bool software, string? voiceProject)
    {
        Program.Build(software).SetupWithoutStarting();
        var session = new EditingSession();
        var window = new MainWindow(session);
        string mode = software ? "software" : "auto";
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(110));
        int result = 1;
        window.Opened += async (_, _) =>
        {
            try
            {
                await window.OpenPath(sample);
                var wave = window.GetVisualDescendants().OfType<WaveformView>().Single();
                string assetId = session.GetWaveformInputs().Single().id;
                for (int i = 0; i < 100 && !wave.HasSource(assetId); i++) await Task.Delay(50);
                Require(wave.HasSource(assetId) && wave.Bounds.Width > 500, "ventana renderiza onda: " + mode);
                wave.SetSelection(new AudioRange(5, 6), 5);
                using (var bitmap = new RenderTargetBitmap(new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height)))
                {
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(work, "avalonia-" + mode + ".png"));
                }
                var edit = window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, "Eliminar tramo"));
                Require(edit.IsEnabled, "la selección habilita el corte");
                edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                string output = Path.Combine(work, "ventana-" + mode + ".wordline");
                await window.SavePath(output);
                var copy = Store.Load(output);
                Require(Near(copy.Active.Length, expected.Duration) && TranscriptStore.Read(copy).words.Single().end == expected.WordEnd
                    && MarkerStore.List(copy).Single().Sample == expected.Marker, "Avalonia y el motor guardan el mismo resultado: " + mode);
                wave.SetSelection(new AudioRange(0, .65), 0);
                window.TogglePlayback();
                var label = window.GetVisualDescendants().OfType<TextBlock>().ToList();
                for (int i = 0; i < 110 && !label.Any(x => x.Text == "Reproducción terminada"); i++) await Task.Delay(50);
                Require(label.Any(x => x.Text == "Reproducción terminada"), "reproducción de selección en salida Windows: " + mode +
                    " (" + string.Join(", ", label.Select(x => x.Text)) + ")");
                if (voiceProject != null)
                {
                    await window.OpenPath(voiceProject);
                    await window.Analyze(false);
                    var list = window.GetVisualDescendants().OfType<ListBox>().FirstOrDefault(box => box.ItemCount >= 5);
                    Require(list != null, "Avalonia presenta los segmentos del análisis real por CPU: " + mode);
                    string voiceCopy = Path.Combine(work, "voz-analizada.wordline");
                    await window.SavePath(voiceCopy);
                    Require(TranscriptStore.Read(Store.Load(voiceCopy)).words.Count >= 5, "la ventana guarda los nuevos segmentos");
                    using var image = new RenderTargetBitmap(new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height));
                    image.Render(window);
                    image.Save(Path.Combine(work, "voz-" + mode + ".png"));
                }
                result = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { window.Close(); stop.Cancel(); }
        };
        window.Show();
        Dispatcher.UIThread.MainLoop(stop.Token);
        return result;
    }
}
