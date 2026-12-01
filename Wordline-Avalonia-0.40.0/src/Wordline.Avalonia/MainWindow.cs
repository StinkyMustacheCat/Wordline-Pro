using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wordline.Editing;
using Wordline.Engine;

namespace Wordline.Desktop;

internal sealed partial class MainWindow : Window
{
    private readonly EditingSession session;
    private readonly WaveformView wave = new();
    private readonly TextBlock projectName = new() { FontSize = 23, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock clock = new() { FontSize = 16, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock interval = new() { Foreground = Brush.Parse("#AAC4D4") };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(35) };
    private readonly Button play;
    private readonly Button cut;
    private readonly Button[] fileActions;
    private AudioPlayback? playback;
    private CancellationTokenSource? waveformWork;
    private bool busy;
    private bool closingApproved;
    private bool previewPlayback;

    public MainWindow(EditingSession session)
    {
        this.session = session;
        Width = 1120;
        Height = 840;
        MinWidth = 710;
        MinHeight = 590;
        Background = Brush.Parse("#141F28");
        Foreground = Brush.Parse("#E4EFF5");
        using (var icon = AssetLoader.Open(new Uri("avares://Wordline/Assets/Wordline.ico")))
            Icon = new WindowIcon(icon);

        var toolbar = new WrapPanel();
        fileActions =
        [
            MakeButton("Nuevo", NewProject), MakeButton("Abrir…", PickProject),
            MakeButton("Guardar", () => Save(false)), MakeButton("Guardar como…", () => Save(true)),
            MakeButton("Importar audio…", PickAudio)
        ];
        foreach (var button in fileActions) toolbar.Children.Add(button);
        exportWaveButton = MakeButton("Exportar WAV…", ExportSmartJoinWave);
        toolbar.Children.Add(exportWaveButton);

        play = MakeButton("▶  Reproducir", () => RunSync(TogglePlayback));
        cut = MakeButton("Eliminar tramo", () => RunSync(CutSelection));
        joinButton = MakeButton("Smart Join…", OpenJoin);
        var transport = new WrapPanel();
        foreach (var button in new[] { play, MakeButton("Detener", () => RunSync(StopPlayback)), cut, joinButton,
                     MakeButton("Deshacer", () => RunSync(() => EditHistory(false))),
                     MakeButton("Rehacer", () => RunSync(() => EditHistory(true))),
                     MakeButton("Ajustar vista", () => RunSync(wave.Fit)) })
            transport.Children.Add(button);
        clock.Margin = new Thickness(10, 5, 0, 0);
        transport.Children.Add(clock);

        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,3*,Auto,8,2*,Auto"),
            Margin = new Thickness(18)
        };
        AddRow(layout, toolbar, 0);
        interval.Margin = new Thickness(0, 6, 0, 0);
        AddRow(layout, new StackPanel { Children = { projectName, interval } }, 1);
        var frame = new Border
        {
            Background = WaveformView.BackgroundBrush, BorderBrush = Brush.Parse("#2C4556"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = wave
        };
        AddRow(layout, frame, 2);
        AddRow(layout, transport, 3);
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Background = Brush.Parse("#2C4556"), Height = 5, HorizontalAlignment = HorizontalAlignment.Stretch };
        Grid.SetRow(splitter, 4);
        layout.Children.Add(splitter);
        AddRow(layout, BuildVoiceWorkspace(), 5);
        AddRow(layout, status, 6);
        Content = layout;

        wave.Changed += RefreshControls;
        timer.Tick += (_, _) => TickPlayback();
        Closing += OnClosing;
        Closed += (_, _) => { StopPlayback(); waveformWork?.Cancel(); voiceWork?.Cancel(); };
        AddHandler(KeyDownEvent, OnKeyboard, RoutingStrategies.Tunnel);
        ApplyTimeline(true);
        status.Text = "Arrastra para seleccionar · Ctrl+rueda para ampliar · Espacio para escuchar";
    }

    private static void AddRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        if (row > 0) control.Margin = new Thickness(0, 9, 0, 0);
        grid.Children.Add(control);
    }

    private Button MakeButton(string label, Func<Task> action)
    {
        var button = new Button { Content = label, Padding = new Thickness(11, 7), Margin = new Thickness(0, 0, 8, 4) };
        button.Click += async (_, _) =>
        {
            try { await action(); }
            catch (Exception error) { status.Text = error.Message; }
        };
        return button;
    }

    private static Task RunSync(Action action) { action(); return Task.CompletedTask; }

    private void ApplyTimeline(bool reset)
    {
        wave.SetTimeline(session.GetTimeline(), reset);
        wave.SetJoinPositions(session.GetJoinPositions());
        projectName.Text = session.Name;
        RefreshVoice();
    }

    private void RefreshControls()
    {
        Title = "Wordline Pro · 0.40.0" + (session.HasChanges ? " *" : "");
        clock.Text = WaveformView.FormatTime(wave.Playhead);
        interval.Text = wave.Selection is AudioRange selected && selected.End > selected.Start
            ? $"Selección   {WaveformView.FormatTime(selected.Start)}  a  {WaveformView.FormatTime(selected.End)}"
            : $"Pista de audio   {WaveformView.FormatTime(session.Duration)}";
        play.IsEnabled = !busy && session.Duration > 0;
        cut.IsEnabled = !busy && wave.Selection is AudioRange range && range.End - range.Start >= 1d / 48000;
        joinButton.IsEnabled = exportWaveButton.IsEnabled = !busy && session.Duration > 0;
        foreach (var button in fileActions) button.IsEnabled = !busy;
        UpdateVoiceButtons();
    }

    private async Task NewProject()
    {
        if (busy || !await ConfirmLeaving()) return;
        StopPlayback();
        waveformWork?.Cancel();
        session.New();
        ApplyTimeline(true);
        status.Text = "Proyecto nuevo";
    }

    private static readonly FilePickerFileType ProjectFileType = new("Proyecto Wordline") { Patterns = ["*.wordline", "*.wordline-edit.json"] };
    private static readonly FilePickerFileType AudioFileType = new("Audio")
    {
        Patterns = ["*.wav", "*.mp3", "*.flac", "*.m4a", "*.mp4", "*.mka", "*.ogg", "*.opus", "*.aac", "*.wma", "*.aiff"]
    };
    private static readonly FilePickerFileType AllFiles = new("Todos los archivos") { Patterns = ["*"] };

    private async Task PickProject()
    {
        if (busy) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir proyecto",
            FileTypeFilter = [ProjectFileType]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is string selected)
            await OpenPath(selected);
    }

    internal async Task OpenPath(string path)
    {
        if (busy || !await ConfirmLeaving()) return;
        StopPlayback();
        var replacements = new Dictionary<string, string>();
        busy = true;
        RefreshControls();
        try
        {
            while (true)
            {
                try
                {
                    await Task.Run(() => session.Open(path, replacements));
                    break;
                }
                catch (MissingMediaException missing)
                {
                    var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = "Buscar audio original: " + missing.AssetName,
                        FileTypeFilter = [AudioFileType, AllFiles]
                    });
                    if (files.FirstOrDefault()?.TryGetLocalPath() is not string replacement) return;
                    replacements[missing.AssetId] = replacement;
                }
            }
            WaveformsChanged(true);
            status.Text = "Proyecto abierto: " + Path.GetFileName(path);
        }
        catch (Exception error) { status.Text = error.Message; }
        finally { busy = false; RefreshControls(); }
    }

    private async Task PickAudio()
    {
        if (busy) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar audio",
            FileTypeFilter = [AudioFileType, AllFiles]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is string selected) await ImportPath(selected);
    }

    internal async Task ImportPath(string path)
    {
        if (busy) return;
        StopPlayback();
        double position = wave.Playhead;
        busy = true;
        RefreshControls();
        status.Text = "Importando audio…";
        try
        {
            var media = await Task.Run(() => EditingSession.PrepareImport(path, CancellationToken.None));
            string? subtitleIssue = null;
            try
            {
                var scan = await Task.Run(() => EditingSession.ScanEmbedded(media, CancellationToken.None));
                var option = await PickEmbedded(scan);
                if (option != null) await Task.Run(() => EditingSession.ReadEmbedded(media, option, CancellationToken.None));
                else if (scan.Warnings.Count > 0) subtitleIssue = string.Join(" · ", scan.Warnings);
            }
            catch (Exception error) { subtitleIssue = error.Message; }
            session.InsertAudio(media, position);
            WaveformsChanged(false);
            wave.UpdatePlayhead(position);
            status.Text = "Audio importado: " + Path.GetFileName(path) + (subtitleIssue != null ? " · Texto: " + subtitleIssue : "");
        }
        catch (Exception error) { status.Text = error.Message; }
        finally { busy = false; RefreshControls(); }
    }

    private void WaveformsChanged(bool reset)
    {
        ApplyTimeline(reset);
        waveformWork?.Cancel();
        var work = new CancellationTokenSource();
        waveformWork = work;
        _ = BuildWaveforms(session.GetWaveformInputs(), work);
    }

    private async Task BuildWaveforms(IReadOnlyList<Asset> assets, CancellationTokenSource work)
    {
        try
        {
            foreach (var asset in assets)
            {
                if (wave.HasSource(asset.id)) continue;
                var source = await Task.Run(() => EditingSession.ReadWaveform(asset, work.Token), work.Token);
                if (work.IsCancellationRequested) return;
                wave.SetSource(source);
            }
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!work.IsCancellationRequested) status.Text = "Forma de onda: " + error.Message;
        }
        finally
        {
            if (ReferenceEquals(work, waveformWork)) waveformWork = null;
            work.Dispose();
        }
    }

    private async Task Save(bool asCopy)
    {
        if (busy) return;
        string? path = session.ProjectPath;
        if (asCopy || path == null || !path.EndsWith(".wordline", StringComparison.OrdinalIgnoreCase))
        {
            var destination = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Guardar proyecto",
                SuggestedFileName = path == null ? "Proyecto.wordline" : Path.GetFileName(path),
                DefaultExtension = "wordline",
                FileTypeChoices = [new FilePickerFileType("Proyecto Wordline") { Patterns = ["*.wordline"] }],
                ShowOverwritePrompt = true
            });
            path = destination?.TryGetLocalPath();
        }
        if (path != null)
        {
            if (string.IsNullOrEmpty(Path.GetExtension(path))) path += ".wordline";
            await SavePath(path);
        }
    }

    internal async Task SavePath(string path)
    {
        busy = true;
        RefreshControls();
        try
        {
            await Task.Run(() => session.Save(path));
            status.Text = "Proyecto guardado: " + Path.GetFileName(path);
        }
        finally { busy = false; RefreshControls(); }
    }

    private async Task<bool> ConfirmLeaving()
    {
        if (!session.HasChanges) return true;
        var dialog = new Window { Title = "Cambios sin guardar", Width = 440, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var choices = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var item in new[] { ("Cancelar", 0), ("Descartar", 1), ("Guardar", 2) })
        {
            var button = new Button { Content = item.Item1 };
            button.Click += (_, _) => dialog.Close(item.Item2);
            choices.Children.Add(button);
        }
        dialog.Content = new StackPanel { Margin = new Thickness(20), Spacing = 18,
            Children = { new TextBlock { Text = "¿Quieres guardar los cambios del proyecto?" }, choices } };
        int choice = await dialog.ShowDialog<int>(this);
        if (choice == 2) await Save(false);
        return choice == 1 || (choice == 2 && !session.HasChanges);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (closingApproved) return;
        if (busy) { e.Cancel = true; return; }
        if (!session.HasChanges) return;
        e.Cancel = true;
        try
        {
            if (await ConfirmLeaving()) { closingApproved = true; Close(); }
        }
        catch (Exception error) { status.Text = error.Message; }
    }

    internal void CutSelection()
    {
        if (busy || wave.Selection is not AudioRange range) return;
        StopPlayback();
        if (session.Cut(range))
        {
            ApplyTimeline(false);
            wave.SetSelection(null, range.Start);
            status.Text = "Intervalo eliminado. El audio posterior se juntó.";
        }
    }

    private void EditHistory(bool redo)
    {
        if (busy) return;
        StopPlayback();
        if (redo) session.Redo(); else session.Undo();
        WaveformsChanged(false);
    }

    internal void TogglePlayback()
    {
        if (busy || session.Duration <= 0) return;
        if (playback is not null)
        {
            if (playback.IsPaused) playback.Resume(); else playback.Pause();
            play.Content = playback.IsPaused ? "▶  Continuar" : "Ⅱ  Pausar";
            return;
        }

        var range = wave.Selection is AudioRange selected && selected.End - selected.Start >= 1d / 48000
            ? selected : new AudioRange(wave.Playhead >= session.Duration ? 0 : wave.Playhead, session.Duration);
        BeginPlayback(session.Play(range), false);
    }

    private void BeginPlayback(AudioPlayback next, bool preview)
    {
        StopPlayback();
        playback = next;
        previewPlayback = preview;
        play.Content = "Ⅱ  Pausar";
        timer.Start();
        status.Text = "Reproduciendo";
    }

    private void TickPlayback()
    {
        if (playback is null) return;
        if (!previewPlayback)
        {
            wave.UpdatePlayhead(playback.PositionSeconds);
            clock.Text = WaveformView.FormatTime(wave.Playhead);
        }
        if (!playback.IsFinished) return;
        string? error = playback.Error;
        status.Text = error ?? "Reproducción terminada";
        StopPlayback();
        if (error != null) joinAuditionError?.Invoke(error);
    }

    private void StopPlayback()
    {
        timer.Stop();
        playback?.Dispose();
        playback = null;
        play.Content = "▶  Reproducir";
    }

    private async void OnKeyboard(object? sender, KeyEventArgs e)
    {
        try
        {
            var source = e.Source as Control;
            bool textSegmentHasFocus = source == segments || source?.FindAncestorOfType<ListBox>() == segments;
            if (textSegmentHasFocus && e.Key is Key.F2 or Key.Delete)
            {
                e.Handled = true;
                if (e.Key == Key.F2) await EditSelectedText(); else RemoveSelectedText();
                return;
            }
            if (source is TextBox && e.Key == Key.Delete) return;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                switch (e.Key)
                {
                    case Key.O: await PickProject(); break;
                    case Key.S: await Save(e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
                    case Key.Z: EditHistory(e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
                    case Key.F: await OpenFinder(); break;
                    default: return;
                }
            }
            else
            {
                switch (e.Key)
                {
                    case Key.Space: TogglePlayback(); break;
                    case Key.Escape: StopPlayback(); break;
                    case Key.Delete: CutSelection(); break;
                    default: return;
                }
            }
            e.Handled = true;
        }
        catch (Exception error) { status.Text = error.Message; }
    }
}
