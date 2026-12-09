using System;
using System.Diagnostics;
using System.Linq;
using Packing2D;
using Xunit;
using Xunit.Abstractions;

namespace Packing2D.Tests
{
    [Collection(nameof(PerformanceTests))]
    public class SpeedupTest
    {
        private readonly ITestOutputHelper output;

        public SpeedupTest(ITestOutputHelper output) => this.output = output;

        [Fact]
        public void ManyThreadsAreFasterThanOne()
        {
            Figure[] figures = Enumerable.Range(0, 1000)
                .Select(i => Figure.AllowedSizes[i % Figure.AllowedSizes.Count])
                .ToArray();

            var options = new GeneticOptions
            {
                PopulationSize = 200,    
                MaxGenerations = 120,     
                Seed = 69696969,  
                UseHeuristicSeeding = false, 
                StopWhenOptimal = false, 
            };

            int cores = Environment.ProcessorCount; 
            output.WriteLine($"Ядер в системе: {cores}");

            new PackingSolver(figures, options with { MaxGenerations = 10 }).Run();

            var watch = Stopwatch.StartNew();
            new PackingSolver(figures, options with { MaxDegreeOfParallelism = 1 }).Run();
            TimeSpan oneThread = watch.Elapsed;

            watch.Restart();
            new PackingSolver(figures, options with { MaxDegreeOfParallelism = cores }).Run();
            TimeSpan manyThreads = watch.Elapsed;

            double speedup = oneThread.TotalMilliseconds / manyThreads.TotalMilliseconds;

            output.WriteLine($"1 поток:      {oneThread.TotalMilliseconds:F0} мс");
            output.WriteLine($"{cores} потоков:    {manyThreads.TotalMilliseconds:F0} мс");
            output.WriteLine($"Ускорение:    {speedup:F2}x");

            Assert.True(speedup > 1.5, $"Ускорение всего {speedup:F2}x");
        }
    }
}
