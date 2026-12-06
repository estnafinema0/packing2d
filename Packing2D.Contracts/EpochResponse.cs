namespace Packing2D.Contracts
{
    /// <summary>Результат эпохи: популяция острова и лучшее решение</summary>
    public class EpochResponse
    {
        /// <summary>Номер последнего вычисленного поколения</summary>
        public int LastGeneration { get; set; }

        /// <summary>Координаты x левых нижних вершин фигур лучшего решения</summary>
        public int[] X { get; set; } = Array.Empty<int>();

        /// <summary>Координаты y левых нижних вершин фигур лучшего решения</summary>
        public int[] Y { get; set; } = Array.Empty<int>();

        /// <summary>Площадь ограничивающего прямоугольника лучшего решения</summary>
        public int BestArea { get; set; }

        public double AverageArea { get; set; }

        /// <summary>Популяция в конце эпохи, лучшие экземпляры первыми</summary>
        public Individual[] Population { get; set; } = Array.Empty<Individual>();
    }
}
