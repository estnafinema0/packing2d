using Xunit;

namespace Packing2D.Tests
{
    // Время процессора измеряется для всего тестового процесса.
    [CollectionDefinition(nameof(PerformanceTests), DisableParallelization = true)]
    public class PerformanceTests { }
}
