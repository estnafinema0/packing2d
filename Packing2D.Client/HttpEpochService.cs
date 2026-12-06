using System.Net;
using System.Net.Http.Json;
using Packing2D.Contracts;
using Polly;

namespace Packing2D.Client
{
    /// <summary>
    /// Обращение к вычислительному сервису по HTTP. Временные сетевые ошибки
    /// и ответы 5xx повторяются с экспоненциальной задержкой; если сервис
    /// так и не ответил, выбрасывается <see cref="ServiceUnavailableException"/>.
    /// </summary>
    public class HttpEpochService : IEpochService
    {
        private readonly HttpClient client;
        private readonly IAsyncPolicy<HttpResponseMessage> retryPolicy;

        public HttpEpochService(HttpClient client, int retryCount = 3, TimeSpan? firstDelay = null)
        {
            this.client = client;
            Name = client.BaseAddress?.ToString() ?? "service";

            var delay = firstDelay ?? TimeSpan.FromMilliseconds(200);
            var jitterer = new Random();

            retryPolicy = Policy
                .Handle<HttpRequestException>()
                .Or<TaskCanceledException>(error => error.InnerException is TimeoutException)
                .OrResult<HttpResponseMessage>(response => (int)response.StatusCode >= 500)
                .WaitAndRetryAsync(retryCount,
                    retryAttempt => delay * Math.Pow(2, retryAttempt - 1)            // 1, 2, 4 ... задержки
                                  + TimeSpan.FromMilliseconds(jitterer.Next(0, 100))); // и немного случайности
        }

        /// <summary>Создаёт клиента для адреса вида "host:port" или "http://host:port"</summary>
        public static HttpEpochService Create(string address, TimeSpan timeout)
        {
            var client = new HttpClient
            {
                BaseAddress = ParseAddress(address),
                Timeout = timeout
            };
            return new HttpEpochService(client);
        }

        /// <summary>Разбирает адрес сервиса; схема http подставляется по умолчанию</summary>
        public static Uri ParseAddress(string address)
        {
            string text = address.Trim();
            if (!text.Contains("://"))
                text = "http://" + text;

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                throw new FormatException($"Неверный адрес сервиса: {address}");

            return uri;
        }

        public string Name { get; }

        public async Task<EpochResponse> RunEpochAsync(EpochRequest request, CancellationToken token)
        {
            HttpResponseMessage response;
            try
            {
                response = await retryPolicy.ExecuteAsync(ct => client.PostAsJsonAsync("api/epochs", request, ct), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
            {
                throw new ServiceUnavailableException(Name, "сервис недоступен", error);
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    // Ошибка в задании: повтор на другом сервисе ничего не даст
                    string message = await response.Content.ReadAsStringAsync(token);
                    throw new ArgumentException(message);
                }
                if (!response.IsSuccessStatusCode)
                    throw new ServiceUnavailableException(Name, $"ответ {(int)response.StatusCode} {response.ReasonPhrase}");

                try
                {
                    var result = await response.Content.ReadFromJsonAsync<EpochResponse>(token);
                    return result ?? throw new ServiceUnavailableException(Name, "пустой ответ");
                }
                catch (Exception error) when (error is System.Text.Json.JsonException or HttpRequestException or IOException)
                {
                    throw new ServiceUnavailableException(Name, "ответ повреждён", error);
                }
            }
        }
    }
}
