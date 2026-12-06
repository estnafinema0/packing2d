namespace Packing2D.Contracts
{
    public static class EpochCalculation
    {
        public static EpochResponse Run(EpochRequest request, int threadCount, CancellationToken token)
        {
            var figures = request.Figures.Select(f => new Figure(f.Width, f.Height)).ToArray();
            var settings = request.Settings;

            var solver = new PackingSolver(figures, new GeneticOptions
            {
                PopulationSize = settings.PopulationSize,
                EliteCount = settings.EliteCount,
                TournamentSize = settings.TournamentSize,
                CrossoverProbability = settings.CrossoverProbability,
                MutationProbability = settings.MutationProbability,
                UseHeuristicSeeding = settings.UseHeuristicSeeding,
                MaxDegreeOfParallelism = threadCount,
                Seed = request.Seed
            });

            var population = request.Population
                .Select(i => new Genotype(i.Order, i.StripWidth))
                .ToArray();

            var result = solver.RunEpoch(population, request.FirstGeneration, request.Generations, token);

            return new EpochResponse
            {
                LastGeneration = result.LastGeneration,
                X = result.Best.X.ToArray(),
                Y = result.Best.Y.ToArray(),
                BestArea = result.Best.Area,
                AverageArea = result.AverageArea,
                Population = result.Population
                    .Select(g => new Individual { Order = g.Order, StripWidth = g.StripWidth })
                    .ToArray()
            };
        }
    }
}
