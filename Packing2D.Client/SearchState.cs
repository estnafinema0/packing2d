using Packing2D.Contracts;

namespace Packing2D.Client
{
    public sealed record IslandState(int Generation, Individual[] Population);

    /// <summary>Состояние после миграции, перед началом следующей эпохи.</summary>
    public sealed record SearchState(int Seed, int Epoch, IslandState[] Islands, GenerationReport Report);
}
