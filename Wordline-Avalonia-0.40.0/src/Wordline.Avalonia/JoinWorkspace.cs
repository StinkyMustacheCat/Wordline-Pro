using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Wordline.Editing;
using Wordline.Engine;

namespace Wordline.Desktop;

internal sealed partial class MainWindow
{
    private Button joinButton = null!;
    private Button exportWaveButton = null!;
    private Action<string>? joinAuditionError;

    internal async Task OpenJoin()
    {
        if (busy || session.Duration <= 0) return;
        StopPlayback();
        status.Text = "Leyendo los bordes del empalme…";
        busy = true;
        RefreshControls();
        JoinDraft draft;
        try { draft = await session.ProposeJoin(wave.Selection, wave.Playhead, CancellationToken.None); }
        finally { busy = false; RefreshControls(); }

        var layout = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,Auto,2*,Auto,Auto,Auto") };
        var caption = new TextBlock { TextWrapping = TextWrapping.Wrap };
        bool editableEdges = draft.CutFrom != draft.CutUntil;
        var start = new NumericUpDown { Minimum = 0, Maximum = (decimal)session.Duration, Increment = .001m, FormatString = "0.00000", Width = 150 };
        var end = new NumericUpDown { Minimum = 0, Maximum = (decimal)session.Duration, Increment = .001m, FormatString = "0.00000", Width = 150 };
        start.Value = (decimal)JoinTransitions.Time(draft.CutFrom);
        end.Value = (decimal)JoinTransitions.Time(draft.CutUntil);
        var side = new ComboBox { ItemsSource = new[] { "Antes del corte", "Después del corte" }, SelectedIndex = 0 };
        var curve = new ComboBox { ItemsSource = new[] { "Lineal", "Potencia constante" }, SelectedIndex = 0 };
        var duration = new NumericUpDown { Minimum = 0, Maximum = 100, Increment = 1, FormatString = "0.00", Width = 135 };
        var preview = new JoinWaveView { MinHeight = 130 };
        var dialog = VoiceDialog("Smart Join · Empalme", layout, 850, 570);
        dialog.Background = Brush.Parse("#141F28");
        var feedback = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var repeat = new CheckBox { Content = "Escuchar en bucle" };
        var direct = new CheckBox { Content = "Aplicar como corte directo" };
        var auditionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        Action? replay = null;
        bool updating = false;
        bool recalculating = false;

        JoinSide Side() => side.SelectedIndex == 1 ? JoinSide.After : JoinSide.Before;
        int Max() => Side() == JoinSide.Before ? draft.Before : draft.After;
        JoinSetting? Manual()
        {
            int samples = Math.Clamp((int)Math.Round((double)(duration.Value ?? 0) * 48), 0, Max());
            return samples == 0 ? null : new JoinSetting(samples, Side(), curve.SelectedIndex == 1 ? JoinCurve.EqualPower : JoinCurve.Linear);
        }
        void Stop()
        {
            auditionTimer.Stop();
            replay = null;
            joinAuditionError = null;
            StopPlayback();
        }
        void Listen(JoinSetting? mode)
        {
            if (recalculating) return;
            Stop();
            replay = () => BeginPlayback(session.PreviewJoin(draft, mode), true);
            replay();
            joinAuditionError = message => { Stop(); feedback.Text = message; };
            if (repeat.IsChecked == true) auditionTimer.Start();
            feedback.Text = mode == null ? "Escuchando corte directo." : $"Escuchando fundido de {mode.Milliseconds:0.##} ms.";
        }
        auditionTimer.Tick += (_, _) =>
        {
            if (repeat.IsChecked != true) { auditionTimer.Stop(); return; }
            if (playback != null || replay == null) return;
            try { replay(); }
            catch (Exception error) { feedback.Text = error.Message; Stop(); }
        };
        void UpdateGraph()
        {
            if (updating) return;
            updating = true;
            duration.Maximum = (decimal)Max() / 48;
            if (duration.Value > duration.Maximum) duration.Value = duration.Maximum;
            preview.SetWave(draft.Waves.FirstOrDefault(item => item.Side == Side()), Manual()?.Samples ?? 0);
            updating = false;
        }
        void LoadDraft()
        {
            updating = true;
            var preferred = draft.Existing ?? draft.Suggested;
            var initial = preferred?.Side ?? (draft.Before >= draft.After ? JoinSide.Before : JoinSide.After);
            side.SelectedIndex = initial == JoinSide.Before ? 0 : 1;
            curve.SelectedIndex = preferred?.Curve == JoinCurve.EqualPower ? 1 : 0;
            duration.Maximum = (decimal)Max() / 48;
            duration.Value = Math.Min(duration.Maximum, (decimal)(preferred?.Milliseconds ?? 8));
            caption.Text = draft.Reason;
            direct.IsChecked = Max() == 0 && draft.Before == 0 && draft.After == 0;
            updating = false;
            UpdateGraph();
        }

        var edges = new WrapPanel();
        if (editableEdges)
        {
            edges.Children.Add(new TextBlock { Text = "Sale (s)", Margin = new Thickness(0, 7, 8, 0) });
            edges.Children.Add(start);
            edges.Children.Add(new TextBlock { Text = "Entra (s)", Margin = new Thickness(8, 7, 8, 0) });
            edges.Children.Add(end);
            edges.Children.Add(MakeButton("Actualizar bordes", async () =>
            {
                if (recalculating || start.Value is not decimal from || end.Value is not decimal until) return;
                if (until <= from) { feedback.Text = "El punto de entrada debe quedar después del punto de salida."; return; }
                Stop();
                recalculating = true;
                feedback.Text = "Leyendo los nuevos bordes…";
                try
                {
                    draft = await session.ProposeJoin(new AudioRange((double)from, (double)until), 0, CancellationToken.None);
                    LoadDraft();
                    feedback.Text = "Bordes actualizados.";
                }
                catch (Exception error) { feedback.Text = error.Message; }
                finally { recalculating = false; }
            }));
        }
        else edges.Children.Add(new TextBlock { Text = "Corte   " + WaveformView.FormatTime(JoinTransitions.Time(draft.CutFrom)) });

        var controls = new WrapPanel();
        controls.Children.Add(side); controls.Children.Add(curve); controls.Children.Add(duration);
        controls.Children.Add(new TextBlock { Text = "ms", Margin = new Thickness(6, 7, 10, 0) });
        controls.Children.Add(repeat);
        side.SelectionChanged += (_, _) => UpdateGraph();
        duration.ValueChanged += (_, _) => UpdateGraph();

        var compare = new WrapPanel();
        void AddAction(WrapPanel panel, string text, Action action) => panel.Children.Add(MakeButton(text, () => RunSync(() =>
        {
            try { action(); }
            catch (Exception error) { feedback.Text = error.Message; }
        })));
        AddAction(compare, "Oír corte directo", () => Listen(null));
        AddAction(compare, "Oír fijo de 8 ms", () =>
        {
            JoinSide fixedSide = draft.Before >= 384 ? JoinSide.Before : JoinSide.After;
            if ((fixedSide == JoinSide.Before ? draft.Before : draft.After) < 384)
                throw new InvalidOperationException("El corte no tiene 8 ms disponibles para un fundido fijo.");
            Listen(new JoinSetting(384, fixedSide, JoinCurve.Linear));
        });
        AddAction(compare, "Oír propuesta", () => Listen(draft.Suggested ?? throw new InvalidOperationException(draft.Reason)));
        AddAction(compare, "Oír ajuste actual", () => Listen(Manual()));
        AddAction(compare, "Detener", Stop);

        var apply = new WrapPanel();
        apply.Children.Add(direct);
        AddAction(apply, "Aplicar unión", () =>
        {
            if (recalculating) return;
            if (editableEdges && (JoinTransitions.Sample((double)(start.Value ?? 0)) != draft.CutFrom ||
                                  JoinTransitions.Sample((double)(end.Value ?? 0)) != draft.CutUntil))
                throw new InvalidOperationException("Pulsa Actualizar bordes antes de aplicar.");
            var choice = direct.IsChecked == true ? null : Manual();
            if (direct.IsChecked != true && choice == null) throw new InvalidOperationException("Elige un fundido o activa Aplicar como corte directo.");
            session.ApplySmartJoin(draft, choice);
            dialog.Close(true);
        });
        AddAction(apply, "Cancelar", () => dialog.Close(false));

        var footer = new StackPanel { Children = { apply, feedback } };
        AddRow(layout, caption, 0); AddRow(layout, edges, 1); AddRow(layout, preview, 2);
        AddRow(layout, controls, 3); AddRow(layout, compare, 4); AddRow(layout, footer, 5);
        LoadDraft();
        bool committed;
        try { committed = await dialog.ShowDialog<bool>(this); }
        finally { Stop(); }
        if (committed)
        {
            ApplyTimeline(false);
            wave.UpdatePlayhead(JoinTransitions.Time(draft.CutFrom));
            status.Text = "Empalme aplicado. Ctrl+Z revierte el cambio.";
        }
        else status.Text = "Empalme sin aplicar.";
    }

    private async Task ExportSmartJoinWave()
    {
        if (busy || session.Duration <= 0) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar audio WAV",
            SuggestedFileName = session.Name + ".wav",
            DefaultExtension = "wav",
            FileTypeChoices = [new FilePickerFileType("Audio WAV") { Patterns = ["*.wav"] }],
            ShowOverwritePrompt = true
        });
        if (file?.TryGetLocalPath() is not string path) return;
        if (string.IsNullOrEmpty(Path.GetExtension(path))) path += ".wav";
        StopPlayback();
        busy = true;
        status.Text = "Exportando WAV…";
        RefreshControls();
        try
        {
            await session.ExportWaveAsync(path, CancellationToken.None);
            status.Text = "WAV guardado: " + Path.GetFileName(path);
        }
        finally { busy = false; RefreshControls(); }
    }
}
