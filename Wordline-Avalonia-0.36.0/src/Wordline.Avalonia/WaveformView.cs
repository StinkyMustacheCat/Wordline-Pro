using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Wordline.Engine;

namespace Wordline.Desktop;

internal sealed class WaveformView : Control
{
    public static readonly IBrush BackgroundBrush = Brush.Parse("#10191F");
    private static readonly IBrush RulerBrush = Brush.Parse("#1B2A36");
    private static readonly IBrush GridBrush = Brush.Parse("#253946");
    private static readonly IBrush PeakBrush = Brush.Parse("#88C5EB");
    private static readonly IBrush LabelBrush = Brush.Parse("#AFC8D7");
    private static readonly IBrush SelectionBrush = Brush.Parse("#475EBAF1");
    private static readonly Pen CursorPen = new(Brush.Parse("#F3CA79"), 1);
    private static readonly Pen GridPen = new(GridBrush, 1);

    private readonly Dictionary<string, float[][]> peaks = new();
    private TimelineView timeline = new(0, []);
    private double viewStart;
    private double span;
    private Point? press;
    private double anchor;
    private IPointer? dragPointer;
    private double playhead;
    private AudioRange? selection;
    private StreamGeometry? waveformGeometry;
    private Size lastWaveformSize;

    public WaveformView() { Focusable = true; ClipToBounds = true; }
    public event Action? Changed;
    public double Playhead => playhead;
    public AudioRange? Selection => selection;
    public bool HasSource(string id) => peaks.ContainsKey(id);

    private double VisibleDuration => span > 0 ? span : Math.Max(.001, timeline.Duration);
    private double X(double time) => (time - viewStart) * Bounds.Width / VisibleDuration;
    private double TimeAt(double x) => Math.Clamp(viewStart + Math.Clamp(x / Math.Max(1, Bounds.Width), 0, 1) * VisibleDuration, 0, timeline.Duration);

    public void SetTimeline(TimelineView value, bool reset)
    {
        timeline = value;
        waveformGeometry = null;
        if (reset)
        {
            peaks.Clear();
            Fit();
            SetSelection(null, 0);
        }
        else
        {
            if (span >= value.Duration) Fit();
            viewStart = Math.Clamp(viewStart, 0, Math.Max(0, timeline.Duration - VisibleDuration));
            SetSelection(null, Math.Min(playhead, value.Duration));
        }
        InvalidateVisual();
    }

    public void SetSource(WaveformSource source)
    {
        var levels = new List<float[]> { source.Peaks };
        while (levels[^1].Length > 1)
        {
            var previous = levels[^1];
            var next = new float[(previous.Length + 1) / 2];
            for (int i = 0; i < next.Length; i++)
                next[i] = Math.Max(previous[2 * i], previous[Math.Min(2 * i + 1, previous.Length - 1)]);
            levels.Add(next);
        }
        peaks[source.Id] = levels.ToArray();
        waveformGeometry = null;
        InvalidateVisual();
    }

    public void Fit()
    {
        viewStart = 0;
        span = 0;
        waveformGeometry = null;
        InvalidateVisual();
    }

    public void UpdatePlayhead(double time)
    {
        playhead = Math.Clamp(time, 0, timeline.Duration);
        if (playhead > viewStart + VisibleDuration || playhead < viewStart)
        {
            viewStart = Math.Clamp(playhead - VisibleDuration * .15, 0, Math.Max(0, timeline.Duration - VisibleDuration));
            waveformGeometry = null;
        }
        InvalidateVisual();
    }

    internal void SetSelection(AudioRange? range, double position)
    {
        selection = range;
        playhead = Math.Clamp(position, 0, timeline.Duration);
        InvalidateVisual();
        Changed?.Invoke();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed || timeline.Duration <= 0 || dragPointer != null) return;
        Focus();
        press = point.Position;
        anchor = TimeAt(point.Position.X);
        dragPointer = e.Pointer;
        e.Pointer.Capture(this);
        SetSelection(null, anchor);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (press is not Point origin || dragPointer != e.Pointer) return;
        var point = e.GetPosition(this);
        if (Math.Abs(point.X - origin.X) < 3 && selection == null) return;
        double target = TimeAt(point.X);
        SetSelection(new AudioRange(Math.Min(anchor, target), Math.Max(anchor, target)), anchor);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (press == null || dragPointer != e.Pointer) return;
        OnPointerMoved(e);
        press = null;
        dragPointer = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        press = null;
        dragPointer = null;
        base.OnPointerCaptureLost(e);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (timeline.Duration <= 0 || Bounds.Width <= 0) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            double fraction = Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1);
            double fixedTime = viewStart + VisibleDuration * fraction;
            span = Math.Clamp(VisibleDuration * Math.Pow(.78, e.Delta.Y), Math.Min(.04, timeline.Duration), timeline.Duration);
            viewStart = fixedTime - span * fraction;
        }
        else
        {
            double delta = e.Delta.X != 0 ? e.Delta.X : e.Delta.Y;
            viewStart -= delta * VisibleDuration * .13;
        }
        viewStart = Math.Clamp(viewStart, 0, Math.Max(0, timeline.Duration - VisibleDuration));
        waveformGeometry = null;
        InvalidateVisual();
        e.Handled = true;
    }

    private static double GridStep(double target)
    {
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(target)));
        double unit = target / magnitude;
        return magnitude * (unit <= 1 ? 1 : unit <= 2 ? 2 : unit <= 5 ? 5 : 10);
    }

    private static void DrawLabel(DrawingContext dc, string text, double x, double y) =>
        dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 12, LabelBrush), new Point(x, y));

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        double width = Bounds.Width, height = Bounds.Height;
        if (width < 1 || height < 34) return;
        const double ruler = 29;
        dc.FillRectangle(BackgroundBrush, new Rect(0, 0, width, height));
        dc.FillRectangle(RulerBrush, new Rect(0, 0, width, ruler));
        if (timeline.Duration <= 0)
        {
            DrawLabel(dc, "Importa un audio o abre un proyecto .wordline", 20, ruler + 24);
            return;
        }

        double step = GridStep(VisibleDuration * 95 / width);
        for (double tick = Math.Ceiling(viewStart / step) * step; tick <= Math.Min(viewStart + VisibleDuration, timeline.Duration); tick += step)
        {
            double x = X(tick);
            dc.DrawLine(GridPen, new Point(x, 18), new Point(x, height));
            DrawLabel(dc, FormatTime(tick, step < 1), x + 4, 6);
        }

        double middle = (height + ruler) / 2, amplitude = (height - ruler) * .47;
        dc.DrawLine(GridPen, new Point(0, middle), new Point(width, middle));
        if (waveformGeometry is null || lastWaveformSize != Bounds.Size)
        {
            waveformGeometry = BuildWaveform(width, middle, amplitude);
            lastWaveformSize = Bounds.Size;
        }
        dc.DrawGeometry(null, new Pen(PeakBrush, 1), waveformGeometry);

        if (selection is AudioRange range)
        {
            double left = Math.Clamp(X(range.Start), 0, width), right = Math.Clamp(X(range.End), 0, width);
            if (right > left) dc.FillRectangle(SelectionBrush, new Rect(left, ruler, right - left, height - ruler));
        }
        double cursor = X(playhead);
        if (cursor >= 0 && cursor <= width)
            dc.DrawLine(CursorPen, new Point(cursor, 0), new Point(cursor, height));
    }

    private StreamGeometry BuildWaveform(double width, double middle, double amplitude)
    {
        // Coarser levels keep the number of peak lookups bounded when zoomed out.
        var geometryPath = new StreamGeometry();
        using (var path = geometryPath.Open())
        {
            foreach (var clip in timeline.Clips)
            {
                if (!peaks.TryGetValue(clip.SourceId, out var levels) || clip.End <= viewStart || clip.Start >= viewStart + VisibleDuration)
                    continue;
                int first = Math.Max(0, (int)Math.Floor(X(clip.Start)));
                int last = Math.Min((int)Math.Ceiling(width), (int)Math.Ceiling(X(clip.End)));
                double stride = levels[0].Length * VisibleDuration * clip.Speed / (width * clip.SourceDuration);
                int level = Math.Clamp((int)Math.Floor(Math.Log2(Math.Max(1, stride))), 0, levels.Length - 1);
                var data = levels[level];
                double samplesPerBin = 1 << level;
                for (int pixel = first; pixel < last; pixel++)
                {
                    double source = clip.SourceStart + Math.Max(0, TimeAt(pixel) - clip.Start) * clip.Speed;
                    double sourceEnd = clip.SourceStart + Math.Max(0, Math.Min(clip.End, TimeAt(pixel + 1)) - clip.Start) * clip.Speed;
                    double scale = levels[0].Length / (clip.SourceDuration * samplesPerBin);
                    int a = Math.Clamp((int)(source * scale), 0, data.Length - 1);
                    int b = Math.Clamp((int)Math.Ceiling(sourceEnd * scale) - 1, a, data.Length - 1);
                    float peak = 0;
                    for (int index = a; index <= b; index++) peak = Math.Max(peak, data[index]);
                    double extent = Math.Max(.5, peak * amplitude);
                    path.BeginFigure(new Point(pixel + .5, middle - extent), false);
                    path.LineTo(new Point(pixel + .5, middle + extent));
                    path.EndFigure(false);
                }
            }
        }
        return geometryPath;
    }

    public static string FormatTime(double seconds, bool fractions = true)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return time.ToString(fractions ? @"hh\:mm\:ss\.fff" : @"hh\:mm\:ss");
    }
}
