using System;
using System.Collections.Generic;

namespace Packing2D
{
    /// <summary>
    /// Прямоугольная фигура с целочисленными сторонами.
    /// </summary>
    public readonly record struct Figure(int Width, int Height)
    {
        /// <summary>Площадь фигуры</summary>
        public int Area => Width * Height;

        /// <summary>Обозначение 3x1</summary>
        public override string ToString() => $"{Width}x{Height}";

        /// <summary>Семь типоразмеров из условия задачи</summary>
        public static IReadOnlyList<Figure> AllowedSizes { get; } = new[]
        {
            new Figure(1, 1),
            new Figure(2, 1),
            new Figure(1, 2),
            new Figure(2, 2),
            new Figure(3, 1),
            new Figure(1, 3),
            new Figure(3, 3)
        };

        /// <summary>Проверка на положительность</summary>
        public void Validate()
        {
            if (Width <= 0 || Height <= 0)
                throw new ArgumentOutOfRangeException(nameof(Figure), $"Figure {this} has non-positive side");
        }
    }
}
