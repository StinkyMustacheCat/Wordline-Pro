using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Wordline.Editing;
using Wordline.Engine;

namespace Wordline.Desktop;

internal sealed partial class MainWindow
{
    private sealed record CleanupOption(AudioRange Range, string Title, string Kind, TakeGroup? Group = null, bool ReviewOnly = false)
    {
        public override string ToString() => Title;
    }

    private sealed record CleanupExit(int Applied, AudioRange? Range, bool Analyze = false);

    private async Task ReviewCleanup(CleanupDraft draft)
    {
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,*,Auto,125,Auto,Auto") };
        var dialog = VoiceDialog("Limpieza asistida · Tomas y cortes", grid, 980, 685);
        dialog.MinWidth = 655;
        dialog.MinHeight = 510;
        var mode = new ComboBox
        {
            ItemsSource = new[] { $"Tomas ({draft.Groups.Count})", $"Silencios y muletillas ({draft.Suggestions.Count})", $"Voz por revisar ({draft.Voice.Count})" },
            SelectedIndex = draft.Groups.Count > 0 ? 0 : draft.Suggestions.Count > 0 ? 1 : 2
        };
        var groups = new ListBox { ItemsSource = draft.Groups, ItemTemplate = new FuncDataTemplate<TakeGroup>((item, _) =>
            Wrapped($"{item?.Title}\n{item?.Attempts.Count} intentos · {(item?.FromScript == true ? "Según guion" : "Frase repetida")}")) };
        var candidates = new ListBox { ItemTemplate = new FuncDataTemplate<CleanupOption>((item, _) => Wrapped(item?.Title)) };
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,1.65*"), Children = { groups, candidates } };
        Grid.SetColumn(candidates, 1);
        var cuts = new ListBox { ItemTemplate = new FuncDataTemplate<CleanupSuggestion>((item, _) => Wrapped(item?.ToString())) };
        var note = Wrapped("Marca una toma para conservarla o añade al lote los tramos que quieres cortar.");
        var staged = new List<(CleanupOption Source, CleanupSuggestion Cut)>();
        var kept = new Dictionary<TakeGroup, AudioRange>();
        Button keep = null!, add = null!, apply = null!;

        CleanupOption? Selected() => candidates.SelectedItem as CleanupOption;
        var listen = MakeButton("Escuchar tramo", () => RunSync(() =>
        {
            if (Selected() is { } item) BeginPlayback(session.Play(item.Range), true);
        }));
        var context = MakeButton("Escuchar en contexto", () => RunSync(() =>
        {
            if (Selected() is { } item)
                BeginPlayback(session.Play(new AudioRange(Math.Max(0, item.Range.Start - .6), Math.Min(session.Duration, item.Range.End + .6))), true);
        }));
        var go = MakeButton("Ir al audio", () => RunSync(() =>
        {
            if (staged.Count > 0) { note.Text = "Aplica o retira los cortes pendientes antes de salir a la línea de tiempo."; return; }
            if (Selected() is { } item) dialog.Close(new CleanupExit(0, item.Range));
        }));
        var reanalyze = MakeButton("Reanalizar tramo", () => RunSync(() =>
        {
            if (staged.Count > 0) { note.Text = "Aplica o retira los cortes pendientes antes de reanalizar."; return; }
            if (Selected() is { ReviewOnly: true } item) dialog.Close(new CleanupExit(0, item.Range, true));
        }));
        keep = MakeButton("Conservar toma", () => RunSync(() =>
        {
            if (Selected() is not { Group: { } group } item) return;
            if (staged.Any(entry => item.Range.Overlaps(new AudioRange(entry.Cut.Start, entry.Cut.End))))
            {
                note.Text = "Retira o ajusta el corte pendiente antes de conservar esta toma.";
                return;
            }
            if (kept.TryGetValue(group, out var range) && range == item.Range)
            {
                kept.Remove(group);
                note.Text = "Se quitó la protección de esta toma.";
            }
            else
            {
                kept[group] = item.Range;
                note.Text = $"Toma protegida en {WaveformView.FormatTime(item.Range.Start)}.";
            }
            UpdateSelection();
        }));
        add = MakeButton("Añadir corte", () => RunSync(() =>
        {
            if (Selected() is not { ReviewOnly: false } item) return;
            var cut = MakeCut(item, item.Range);
            staged.Add((item, cut));
            UpdateCuts(cut);
            note.Text = "Corte pendiente. Puedes escuchar cómo quedaría o ajustar sus límites.";
        }));
        var adjust = MakeButton("Ajustar corte…", async () =>
        {
            if (cuts.SelectedItem is not CleanupSuggestion original) return;
            int index = staged.FindIndex(entry => entry.Cut == original);
            if (index < 0) return;
            var range = await PromptCutRange(dialog, original);
            if (range == null) return;
            var replacement = MakeCut(staged[index].Source, range.Value);
            staged[index] = (staged[index].Source, replacement);
            UpdateCuts(replacement);
        });
        var preview = MakeButton("Escuchar empalme", () => RunSync(() =>
        {
            if (cuts.SelectedItem is CleanupSuggestion cut)
            {
                try { BeginPlayback(session.PreviewCleanup(new AudioRange(cut.Start, cut.End)), true); }
                catch (Exception ex) { note.Text = ex.Message; }
            }
        }));
        var remove = MakeButton("Retirar del lote", () => RunSync(() =>
        {
            if (cuts.SelectedItem is CleanupSuggestion cut) staged.RemoveAll(entry => entry.Cut == cut);
            UpdateCuts(null);
        }));
        apply = MakeButton("Aplicar lote", () => RunSync(() =>
        {
            try
            {
                StopPlayback();
                int count = session.ApplyCleanup(draft, staged.Select(entry => entry.Cut), kept.Values);
                if (count > 0) dialog.Close(new CleanupExit(count, null));
            }
            catch (Exception ex) { note.Text = ex.Message; }
        }));
        void UpdateSelection()
        {
            var item = Selected();
            listen.IsEnabled = context.IsEnabled = go.IsEnabled = item != null;
            reanalyze.IsVisible = mode.SelectedIndex == 2;
            reanalyze.IsEnabled = item?.ReviewOnly == true && item.Range.End - item.Range.Start >= .2;
            keep.IsVisible = mode.SelectedIndex == 0;
            keep.IsEnabled = item?.Group != null;
            bool protectedTake = item?.Group != null && kept.TryGetValue(item.Group, out var range) && range == item.Range;
            keep.Content = protectedTake ? "Quitar protección" : "Conservar toma";
            add.IsVisible = mode.SelectedIndex != 2;
            add.IsEnabled = item is { ReviewOnly: false } && !protectedTake && !staged.Any(entry => entry.Source == item);
        }
        void UpdateCuts(CleanupSuggestion? selected)
        {
            cuts.ItemsSource = staged.Select(entry => entry.Cut).ToArray();
            cuts.SelectedItem = selected;
            apply.IsEnabled = staged.Count > 0;
            apply.Content = staged.Count > 0 ? $"Aplicar lote ({staged.Count})" : "Aplicar lote";
            UpdateSelection();
        }
        void RefreshCandidates()
        {
            var group = groups.SelectedItem as TakeGroup;
            candidates.ItemsSource = mode.SelectedIndex switch
            {
                0 => group?.Attempts.OrderBy(take => take.Kind).ThenByDescending(take => take.Similarity).ThenBy(take => take.Range.Start)
                    .Select(take => new CleanupOption(take.Range, FormatTake(take, group), "Toma descartada", group)).ToArray() ?? [],
                1 => draft.Suggestions.Select(item => new CleanupOption(new AudioRange(item.Start, item.End), item.ToString(), item.Kind)).ToArray(),
                _ => draft.Voice.Select(item => new CleanupOption(item.Range,
                    $"{FormatRange(item.Range)} · {item.Label}", item.Label, ReviewOnly: true)).ToArray()
            };
            candidates.SelectedIndex = candidates.ItemCount > 0 ? 0 : -1;
            UpdateSelection();
        }
        void UpdateMode()
        {
            bool showGroups = mode.SelectedIndex == 0;
            groups.IsVisible = showGroups;
            columns.ColumnDefinitions[0].Width = showGroups ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            if (showGroups && groups.SelectedIndex < 0 && groups.ItemCount > 0) groups.SelectedIndex = 0;
            RefreshCandidates();
        }
        mode.SelectionChanged += (_, _) => UpdateMode();
        groups.SelectionChanged += (_, _) => RefreshCandidates();
        candidates.SelectionChanged += (_, _) => UpdateSelection();
        cuts.SelectionChanged += (_, _) => adjust.IsEnabled = remove.IsEnabled = preview.IsEnabled = cuts.SelectedItem != null;

        var controls = new WrapPanel();
        foreach (var button in new[] { listen, context, MakeButton("Detener", () => RunSync(StopPlayback)), go, keep, add, reanalyze })
            controls.Children.Add(button);
        var batch = new WrapPanel();
        foreach (var button in new[] { adjust, preview, remove, apply }) batch.Children.Add(button);
        AddRow(grid, mode, 0); AddRow(grid, columns, 1); AddRow(grid, controls, 2);
        AddRow(grid, cuts, 3); AddRow(grid, batch, 4); AddRow(grid, note, 5);
        adjust.IsEnabled = remove.IsEnabled = preview.IsEnabled = false;
        UpdateCuts(null);
        UpdateMode();

        var exit = await dialog.ShowDialog<CleanupExit?>(this);
        StopPlayback();
        if (exit is { Applied: > 0 })
        {
            ApplyTimeline(false);
            status.Text = $"Limpieza aplicada a {exit.Applied} tramo(s). Ctrl+Z revierte el lote.";
        }
        if (exit?.Range is AudioRange selected)
        {
            GoToRange(selected);
            if (exit.Analyze) await Analyze(true);
        }
    }

    private async Task<AudioRange?> PromptCutRange(Window owner, CleanupSuggestion cut)
    {
        var panel = new StackPanel { Spacing = 7, Margin = new Thickness(14) };
        var start = CutTime(cut.Start);
        var end = CutTime(cut.End);
        var note = Wrapped("");
        var dialog = VoiceDialog("Ajustar corte", panel, 425, 285);
        panel.Children.Add(Wrapped("Inicio (segundos)")); panel.Children.Add(start);
        panel.Children.Add(Wrapped("Fin (segundos)")); panel.Children.Add(end);
        panel.Children.Add(MakeButton("Guardar ajuste", () => RunSync(() =>
        {
            if (start.Value is decimal a && end.Value is decimal b && b - a >= .001m)
                dialog.Close(new AudioRange((double)a, (double)b));
            else note.Text = "El fin debe estar al menos 1 ms después del inicio.";
        })));
        panel.Children.Add(note);
        return await dialog.ShowDialog<AudioRange?>(owner);
    }

    private NumericUpDown CutTime(double value) => new()
    {
        Minimum = 0, Maximum = (decimal)session.Duration, Value = (decimal)value, Increment = .01m, FormatString = "0.000"
    };

    private static TextBlock Wrapped(string? text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    private static string FormatRange(AudioRange range) => $"{WaveformView.FormatTime(range.Start)}–{WaveformView.FormatTime(range.End)}";
    private static CleanupSuggestion MakeCut(CleanupOption option, AudioRange range) =>
        new() { Start = range.Start, End = range.End, Kind = option.Kind, Description = option.Group?.Title ?? "Tramo revisado" };

    private static string FormatTake(TakeAttempt take, TakeGroup group)
    {
        string kind = take.Kind switch
        {
            TakeKind.Restart => "Posible arranque fallido",
            TakeKind.Partial => "Toma parcial",
            _ => group.FromScript ? "Completa según guion" : "Frase repetida"
        };
        var details = new List<string>();
        if (take.Similarity is double match) details.Add($"Similitud {match:P0}");
        if (take.WordsPerSecond is double pace) details.Add($"{pace:F1} palabras/s");
        if (take.PauseLevel is double level) details.Add($"Pausas {level:F0} dBFS");
        if (take.TimingUncertain) details.Add("Bordes por revisar");
        if (take.HasReview) details.Add("Contiene tramo marcado");
        string evidence = details.Count == 0 ? "" : "\n" + string.Join(" · ", details);
        return $"{FormatRange(take.Range)} · {kind}\n{take.Text}{evidence}";
    }
}
