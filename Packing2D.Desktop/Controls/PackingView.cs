using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Packing2D.Desktop.Controls
{
    /// <summary>
    /// Отображает решение задачи: фигуры на плоскости и охватывающий их
    /// прямоугольник. Ось Y направлена вверх, поэтому при отрисовке координаты
    /// переворачиваются.
    /// </summary>
    public sealed class PackingView : Control
    {
        private const double Padding = 16;

        /// <summary>Цвет каждого из семи типоразмеров</summary>
        private static readonly Dictionary<Figure, IBrush> Palette = new()
        {
            [new Figure(1, 1)] = Brush("#7DA2F5"),
            [new Figure(2, 1)] = Brush("#63C2A6"),
            [new Figure(1, 2)] = Brush("#45A886"),
            [new Figure(2, 2)] = Brush("#a80b69"),
            [new Figure(3, 1)] = Brush("#e3435b"),
            [new Figure(1, 3)] = Brush("#cee100"),
            [new Figure(3, 3)] = Brush("#8B84DE")
        };

        private static ImmutableSolidColorBrush Brush(string color) => new(Color.Parse(color));

        private static readonly IBrush FallbackBrush = Brush("#9AA4B4");
        private static readonly IPen GridPen = new ImmutablePen(Brush("#EDF0F4"), 1);
        private static readonly IPen BoundsPen = new ImmutablePen(Brush("#C3CAD5"), 1.5);
        private static readonly IBrush GapBrush = Brushes.White;

        public static readonly StyledProperty<Packing?> PackingProperty =
            AvaloniaProperty.Register<PackingView, Packing?>(nameof(Packing));

        static PackingView() => AffectsRender<PackingView>(PackingProperty);

        public Packing? Packing
        {
            get => GetValue(PackingProperty);
            set => SetValue(PackingProperty, value);
        }

        public override void Render(DrawingContext context)
        {
            var packing = Packing;
            if (packing is null || packing.Width == 0 || packing.Height == 0)
                return;

            double scale = Math.Min(
                (Bounds.Width - 2 * Padding) / packing.Width,
                (Bounds.Height - 2 * Padding) / packing.Height);

            if (scale <= 0)
                return;

            double left = (Bounds.Width - packing.Width * scale) / 2;
            double top = (Bounds.Height - packing.Height * scale) / 2;
            var frame = new Rect(left, top, packing.Width * scale, packing.Height * scale);

            context.DrawRectangle(GapBrush, BoundsPen, frame);
            DrawGrid(context, frame, packing, scale);

            double corner = Math.Min(4, scale * 0.18);
            double gap = scale > 6 ? 0.75 : 0.25;

            foreach (var placement in packing.Placements)
            {
                var cell = new Rect(
                    left + placement.X * scale + gap,
                    top + (packing.Height - placement.Top) * scale + gap,
                    placement.Figure.Width * scale - 2 * gap,
                    placement.Figure.Height * scale - 2 * gap);

                context.DrawRectangle(Fill(placement.Figure), null, cell, corner, corner);
            }
        }

        /// <summary>Сетка единичных клеток - её видно, только когда клетки достаточно крупные</summary>
        private static void DrawGrid(DrawingContext context, Rect frame, Packing packing, double scale)
        {
            if (scale < 9)
                return;

            for (int x = 1; x < packing.Width; x++)
            {
                double at = frame.X + x * scale;
                context.DrawLine(GridPen, new Point(at, frame.Y), new Point(at, frame.Bottom));
            }

            for (int y = 1; y < packing.Height; y++)
            {
                double at = frame.Y + y * scale;
                context.DrawLine(GridPen, new Point(frame.X, at), new Point(frame.Right, at));
            }
        }

        private static IBrush Fill(Figure figure) =>
            Palette.TryGetValue(figure, out var brush) ? brush : FallbackBrush;
    }
}
