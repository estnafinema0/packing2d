using System;
using System.Collections.Generic;
using System.Linq;

namespace Packing2D
{
    /// <summary>
    /// Экземпляр решения задаётся векторами X и Y целочисленных координат
    /// левых нижних вершин фигур.
    /// </summary>
    public sealed class Packing
    {
        private readonly Placement[] placements;

        /// <summary>Собирает решение из размещений фигур</summary>
        public Packing(IEnumerable<Placement> placements)
        {
            this.placements = placements.ToArray();

            foreach (var p in this.placements)
            {
                if (p.Right > Width) Width = p.Right;
                if (p.Top > Height) Height = p.Top;
                FiguresArea += p.Figure.Area;
            }
        }

        /// <summary>Размещения фигур в том же порядке, в каком фигуры были заданы</summary>
        public IReadOnlyList<Placement> Placements => placements;

        /// <summary>Вектор x координат левых нижних вершин фигур</summary>
        public IReadOnlyList<int> X => placements.Select(p => p.X).ToArray();

        /// <summary>Вектор y координат левых нижних вершин фигур</summary>
        public IReadOnlyList<int> Y => placements.Select(p => p.Y).ToArray();

        /// <summary>Ширина ограничивающего прямоугольника</summary>
        public int Width { get; }

        /// <summary>Высота ограничивающего прямоугольника</summary>
        public int Height { get; }

        /// <summary>Метрика компактности: площадь ограничивающего прямоугольника</summary>
        public int Area => Width * Height;

        /// <summary>Суммарная площадь фигур</summary>
        public int FiguresArea { get; }

        /// <summary>Доля полезно использованной площади: от 0 до 1</summary>
        public double Density => Area == 0 ? 0 : FiguresArea / (double)Area;

        /// <summary>Достигнута ли нижняя граница</summary>
        public bool IsOptimal => Area == FiguresArea;

        /// <summary>
        /// Проверка допустимости решения: все координаты неотрицательны
        /// и фигуры попарно не пересекаются.
        /// </summary>
        public bool IsFeasible()
        {
            for (int i = 0; i < placements.Length; i++)
            {
                if (placements[i].X < 0 || placements[i].Y < 0)
                    return false;

                for (int j = i + 1; j < placements.Length; j++)
                    if (placements[i].Intersects(placements[j]))
                        return false;
            }
            return true;
        }

        /// <summary>Краткое описание решения</summary>
        public override string ToString() =>
            $"{placements.Length} figures, bounding box {Width}x{Height} = {Area}, density {Density:P1}";
    }
}
