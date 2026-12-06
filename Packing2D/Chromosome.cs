using System;

namespace Packing2D
{
    /// Экземпляр решения в генетическом алгоритме.
    ///
    /// Генотип - порядок укладки фигур и ширина полосы.
    /// фенотипом- координаты левых нижних вершин (восстанавливает <see cref="BottomLeftDecoder"/>)
    internal sealed class Chromosome
    {
        public Chromosome(int figureCount)
        {
            Order = new int[figureCount];
        }

        /// <summary>Порядок укладки</summary>
        public int[] Order { get; }

        /// <summary>Ширина полосы, в которую укладываются фигуры</summary>
        public int StripWidth { get; set; }

        public Fitness Fitness { get; set; }

        public void CopyFrom(Chromosome other)
        {
            Array.Copy(other.Order, Order, Order.Length);
            StripWidth = other.StripWidth;
            Fitness = other.Fitness;
        }
    }

    /// <summary>
    /// Рабочие буферы одного потока: свой декодер и своя отметка использованных
    /// генов для скрещивания. Разделяемых между потоками данных нет, поэтому
    /// синхронизация при вычислении приспособленности не нужна.
    /// </summary>
    internal sealed class EvolutionWorker
    {
        public EvolutionWorker(Figure[] figures, int maxStripWidth)
        {
            Decoder = new BottomLeftDecoder(figures, maxStripWidth);
            Taken = new bool[figures.Length];
        }

        public BottomLeftDecoder Decoder { get; }

        public bool[] Taken { get; }
    }
}
