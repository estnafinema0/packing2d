namespace Packing2D.Contracts
{
    /// <summary>Параметры генетического алгоритма, которые задаёт пользователь</summary>
    public class AlgorithmSettings
    {
        public int PopulationSize { get; set; } = 240;

        public int EliteCount { get; set; } = 6;

        public int TournamentSize { get; set; } = 5;

        public double CrossoverProbability { get; set; } = 0.9;

        public double MutationProbability { get; set; } = 0.35;

        public bool UseHeuristicSeeding { get; set; } = true;
    }
}
