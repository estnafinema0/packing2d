using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Packing2D.Contracts;
using Xunit;

namespace Packing2D.Server.Tests
{
    /// <summary>
    /// Сценарные тесты: сервис поднимается в памяти процесса вместе со всем
    /// конвейером ASP.NET Core, запросы идут через настоящий HttpClient.
    /// </summary>
    public class EpochsControllerTests : IClassFixture<WebApplicationFactory<Startup>>
    {
        private readonly WebApplicationFactory<Startup> factory;

        public EpochsControllerTests(WebApplicationFactory<Startup> factory)
        {
            this.factory = factory;
        }

        public static EpochRequest CreateRequest(int generations = 10, int seed = 1) => new EpochRequest
        {
            // Площадь 58 = 2 x 29: квадрат 3x3 в такой прямоугольник не помещается,
            // поэтому оптимум недостижим и поиск не останавливается досрочно
            Figures = Enumerable.Repeat(new FigureSize { Width = 3, Height = 3 }, 5)
                .Concat(Enumerable.Repeat(new FigureSize { Width = 2, Height = 2 }, 3))
                .Append(new FigureSize { Width = 1, Height = 1 })
                .ToArray(),
            Settings = new AlgorithmSettings { PopulationSize = 40, UseHeuristicSeeding = false },
            Generations = generations,
            Seed = seed
        };

        private static void AssertFeasible(EpochRequest request, EpochResponse response)
        {
            var packing = new Packing(request.Figures.Select((f, i) =>
                new Placement(new Figure(f.Width, f.Height), response.X[i], response.Y[i])));

            Assert.True(packing.IsFeasible());
            Assert.Equal(packing.Area, response.BestArea);
        }

        [Fact]
        public async Task InfoReportsProcessorCount()
        {
            var client = factory.CreateClient();

            var info = await client.GetFromJsonAsync<ServiceInfo>("api/info");

            Assert.NotNull(info);
            Assert.True(info!.ProcessorCount >= 1);
        }

        [Fact]
        public async Task FirstEpochReturnsFeasiblePackingAndPopulation()
        {
            var client = factory.CreateClient();
            var request = CreateRequest();

            var response = await client.PostAsJsonAsync("api/epochs", request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var result = await response.Content.ReadFromJsonAsync<EpochResponse>();
            Assert.NotNull(result);
            Assert.Equal(10, result!.LastGeneration);
            Assert.Equal(request.Figures.Length, result.X.Length);
            Assert.Equal(request.Settings.PopulationSize, result.Population.Length);
            Assert.True(result.BestArea >= request.Figures.Sum(f => f.Width * f.Height));
            AssertFeasible(request, result);

            foreach (var individual in result.Population)
                Assert.Equal(Enumerable.Range(0, request.Figures.Length), individual.Order.OrderBy(gene => gene));
        }

        [Fact]
        public async Task EpochContinuesFromReturnedPopulation()
        {
            var client = factory.CreateClient();
            var request = CreateRequest();

            var first = await (await client.PostAsJsonAsync("api/epochs", request)).Content.ReadFromJsonAsync<EpochResponse>();

            request.Population = first!.Population;
            request.FirstGeneration = first.LastGeneration;
            var second = await (await client.PostAsJsonAsync("api/epochs", request)).Content.ReadFromJsonAsync<EpochResponse>();

            Assert.Equal(20, second!.LastGeneration);
            // Лучший экземпляр не теряется: элита переходит из эпохи в эпоху
            Assert.True(second.BestArea <= first.BestArea);
            AssertFeasible(request, second);
        }

        [Fact]
        public async Task SameSeedGivesSameResult()
        {
            var client = factory.CreateClient();

            var a = await (await client.PostAsJsonAsync("api/epochs", CreateRequest(seed: 7))).Content.ReadFromJsonAsync<EpochResponse>();
            var b = await (await client.PostAsJsonAsync("api/epochs", CreateRequest(seed: 7))).Content.ReadFromJsonAsync<EpochResponse>();

            Assert.Equal(a!.X, b!.X);
            Assert.Equal(a.Y, b.Y);
        }

        [Fact]
        public async Task EmptyFigureListIsBadRequest()
        {
            var client = factory.CreateClient();
            var request = CreateRequest();
            request.Figures = Array.Empty<FigureSize>();

            var response = await client.PostAsJsonAsync("api/epochs", request);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task WrongGenerationCountIsBadRequest()
        {
            var client = factory.CreateClient();

            var response = await client.PostAsJsonAsync("api/epochs", CreateRequest(generations: 0));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task InvalidSettingsAreBadRequest()
        {
            var client = factory.CreateClient();
            var request = CreateRequest();
            request.Settings.CrossoverProbability = 2;

            var response = await client.PostAsJsonAsync("api/epochs", request);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task OrderThatIsNotPermutationIsBadRequest()
        {
            var client = factory.CreateClient();
            var request = CreateRequest();
            request.Population = new[]
            {
                new Individual { Order = new int[request.Figures.Length], StripWidth = 6 }
            };

            var response = await client.PostAsJsonAsync("api/epochs", request);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task MalformedJsonIsBadRequest()
        {
            var client = factory.CreateClient();

            var response = await client.PostAsync("api/epochs",
                new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task SwaggerDescribesTheContract()
        {
            var client = factory.CreateClient();

            string document = await client.GetStringAsync("swagger/v1/swagger.json");

            Assert.Contains("/api/Epochs", document);
        }
    }
}
