using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Packing2D.Client;
using Packing2D.Contracts;
using Xunit;

namespace Packing2D.Server.Tests
{
    /// <summary>
    /// Управляющая часть вместе с настоящими сервисами в памяти процесса
    /// и сервисами, которые отказывают по-разному.
    /// </summary>
    public class DistributedSolverTests : IClassFixture<WebApplicationFactory<Startup>>
    {
        private readonly WebApplicationFactory<Startup> factory;

        public DistributedSolverTests(WebApplicationFactory<Startup> factory)
        {
            this.factory = factory;
        }

        /// <summary>Площадь 58 = 2 x 29, оптимум недостижим - поиск не останавливается сам</summary>
        private static readonly Figure[] Figures = Enumerable.Repeat(new Figure(3, 3), 5)
            .Concat(Enumerable.Repeat(new Figure(2, 2), 3))
            .Append(new Figure(1, 1))
            .ToArray();

        private static readonly AlgorithmSettings Settings = new AlgorithmSettings { PopulationSize = 40 };

        private IEpochService Healthy(string name) =>
            new HttpEpochService(factory.CreateClient(), retryCount: 0);

        /// <summary>HttpClient, за которым вместо сервиса стоит заданный обработчик</summary>
        private static HttpEpochService Broken(HttpMessageHandler handler, int retryCount = 2) =>
            new HttpEpochService(new HttpClient(handler) { BaseAddress = new Uri("http://broken:5000/") },
                retryCount, TimeSpan.FromMilliseconds(1));

        private sealed class Handler : HttpMessageHandler
        {
            private readonly Func<int, HttpResponseMessage> respond;

            public Handler(Func<int, HttpResponseMessage> respond) => this.respond = respond;

            public int Calls { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
                Task.FromResult(respond(++Calls));
        }

        private static HttpResponseMessage Refuse(int _) => throw new HttpRequestException("Connection refused");

        [Fact]
        public async Task SeveralServicesFindFeasiblePacking()
        {
            var solver = new DistributedSolver(Figures, Settings,
                new[] { Healthy("a"), Healthy("b"), Healthy("c") },
                new DistributedOptions { GenerationsPerEpoch = 10, MaxEpochs = 3, Seed = 5 });
            var reports = new List<GenerationReport>();

            var packing = await solver.RunAsync(new SyncProgress<GenerationReport>(reports.Add));

            Assert.NotNull(packing);
            Assert.True(packing!.IsFeasible());
            Assert.Equal(Figures.Length, packing.Placements.Count);
            Assert.InRange(reports.Count, 1, 3);
            Assert.Equal(3, solver.IslandCount);
            // Лучшее решение не ухудшается от эпохи к эпохе
            Assert.Equal(reports.Select(r => r.BestArea).OrderByDescending(a => a), reports.Select(r => r.BestArea));
        }

        [Fact]
        public async Task RefusedServiceIsDroppedAndItsIslandIsReassigned()
        {
            var handler = new Handler(Refuse);
            var messages = new List<string>();
            var solver = new DistributedSolver(Figures, Settings,
                new IEpochService[] { Broken(handler), Healthy("a") },
                new DistributedOptions { GenerationsPerEpoch = 5, MaxEpochs = 2, Seed = 1 });

            var packing = await solver.RunAsync(log: new SyncProgress<string>(messages.Add));

            Assert.NotNull(packing);
            Assert.True(packing!.IsFeasible());
            Assert.Single(solver.AliveServices);
            Assert.Single(messages);
            Assert.Equal(3, handler.Calls); // первая попытка и два повтора
        }

        [Fact]
        public async Task TemporaryErrorIsRetried()
        {
            var real = factory.CreateClient();
            var handler = new FlakyHandler(failures: 2, factory.Server.CreateHandler());
            var service = new HttpEpochService(new HttpClient(handler) { BaseAddress = real.BaseAddress }, 3, TimeSpan.FromMilliseconds(1));
            var solver = new DistributedSolver(Figures, Settings, new[] { service },
                new DistributedOptions { GenerationsPerEpoch = 5, MaxEpochs = 1 });

            var packing = await solver.RunAsync();

            Assert.NotNull(packing);
            Assert.Single(solver.AliveServices);
            Assert.Equal(3, handler.Calls);
        }

        [Fact]
        public async Task ServerErrorStatusMakesServiceUnavailable()
        {
            var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var solver = new DistributedSolver(Figures, Settings, new[] { Broken(handler) },
                new DistributedOptions { MaxEpochs = 1 });

            await Assert.ThrowsAsync<ServiceUnavailableException>(() => solver.RunAsync());
            Assert.Empty(solver.AliveServices);
        }

        [Fact]
        public async Task GarbageResponseMakesServiceUnavailable()
        {
            var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html>proxy error</html>")
            });
            var solver = new DistributedSolver(Figures, Settings, new[] { Broken(handler, 0) },
                new DistributedOptions { MaxEpochs = 1 });

            await Assert.ThrowsAsync<ServiceUnavailableException>(() => solver.RunAsync());
        }

        [Fact]
        public async Task InfeasibleAnswerIsRejected()
        {
            var cheat = new FakeService(request => new EpochResponse
            {
                X = new int[request.Figures.Length],   // все фигуры в одной точке
                Y = new int[request.Figures.Length],
                BestArea = 9,
                Population = new[] { new Individual() }
            });
            var solver = new DistributedSolver(Figures, Settings, new IEpochService[] { cheat, Healthy("a") },
                new DistributedOptions { GenerationsPerEpoch = 5, MaxEpochs = 1 });

            var packing = await solver.RunAsync();

            Assert.True(packing!.IsFeasible());
            Assert.DoesNotContain(cheat, solver.AliveServices);
        }

        [Fact]
        public async Task InvalidPopulationCannotBecomeASavedEpoch()
        {
            var broken = new FakeService(request =>
            {
                var response = Run(request);
                var order = response.Population[0].Order;
                order[0] = order[1];
                return response;
            });
            var solver = new DistributedSolver(Figures, Settings, new IEpochService[] { broken },
                new DistributedOptions { MaxEpochs = 1 });
            SearchState? saved = null;
            await Assert.ThrowsAsync<ServiceUnavailableException>(() =>
                solver.RunAsync(completed: state => saved = state));
            Assert.Null(saved);
        }

        [Fact]
        public async Task TimeoutMakesServiceUnavailable()
        {
            var service = new HttpEpochService(new HttpClient(new HangingHandler())
            {
                BaseAddress = new Uri("http://slow:5000/"),
                Timeout = TimeSpan.FromMilliseconds(100)
            }, 1, TimeSpan.FromMilliseconds(1));
            var solver = new DistributedSolver(Figures, Settings, new IEpochService[] { service, Healthy("a") },
                new DistributedOptions { GenerationsPerEpoch = 5, MaxEpochs = 1 });

            var packing = await solver.RunAsync();

            Assert.NotNull(packing);
            Assert.Single(solver.AliveServices);
        }

        [Fact]
        public async Task AllServicesDownThrowsAfterBestWasShown()
        {
            int calls = 0;
            var dying = new FakeService(request =>
            {
                if (++calls > 1)
                    throw new ServiceUnavailableException("dying", "connection refused");
                return Run(request);
            });
            var reports = new List<GenerationReport>();
            var solver = new DistributedSolver(Figures, Settings, new[] { dying },
                new DistributedOptions { GenerationsPerEpoch = 5 });

            await Assert.ThrowsAsync<ServiceUnavailableException>(() =>
                solver.RunAsync(new SyncProgress<GenerationReport>(reports.Add)));

            // Результат первой эпохи успел дойти до пользователя
            Assert.Single(reports);
            Assert.True(reports[0].Best.IsFeasible());
        }

        [Fact]
        public async Task BadRequestIsNotRetriedOnOtherServices()
        {
            var settings = new AlgorithmSettings { PopulationSize = 40, CrossoverProbability = 5 };
            var solver = new DistributedSolver(Figures, settings, new[] { Healthy("a"), Healthy("b") },
                new DistributedOptions { MaxEpochs = 1 });

            await Assert.ThrowsAsync<ArgumentException>(() => solver.RunAsync());
        }

        [Fact]
        public async Task CancellationReturnsBestSoFar()
        {
            using var source = new CancellationTokenSource();
            var solver = new DistributedSolver(Figures, Settings, new[] { Healthy("a"), Healthy("b") },
                new DistributedOptions { GenerationsPerEpoch = 5 });
            int epochs = 0;

            var packing = await solver.RunAsync(new SyncProgress<GenerationReport>(_ =>
            {
                if (++epochs == 2)
                    source.Cancel();
            }), token: source.Token);

            Assert.NotNull(packing);
            Assert.True(packing!.IsFeasible());
            Assert.Equal(2, solver.AliveServices.Count);
        }

        [Theory]
        [InlineData("localhost:5000", "http://localhost:5000/")]
        [InlineData(" 10.0.0.2:8080 ", "http://10.0.0.2:8080/")]
        [InlineData("https://example.org", "https://example.org/")]
        public void AddressIsParsed(string text, string expected)
        {
            Assert.Equal(new Uri(expected), HttpEpochService.ParseAddress(text));
        }

        [Fact]
        public void WrongAddressIsRejected()
        {
            Assert.Throws<FormatException>(() => HttpEpochService.ParseAddress("ftp://host"));
        }

        private static EpochResponse Run(EpochRequest request)
        {
            var solver = new PackingSolver(request.Figures.Select(f => new Figure(f.Width, f.Height)),
                new GeneticOptions { PopulationSize = request.Settings.PopulationSize, Seed = request.Seed });
            var result = solver.RunEpoch(
                request.Population.Select(i => new Genotype(i.Order, i.StripWidth)).ToArray(),
                request.FirstGeneration, request.Generations);

            return new EpochResponse
            {
                LastGeneration = result.LastGeneration,
                X = result.Best.X.ToArray(),
                Y = result.Best.Y.ToArray(),
                BestArea = result.Best.Area,
                AverageArea = result.AverageArea,
                Population = result.Population.Select(g => new Individual { Order = g.Order, StripWidth = g.StripWidth }).ToArray()
            };
        }

        private sealed class FakeService : IEpochService
        {
            private readonly Func<EpochRequest, EpochResponse> run;

            public FakeService(Func<EpochRequest, EpochResponse> run) => this.run = run;

            public string Name => "fake";

            public Task<EpochResponse> RunEpochAsync(EpochRequest request, CancellationToken token) =>
                Task.FromResult(run(request));
        }

        /// <summary>Первые несколько запросов обрывает, остальные передаёт сервису</summary>
        private sealed class FlakyHandler : DelegatingHandler
        {
            private int failures;

            public FlakyHandler(int failures, HttpMessageHandler inner) : base(inner) => this.failures = failures;

            public int Calls { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Calls++;
                if (failures-- > 0)
                    throw new HttpRequestException("Connection reset");
                return base.SendAsync(request, token);
            }
        }

        private sealed class HangingHandler : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException();
            }
        }

        /// <summary>Progress без контекста синхронизации: вызывает обработчик сразу</summary>
        private sealed class SyncProgress<T> : IProgress<T>
        {
            private readonly Action<T> handler;

            public SyncProgress(Action<T> handler) => this.handler = handler;

            public void Report(T value) => handler(value);
        }
    }
}
