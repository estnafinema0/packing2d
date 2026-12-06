using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Packing2D
{
    /// <summary>
    /// Поиск компактной упаковки прямоугольников методом генетического
    /// программирования. Cообщает о ходе поиска через
    /// <see cref="IProgress{T}"/>.
    /// </summary>
    public sealed class PackingSolver
    {
        /// <summary>Какая доля популяции засевается эвристическими решениями</summary>
        private const int HeuristicShare = 10;

        private readonly Figure[] figures;
        private readonly GeneticOptions options;
        private readonly int[][] heuristicOrders;
        private readonly int seed;
        private readonly int minStripWidth;
        private readonly int maxStripWidth;

        /// <summary>Готовит алгоритм к поиску упаковки заданного набора фигур</summary>
        /// <param name="figures">Фигуры, которые требуется упаковать</param>
        /// <param name="options">Параметры алгоритма; null - значения по умолчанию</param>
        public PackingSolver(IEnumerable<Figure> figures, GeneticOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(figures);

            this.figures = figures.ToArray();
            if (this.figures.Length == 0)
                throw new ArgumentException("At least one figure is required", nameof(figures));

            foreach (var figure in this.figures)
                figure.Validate();

            this.options = options ?? new GeneticOptions();
            this.options.Validate();

            seed = this.options.Seed ?? Environment.TickCount;
            LowerBound = this.figures.Sum(figure => figure.Area);
            
            double side = Math.Sqrt(LowerBound);
            int widest = this.figures.Max(figure => figure.Width);
            minStripWidth = Math.Max(widest, (int)Math.Floor(0.5 * side));
            maxStripWidth = Math.Max(minStripWidth + 1, (int)Math.Ceiling(2.2 * side));

            heuristicOrders = CreateHeuristicOrders();
        }

        /// <summary>Фигуры, которые требуется упаковать</summary>
        public IReadOnlyList<Figure> Figures => figures;

        /// <summary>
        /// Нижняя граница метрики компактности
        /// </summary>
        public int LowerBound { get; }

        /// <summary>Запускает поиск в отдельной задаче</summary>
        /// <param name="progress">Приёмник отчётов о состоянии поиска</param>
        /// <param name="token">Признак досрочного завершения поиска</param>
        /// <returns>Лучшее найденное решение, в том числе при остановке пользователем</returns>
        public Task<Packing> RunAsync(IProgress<GenerationReport>? progress = null, CancellationToken token = default) =>
            Task.Run(() => Run(progress, token));

        /// <summary>Выполняет поиск в текущем потоке, распараллеливая работу с популяцией</summary>
        public Packing Run(IProgress<GenerationReport>? progress = null, CancellationToken token = default)
        {
            var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = options.MaxDegreeOfParallelism };
            using var workers = new ThreadLocal<EvolutionWorker>(() => new EvolutionWorker(figures, maxStripWidth));

            var best = new BottomLeftDecoder(figures, maxStripWidth);
            var watch = Stopwatch.StartNew();

            var population = CreateInitialPopulation(workers, parallelOptions);
            var offspring = Enumerable.Range(0, options.PopulationSize)
                .Select(_ => new Chromosome(figures.Length))
                .ToArray();

            Array.Sort(population, CompareByFitness);

            var champion = new Chromosome(figures.Length);
            champion.CopyFrom(population[0]);

            int generation = 0;
            var reported = TimeSpan.Zero;
            progress?.Report(CreateReport(generation, champion, population, best, watch.Elapsed));

            while (!token.IsCancellationRequested)
            {
                if (options.MaxGenerations is int limit && generation >= limit)
                    break;
                if (options.StopWhenOptimal && champion.Fitness.Area <= LowerBound)
                    break;

                generation++;
                Evolve(population, offspring, generation, workers, parallelOptions);

                (population, offspring) = (offspring, population);
                Array.Sort(population, CompareByFitness);

                if (population[0].Fitness < champion.Fitness)
                    champion.CopyFrom(population[0]);

                if (progress is not null && watch.Elapsed - reported >= options.ReportInterval)
                {
                    reported = watch.Elapsed;
                    progress.Report(CreateReport(generation, champion, population, best, watch.Elapsed));
                }
            }

            var result = CreateReport(generation, champion, population, best, watch.Elapsed);
            progress?.Report(result);
            return result.Best;
        }

        /// <summary>
        /// Одна эпоха островной модели: продолжает эволюцию переданной
        /// популяции заданное число поколений и возвращает её обратно.
        /// Состояние между эпохами хранит вызывающая сторона, поэтому
        /// эпохи одного острова можно выполнять на разных компьютерах.
        /// </summary>
        /// <param name="population">Популяция острова; пустая - начать с первого поколения</param>
        /// <param name="firstGeneration">Номер поколения, с которого продолжается эволюция</param>
        /// <param name="generations">Сколько поколений вычислить</param>
        /// <param name="token">Признак досрочного завершения эпохи</param>
        public EpochResult RunEpoch(IReadOnlyList<Genotype>? population, int firstGeneration, int generations,
            CancellationToken token = default)
        {
            if (firstGeneration < 0)
                throw new ArgumentOutOfRangeException(nameof(firstGeneration), "Generation number must not be negative");
            if (generations < 1)
                throw new ArgumentOutOfRangeException(nameof(generations), "At least one generation is required");

            var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = options.MaxDegreeOfParallelism };
            using var workers = new ThreadLocal<EvolutionWorker>(() => new EvolutionWorker(figures, maxStripWidth));

            var current = population is null || population.Count == 0
                ? CreateInitialPopulation(workers, parallelOptions)
                : RestorePopulation(population, firstGeneration, workers, parallelOptions);
            var offspring = Enumerable.Range(0, options.PopulationSize)
                .Select(_ => new Chromosome(figures.Length))
                .ToArray();

            Array.Sort(current, CompareByFitness);

            var champion = new Chromosome(figures.Length);
            champion.CopyFrom(current[0]);

            int generation = firstGeneration;
            int last = firstGeneration + generations;

            while (!token.IsCancellationRequested && generation < last)
            {
                if (options.StopWhenOptimal && champion.Fitness.Area <= LowerBound)
                    break;

                generation++;
                Evolve(current, offspring, generation, workers, parallelOptions);

                (current, offspring) = (offspring, current);
                Array.Sort(current, CompareByFitness);

                if (current[0].Fitness < champion.Fitness)
                    champion.CopyFrom(current[0]);
            }

            // Без элиты лучший экземпляр мог не дожить до конца эпохи
            if (champion.Fitness < current[0].Fitness)
            {
                current[^1].CopyFrom(champion);
                Array.Sort(current, CompareByFitness);
            }

            var decoder = new BottomLeftDecoder(figures, maxStripWidth);
            decoder.Decode(champion.Order, champion.StripWidth);

            return new EpochResult(
                generation,
                decoder.CreatePacking(),
                current.Average(instance => (double)instance.Fitness.Area),
                current.Select(instance => new Genotype((int[])instance.Order.Clone(), instance.StripWidth)).ToArray());
        }

        /// <summary>
        /// Восстанавливает популяцию, присланную вызывающей стороной. Порядок
        /// укладки обязан быть перестановкой номеров фигур, ширина полосы
        /// приводится к допустимому диапазону. Недостающие экземпляры
        /// получают случайный порядок укладки, лишние отбрасываются.
        /// </summary>
        private Chromosome[] RestorePopulation(IReadOnlyList<Genotype> population, int generation,
            ThreadLocal<EvolutionWorker> workers, ParallelOptions parallelOptions)
        {
            foreach (var genotype in population)
                ValidateGenotype(genotype);

            var restored = new Chromosome[options.PopulationSize];

            Parallel.For(0, restored.Length, parallelOptions, index =>
            {
                var decoder = workers.Value!.Decoder;

                if (index < population.Count)
                {
                    var instance = new Chromosome(figures.Length);
                    Array.Copy(population[index].Order, instance.Order, figures.Length);
                    instance.StripWidth = Math.Clamp(population[index].StripWidth, minStripWidth, maxStripWidth);
                    instance.Fitness = decoder.Decode(instance.Order, instance.StripWidth);
                    restored[index] = instance;
                }
                else
                {
                    restored[index] = CreateRandom(new Random(Mix(seed, generation, -1 - index)), decoder);
                }
            });

            return restored;
        }

        private void ValidateGenotype(Genotype genotype)
        {
            ArgumentNullException.ThrowIfNull(genotype);

            if (genotype.Order is null || genotype.Order.Length != figures.Length)
                throw new ArgumentException($"Order must contain {figures.Length} figure numbers", nameof(genotype));

            var seen = new bool[figures.Length];
            foreach (int gene in genotype.Order)
            {
                if (gene < 0 || gene >= figures.Length || seen[gene])
                    throw new ArgumentException("Order must be a permutation of figure numbers", nameof(genotype));
                seen[gene] = true;
            }
        }

        private Chromosome CreateRandom(Random random, BottomLeftDecoder decoder)
        {
            var instance = new Chromosome(figures.Length);

            for (int i = 0; i < figures.Length; i++)
                instance.Order[i] = i;

            Shuffle(instance.Order, random);
            instance.StripWidth = random.Next(minStripWidth, maxStripWidth + 1);
            instance.Fitness = decoder.Decode(instance.Order, instance.StripWidth);
            return instance;
        }

        private static int CompareByFitness(Chromosome a, Chromosome b) => a.Fitness.CompareTo(b.Fitness);

        private GenerationReport CreateReport(int generation, Chromosome champion, Chromosome[] population,
            BottomLeftDecoder decoder, TimeSpan elapsed)
        {
            decoder.Decode(champion.Order, champion.StripWidth);
            double average = population.Average(instance => (double)instance.Fitness.Area);

            return new GenerationReport(generation, decoder.CreatePacking(), average, elapsed);
        }

        /// <summary>
        /// Первое поколение. Сначала перебираются все эвристические порядки
        /// укладки при каждой допустимой ширине полосы - это дешёвый полный
        /// перебор, который сразу даёт хорошее опорное решение. Лучшими из них
        /// засевается десятая часть популяции, остальные экземпляры получают
        /// случайный порядок укладки, чтобы популяция осталась разнообразной.
        /// </summary>
        private Chromosome[] CreateInitialPopulation(ThreadLocal<EvolutionWorker> workers, ParallelOptions parallelOptions)
        {
            var population = new Chromosome[options.PopulationSize];
            int seeded = 0;

            if (options.UseHeuristicSeeding)
            {
                var candidates = ScanHeuristicOrders(workers, parallelOptions);
                seeded = Math.Clamp(options.PopulationSize / HeuristicShare, 1, Math.Min(candidates.Length, options.PopulationSize));

                for (int index = 0; index < seeded; index++)
                    population[index] = candidates[index];
            }

            Parallel.For(seeded, population.Length, parallelOptions, index =>
            {
                population[index] = CreateRandom(new Random(Mix(seed, 0, index)), workers.Value!.Decoder);
            });

            return population;
        }

        /// <summary>
        /// Укладывает фигуры каждым эвристическим порядком при каждой ширине
        /// полосы и оставляет по лучшему экземпляру на ширину. Перебор стоит
        /// нескольких миллисекунд, зато ни одна перспективная ширина не будет
        /// пропущена из-за случайности начального поколения.
        /// </summary>
        private Chromosome[] ScanHeuristicOrders(ThreadLocal<EvolutionWorker> workers, ParallelOptions parallelOptions)
        {
            var best = new Chromosome[maxStripWidth - minStripWidth + 1];

            Parallel.For(0, best.Length, parallelOptions, index =>
            {
                var decoder = workers.Value!.Decoder;
                int width = minStripWidth + index;
                Chromosome? winner = null;

                foreach (var order in heuristicOrders)
                {
                    var fitness = decoder.Decode(order, width);
                    if (winner is not null && fitness >= winner.Fitness)
                        continue;

                    winner = new Chromosome(figures.Length) { StripWidth = width, Fitness = fitness };
                    Array.Copy(order, winner.Order, figures.Length);
                }

                best[index] = winner!;
            });

            Array.Sort(best, CompareByFitness);
            return best;
        }

        /// <summary>
        /// Одно поколение. Каждый потомок готовится независимо от остальных,
        /// поэтому популяция обрабатывается всеми доступными ядрами сразу.
        /// </summary>
        private void Evolve(Chromosome[] parents, Chromosome[] children, int generation,
            ThreadLocal<EvolutionWorker> workers, ParallelOptions parallelOptions)
        {
            int elite = Math.Min(options.EliteCount, parents.Length);

            Parallel.For(0, children.Length, parallelOptions, index =>
            {
                var child = children[index];

                if (index < elite)
                {
                    child.CopyFrom(parents[index]);
                    return;
                }

                var worker = workers.Value!;
                var random = new Random(Mix(seed, generation, index));
                var first = SelectParent(parents, random);

                if (random.NextDouble() < options.CrossoverProbability)
                    Crossover(first, SelectParent(parents, random), child, random, worker.Taken);
                else
                    child.CopyFrom(first);

                Mutate(child, random);
                child.Fitness = worker.Decoder.Decode(child.Order, child.StripWidth);
            });
        }

        /// <summary>Турнирный отбор</summary>
        private Chromosome SelectParent(Chromosome[] population, Random random)
        {
            var best = population[random.Next(population.Length)];

            for (int i = 1; i < options.TournamentSize; i++)
            {
                var rival = population[random.Next(population.Length)];
                if (rival.Fitness < best.Fitness)
                    best = rival;
            }

            return best;
        }

        /// <summary>
        /// Упорядочивающее скрещивание: потомок наследует отрезок порядка укладки
        /// от первого родителя, а остальные фигуры расставляет в том порядке,
        /// в каком они идут у второго родителя.
        /// </summary>
        private static void Crossover(Chromosome first, Chromosome second, Chromosome child, Random random, bool[] taken)
        {
            int count = first.Order.Length;
            Array.Clear(taken);

            int from = random.Next(count);
            int to = random.Next(count);
            if (from > to)
                (from, to) = (to, from);

            for (int i = from; i <= to; i++)
            {
                int gene = first.Order[i];
                child.Order[i] = gene;
                taken[gene] = true;
            }

            int position = (to + 1) % count;
            for (int step = 1; step <= count; step++)
            {
                int gene = second.Order[(to + step) % count];
                if (taken[gene])
                    continue;

                child.Order[position] = gene;
                position = (position + 1) % count;
            }

            child.StripWidth = random.Next(2) == 0 ? first.StripWidth : second.StripWidth;
        }

        private void Mutate(Chromosome child, Random random)
        {
            int count = child.Order.Length;

            // Перестановка двух фигур в порядке укладки
            if (count > 1 && random.NextDouble() < options.MutationProbability)
            {
                int i = random.Next(count);
                int j = random.Next(count);
                (child.Order[i], child.Order[j]) = (child.Order[j], child.Order[i]);
            }

            // Перенос одной фигуры на новое место: меняет порядок мягче,
            // чем перестановка, и хорошо доводит почти готовые решения
            if (count > 2 && random.NextDouble() < options.MutationProbability)
            {
                int from = random.Next(count);
                int to = random.Next(count);
                int gene = child.Order[from];

                if (from < to)
                    Array.Copy(child.Order, from + 1, child.Order, from, to - from);
                else
                    Array.Copy(child.Order, to, child.Order, to + 1, from - to);

                child.Order[to] = gene;
            }

            // Подбор ширины полосы: обычно на одну клетку, изредка - заново
            if (random.NextDouble() < options.WidthMutationProbability)
            {
                int width = random.Next(4) == 0
                    ? random.Next(minStripWidth, maxStripWidth + 1)
                    : child.StripWidth + (random.Next(2) == 0 ? -1 : 1);

                child.StripWidth = Math.Clamp(width, minStripWidth, maxStripWidth);
            }
        }

        /// <summary>
        /// Порядки укладки, с которых выгодно начинать: правило "левее и ниже"
        /// заметно лучше работает, когда крупные фигуры идут первыми.
        /// </summary>
        private int[][] CreateHeuristicOrders()
        {
            var indices = Enumerable.Range(0, figures.Length);

            return new[]
            {
                indices.OrderByDescending(i => figures[i].Area)
                       .ThenByDescending(i => figures[i].Height).ToArray(),
                indices.OrderByDescending(i => figures[i].Height)
                       .ThenByDescending(i => figures[i].Width).ToArray(),
                indices.OrderByDescending(i => figures[i].Width)
                       .ThenByDescending(i => figures[i].Height).ToArray(),
                indices.OrderByDescending(i => Math.Max(figures[i].Width, figures[i].Height))
                       .ThenByDescending(i => figures[i].Area).ToArray()
            };
        }

        private static void Shuffle(int[] items, Random random)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }

        /// <summary>
        /// Зерно генератора для конкретного экземпляра конкретного поколения.
        /// Оно не зависит от того, в каком порядке потоки разберут популяцию,
        /// поэтому при заданном GeneticOptions.Seed результат воспроизводится.
        /// </summary>
        private static int Mix(int seed, int generation, int index)
        {
            unchecked
            {
                uint hash = (uint)seed * 2654435761u;
                hash = ((hash ^ ((uint)generation * 2246822519u)) << 13) | (hash >> 19);
                hash = ((hash ^ ((uint)index * 3266489917u)) << 7) | (hash >> 25);
                hash *= 668265263u;
                return (int)(hash ^ (hash >> 15));
            }
        }
    }
}
