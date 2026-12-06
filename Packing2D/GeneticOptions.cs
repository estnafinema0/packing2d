using System;

namespace Packing2D
{
    /// <summary>Параметры генетического алгоритма</summary>
    public sealed record GeneticOptions
    {
        /// <summary>Размер популяции</summary>
        public int PopulationSize { get; init; } = 240;

        /// <summary>Сколько лучших экземпляров переходит в следующее поколение без изменений</summary>
        public int EliteCount { get; init; } = 6;

        /// <summary>Размер турнира при отборе родителей</summary>
        public int TournamentSize { get; init; } = 5;

        /// <summary>Вероятность скрещивания, иначе потомок - копия одного родителя</summary>
        public double CrossoverProbability { get; init; } = 0.9;

        /// <summary>Вероятность каждой из мутаций порядка укладки</summary>
        public double MutationProbability { get; init; } = 0.35;

        /// <summary>Вероятность мутации ширины полосы</summary>
        public double WidthMutationProbability { get; init; } = 0.15;

        /// <summary>
        /// Засевать первое поколение эвристическими укладками
        /// </summary>
        public bool UseHeuristicSeeding { get; init; } = true;

        /// <summary>Зерно генератора случайных чисел</summary>
        public int? Seed { get; init; }

        /// <summary>Максимальное число рабочих потоков</summary>
        public int MaxDegreeOfParallelism { get; init; } = Environment.ProcessorCount;

        /// <summary>Ограничение на число поколений</summary>
        public int? MaxGenerations { get; init; }

        /// <summary>Как часто сообщать о состоянии поиска</summary>
        public TimeSpan ReportInterval { get; init; } = TimeSpan.FromMilliseconds(50);

        /// <summary>
        /// </summary>
        public bool StopWhenOptimal { get; init; } = true;

        /// <summary>Проверяет согласованность параметров алгоритма</summary>
        public void Validate()
        {
            if (PopulationSize < 4)
                throw new ArgumentOutOfRangeException(nameof(PopulationSize), "Population must contain at least 4 instances");
            if (EliteCount < 0 || EliteCount >= PopulationSize)
                throw new ArgumentOutOfRangeException(nameof(EliteCount), "Elite count must be less than the population size");
            if (TournamentSize < 1 || TournamentSize > PopulationSize)
                throw new ArgumentOutOfRangeException(nameof(TournamentSize), "Tournament size must be between 1 and the population size");
            if (CrossoverProbability < 0 || CrossoverProbability > 1)
                throw new ArgumentOutOfRangeException(nameof(CrossoverProbability), "Probability must be between 0 and 1");
            if (MutationProbability < 0 || MutationProbability > 1)
                throw new ArgumentOutOfRangeException(nameof(MutationProbability), "Probability must be between 0 and 1");
            if (WidthMutationProbability < 0 || WidthMutationProbability > 1)
                throw new ArgumentOutOfRangeException(nameof(WidthMutationProbability), "Probability must be between 0 and 1");
            if (MaxDegreeOfParallelism < 1)
                throw new ArgumentOutOfRangeException(nameof(MaxDegreeOfParallelism), "At least one worker thread is required");
            if (MaxGenerations is int limit && limit < 1)
                throw new ArgumentOutOfRangeException(nameof(MaxGenerations), "Generation limit must be positive");
            if (ReportInterval < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(ReportInterval), "Report interval must not be negative");
        }
    }
}
