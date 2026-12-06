using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Packing2D.Desktop.Controls
{
    /// <summary>
    /// График метрики приспособленности за последние поколения: площадь
    /// ограничивающего прямоугольника у лучшего экземпляра и в среднем по
    /// популяции, а также недостижимая нижняя граница метрики.
    /// </summary>
    public sealed class FitnessChart : Control
    {
        private const double Left = 52;
        private const double Inset = 10;

        private static readonly ImmutableSolidColorBrush BestBrush = new(Color.Parse("#3B6FE0"));
        private static readonly ImmutableSolidColorBrush AverageBrush = new(Color.Parse("#B9C4D6"));
        private static readonly ImmutableSolidColorBrush BoundBrush = new(Color.Parse("#63C2A6"));
        private static readonly ImmutableSolidColorBrush TextBrush = new(Color.Parse("#7C8697"));
        private static readonly IBrush AreaBrush = new ImmutableSolidColorBrush(Color.Parse("#3B6FE0"), 0.10);

        private static readonly IPen BestPen = new ImmutablePen(BestBrush, 1.8);
        private static readonly IPen AveragePen = new ImmutablePen(AverageBrush, 1.2);
        private static readonly IPen BoundPen = new ImmutablePen(BoundBrush, 1, new ImmutableDashStyle(new double[] { 4, 4 }, 0));

        public static readonly StyledProperty<double[]?> BestProperty =
            AvaloniaProperty.Register<FitnessChart, double[]?>(nameof(Best));

        public static readonly StyledProperty<double[]?> AverageProperty =
            AvaloniaProperty.Register<FitnessChart, double[]?>(nameof(Average));

        public static readonly StyledProperty<double> LowerBoundProperty =
            AvaloniaProperty.Register<FitnessChart, double>(nameof(LowerBound));

        static FitnessChart() =>
            AffectsRender<FitnessChart>(BestProperty, AverageProperty, LowerBoundProperty);

        /// <summary>Площадь у лучшего экземпляра поколения</summary>
        public double[]? Best
        {
            get => GetValue(BestProperty);
            set => SetValue(BestProperty, value);
        }

        /// <summary>Средняя площадь по популяции</summary>
        public double[]? Average
        {
            get => GetValue(AverageProperty);
            set => SetValue(AverageProperty, value);
        }

        /// <summary>Суммарная площадь фигур</summary>
        public double LowerBound
        {
            get => GetValue(LowerBoundProperty);
            set => SetValue(LowerBoundProperty, value);
        }

        public override void Render(DrawingContext context)
        {
            var best = Best;
            if (best is null || best.Length < 2)
                return;

            var average = Average;
            var plot = new Rect(Left, Inset, Bounds.Width - Left - Inset, Bounds.Height - 2 * Inset - 14);
            if (plot.Width <= 0 || plot.Height <= 0)
                return;

            double low = LowerBound > 0 ? LowerBound : best[0];
            double high = low;

            foreach (double value in best)
                high = Math.Max(high, value);

            // Средняя приспособленность в начале поиска на порядок хуже лучшей.
            // Если отдать ей весь масштаб, кривая лучшего экземпляра прижмётся
            // к нижнему краю, поэтому она поднимает верхнюю границу не более
            // чем на 15 процентов, а всё, что выше, прижимается к верху.
            double ceiling = high * 1.15;
            if (average is not null)
                foreach (double value in average)
                    high = Math.Max(high, Math.Min(value, ceiling));

            high = Math.Max(high, low * 1.02);
            if (high <= low)
                high = low + 1;

            // Немного опускаем низ шкалы, чтобы кривая лучшего экземпляра не
            // сливалась с линией нижней границы
            double bound = low;
            low -= 0.08 * (high - low);

            DrawBaseline(context, plot, low, high, bound);
            if (average is not null && average.Length > 1)
                context.DrawGeometry(null, AveragePen, BuildLine(average, plot, low, high));

            var line = BuildLine(best, plot, low, high);
            context.DrawGeometry(AreaBrush, null, Close(best, plot, low, high));
            context.DrawGeometry(null, BestPen, line);

            DrawCaption(context, plot, best[^1], high);
        }

        private static StreamGeometry BuildLine(double[] values, Rect plot, double low, double high)
        {
            var geometry = new StreamGeometry();
            using var writer = geometry.Open();

            writer.BeginFigure(At(values, 0, plot, low, high), false);
            for (int i = 1; i < values.Length; i++)
                writer.LineTo(At(values, i, plot, low, high));
            writer.EndFigure(false);

            return geometry;
        }

        private static StreamGeometry Close(double[] values, Rect plot, double low, double high)
        {
            var geometry = new StreamGeometry();
            using var writer = geometry.Open();

            writer.BeginFigure(new Point(plot.X, plot.Bottom), true);
            for (int i = 0; i < values.Length; i++)
                writer.LineTo(At(values, i, plot, low, high));
            writer.LineTo(new Point(plot.Right, plot.Bottom));
            writer.EndFigure(true);

            return geometry;
        }

        private static Point At(double[] values, int index, Rect plot, double low, double high)
        {
            double x = plot.X + plot.Width * index / (values.Length - 1);
            double value = Math.Clamp(values[index], low, high);
            double y = plot.Bottom - plot.Height * (value - low) / (high - low);
            return new Point(x, y);
        }

        private static void DrawBaseline(DrawingContext context, Rect plot, double low, double high, double bound)
        {
            double y = plot.Bottom - plot.Height * (bound - low) / (high - low);
            context.DrawLine(BoundPen, new Point(plot.X, y), new Point(plot.Right, y));
            context.DrawText(Label($"нижняя граница {bound:F0}", BoundBrush), new Point(plot.X + 4, y + 3));
        }

        private static void DrawCaption(DrawingContext context, Rect plot, double current, double high)
        {
            context.DrawText(Label($"{high:F0}", TextBrush), new Point(6, plot.Y - 2));

            var caption = Label($"лучший: {current:F0}", BestBrush);
            context.DrawText(caption, new Point(plot.Right - caption.Width, plot.Y - 2));
        }

        private static FormattedText Label(string text, IBrush brush) =>
            new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                Typeface.Default, 11, brush);
    }
}
