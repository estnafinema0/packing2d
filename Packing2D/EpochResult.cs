using System.Collections.Generic;

namespace Packing2D
{
    /// <summary>Итог одной эпохи островной модели</summary>
    /// <param name="LastGeneration">Номер последнего вычисленного поколения</param>
    /// <param name="Best">Лучшее решение, найденное за эпоху</param>
    /// <param name="AverageArea">Средняя по популяции площадь в конце эпохи</param>
    /// <param name="Population">Популяция в конце эпохи, лучшие экземпляры первыми</param>
    public sealed record EpochResult(int LastGeneration, Packing Best, double AverageArea, IReadOnlyList<Genotype> Population);
}
