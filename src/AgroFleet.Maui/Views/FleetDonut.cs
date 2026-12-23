using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class FleetDonut : GraphicsView
{
    public static readonly BindableProperty SegmentsProperty = BindableProperty.Create(
        nameof(Segments), typeof(FleetSlice[]), typeof(FleetDonut), Array.Empty<FleetSlice>(),
        propertyChanged: (bindable, _, value) =>
        {
            var chart = (FleetDonut)bindable;
            chart.Drawable = new Donut((FleetSlice[])value);
            chart.Invalidate();
        });

    public FleetSlice[] Segments
    {
        get => (FleetSlice[])GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    private sealed class Donut(FleetSlice[] segments) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            var total = segments.Sum(x => x.Count);
            var diameter = Math.Min(bounds.Width, bounds.Height) - 24;
            if (diameter <= 0) return;
            var ring = new RectF(bounds.Center.X - diameter / 2, bounds.Center.Y - diameter / 2, diameter, diameter);
            canvas.StrokeSize = 11;
            if (total == 0)
            {
                canvas.StrokeColor = Color.FromArgb("#9AA9A0");
                canvas.DrawEllipse(ring);
                return;
            }

            float start = 90;
            foreach (var slice in segments.Where(x => x.Count > 0))
            {
                var angle = 360f * slice.Count / total;
                canvas.StrokeColor = Color.FromArgb(slice.Color);
                if (angle >= 360) canvas.DrawEllipse(ring);
                else canvas.DrawArc(ring.X, ring.Y, ring.Width, ring.Height, start, start + angle, false, false);
                start += angle;
            }
        }
    }
}
