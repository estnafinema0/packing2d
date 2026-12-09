using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Packing2D;
using Xunit;
using Xunit.Abstractions;

namespace Packing2D.Tests
{
    [Collection(nameof(PerformanceTests))]
    public class PackingSolverTests
    {
        private readonly ITestOutputHelper output;

        public PackingSolverTests(ITestOutputHelper output) => this.output = output;

        private static Figure[] Mixture(int perSize) =>
            Figure.AllowedSizes.SelectMany(size => Enumerable.Repeat(size, perSize)).ToArray();

        private static GeneticOptions Fixed(int generations) => new()
        {
            PopulationSize = 120,
            Seed = 20260921,
            MaxGenerations = generations,
            ReportInterval = TimeSpan.Zero
        };

        [Fact]
        public void RejectsEmptySetOfFigures()
        {
            Assert.Throws<ArgumentException>(() => new PackingSolver(Array.Empty<Figure>()));
        }

        [Fact]
        public void RejectsInconsistentOptions()
        {
            var figures = new[] { new Figure(1, 1) };

            Assert.Throws<ArgumentOutOfRangeException>(
                () => new PackingSolver(figures, new GeneticOptions { PopulationSize = 2 }));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new PackingSolver(figures, new GeneticOptions { PopulationSize = 10, EliteCount = 10 }));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new PackingSolver(figures, new GeneticOptions { MutationProbability = 1.5 }));
        }

        [Fact]
        public void SearchesFromScratchWithoutHeuristicSeeding()
        {
            var options = Fixed(80) with { UseHeuristicSeeding = false };
            var packing = new PackingSolver(Mixture(6), options).Run();

            Assert.True(packing.IsFeasible());
            Assert.Equal(Mixture(6).Length, packing.Placements.Count);
        }

        [Fact]
        public void SolutionIsAlwaysFeasible()
        {
            var solver = new PackingSolver(Mixture(6), Fixed(30));
            var packing = solver.Run();

            Assert.Equal(Mixture(6).Length, packing.Placements.Count);
            Assert.True(packing.IsFeasible());
            Assert.Equal(solver.LowerBound, packing.FiguresArea);
            Assert.True(packing.Area >= solver.LowerBound);
        }

        [Fact]
        public void FindsTheOptimumForFiguresThatTileARectangle()
        {
            // 36 квадратов 2x2 полностью заполняют прямоугольник 12x12
            var solver = new PackingSolver(Enumerable.Repeat(new Figure(2, 2), 36).ToArray(), Fixed(200));
            var packing = solver.Run();

            Assert.True(packing.IsOptimal);
            Assert.Equal(144, packing.Area);
        }

        [Fact]
        public void HandlesASingleFigure()
        {
            var solver = new PackingSolver(new[] { new Figure(3, 1) }, Fixed(20));
            var packing = solver.Run();

            Assert.Equal(3, packing.Area);
            Assert.Equal(new Placement(new Figure(3, 1), 0, 0), Assert.Single(packing.Placements));
        }

        [Fact]
        public void ImprovesFitnessFromGenerationToGeneration()
        {
            // Засев эвристикой выключен: иначе первое же поколение оказывается
            // почти оптимальным и улучшать становится нечего
            var options = Fixed(400) with { PopulationSize = 24, UseHeuristicSeeding = false };
            var solver = new PackingSolver(Mixture(10), options);

            var reports = new List<GenerationReport>();
            var packing = solver.Run(new SynchronousProgress(reports.Add));

            Assert.NotEmpty(reports);
            Assert.Equal(0, reports[0].Generation);

            // Приспособленность лучшего экземпляра не может ухудшаться: лучшие
            // решения переходят в следующее поколение без изменений
            for (int i = 1; i < reports.Count; i++)
                Assert.True(reports[i].BestArea <= reports[i - 1].BestArea);

            Assert.True(reports[^1].BestArea < reports[0].BestArea);
            Assert.Equal(reports[^1].BestArea, packing.Area);
        }

        [Fact]
        public void KeepsTheBestSolutionEvenWithoutElite()
        {
            // Без элиты поколение целиком заменяется потомками и может
            // оказаться хуже предыдущего, но пользователю всё равно должно
            // достаться лучшее из найденного за весь поиск
            var options = Fixed(120) with { EliteCount = 0, UseHeuristicSeeding = false };
            var solver = new PackingSolver(Mixture(6), options);

            var reports = new List<GenerationReport>();
            var packing = solver.Run(new SynchronousProgress(reports.Add));

            for (int i = 1; i < reports.Count; i++)
                Assert.True(reports[i].BestArea <= reports[i - 1].BestArea);

            Assert.Equal(reports.Min(report => report.BestArea), packing.Area);
            Assert.True(packing.IsFeasible());
        }

        [Fact]
        public void RepeatsTheSameResultForTheSameSeed()
        {
            var figures = Mixture(8);

            var first = new PackingSolver(figures, Fixed(60)).Run();
            var second = new PackingSolver(figures, Fixed(60)).Run();

            Assert.Equal(first.Area, second.Area);
            Assert.Equal(first.X, second.X);
            Assert.Equal(first.Y, second.Y);
        }

        [Fact]
        public void DoesNotDependOnTheNumberOfWorkerThreads()
        {
            var figures = Mixture(8);

            var single = new PackingSolver(figures, Fixed(60) with { MaxDegreeOfParallelism = 1 }).Run();
            var many = new PackingSolver(figures, Fixed(60) with { MaxDegreeOfParallelism = 8 }).Run();

            Assert.Equal(single.Area, many.Area);
            Assert.Equal(single.X, many.X);
        }

        [Fact]
        public async Task StopsOnRequestAndReturnsTheBestSolutionFound()
        {
            var options = new GeneticOptions { PopulationSize = 200, Seed = 1, ReportInterval = TimeSpan.FromMilliseconds(5) };
            var solver = new PackingSolver(Mixture(20), options);

            using var cancellation = new CancellationTokenSource();
            var reports = 0;
            var progress = new SynchronousProgress(_ =>
            {
                if (Interlocked.Increment(ref reports) == 5)
                    cancellation.Cancel();
            });

            var watch = Stopwatch.StartNew();
            var packing = await solver.RunAsync(progress, cancellation.Token);
            watch.Stop();

            Assert.True(packing.IsFeasible());
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Search took {watch.Elapsed}");
        }

        [Fact]
        public void StopsEarlyWhenTheOptimumIsReached()
        {
            var options = new GeneticOptions { PopulationSize = 40, Seed = 7, ReportInterval = TimeSpan.Zero };
            var solver = new PackingSolver(Enumerable.Repeat(new Figure(1, 1), 49).ToArray(), options);

            var reports = new List<GenerationReport>();
            var packing = solver.Run(new SynchronousProgress(reports.Add));

            Assert.True(packing.IsOptimal);
            Assert.Equal(49, packing.Area);
            Assert.True(reports[^1].Generation <= 1, "Эвристический порядок укладки даёт оптимум сразу");
        }

        /// <summary>
        /// Отчёты доставляются в вызывающем потоке: в тестах нет цикла обработки
        /// сообщений, который использует <see cref="Progress{T}"/>.
        /// </summary>
        private sealed class SynchronousProgress : IProgress<GenerationReport>
        {
            private readonly Action<GenerationReport> handler;

            public SynchronousProgress(Action<GenerationReport> handler) => this.handler = handler;

            public void Report(GenerationReport value) => handler(value);
        }

         [Fact]
        public void UsesSeveralCoresInParallel()
        {
            if (Environment.ProcessorCount < 2)
                return;

            var figures = Mixture(40);
            var options = new GeneticOptions { PopulationSize = 600, Seed = 7, MaxGenerations = 150, StopWhenOptimal = false };

            static double CpuToWallRatio(Figure[] figures, GeneticOptions options)
            {
                var process = Process.GetCurrentProcess();
                process.Refresh();
                var cpuBefore = process.TotalProcessorTime;
                var watch = Stopwatch.StartNew();

                new PackingSolver(figures, options).Run();

                watch.Stop();
                process.Refresh();
                return (process.TotalProcessorTime - cpuBefore).TotalMilliseconds / watch.Elapsed.TotalMilliseconds;
            }

            double single = CpuToWallRatio(figures, options with { MaxDegreeOfParallelism = 1 });
            double parallel = CpuToWallRatio(figures, options with { MaxDegreeOfParallelism = Environment.ProcessorCount });

            output.WriteLine($"Ядер в системе: {Environment.ProcessorCount}");
            output.WriteLine($"1 поток:   загружено {single:F2} ядра");
            output.WriteLine($"{Environment.ProcessorCount} потоков: загружено {parallel:F2} ядра");

            Assert.True(parallel > 1.5, $"в параллельном режиме загружено {parallel:F2} ядра");
            Assert.True(parallel > single * 1.3, $"один поток: {single:F2} ядра, все потоки: {parallel:F2} ядра");
        }
    }
}
