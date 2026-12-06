using Microsoft.EntityFrameworkCore;
using Packing2D.Client;
using Packing2D.Contracts;

namespace Packing2D.Storage
{
    public sealed record CalculationParameters(AlgorithmSettings Algorithm, int RequestedSeed, int ThreadCount,
        int GenerationsPerEpoch, int RequestTimeout, string[] Addresses);

    public sealed record Calculation(CalculationParameters Parameters, SearchState State);

    public sealed class TaskStore
    {
        private readonly string path;

        public TaskStore(string path) => this.path = Path.GetFullPath(path);

        public string[] ListNames()
        {
            if (!File.Exists(path))
                return Array.Empty<string>();

            using var db = Open();
            return db.Tasks.OrderBy(t => t.Name).Select(t => t.Name).ToArray();
        }

        private PackingContext Open()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var db = new PackingContext(path);
            db.Database.EnsureCreated();
            return db;
        }

        public void Save(string name, Calculation calculation)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            name = name.Trim();
            using var db = Open();
            using var transaction = db.Database.BeginTransaction();
            if (db.Tasks.Any(t => t.Name == name))
                throw new InvalidOperationException("Задача с таким именем уже сохранена");

            var parameters = calculation.Parameters;
            var algorithm = parameters.Algorithm;
            var state = calculation.State;
            var task = new SavedTask
            {
                Name = name, RequestedSeed = parameters.RequestedSeed, Seed = state.Seed,
                ThreadCount = parameters.ThreadCount, RequestTimeout = parameters.RequestTimeout,
                GenerationsPerEpoch = parameters.GenerationsPerEpoch, Epoch = state.Epoch,
                ElapsedTicks = state.Report.Elapsed.Ticks, AverageArea = state.Report.AverageArea,
                PopulationSize = algorithm.PopulationSize, EliteCount = algorithm.EliteCount,
                TournamentSize = algorithm.TournamentSize, CrossoverProbability = algorithm.CrossoverProbability,
                MutationProbability = algorithm.MutationProbability, UseHeuristicSeeding = algorithm.UseHeuristicSeeding
            };
            db.Tasks.Add(task);
            db.SaveChanges();
            int id = task.SavedTaskId;

            db.Services.AddRange(parameters.Addresses.Select((address, i) =>
                new SavedService { TaskId = id, Number = i, Address = address }));
            db.Figures.AddRange(state.Report.Best.Placements.Select((p, i) => new SavedFigure
            {
                TaskId = id, Number = i, Width = p.Figure.Width, Height = p.Figure.Height, X = p.X, Y = p.Y
            }));

            for (int i = 0; i < state.Islands.Length; i++)
            {
                var island = state.Islands[i];
                db.Islands.Add(new SavedIsland { TaskId = id, Number = i, Generation = island.Generation });
                db.Individuals.AddRange(island.Population.Select((individual, j) =>
                    new SavedIndividual { TaskId = id, Island = i, Number = j, StripWidth = individual.StripWidth }));
            }
            db.SaveChanges();
            db.ChangeTracker.Clear();

            // Даже для большой популяции контекст отслеживает только одну порцию генов.
            foreach (var batch in Genes(id, state.Islands).Chunk(2048))
            {
                db.Genes.AddRange(batch);
                db.SaveChanges();
                db.ChangeTracker.Clear();
            }
            transaction.Commit();
        }

        private static IEnumerable<SavedGene> Genes(int id, IslandState[] islands)
        {
            for (int i = 0; i < islands.Length; i++)
                for (int j = 0; j < islands[i].Population.Length; j++)
                {
                    var order = islands[i].Population[j].Order;
                    for (int k = 0; k < order.Length; k++)
                        yield return new SavedGene { TaskId = id, Island = i, Individual = j, Position = k, Figure = order[k] };
                }
        }

        public Calculation Load(string name)
        {
            using var db = Open();
            var task = db.Tasks.SingleOrDefault(t => t.Name == name)
                ?? throw new InvalidOperationException("Сохранённая задача не найдена");
            int id = task.SavedTaskId;
            var algorithm = new AlgorithmSettings
            {
                PopulationSize = task.PopulationSize, EliteCount = task.EliteCount,
                TournamentSize = task.TournamentSize, CrossoverProbability = task.CrossoverProbability,
                MutationProbability = task.MutationProbability, UseHeuristicSeeding = task.UseHeuristicSeeding
            };
            var addresses = db.Services.Where(s => s.TaskId == id).OrderBy(s => s.Number).Select(s => s.Address).ToArray();
            var parameters = new CalculationParameters(algorithm, task.RequestedSeed, task.ThreadCount,
                task.GenerationsPerEpoch, task.RequestTimeout, addresses);

            var best = new Packing(db.Figures.AsNoTracking().Where(f => f.TaskId == id).OrderBy(f => f.Number)
                .AsEnumerable().Select(f => new Placement(new Figure(f.Width, f.Height), f.X, f.Y)));
            var islands = db.Islands.Where(i => i.TaskId == id).OrderBy(i => i.Number).Select(i => i.Generation)
                .AsEnumerable().Select(g => new IslandState(g, new Individual[task.PopulationSize])).ToArray();

            foreach (var item in db.Individuals.AsNoTracking().Where(i => i.TaskId == id))
                islands[item.Island].Population[item.Number] = new Individual
                {
                    StripWidth = item.StripWidth, Order = new int[best.Placements.Count]
                };

            foreach (var gene in db.Genes.AsNoTracking().Where(g => g.TaskId == id))
                islands[gene.Island].Population[gene.Individual].Order[gene.Position] = gene.Figure;

            var report = new GenerationReport(islands.Max(i => i.Generation), best, task.AverageArea,
                TimeSpan.FromTicks(task.ElapsedTicks));
            return new Calculation(parameters, new SearchState(task.Seed, task.Epoch, islands, report));
        }
    }
}
