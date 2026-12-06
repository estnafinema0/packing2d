namespace Packing2D.Contracts
{
    /// <summary>Экземпляр популяции: порядок укладки фигур и ширина полосы</summary>
    public class Individual
    {
        public int[] Order { get; set; } = Array.Empty<int>();

        public int StripWidth { get; set; }
    }
}
