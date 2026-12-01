using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Wordline.Editing;
using Wordline.Engine;

namespace Wordline.Desktop;

internal sealed class JoinWaveView : Control
{
    private static readonly Pen ExitPen = new(Brush.Parse("#83CEFF"), 1);
    private static readonly Pen EntryPen = new(Brush.Parse("#FFD380"), 1);
    private static readonly Pen Divider = new(Brush.Parse("#425D70"), 1);
    private JoinWave? source;
    private int selection;

    public void SetWave(JoinWave? wave, int samples)
    {
        source = wave;
        selection = samples;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double width = Bounds.Width, height = Bounds.Height;
        if (width <= 1 || height <= 1) return;
        context.FillRectangle(WaveformView.BackgroundBrush, new Rect(Bounds.Size));
        if (source == null)
        {
            Label(context, "No hay dos tramos disponibles para superponer.", 12, 12, Brushes.White);
            return;
        }
        int length = source.Outgoing.Length;
        int count = Math.Clamp(selection, 0, length);
        int skip = source.Side == JoinSide.Before ? length - count : 0;
        double x = width * skip / length;
        if (count > 0)
            context.FillRectangle(Brush.Parse("#394580AB"), new Rect(x, 0, width * count / length, height));
        double peak = Math.Max(.05, Math.Max(source.Outgoing.Max(value => Math.Abs(value)), source.Incoming.Max(value => Math.Abs(value))));
        Draw(context, source.Outgoing, ExitPen, width, height * .29, height * .17 / peak);
        Draw(context, source.Incoming, EntryPen, width, height * .75, height * .17 / peak);
        context.DrawLine(Divider, new Point(0, height / 2), new Point(width, height / 2));
        Label(context, "Salida", 10, 5, ExitPen.Brush!);
        Label(context, "Entrada", 10, height / 2 + 5, EntryPen.Brush!);
    }

    private static void Draw(DrawingContext context, float[] samples, Pen pen, double width, double center, double scale)
    {
        context.DrawLine(Divider, new Point(0, center), new Point(width, center));
        int columns = Math.Min(samples.Length, (int)Math.Ceiling(width));
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            for (int pixel = 0; pixel < columns; pixel++)
            {
                int start = pixel * samples.Length / columns, end = (pixel + 1) * samples.Length / columns;
                float min = samples[start], max = min;
                for (int i = start + 1; i < end; i++) { min = Math.Min(min, samples[i]); max = Math.Max(max, samples[i]); }
                double x = pixel * width / columns;
                path.BeginFigure(new Point(x, center - max * scale), false);
                path.LineTo(new Point(x, center - min * scale + .5));
                path.EndFigure(false);
            }
        }
        context.DrawGeometry(null, pen, geometry);
    }

    private static void Label(DrawingContext context, string value, double x, double y, IBrush color) =>
        context.DrawText(new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 12, color), new Point(x, y));
}
