namespace Packing2D.Contracts
{
    /// <summary>
    /// Задание вычислительному сервису: продолжить эволюцию популяции
    /// одного острова на заданное число поколений.
    /// </summary>
    public class EpochRequest
    {
        public FigureSize[] Figures { get; set; } = Array.Empty<FigureSize>();

        public AlgorithmSettings Settings { get; set; } = new AlgorithmSettings();

        /// <summary>Популяция острова; пустая - первая эпоха</summary>
        public Individual[] Population { get; set; } = Array.Empty<Individual>();

        /// <summary>Номер поколения, с которого продолжается эволюция</summary>
        public int FirstGeneration { get; set; }

        /// <summary>Сколько поколений вычислить</summary>
        public int Generations { get; set; }

        /// <summary>Зерно генератора случайных чисел острова</summary>
        public int Seed { get; set; }
    }
}
