using Packing2D.Contracts;

namespace Packing2D.Client
{
    /// <summary>Выполняет эпоху в рабочем потоке без обращения к HTTP.</summary>
    public sealed class LocalEpochService : IEpochService
    {
        private readonly int threadCount;

        public LocalEpochService(int threadCount) => this.threadCount = threadCount;

        public string Name => "Этот компьютер";

        public Task<EpochResponse> RunEpochAsync(EpochRequest request, CancellationToken token) =>
            Task.Run(() => EpochCalculation.Run(request, threadCount, token), token);
    }
}
