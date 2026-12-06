using Packing2D.Contracts;

namespace Packing2D.Client
{
    /// <summary>Вычислительный сервис, выполняющий эпохи островной модели</summary>
    public interface IEpochService
    {
        /// <summary>Адрес сервиса для сообщений пользователю</summary>
        string Name { get; }

        Task<EpochResponse> RunEpochAsync(EpochRequest request, CancellationToken token);
    }

    /// <summary>
    /// Сервис не справился с заданием и после повторных попыток.
    /// </summary>
    public class ServiceUnavailableException : Exception
    {
        public ServiceUnavailableException(string service, string message, Exception? inner = null)
            : base($"{service}: {message}", inner)
        {
            Service = service;
        }

        public string Service { get; }
    }
}
