using System;

namespace Packing2D
{
    /// <summary>Состояние процесса поиска на момент очередного отчёта</summary>
    /// <param name="Generation">Номер поколения</param>
    /// <param name="Best">Лучшее найденное решение</param>
    /// <param name="AverageArea">Средняя по популяции площадь ограничивающего прямоугольника</param>
    /// <param name="Elapsed">Время, прошедшее с начала поиска</param>
    public sealed record GenerationReport(int Generation, Packing Best, double AverageArea, TimeSpan Elapsed)
    {
        /// <summary>Метрика приспособленности лучшего экземпляра</summary>
        public int BestArea => Best.Area;

        /// <summary>Нижняя граница метрики - суммарная площадь фигур</summary>
        public int LowerBound => Best.FiguresArea;

        /// <summary>Доля полезно использованной площади лучшего решения</summary>
        public double BestDensity => Best.Density;

        /// <summary>Число поколений в секунду</summary>
        public double GenerationsPerSecond =>
            Elapsed > TimeSpan.Zero ? Generation / Elapsed.TotalSeconds : 0;
    }
}
