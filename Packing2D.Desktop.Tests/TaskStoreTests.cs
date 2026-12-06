using Microsoft.EntityFrameworkCore;
using Packing2D.Client;
using Packing2D.Contracts;
using Packing2D.Storage;
using Xunit;

namespace Packing2D.Desktop.Tests
{
    public class TaskStoreTests : IDisposable
    {
        private readonly string directory = Directory.CreateTempSubdirectory().FullName;
        private readonly Figure[] figures = Enumerable.Repeat(new Figure(3, 3), 5)
            .Concat(Enumerable.Repeat(new Figure(2, 2), 3)).Append(new Figure(1, 1)).ToArray();
        private readonly AlgorithmSettings algorithm = new()
        {
            PopulationSize = 12, EliteCount = 0, TournamentSize = 3, CrossoverProbability = 0.65,
            MutationProbability = 0.45, UseHeuristicSeeding = false
        };

        private TaskStore Open() => new TaskStore(Path.Combine(directory, "tasks.db"));

        private async Task<SearchState> Run(int lastEpoch, int islands, int? seed, SearchState? initial = null)
        {
            var solver = new DistributedSolver(figures, algorithm, new[] { new LocalEpochService(2) },
                new DistributedOptions { IslandCount = islands, GenerationsPerEpoch = 3, MaxEpochs = lastEpoch, Seed = seed });
            SearchState? state = null;
            await solver.RunAsync(initial: initial, completed: s => state = s);
            return Assert.IsType<SearchState>(state);
        }

        private Calculation Wrap(SearchState state) => new Calculation(
            new CalculationParameters(algorithm, 0, 2, 3, 17, new[] { "localhost:5101", "localhost:5102" }), state);

        private static void EqualState(SearchState expected, SearchState actual)
        {
            Assert.Equal(expected.Seed, actual.Seed);
            Assert.Equal(expected.Epoch, actual.Epoch);
            Assert.Equal(expected.Report.Generation, actual.Report.Generation);
            Assert.Equal(expected.Report.AverageArea, actual.Report.AverageArea);
            Assert.Equal(expected.Report.Best.Placements.ToArray(), actual.Report.Best.Placements.ToArray());
            Assert.Equal(expected.Islands.Length, actual.Islands.Length);
            for (int i = 0; i < expected.Islands.Length; i++)
            {
                var a = expected.Islands[i];
                var b = actual.Islands[i];
                Assert.Equal(a.Generation, b.Generation);
                Assert.Equal(a.Population.Length, b.Population.Length);
                for (int j = 0; j < a.Population.Length; j++)
                {
                    Assert.Equal(a.Population[j].StripWidth, b.Population[j].StripWidth);
                    Assert.Equal(a.Population[j].Order, b.Population[j].Order);
                }
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public async Task ResumeProducesExactlyTheUninterruptedPopulation(int islands)
        {
            var first = await Run(2, islands, null);
            Open().Save("  Прогон №1  ", Wrap(first));
            var loaded = Open().Load("Прогон №1");
            EqualState(first, loaded.State);
            Assert.Equal(first.Report.Elapsed, loaded.State.Report.Elapsed);

            var resumed = await Run(5, islands, -1, loaded.State);
            var uninterrupted = await Run(5, islands, first.Seed);
            EqualState(uninterrupted, resumed);
            Assert.Equal(15, resumed.Report.Generation);
            Assert.True(resumed.Report.Elapsed >= first.Report.Elapsed);
        }

        [Fact]
        public async Task NamesAreIndependentAndFailedWritesLeaveNoPartialTasks()
        {
            var store = Open();
            Assert.Empty(store.ListNames());
            var calculation = Wrap(await Run(1, 2, 71));
            store.Save("Бета", calculation);
            store.Save("Альфа", calculation);
            Assert.Throws<ArgumentException>(() => store.Save("  ", calculation));
            Assert.Throws<InvalidOperationException>(() => store.Save(" Бета ", calculation));
            Assert.Throws<InvalidOperationException>(() => store.Load("нет такой задачи"));

            // Нарушение внешнего ключа при вставке гена происходит уже после записи параметров.
            calculation.State.Islands[0].Population[0].Order[0] = 999;
            Assert.Throws<DbUpdateException>(() => store.Save("Оборванная запись", calculation));
            Assert.Equal(new[] { "Альфа", "Бета" }, Open().ListNames());
            EqualState(await Run(1, 2, 71), Open().Load("Бета").State);
        }

        public void Dispose() => Directory.Delete(directory, true);
    }
}
