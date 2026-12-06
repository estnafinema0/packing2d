using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Packing2D.Client;
using Packing2D.Contracts;

namespace Packing2D.Desktop.ViewModels
{
    /// <summary>Модель представления главного окна</summary>
    public sealed class MainWindowViewModel : ViewModelBase
    {
        /// <summary>Сколько последних отсчётов показывает график приспособленности</summary>
        private const int HistoryLength = 240;

        private static readonly int[] DefaultCounts = { 12, 8, 8, 10, 6, 6, 6 };

        private readonly RelayCommand startCommand;
        private readonly RelayCommand stopCommand;
        private readonly RelayCommand resetCountsCommand;
        private readonly List<double> bestTrack = new();
        private readonly List<double> averageTrack = new();

        private CancellationTokenSource? cancellation;

        private int populationSize = 240;
        private int eliteCount = 6;
        private int tournamentSize = 5;
        private double crossoverProbability = 0.9;
        private double mutationProbability = 0.35;
        private int threadCount = Environment.ProcessorCount;
        private int seed;
        private bool useHeuristicSeeding = true;
        private string serviceAddresses = "";
        private int generationsPerEpoch = 50;
        private int requestTimeout = 60;
        private string servicesText = "Сервисы не заданы - поиск идёт на этом компьютере";

        private bool isRunning;
        private string status = "Задайте набор фигур и запустите поиск";
        private int generation;
        private int bestArea;
        private int lowerBound;
        private double density;
        private double averageArea;
        private double generationsPerSecond;
        private TimeSpan elapsed;
        private Packing? best;
        private double[] bestHistory = Array.Empty<double>();
        private double[] averageHistory = Array.Empty<double>();

        public MainWindowViewModel()
        {
            Figures = Figure.AllowedSizes
                .Select((size, index) => new FigureCountViewModel(size, DefaultCounts[index]))
                .ToArray();

            foreach (var item in Figures)
                item.PropertyChanged += (_, _) => RaisePropertyChanged(nameof(TotalText));

            startCommand = new RelayCommand(() => _ = SearchAsync(), () => !IsRunning);
            stopCommand = new RelayCommand(() => cancellation?.Cancel(), () => IsRunning);
            resetCountsCommand = new RelayCommand(ResetCounts, () => !IsRunning);
        }

        /// <summary>Количество фигур каждого из семи типоразмеров</summary>
        public IReadOnlyList<FigureCountViewModel> Figures { get; }

        public RelayCommand StartCommand => startCommand;

        public RelayCommand StopCommand => stopCommand;

        /// <summary>Обнуляет количество фигур всех типоразмеров</summary>
        public RelayCommand ResetCountsCommand => resetCountsCommand;

        public int PopulationSize
        {
            get => populationSize;
            set => SetProperty(ref populationSize, value);
        }

        public int EliteCount
        {
            get => eliteCount;
            set => SetProperty(ref eliteCount, value);
        }

        public int TournamentSize
        {
            get => tournamentSize;
            set => SetProperty(ref tournamentSize, value);
        }

        public double CrossoverProbability
        {
            get => crossoverProbability;
            set => SetProperty(ref crossoverProbability, value);
        }

        public double MutationProbability
        {
            get => mutationProbability;
            set => SetProperty(ref mutationProbability, value);
        }

        public int ThreadCount
        {
            get => threadCount;
            set => SetProperty(ref threadCount, value);
        }

        /// <summary>Зерно генератора случайных чисел; 0 - каждый запуск новый</summary>
        public int Seed
        {
            get => seed;
            set => SetProperty(ref seed, value);
        }

        public bool UseHeuristicSeeding
        {
            get => useHeuristicSeeding;
            set => SetProperty(ref useHeuristicSeeding, value);
        }

        /// <summary>
        /// Адреса вычислительных сервисов, по одному в строке, например
        /// localhost:5000. Пустой список - поиск на этом компьютере.
        /// </summary>
        public string ServiceAddresses
        {
            get => serviceAddresses;
            set => SetProperty(ref serviceAddresses, value);
        }

        /// <summary>Сколько поколений остров вычисляет за одно обращение к сервису</summary>
        public int GenerationsPerEpoch
        {
            get => generationsPerEpoch;
            set => SetProperty(ref generationsPerEpoch, value);
        }

        /// <summary>Сколько секунд ждать ответа сервиса</summary>
        public int RequestTimeout
        {
            get => requestTimeout;
            set => SetProperty(ref requestTimeout, value);
        }

        /// <summary>Состояние вычислительных сервисов</summary>
        public string ServicesText
        {
            get => servicesText;
            private set => SetProperty(ref servicesText, value);
        }

        public string ThreadsLabel => $"Потоков из {Environment.ProcessorCount}";

        /// <summary>Сводка по заданному набору фигур</summary>
        public string TotalText
        {
            get
            {
                int count = Figures.Sum(item => Math.Max(0, item.Count));
                int area = Figures.Sum(item => Math.Max(0, item.Count) * item.Figure.Area);
                return $"Всего {count} фигур, суммарная площадь {area}";
            }
        }

        public bool IsRunning
        {
            get => isRunning;
            private set
            {
                if (!SetProperty(ref isRunning, value))
                    return;

                RaisePropertyChanged(nameof(IsIdle));
                startCommand.RaiseCanExecuteChanged();
                stopCommand.RaiseCanExecuteChanged();
                resetCountsCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsIdle => !isRunning;

        public string Status
        {
            get => status;
            private set => SetProperty(ref status, value);
        }

        public int Generation
        {
            get => generation;
            private set => SetProperty(ref generation, value);
        }

        public int BestArea
        {
            get => bestArea;
            private set => SetProperty(ref bestArea, value);
        }

        public int LowerBound
        {
            get => lowerBound;
            private set => SetProperty(ref lowerBound, value);
        }

        public double Density
        {
            get => density;
            private set => SetProperty(ref density, value);
        }

        public double AverageArea
        {
            get => averageArea;
            private set => SetProperty(ref averageArea, value);
        }

        public double GenerationsPerSecond
        {
            get => generationsPerSecond;
            private set => SetProperty(ref generationsPerSecond, value);
        }

        public TimeSpan Elapsed
        {
            get => elapsed;
            private set => SetProperty(ref elapsed, value);
        }

        /// <summary>Лучшее найденное решение</summary>
        public Packing? Best
        {
            get => best;
            private set
            {
                if (!SetProperty(ref best, value))
                    return;

                RaisePropertyChanged(nameof(BoundingBox));
            }
        }

        public string BoundingBox => best is null ? "—" : $"{best.Width} × {best.Height}";

        public string GenerationText => generation.ToString("N0", CultureInfo.CurrentCulture);

        public string BestAreaText => best is null ? "—" : bestArea.ToString("N0", CultureInfo.CurrentCulture);

        public string LowerBoundText => lowerBound == 0 ? "—" : $"нижняя граница {lowerBound}";

        public string DensityText => best is null ? "—" : density.ToString("P1", CultureInfo.CurrentCulture);

        public string AverageAreaText => averageArea == 0 ? "—" : $"в среднем {averageArea:N0}";

        public string SpeedText => generationsPerSecond == 0 ? "—" : $"{generationsPerSecond:N0} поколений/с";

        public string ElapsedText => elapsed.ToString(@"mm\:ss", CultureInfo.CurrentCulture);

        public double[] BestHistory
        {
            get => bestHistory;
            private set => SetProperty(ref bestHistory, value);
        }

        public double[] AverageHistory
        {
            get => averageHistory;
            private set => SetProperty(ref averageHistory, value);
        }

        private async Task SearchAsync()
        {
            var figures = Figures
                .SelectMany(item => Enumerable.Repeat(item.Figure, Math.Max(0, item.Count)))
                .ToArray();

            if (figures.Length == 0)
            {
                Status = "Нужна хотя бы одна фигура";
                return;
            }

            string[] addresses = ServiceAddresses
                .Split(new[] { '\n', '\r', ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (addresses.Length == 0)
                await SearchLocallyAsync(figures);
            else
                await SearchDistributedAsync(figures, addresses);
        }

        private async Task SearchLocallyAsync(Figure[] figures)
        {
            PackingSolver solver;
            try
            {
                solver = new PackingSolver(figures, new GeneticOptions
                {
                    PopulationSize = PopulationSize,
                    EliteCount = EliteCount,
                    TournamentSize = Math.Min(TournamentSize, PopulationSize),
                    CrossoverProbability = CrossoverProbability,
                    MutationProbability = MutationProbability,
                    MaxDegreeOfParallelism = ThreadCount,
                    UseHeuristicSeeding = UseHeuristicSeeding,
                    Seed = Seed == 0 ? null : Seed
                });
            }
            catch (ArgumentException error)
            {
                Status = error.Message;
                return;
            }

            ResetTracks();
            LowerBound = solver.LowerBound;
            ServicesText = "Сервисы не заданы - поиск идёт на этом компьютере";

            using var source = new CancellationTokenSource();
            cancellation = source;
            IsRunning = true;
            Status = $"Идёт поиск, {figures.Length} фигур в {ThreadCount} потоках";

            try
            {
                // Progress создаётся в потоке пользовательского интерфейса,
                // поэтому отчёты приходят именно в него
                var progress = new Progress<GenerationReport>(Show);
                var packing = await solver.RunAsync(progress, source.Token);

                Status = FinalStatus(packing, source.IsCancellationRequested);
            }
            catch (Exception error)
            {
                Status = error.Message;
            }
            finally
            {
                cancellation = null;
                IsRunning = false;
            }
        }

        /// <summary>
        /// Поиск на вычислительных сервисах. Каждому сервису достаётся свой
        /// остров популяции; отказавший сервис отключается, а его остров
        /// переходит к оставшимся.
        /// </summary>
        private async Task SearchDistributedAsync(Figure[] figures, string[] addresses)
        {
            DistributedSolver solver;
            try
            {
                var services = addresses
                    .Select(address => HttpEpochService.Create(address, TimeSpan.FromSeconds(Math.Max(1, RequestTimeout))))
                    .ToArray();

                solver = new DistributedSolver(figures, new AlgorithmSettings
                {
                    PopulationSize = PopulationSize,
                    EliteCount = EliteCount,
                    TournamentSize = Math.Min(TournamentSize, PopulationSize),
                    CrossoverProbability = CrossoverProbability,
                    MutationProbability = MutationProbability,
                    UseHeuristicSeeding = UseHeuristicSeeding
                }, services, new DistributedOptions
                {
                    GenerationsPerEpoch = GenerationsPerEpoch,
                    Seed = Seed == 0 ? null : Seed
                });
            }
            catch (Exception error) when (error is ArgumentException or FormatException)
            {
                Status = error.Message;
                return;
            }

            ResetTracks();
            LowerBound = solver.LowerBound;
            ServicesText = $"Сервисов в работе: {addresses.Length} из {addresses.Length}";

            using var source = new CancellationTokenSource();
            cancellation = source;
            IsRunning = true;
            Status = $"Идёт распределённый поиск, {figures.Length} фигур на {addresses.Length} сервисах";

            try
            {
                var progress = new Progress<GenerationReport>(Show);
                var log = new Progress<string>(message =>
                {
                    ServicesText = $"Сервисов в работе: {solver.AliveServices.Count} из {addresses.Length}. {message}";
                });

                var packing = await solver.RunAsync(progress, log, source.Token);

                Status = packing is null
                    ? "Поиск остановлен до получения первого ответа от сервисов"
                    : FinalStatus(packing, source.IsCancellationRequested);
            }
            catch (ServiceUnavailableException error)
            {
                ServicesText = $"Сервисов в работе: 0 из {addresses.Length}";
                Status = Best is null
                    ? $"Ни один сервис не ответил: {error.Message}"
                    : "Все сервисы недоступны, показано лучшее найденное решение";
            }
            catch (Exception error)
            {
                Status = error.Message;
            }
            finally
            {
                cancellation = null;
                IsRunning = false;
            }
        }

        private static string FinalStatus(Packing packing, bool cancelled) =>
            packing.IsOptimal
                ? "Найдено оптимальное решение: пустых клеток нет"
                : cancelled
                    ? "Поиск остановлен, показано лучшее найденное решение"
                    : "Поиск завершён";

        private void Show(GenerationReport report)
        {
            Generation = report.Generation;
            Best = report.Best;
            BestArea = report.BestArea;
            LowerBound = report.LowerBound;
            Density = report.BestDensity;
            AverageArea = report.AverageArea;
            GenerationsPerSecond = report.GenerationsPerSecond;
            Elapsed = report.Elapsed;

            Append(bestTrack, report.BestArea);
            Append(averageTrack, report.AverageArea);
            BestHistory = bestTrack.ToArray();
            AverageHistory = averageTrack.ToArray();

            RaisePropertyChanged(nameof(GenerationText));
            RaisePropertyChanged(nameof(BestAreaText));
            RaisePropertyChanged(nameof(LowerBoundText));
            RaisePropertyChanged(nameof(DensityText));
            RaisePropertyChanged(nameof(AverageAreaText));
            RaisePropertyChanged(nameof(SpeedText));
            RaisePropertyChanged(nameof(ElapsedText));
        }

        private void ResetCounts()
        {
            foreach (var item in Figures)
                item.Count = 0;
        }

        private static void Append(List<double> track, double value)
        {
            track.Add(value);
            if (track.Count > HistoryLength)
                track.RemoveRange(0, track.Count - HistoryLength);
        }

        private void ResetTracks()
        {
            bestTrack.Clear();
            averageTrack.Clear();
            BestHistory = Array.Empty<double>();
            AverageHistory = Array.Empty<double>();
            Generation = 0;
            Elapsed = TimeSpan.Zero;
            GenerationsPerSecond = 0;
        }
    }
}
