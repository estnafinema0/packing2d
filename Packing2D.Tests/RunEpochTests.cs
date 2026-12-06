using System;
using System.Linq;
using Packing2D;
using Xunit;

namespace Packing2D.Tests
{
    public class RunEpochTests
    {
        /// <summary>Площадь 58 = 2 x 29, оптимум недостижим</summary>
        private static readonly Figure[] Figures = Enumerable.Repeat(new Figure(3, 3), 5)
            .Concat(Enumerable.Repeat(new Figure(2, 2), 3))
            .Append(new Figure(1, 1))
            .ToArray();

        private static PackingSolver Solver(int seed = 3) =>
            new PackingSolver(Figures, new GeneticOptions { PopulationSize = 40, Seed = seed });

        [Fact]
        public void FirstEpochCreatesPopulation()
        {
            var result = Solver().RunEpoch(null, 0, 15);

            Assert.Equal(15, result.LastGeneration);
            Assert.Equal(40, result.Population.Count);
            Assert.True(result.Best.IsFeasible());
            Assert.Equal(Figures.Length, result.Best.Placements.Count);
        }

        [Fact]
        public void EpochsContinueEachOther()
        {
            var solver = Solver();
            var first = solver.RunEpoch(null, 0, 10);
            var second = solver.RunEpoch(first.Population, first.LastGeneration, 10);

            Assert.Equal(20, second.LastGeneration);
            Assert.True(second.Best.Area <= first.Best.Area);
        }

        [Fact]
        public void ShortPopulationIsCompletedWithRandomInstances()
        {
            var solver = Solver();
            var single = new Genotype(Enumerable.Range(0, Figures.Length).ToArray(), 8);

            var result = solver.RunEpoch(new[] { single }, 0, 3);

            Assert.Equal(40, result.Population.Count);
            Assert.True(result.Best.IsFeasible());
        }

        [Fact]
        public void TooNarrowStripIsClamped()
        {
            var narrow = new Genotype(Enumerable.Range(0, Figures.Length).ToArray(), 1);

            var result = Solver().RunEpoch(new[] { narrow }, 0, 1);

            Assert.True(result.Best.IsFeasible());
        }

        [Fact]
        public void RejectsOrderThatIsNotPermutation()
        {
            var twice = new Genotype(new int[Figures.Length], 8);
            var shorter = new Genotype(new int[] { 0, 1 }, 8);

            Assert.Throws<ArgumentException>(() => Solver().RunEpoch(new[] { twice }, 0, 1));
            Assert.Throws<ArgumentException>(() => Solver().RunEpoch(new[] { shorter }, 0, 1));
        }

        [Fact]
        public void RejectsWrongGenerationNumbers()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Solver().RunEpoch(null, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Solver().RunEpoch(null, -1, 1));
        }

        [Fact]
        public void SameSeedGivesSameEpoch()
        {
            var a = Solver(11).RunEpoch(null, 0, 10);
            var b = Solver(11).RunEpoch(null, 0, 10);

            Assert.Equal(a.Best.X, b.Best.X);
            Assert.Equal(a.Best.Y, b.Best.Y);
        }

        [Fact]
        public void StopsAtOptimum()
        {
            var squares = Enumerable.Repeat(new Figure(2, 2), 16);
            var result = new PackingSolver(squares, new GeneticOptions { PopulationSize = 40 }).RunEpoch(null, 0, 1000);

            Assert.True(result.Best.IsOptimal);
            Assert.True(result.LastGeneration < 1000);
        }
    }
}
