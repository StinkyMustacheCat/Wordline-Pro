using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Wordline.Editing;
using Wordline.Engine;

namespace Wordline.Desktop;

internal sealed partial class MainWindow
{
    private sealed record ScriptResult(ParallelRow Row)
    {
        public override string ToString()
        {
            string label = Row.Status switch
            {
                ParallelStatus.Matched => "Coincidencia",
                ParallelStatus.Partial => "Parcial",
                ParallelStatus.Ambiguous => "Ambigua",
                ParallelStatus.Missing => "Sin coincidencia",
                _ => "Fuera de guion"
            };
            string heading = Row.Line is int line ? $"Línea {line} · {label}" : label;
            string description = Row.Line.HasValue ? Row.Script : Row.Preferred?.Text ?? "";
            return $"{heading}\n{description}";
        }
    }

    private sealed record ScriptTake(SpokenMatch Match, string Label, bool ShowSimilarity)
    {
        public override string ToString()
        {
            string time = $"{WaveformView.FormatTime(Match.Start / 48000d)}–{WaveformView.FormatTime(Match.End / 48000d)}";
            string score = ShowSimilarity ? $" · Similitud {Match.Similarity:P0}" : "";
            string timing = Match.ByBlock ? " · Por bloque" : "";
            if (Match.Uncertain) timing += " · Revisar tiempo";
            return $"{Label} · {time}{score}{timing}\n{Match.Text}";
        }
    }

    private async Task OpenParallelWord()
    {
        if (busy) return;
        StopPlayback();
        var layout = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,120,Auto,*,Auto") };
        var dialog = VoiceDialog("Parallel Word · Guion y audio", layout, 980, 690);
        dialog.MinWidth = 630;
        dialog.MinHeight = 410;
        var script = new TextBox { Text = session.GetScript(), Watermark = "Pega el guion aquí", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var filters = new ComboBox { ItemsSource = new[] { "Todo", "Por revisar", "Fuera de guion" }, SelectedIndex = 0 };
        var results = new ListBox();
        var takes = new ListBox();
        results.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ScriptResult>(
            (item, _) => new TextBlock { Text = item?.ToString(), TextWrapping = TextWrapping.Wrap });
        takes.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ScriptTake>(
            (item, _) => new TextBlock { Text = item?.ToString(), TextWrapping = TextWrapping.Wrap });
        var details = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(8, 0, 0, 0) };
        var guide = new TextBlock { Text = "Audio correspondiente", Margin = new Thickness(6) };
        AddRow(details, guide, 0);
        AddRow(details, takes, 1);
        var split = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,1.25*") };
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(details, 2);
        split.Children.Add(results);
        split.Children.Add(splitter);
        split.Children.Add(details);

        ScriptComparison? comparison = null;
        CancellationTokenSource? pending = null;
        bool closed = false;
        var toolbar = new WrapPanel();
        var actions = new WrapPanel();
        AudioRange? Range() => comparison != null && takes.SelectedItem is ScriptTake take
            ? session.GetSpokenRange(comparison, take.Match) : null;

        var listen = MakeButton("Escuchar tramo", () => RunSync(() =>
        {
            if (Range() is AudioRange range) BeginPlayback(session.Play(range), true);
        }));
        var go = MakeButton("Ir al audio", () => RunSync(() =>
        {
            if (Range() is AudioRange range) dialog.Close(range);
        }));
        var stop = MakeButton("Detener", () => RunSync(StopPlayback));
        void UpdateActions() => listen.IsEnabled = go.IsEnabled = comparison != null && takes.SelectedItem is ScriptTake;
        takes.SelectionChanged += (_, _) => UpdateActions();
        results.SelectionChanged += (_, _) =>
        {
            var options = new List<ScriptTake>();
            if (results.SelectedItem is ScriptResult result)
            {
                var row = result.Row;
                if (row.Preferred is SpokenMatch preferred)
                    options.Add(new ScriptTake(preferred, row.Line.HasValue ? "Tramo sugerido" : "Tramo hablado", row.Line.HasValue));
                options.AddRange(row.Alternatives.Select((match, index) => new ScriptTake(match, $"Alternativa {index + 1}", true)));
            }
            takes.ItemsSource = options;
            takes.SelectedIndex = options.Count == 0 ? -1 : 0;
            UpdateActions();
        };
        void UpdateResults()
        {
            var rows = comparison?.Report;
            IEnumerable<ParallelRow> filtered = rows == null ? [] : filters.SelectedIndex switch
            {
                1 => rows.Lines.Where(item => item.Status != ParallelStatus.Matched),
                2 => rows.OutsideScript,
                _ => rows.Lines.Concat(rows.OutsideScript)
            };
            results.ItemsSource = filtered.Select(item => new ScriptResult(item)).ToArray();
            results.SelectedIndex = results.ItemCount > 0 ? 0 : -1;
            if (rows != null)
            {
                int review = rows.Lines.Count(item => item.Status != ParallelStatus.Matched);
                note.Text = $"{rows.Lines.Count} fragmentos · {review} por revisar · {rows.OutsideScript.Count} tramos fuera de guion" +
                    (rows.Limited ? " · Se limitó el número de candidatos en algunas frases." : "");
            }
            UpdateActions();
        }
        void ClearReport(string message)
        {
            comparison = null;
            UpdateResults();
            note.Text = message;
        }

        var load = MakeButton("Cargar guion TXT…", async () =>
        {
            try
            {
                var files = await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Cargar guion", AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Texto (TXT)") { Patterns = ["*.txt"] }]
                });
                if (files.Count == 0) return;
                await using var file = await files[0].OpenReadAsync();
                using var reader = new StreamReader(file);
                var buffer = new char[180_001];
                int length = await reader.ReadBlockAsync(buffer.AsMemory());
                if (length > 180_000) throw new InvalidDataException("El guion supera el límite de 180.000 caracteres.");
                if (!closed) script.Text = new string(buffer, 0, length);
            }
            catch (Exception ex) { note.Text = ex.Message; }
        });
        var save = MakeButton("Guardar guion en proyecto", () => RunSync(() =>
        {
            try
            {
                string value = script.Text ?? "";
                if (session.GetScript() == value) { note.Text = "El proyecto ya contiene este guion."; return; }
                session.SaveScript(value);
                RefreshControls();
                ClearReport("Guion incorporado. Guarda el proyecto para conservarlo en disco y vuelve a comparar.");
            }
            catch (Exception ex) { note.Text = ex.Message; }
        }));
        var cancel = MakeButton("Cancelar comparación", () => RunSync(() => pending?.Cancel()));
        cancel.IsEnabled = false;
        var compare = new Button { Content = "Comparar", Margin = new Thickness(3) };
        compare.Click += async (_, _) =>
        {
            if (pending != null) return;
            using var cancellation = new CancellationTokenSource();
            pending = cancellation;
            StopPlayback();
            ClearReport("Comparando guion y transcripción…");
            script.IsReadOnly = true;
            compare.IsEnabled = load.IsEnabled = save.IsEnabled = false;
            cancel.IsEnabled = true;
            try
            {
                var result = await session.CompareScriptAsync(script.Text ?? "", cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (!closed)
                {
                    comparison = result;
                    UpdateResults();
                }
            }
            catch (OperationCanceledException) { note.Text = "Comparación cancelada."; }
            catch (Exception ex) { note.Text = ex.Message; }
            finally
            {
                pending = null;
                script.IsReadOnly = false;
                compare.IsEnabled = load.IsEnabled = save.IsEnabled = true;
                cancel.IsEnabled = false;
            }
        };
        var header = new StackPanel();
        foreach (var control in new Control[] { load, save, compare, cancel, filters }) toolbar.Children.Add(control);
        foreach (var control in new Control[] { listen, stop, go }) actions.Children.Add(control);
        header.Children.Add(toolbar);
        AddRow(layout, header, 0);
        AddRow(layout, script, 1);
        AddRow(layout, note, 2);
        AddRow(layout, split, 3);
        AddRow(layout, actions, 4);
        script.TextChanged += (_, _) => ClearReport("Compara el guion con la transcripción del montaje.");
        filters.SelectionChanged += (_, _) => UpdateResults();
        dialog.Closed += (_, _) => { closed = true; pending?.Cancel(); };
        ClearReport("Compara el guion con la transcripción del montaje.");
        var selected = await dialog.ShowDialog<AudioRange?>(this);
        StopPlayback();
        if (selected is AudioRange range) GoToRange(range);
    }
}
