namespace Packing2D
{
    /// <summary>
    /// Генотип экземпляра решения в виде, пригодном для передачи между
    /// процессами: порядок укладки фигур и ширина полосы.
    /// </summary>
    /// <param name="Order">Номера фигур в порядке укладки</param>
    /// <param name="StripWidth">Ширина полосы, в которую укладываются фигуры</param>
    public sealed record Genotype(int[] Order, int StripWidth);
}
