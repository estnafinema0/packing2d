using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Packing2D.Storage
{
    class SavedTask
    {
        public int SavedTaskId { get; set; }
        public string Name { get; set; } = "";
        public int PopulationSize { get; set; }
        public int EliteCount { get; set; }
        public int TournamentSize { get; set; }
        public double CrossoverProbability { get; set; }
        public double MutationProbability { get; set; }
        public bool UseHeuristicSeeding { get; set; }
        public int ThreadCount { get; set; }
        public int GenerationsPerEpoch { get; set; }
        public int RequestTimeout { get; set; }
        public int RequestedSeed { get; set; }
        public int Seed { get; set; }
        public int Epoch { get; set; }
        public double AverageArea { get; set; }
        public long ElapsedTicks { get; set; }
    }

    class SavedFigure
    {
        public int TaskId { get; set; }
        public int Number { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
    }

    class SavedService
    {
        public int TaskId { get; set; }
        public int Number { get; set; }
        public string Address { get; set; } = "";
    }

    class SavedIsland
    {
        public int TaskId { get; set; }
        public int Number { get; set; }
        public int Generation { get; set; }
    }

    class SavedIndividual
    {
        public int TaskId { get; set; }
        public int Island { get; set; }
        public int Number { get; set; }
        public int StripWidth { get; set; }
    }

    class SavedGene
    {
        public int TaskId { get; set; }
        public int Island { get; set; }
        public int Individual { get; set; }
        public int Position { get; set; }
        public int Figure { get; set; }
    }

    class PackingContext : DbContext
    {
        private readonly string path;

        public PackingContext(string path) => this.path = path;

        public DbSet<SavedTask> Tasks => Set<SavedTask>();
        public DbSet<SavedFigure> Figures => Set<SavedFigure>();
        public DbSet<SavedService> Services => Set<SavedService>();
        public DbSet<SavedIsland> Islands => Set<SavedIsland>();
        public DbSet<SavedIndividual> Individuals => Set<SavedIndividual>();
        public DbSet<SavedGene> Genes => Set<SavedGene>();

        protected override void OnConfiguring(DbContextOptionsBuilder options) =>
            options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false }.ToString());

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<SavedTask>().HasIndex(t => t.Name).IsUnique();
            model.Entity<SavedFigure>().HasKey(f => new { f.TaskId, f.Number });
            model.Entity<SavedFigure>().HasOne<SavedTask>().WithMany().HasForeignKey(f => f.TaskId);
            model.Entity<SavedService>().HasKey(s => new { s.TaskId, s.Number });
            model.Entity<SavedService>().HasOne<SavedTask>().WithMany().HasForeignKey(s => s.TaskId);
            model.Entity<SavedIsland>().HasKey(i => new { i.TaskId, i.Number });
            model.Entity<SavedIsland>().HasOne<SavedTask>().WithMany().HasForeignKey(i => i.TaskId);
            model.Entity<SavedIndividual>().HasKey(i => new { i.TaskId, i.Island, i.Number });
            model.Entity<SavedIndividual>().HasOne<SavedIsland>().WithMany()
                .HasForeignKey(i => new { i.TaskId, i.Island });
            model.Entity<SavedGene>().HasKey(g => new { g.TaskId, g.Island, g.Individual, g.Position });
            model.Entity<SavedGene>().HasIndex(g => new { g.TaskId, g.Island, g.Individual, g.Figure }).IsUnique();
            model.Entity<SavedGene>().HasOne<SavedIndividual>().WithMany()
                .HasForeignKey(g => new { g.TaskId, g.Island, g.Individual });
            model.Entity<SavedGene>().HasOne<SavedFigure>().WithMany().HasForeignKey(g => new { g.TaskId, g.Figure });
        }
    }
}
