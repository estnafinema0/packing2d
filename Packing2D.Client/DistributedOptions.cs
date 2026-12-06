namespace Packing2D.Client
{
    /// <summary>Параметры распределённого поиска</summary>
    public sealed record DistributedOptions
    {
        /// <summary>Число островов; 0 - по одному на сервис</summary>
        public int IslandCount { get; init; }

        /// <summary>Сколько поколений остров вычисляет за одно обращение к сервису</summary>
        public int GenerationsPerEpoch { get; init; } = 50;

        /// <summary>Сколько лучших экземпляров переселяется на соседний остров после эпохи</summary>
        public int MigrantCount { get; init; } = 4;

        /// <summary>Зерно генератора случайных чисел</summary>
        public int? Seed { get; init; }

        /// <summary>Ограничение на число эпох</summary>
        public int? MaxEpochs { get; init; }

        public void Validate()
        {
            if (IslandCount < 0)
                throw new ArgumentOutOfRangeException(nameof(IslandCount), "Island count must not be negative");
            if (GenerationsPerEpoch < 1)
                throw new ArgumentOutOfRangeException(nameof(GenerationsPerEpoch), "At least one generation per epoch is required");
            if (MigrantCount < 0)
                throw new ArgumentOutOfRangeException(nameof(MigrantCount), "Migrant count must not be negative");
            if (MaxEpochs is int limit && limit < 1)
                throw new ArgumentOutOfRangeException(nameof(MaxEpochs), "Epoch limit must be positive");
        }
    }
}
