using System;
using System.Linq;
using Packing2D;
using Xunit;

namespace Packing2D.Tests
{
    public class DecoderTests
    {
        private static int[] Order(int count) => Enumerable.Range(0, count).ToArray();

        [Fact]
        public void PlacesEveryFigureInsideTheStrip()
        {
            var figures = Enumerable.Range(0, 60)
                .Select(i => Figure.AllowedSizes[i % Figure.AllowedSizes.Count])
                .ToArray();

            var decoder = new BottomLeftDecoder(figures, 10);
            decoder.Decode(Order(figures.Length), 10);
            var packing = decoder.CreatePacking();

            Assert.All(packing.Placements, p => Assert.InRange(p.Right, 1, 10));
            Assert.All(packing.Placements, p => Assert.True(p.X >= 0 && p.Y >= 0));
            Assert.True(packing.Width <= 10);
        }

        [Fact]
        public void PlacedFiguresDoNotIntersect()
        {
            var random = new Random(20260921);
            var figures = Enumerable.Range(0, 200)
                .Select(_ => Figure.AllowedSizes[random.Next(Figure.AllowedSizes.Count)])
                .ToArray();

            var order = Order(figures.Length);
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }

            var decoder = new BottomLeftDecoder(figures, 17);
            decoder.Decode(order, 17);

            Assert.True(decoder.CreatePacking().IsFeasible());
        }

        [Fact]
        public void PacksUnitSquaresWithoutAnyGap()
        {
            var figures = Enumerable.Repeat(new Figure(1, 1), 16).ToArray();

            var decoder = new BottomLeftDecoder(figures, 4);
            var fitness = decoder.Decode(Order(figures.Length), 4);

            Assert.Equal(16, fitness.Area);
            Assert.Equal(4, decoder.UsedWidth);
            Assert.Equal(4, decoder.UsedHeight);
        }

        [Fact]
        public void FillsHolesUnderOverhangingFigures()
        {
            // Две фигуры 1x3 занимают два левых столбца полосы шириной 3,
            // сверху их накрывает фигура 3x1 - под ней остаётся колодец
            // глубиной 3. Контурная эвристика такой колодец не видит и дала бы
            // высоту 5, а правило "левее и ниже" укладывает туда все три
            // единичных квадрата и получает высоту 4.
            var figures = new[]
            {
                new Figure(1, 3), new Figure(1, 3), new Figure(3, 1),
                new Figure(1, 1), new Figure(1, 1), new Figure(1, 1)
            };

            var decoder = new BottomLeftDecoder(figures, 3);
            var fitness = decoder.Decode(Order(figures.Length), 3);
            var packing = decoder.CreatePacking();

            Assert.True(packing.IsFeasible());
            Assert.Equal(new Placement(new Figure(1, 1), 2, 0), packing.Placements[3]);
            Assert.Equal(new Placement(new Figure(1, 1), 2, 1), packing.Placements[4]);
            Assert.Equal(new Placement(new Figure(1, 1), 2, 2), packing.Placements[5]);
            Assert.Equal(4, packing.Height);
            Assert.Equal(12, fitness.Area);
        }

        [Fact]
        public void WorksForStripsWiderThanOneMachineWord()
        {
            var figures = Enumerable.Repeat(new Figure(3, 3), 90).ToArray();

            var decoder = new BottomLeftDecoder(figures, 90);
            decoder.Decode(Order(figures.Length), 90);
            var packing = decoder.CreatePacking();

            Assert.True(packing.IsFeasible());
            Assert.Equal(90, packing.Width);
            Assert.Equal(9, packing.Height);
            Assert.True(packing.IsOptimal);
        }

        [Fact]
        public void ReusesInternalBuffersBetweenCalls()
        {
            var figures = Enumerable.Repeat(new Figure(2, 2), 25).ToArray();
            var decoder = new BottomLeftDecoder(figures, 20);

            var wide = decoder.Decode(Order(figures.Length), 20);
            var narrow = decoder.Decode(Order(figures.Length), 10);
            var again = decoder.Decode(Order(figures.Length), 20);

            Assert.Equal(wide, again);
            Assert.Equal(100, narrow.Area);
        }

        [Fact]
        public void RejectsStripNarrowerThanTheWidestFigure()
        {
            var figures = new[] { new Figure(3, 1) };
            var decoder = new BottomLeftDecoder(figures, 8);

            Assert.Throws<ArgumentOutOfRangeException>(() => decoder.Decode(Order(1), 2));
        }
    }
}
