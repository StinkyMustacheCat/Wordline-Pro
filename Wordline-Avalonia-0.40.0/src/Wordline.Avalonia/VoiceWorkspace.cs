using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Wordline.Editing;
using Wordline.Engine;

namespace Wordline.Desktop;

internal sealed partial class MainWindow
{
    private readonly ListBox segments = new();
    private readonly ListBox reviews = new();
    private readonly ListBox cleanupMarkers = new();
    private readonly TextBox continuous = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };
    private readonly ComboBox language = new() { ItemsSource = new[] { "Español", "Automático", "Inglés" }, SelectedIndex = 0 };
    private readonly List<Button> voiceActions = [];
    private CancellationTokenSource? voiceWork;
    private Button cancelVoice = null!;

    private sealed record SegmentRow(TranscriptWord Word)
    {
        public override string ToString() => $"{WaveformView.FormatTime(Word.start / 48000d)}   {Word.text}" +
            (Word.timing_uncertain ? "   · revisar tiempo" : "");
    }

    private sealed record ReviewRow(ReviewSpan Review)
    {
        public override string ToString() => $"{WaveformView.FormatTime(Review.start / 48000d)}   {Review.label}" +
            (string.IsNullOrWhiteSpace(Review.suggestion) ? "" : " · " + Review.suggestion) + (Review.resolved ? " ✓" : "");
    }

    private sealed record CleanupMarkerRow(AudioMarker Marker)
    {
        public override string ToString() => $"{WaveformView.FormatTime(Marker.Time)}   {Marker.Name}";
    }

    private sealed record SearchRow(WordFinderHit Hit)
    {
        public override string ToString() => $"{Hit.location}   {WaveformView.FormatTime(Hit.start)}\n{Hit.context}";
    }

    private Control BuildVoiceWorkspace()
    {
        var tools = new WrapPanel();
        tools.Children.Add(language);
        foreach (var (title, execute) in new (string, Func<Task>)[]
        {
            ("Analizar audio", () => Analyze(false)), ("Reanalizar tramo", () => Analyze(true)),
            ("Importar texto…", PickTranscript), ("Buscar voz…", OpenFinder), ("Parallel Word…", OpenParallelWord),
            ("Limpieza…", FindCleanup)
        })
        {
            var button = MakeButton(title, execute);
            voiceActions.Add(button);
            tools.Children.Add(button);
        }
        cancelVoice = MakeButton("Cancelar análisis", () => RunSync(() => voiceWork?.Cancel()));
        tools.Children.Add(cancelVoice);

        var segmentTools = new WrapPanel();
        foreach (var (title, execute) in new (string, Func<Task>)[]
        {
            ("Corregir", EditSelectedText), ("Crear", CreateSelectedText), ("Ajustar tiempos", AdjustSelectedText),
            ("Dividir", () => RunSync(SplitSelectedText)), ("Eliminar texto", () => RunSync(RemoveSelectedText)),
            ("Ir al tramo", () => RunSync(SelectTextRange))
        })
            segmentTools.Children.Add(MakeButton(title, execute));
        var segmentPanel = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        AddRow(segmentPanel, segmentTools, 0);
        AddRow(segmentPanel, segments, 1);
        segments.DoubleTapped += (_, _) => SelectTextRange();
        segments.SelectionChanged += (_, _) => wave.HighlightSegment((segments.SelectedItem as SegmentRow)?.Word.id);
        wave.SegmentPressed += (id, go) =>
        {
            var row = (segments.ItemsSource as SegmentRow[])?.FirstOrDefault(item => item.Word.id == id);
            if (row == null) return;
            segments.SelectedItem = row;
            segments.ScrollIntoView(row);
            if (go) GoToRange(SegmentRange(row.Word));
        };

        var reviewPanel = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var reviewTools = new WrapPanel();
        var reviewLabels = new ComboBox { ItemsSource = new[] { "Revisado", "Voz ininteligible", "Posible voz", "Sonido sin identificar", "Pausa", "Pendiente" }, SelectedIndex = 0 };
        reviewTools.Children.Add(reviewLabels);
        reviewTools.Children.Add(MakeButton("Cambiar estado", () => RunSync(() =>
        {
            if (!busy && reviews.SelectedItem is ReviewRow row && reviewLabels.SelectedItem is string label)
            {
                session.ResolveReview(row.Review.id, label);
                RefreshVoice();
            }
        })));
        reviewTools.Children.Add(MakeButton("Ir al tramo", () => RunSync(SelectReviewRange)));
        reviews.DoubleTapped += (_, _) => SelectReviewRange();
        AddRow(reviewPanel, reviewTools, 0);
        AddRow(reviewPanel, reviews, 1);

        var markerPanel = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        void JumpToCut()
        {
            if (busy || cleanupMarkers.SelectedItem is not CleanupMarkerRow row) return;
            StopPlayback();
            wave.SetSelection(null, row.Marker.Time);
            wave.UpdatePlayhead(row.Marker.Time);
        }
        cleanupMarkers.DoubleTapped += (_, _) => JumpToCut();
        AddRow(markerPanel, MakeButton("Ir al corte", () => RunSync(JumpToCut)), 0);
        AddRow(markerPanel, cleanupMarkers, 1);

        var tabs = new TabControl
        {
            ItemsSource = new[]
            {
                new TabItem { Header = "Segmentos", Content = segmentPanel },
                new TabItem { Header = "Texto", Content = continuous },
                new TabItem { Header = "Revisiones", Content = reviewPanel },
                new TabItem { Header = "Cortes asistidos", Content = markerPanel }
            },
            SelectedIndex = 0
        };
        var panel = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        AddRow(panel, tools, 0);
        AddRow(panel, tabs, 1);
        return panel;
    }

    private void UpdateVoiceButtons()
    {
        bool available = !busy && session.Duration > 0;
        foreach (var button in voiceActions) button.IsEnabled = available;
        cancelVoice.IsVisible = voiceWork != null;
        language.IsEnabled = available;
    }

    private void RefreshVoice()
    {
        var data = session.GetTranscript();
        string? currentWord = (segments.SelectedItem as SegmentRow)?.Word.id;
        string? currentReview = (reviews.SelectedItem as ReviewRow)?.Review.id;
        var words = data.words.Select(word => new SegmentRow(word)).ToArray();
        var spans = data.reviews.Select(review => new ReviewRow(review)).ToArray();
        var cuts = session.GetCleanupMarkers();
        cleanupMarkers.ItemsSource = cuts.Select(marker => new CleanupMarkerRow(marker)).ToArray();
        wave.SetCleanupMarkers(cuts.Select(marker => marker.Time).ToArray());
        segments.ItemsSource = words;
        reviews.ItemsSource = spans;
        segments.SelectedItem = words.FirstOrDefault(row => row.Word.id == currentWord);
        reviews.SelectedItem = spans.FirstOrDefault(row => row.Review.id == currentReview);
        continuous.Text = string.Join(" ", data.words.Select(word => word.text));
        wave.SetTranscript(data.words, (segments.SelectedItem as SegmentRow)?.Word.id);
        RefreshControls();
    }

    internal async Task Analyze(bool onlySelection)
    {
        if (busy || session.Duration <= 0) return;
        AudioRange? range = onlySelection ? wave.Selection : null;
        if (onlySelection && range is null) { status.Text = "Selecciona un tramo para reanalizar."; return; }
        if (!onlySelection && session.GetTranscript().words.Count > 0 &&
            !await ConfirmVoice("Volver a analizar", "¿Reemplazar el texto actual con el nuevo análisis?")) return;

        StopPlayback();
        using var cancellation = new CancellationTokenSource();
        voiceWork = cancellation;
        busy = true;
        RefreshControls();
        status.Text = "Analizando voz por CPU…";
        try
        {
            string locale = language.SelectedIndex switch { 0 => "es", 2 => "en", _ => "auto" };
            await session.AnalyzeAsync(range, locale, cancellation.Token);
            RefreshVoice();
            status.Text = "Análisis listo";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { status.Text = "Análisis cancelado"; }
        finally { voiceWork = null; busy = false; RefreshControls(); }
    }

    private void GoToRange(AudioRange range)
    {
        if (range.End <= range.Start || busy) return;
        StopPlayback();
        wave.UpdatePlayhead(range.Start);
        wave.SetSelection(range, range.Start);
    }

    private static AudioRange SegmentRange(TranscriptWord word) => new(word.start / 48000d, word.end / 48000d);
    private void SelectTextRange() { if (segments.SelectedItem is SegmentRow row) GoToRange(SegmentRange(row.Word)); }
    private void SelectReviewRange()
    {
        if (reviews.SelectedItem is ReviewRow row) GoToRange(new AudioRange(row.Review.start / 48000d, row.Review.end / 48000d));
    }

    private async Task EditSelectedText()
    {
        if (busy || segments.SelectedItem is not SegmentRow row) return;
        var answer = await PromptVoice("Corregir texto", ("Segmento", row.Word.text));
        if (answer is null) return;
        session.CorrectText(row.Word.id, answer[0]);
        RefreshVoice();
    }

    private async Task CreateSelectedText()
    {
        if (busy || wave.Selection is not AudioRange range) return;
        var answer = await PromptVoice("Crear segmento en la selección", ("Texto", ""));
        if (answer is null) return;
        session.CreateText(range, answer[0]);
        RefreshVoice();
    }

    private async Task AdjustSelectedText()
    {
        if (busy || segments.SelectedItem is not SegmentRow row) return;
        var range = SegmentRange(row.Word);
        var answer = await PromptVoice("Ajustar segmento", ("Inicio (segundos)", range.Start.ToString("0.#####", CultureInfo.CurrentCulture)),
            ("Fin (segundos)", range.End.ToString("0.#####", CultureInfo.CurrentCulture)));
        if (answer is null) return;
        if (!double.TryParse(answer[0], NumberStyles.Float, CultureInfo.CurrentCulture, out double start) ||
            !double.TryParse(answer[1], NumberStyles.Float, CultureInfo.CurrentCulture, out double end) ||
            !double.IsFinite(start) || !double.IsFinite(end))
            throw new ArgumentException("Escribe tiempos válidos en segundos.");
        session.PlaceText(row.Word.id, new AudioRange(start, end));
        RefreshVoice();
    }

    private void SplitSelectedText()
    {
        if (busy || segments.SelectedItem is not SegmentRow row) return;
        session.SplitText(row.Word.id, wave.Playhead);
        RefreshVoice();
    }

    private void RemoveSelectedText()
    {
        if (busy || segments.SelectedItem is not SegmentRow row) return;
        session.RemoveText(row.Word.id);
        RefreshVoice();
    }

    private async Task PickTranscript()
    {
        if (busy || session.Duration <= 0) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar transcripción",
            FileTypeFilter = [new FilePickerFileType("Transcripción") { Patterns = ["*.srt", "*.vtt", "*.txt"] }]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not string path) return;
        var current = session.GetTranscript();
        if ((current.words.Count > 0 || current.reviews.Count > 0) &&
            !await ConfirmVoice("Importar transcripción", "¿Reemplazar el texto y las revisiones del montaje?")) return;
        session.ImportTranscript(path);
        RefreshVoice();
    }

    private static Window VoiceDialog(string title, Control content, double width = 620, double height = 420) => new()
    {
        Title = title, Width = width, Height = height, MinWidth = 400, MinHeight = 210,
        WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = content
    };

    private async Task<string[]?> PromptVoice(string title, params (string Label, string Value)[] fields)
    {
        var layout = new StackPanel { Spacing = 8, Margin = new Thickness(16) };
        var inputs = new List<TextBox>();
        foreach (var (label, value) in fields)
        {
            var control = new TextBox { Text = value };
            inputs.Add(control);
            layout.Children.Add(new TextBlock { Text = label });
            layout.Children.Add(control);
        }
        var dialog = VoiceDialog(title, layout, 480, 235);
        dialog.SizeToContent = SizeToContent.Height;
        layout.Children.Add(MakeButton("Aceptar", () => RunSync(() => dialog.Close(inputs.Select(x => x.Text ?? "").ToArray()))));
        dialog.Opened += (_, _) => inputs[0].Focus();
        return await dialog.ShowDialog<string[]?>(this);
    }

    private async Task<bool> ConfirmVoice(string title, string question)
    {
        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(18) };
        layout.Children.Add(new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap });
        var dialog = VoiceDialog(title, layout, 470, 215);
        var buttons = new WrapPanel();
        buttons.Children.Add(MakeButton("Cancelar", () => RunSync(() => dialog.Close(false))));
        buttons.Children.Add(MakeButton("Continuar", () => RunSync(() => dialog.Close(true))));
        layout.Children.Add(buttons);
        return await dialog.ShowDialog<bool>(this);
    }

    private async Task<EmbeddedSubtitleOption?> PickEmbedded(EmbeddedSubtitleScan scan)
    {
        if (scan.Options.Count == 0) return null;
        if (scan.Options.Count == 1 && scan.Warnings.Count == 0) return scan.Options[0];
        var layout = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var list = new ListBox { ItemsSource = scan.Options, SelectedIndex = 0 };
        var notes = scan.Warnings.Count == 0 ? "Elige el texto que quieres recuperar." : string.Join("\n", scan.Warnings);
        var dialog = VoiceDialog("Transcripción incrustada", layout);
        var actions = new WrapPanel();
        actions.Children.Add(MakeButton("Solo audio", () => RunSync(() => dialog.Close())));
        actions.Children.Add(MakeButton("Usar texto seleccionado", () => RunSync(() => dialog.Close(list.SelectedItem))));
        AddRow(layout, new TextBlock { Text = notes, TextWrapping = TextWrapping.Wrap }, 0);
        AddRow(layout, list, 1);
        AddRow(layout, actions, 2);
        return await dialog.ShowDialog<EmbeddedSubtitleOption?>(this);
    }

    private async Task OpenFinder()
    {
        if (busy) return;
        var search = session.CreateSearchIndex();
        var query = new TextBox { Watermark = "Palabra o frase" };
        var partial = new CheckBox { Content = "Coincidencias parciales" };
        var hits = new ListBox();
        void Update() => hits.ItemsSource = search.Search(query.Text ?? "", partial.IsChecked == true).Select(hit => new SearchRow(hit)).ToArray();
        query.TextChanged += (_, _) => Update();
        partial.IsCheckedChanged += (_, _) => Update();
        var layout = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        var dialog = VoiceDialog("WordFinder", layout, 740);
        var actions = new WrapPanel();
        actions.Children.Add(MakeButton("Ir al montaje", () => RunSync(() =>
        {
            if (hits.SelectedItem is SearchRow row && session.FindInMontage(row.Hit) is AudioRange range) dialog.Close(range);
        })));
        actions.Children.Add(MakeButton("Escuchar", () => RunSync(() =>
        {
            if (hits.SelectedItem is SearchRow row) BeginPlayback(session.ListenToHit(row.Hit), true);
        })));
        actions.Children.Add(MakeButton("Detener", () => RunSync(StopPlayback)));
        AddRow(layout, query, 0); AddRow(layout, partial, 1); AddRow(layout, hits, 2); AddRow(layout, actions, 3);
        dialog.Opened += (_, _) => query.Focus();
        var result = await dialog.ShowDialog<AudioRange?>(this);
        StopPlayback();
        if (result is AudioRange selected) GoToRange(selected);
    }

    private async Task FindCleanup()
    {
        if (busy || session.Duration <= 0) return;
        StopPlayback();
        using var cancellation = new CancellationTokenSource();
        voiceWork = cancellation;
        busy = true;
        RefreshControls();
        status.Text = "Buscando sugerencias de limpieza…";
        CleanupDraft draft;
        try { draft = await session.FindCleanupAsync(cancellation.Token); }
        catch (OperationCanceledException) { status.Text = "Búsqueda cancelada"; return; }
        finally { voiceWork = null; busy = false; RefreshControls(); }
        status.Text = $"{draft.Suggestions.Count} sugerencia(s) de limpieza";
        if (draft.Suggestions.Count == 0 && draft.Groups.Count == 0 && draft.Voice.Count == 0)
        {
            status.Text = "No se encontraron tramos de limpieza para revisar.";
            return;
        }
        await ReviewCleanup(draft);
    }
}
