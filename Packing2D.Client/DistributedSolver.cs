using System.Collections.Concurrent;
using System.Diagnostics;
using Packing2D.Contracts;

namespace Packing2D.Client
{
    /// <summary>
    /// Распределённый поиск упаковки по островной модели. Популяция разбита
    /// на острова, каждый остров эволюционирует независимо. Одна эпоха острова -
    /// одно задание вычислительному сервису: сервис получает популяцию острова,
    /// вычисляет несколько поколений и возвращает её обратно. После эпохи лучшие
    /// экземпляры каждого острова переселяются на соседний по кольцу.
    ///
    /// Популяции островов хранятся здесь, а не на сервисах, поэтому отказ сервиса
    /// ничего не ломает: его задание отдаётся другому сервису, а сам сервис больше
    /// не используется. Поиск прекращается, только если отказали все сервисы.
    /// </summary>
    public sealed class DistributedSolver
    {
        private readonly Figure[] figures;
        private readonly AlgorithmSettings settings;
        private readonly DistributedOptions options;
        private readonly List<IEpochService> alive;
        private readonly int seed;

        public DistributedSolver(IEnumerable<Figure> figures, AlgorithmSettings settings,
            IEnumerable<IEpochService> services, DistributedOptions? options = null)
        {
            this.figures = figures.ToArray();
            if (this.figures.Length == 0)
                throw new ArgumentException("At least one figure is required", nameof(figures));

            alive = services.ToList();
            if (alive.Count == 0)
                throw new ArgumentException("At least one service is required", nameof(services));

            this.settings = settings;
            this.options = options ?? new DistributedOptions();
            this.options.Validate();

            seed = this.options.Seed ?? Environment.TickCount;
            LowerBound = this.figures.Sum(figure => figure.Area);
            IslandCount = this.options.IslandCount > 0 ? this.options.IslandCount : alive.Count;
        }

        /// <summary>Нижняя граница метрики компактности</summary>
        public int LowerBound { get; }

        public int IslandCount { get; }

        /// <summary>Сервисы, которые ещё не отказали</summary>
        public IReadOnlyList<IEpochService> AliveServices
        {
            get { lock (alive) return alive.ToArray(); }
        }

        /// <summary>Запускает поиск</summary>
        /// <param name="progress">Приёмник отчётов о состоянии поиска после каждой эпохи</param>
        /// <param name="log">Приёмник сообщений об отказах сервисов</param>
        /// <param name="token">Признак досрочного завершения поиска</param>
        /// <returns>Лучшее найденное решение, в том числе при остановке пользователем</returns>
        /// <exception cref="ServiceUnavailableException">Отказали все сервисы</exception>
        public async Task<Packing?> RunAsync(IProgress<GenerationReport>? progress = null,
            IProgress<string>? log = null, CancellationToken token = default)
        {
            var islands = Enumerable.Range(0, IslandCount).Select(_ => new Island()).ToArray();
            var watch = Stopwatch.StartNew();
            Packing? best = null;
            int epoch = 0;

            while (!token.IsCancellationRequested)
            {
                if (options.MaxEpochs is int limit && epoch >= limit)
                    break;
                if (best is not null && best.Area <= LowerBound)
                    break;

                var results = await RunEpochAsync(islands, epoch, log, token);
                if (results is null)
                    break; // пользователь остановил поиск посреди эпохи

                epoch++;
                for (int i = 0; i < islands.Length; i++)
                {
                    var response = results[i];
                    islands[i].Population = response.Population;
                    islands[i].Generation = response.LastGeneration;

                    if (best is null || response.BestArea < best.Area)
                        best = CreatePacking(response);
                }

                Migrate(islands);

                progress?.Report(new GenerationReport(
                    islands.Max(island => island.Generation),
                    best!,
                    results.Average(response => response.AverageArea),
                    watch.Elapsed));
            }

            return best;
        }

        /// <summary>
        /// Раздаёт эпохи всех островов живым сервисам. Каждый сервис берёт
        /// задания из общей очереди; задание отказавшего сервиса возвращается
        /// в очередь и достаётся другому сервису.
        /// </summary>
        /// <returns>Ответы по всем островам или null при остановке поиска</returns>
        private async Task<EpochResponse[]?> RunEpochAsync(Island[] islands, int epoch,
            IProgress<string>? log, CancellationToken token)
        {
            var results = new EpochResponse[islands.Length];
            var queue = new ConcurrentQueue<int>(Enumerable.Range(0, islands.Length));

            while (!queue.IsEmpty)
            {
                var workers = AliveServices;
                if (workers.Count == 0)
                    throw new ServiceUnavailableException("все сервисы", "не осталось доступных вычислительных сервисов");

                await Task.WhenAll(workers.Select(service => WorkAsync(service, islands, epoch, queue, results, log, token)));

                if (token.IsCancellationRequested)
                    return null;
            }

            return results;
        }

        private async Task WorkAsync(IEpochService service, Island[] islands, int epoch,
            ConcurrentQueue<int> queue, EpochResponse[] results, IProgress<string>? log, CancellationToken token)
        {
            while (!token.IsCancellationRequested && queue.TryDequeue(out int index))
            {
                try
                {
                    var response = await service.RunEpochAsync(CreateRequest(islands[index], index, epoch), token);
                    Check(service, response);
                    results[index] = response;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (ServiceUnavailableException error)
                {
                    queue.Enqueue(index);
                    lock (alive) alive.Remove(service);
                    log?.Report($"Сервис {service.Name} отключён: {error.Message}");
                    return;
                }
            }
        }

        private EpochRequest CreateRequest(Island island, int index, int epoch) => new EpochRequest
        {
            Figures = figures.Select(f => new FigureSize { Width = f.Width, Height = f.Height }).ToArray(),
            Settings = settings,
            Population = island.Population,
            FirstGeneration = island.Generation,
            Generations = options.GenerationsPerEpoch,
            Seed = unchecked(seed * 31 + index)
        };

        /// <summary>Ответ, не похожий на упаковку наших фигур, считается отказом сервиса</summary>
        private void Check(IEpochService service, EpochResponse response)
        {
            if (response.X.Length != figures.Length || response.Y.Length != figures.Length || response.Population.Length == 0)
                throw new ServiceUnavailableException(service.Name, "ответ не соответствует заданию");

            var packing = CreatePacking(response);
            if (packing.Area != response.BestArea || !packing.IsFeasible())
                throw new ServiceUnavailableException(service.Name, "в ответе недопустимая упаковка");
        }

        private Packing CreatePacking(EpochResponse response) =>
            new Packing(figures.Select((figure, i) => new Placement(figure, response.X[i], response.Y[i])));

        /// <summary>
        /// Миграция по кольцу: лучшие экземпляры острова заменяют худшие
        /// экземпляры следующего острова.
        /// </summary>
        private void Migrate(Island[] islands)
        {
            if (islands.Length < 2 || options.MigrantCount == 0)
                return;

            var migrants = islands
                .Select(island => island.Population.Take(options.MigrantCount).ToArray())
                .ToArray();

            for (int i = 0; i < islands.Length; i++)
            {
                var population = islands[i].Population;
                var incoming = migrants[(i + islands.Length - 1) % islands.Length];
                int count = Math.Min(incoming.Length, population.Length / 2);

                for (int k = 0; k < count; k++)
                    population[population.Length - 1 - k] = incoming[k];
            }
        }

        private sealed class Island
        {
            public Individual[] Population { get; set; } = Array.Empty<Individual>();

            public int Generation { get; set; }
        }
    }
}
