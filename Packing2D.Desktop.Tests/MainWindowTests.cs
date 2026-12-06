using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Packing2D.Desktop.ViewModels;
using Xunit;

namespace Packing2D.Desktop.Tests
{
    public class MainWindowTests
    {
        private static (MainWindow Window, MainWindowViewModel Model) Open()
        {
            var model = new MainWindowViewModel();
            var window = new MainWindow { DataContext = model };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            return (window, model);
        }

        /// <summary>
        /// </summary>
        private static void Pump(Func<bool> until, string expectation, int milliseconds = 30000)
        {
            var watch = Stopwatch.StartNew();

            while (watch.ElapsedMilliseconds < milliseconds)
            {
                Dispatcher.UIThread.RunJobs();
                if (until())
                    return;

                Thread.Sleep(5);
            }

            Assert.Fail($"Не дождались: {expectation}");
        }

        private static void SetEndlessTask(MainWindowViewModel model)
        {
            model.UseHeuristicSeeding = false;
            SetCounts(model, 3, 0, 0, 10, 0, 0, 30);
        }

        private static void SetCounts(MainWindowViewModel model, params int[] counts)
        {
            for (int i = 0; i < model.Figures.Count; i++)
                model.Figures[i].Count = i < counts.Length ? counts[i] : 0;
        }

        [AvaloniaFact]
        public void SavingFinishedTaskKeepsOriginalParametersAndRestoresOptimum()
        {
            string directory = Directory.CreateTempSubdirectory().FullName;
            var store = new Storage.TaskStore(Path.Combine(directory, "tasks.db"));
            var model = new MainWindowViewModel(store);
            var window = new MainWindow { DataContext = model };
            try
            {
                window.Show();
                SetCounts(model, 0, 0, 0, 16);
                model.PopulationSize = 20;
                model.Seed = 317;
                model.StartCommand.Execute(null);
                Pump(() => !model.IsRunning && model.Best != null, "будет найден оптимум");
                var placements = model.Best!.Placements.ToArray();
                int generation = model.Generation;

                SetCounts(model, 1);
                model.PopulationSize = 40;
                model.Seed = 42;
                model.TaskName = "Оптимум";
                Pump(() => model.SaveCommand.CanExecute(null), "можно сохранить результат");
                model.SaveCommand.Execute(null);
                Pump(() => model.LoadCommand.CanExecute(null), "оптимум сохранится");
                model.LoadCommand.Execute(null);
                Pump(() => model.StorageMessage.Contains("загружена") && !model.IsRunning, "оптимум будет восстановлен");
                Assert.Equal(317, model.Seed);
                Assert.Equal(20, model.PopulationSize);
                Assert.Equal(16, model.Figures[3].Count);
                Assert.Equal(0, model.Figures[0].Count);
                Assert.Equal(generation, model.Generation);
                Assert.Equal(placements, model.Best!.Placements.ToArray());
                Assert.Contains("оптимальное", model.Status);
            }
            finally
            {
                window.Close();
                Directory.Delete(directory, true);
            }
        }

        [AvaloniaFact]
        public void ShowsAllSevenFigureSizes()
        {
            var (window, model) = Open();
            var rows = window.GetLogicalDescendants().OfType<ItemsControl>().First();

            Assert.Equal(7, model.Figures.Count);
            Assert.Same(model.Figures, rows.ItemsSource);
            Assert.Equal(new[] { "1 × 1", "2 × 1", "1 × 2", "2 × 2", "3 × 1", "1 × 3", "3 × 3" },
                model.Figures.Select(figure => figure.Title));
        }

        [AvaloniaFact]
        public void NumericEditorWritesBackToTheViewModel()
        {
            var (window, model) = Open();
            var editors = window.GetLogicalDescendants().OfType<NumericUpDown>().ToArray();

            var population = editors.Single(editor => editor.Maximum == 5000);
            Assert.Equal(model.PopulationSize, population.Value);

            population.Value = 64;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(64, model.PopulationSize);
        }

        [AvaloniaFact]
        public void StartFindsTheOptimalPackingAndReportsIt()
        {
            var (_, model) = Open();
            SetCounts(model, 0, 0, 0, 16);

            Assert.Null(model.Best);
            model.StartCommand.Execute(null);
            Pump(() => !model.IsRunning, "поиск завершится");

            Assert.NotNull(model.Best);
            Assert.True(model.Best!.IsFeasible());
            Assert.True(model.Best.IsOptimal);
            Assert.Equal(64, model.BestArea);
            Assert.Equal(64, model.LowerBound);
            Assert.Contains("оптимальное", model.Status);
        }

        [AvaloniaFact]
        public void StopEndsTheSearchAndKeepsTheBestSolution()
        {
            var (_, model) = Open();
            SetEndlessTask(model);

            model.StartCommand.Execute(null);
            Pump(() => model.Generation > 5, "появятся первые поколения");

            Assert.True(model.IsRunning);
            Assert.False(model.StartCommand.CanExecute(null));
            Assert.True(model.StopCommand.CanExecute(null));

            model.StopCommand.Execute(null);
            Pump(() => !model.IsRunning, "поиск остановится");

            Assert.NotNull(model.Best);
            Assert.True(model.Best!.IsFeasible());
            Assert.Equal(43, model.Best.Placements.Count);
            Assert.True(model.BestArea > model.LowerBound, "нижняя граница для этого набора недостижима");
            Assert.True(model.StartCommand.CanExecute(null));
            Assert.False(model.StopCommand.CanExecute(null));
            Assert.Contains("остановлен", model.Status);
        }

        [AvaloniaFact]
        public void ShowsProgressWhileSearching()
        {
            var (_, model) = Open();
            SetEndlessTask(model);

            model.StartCommand.Execute(null);
            Pump(() => model.BestHistory.Length > 4, "график наберёт несколько отсчётов");

            Assert.NotEqual("—", model.BestAreaText);
            Assert.NotEqual("—", model.DensityText);
            Assert.NotEqual("—", model.SpeedText);
            Assert.Equal(model.BestHistory.Length, model.AverageHistory.Length);

            // Приспособленность лучшего экземпляра не ухудшается
            for (int i = 1; i < model.BestHistory.Length; i++)
                Assert.True(model.BestHistory[i] <= model.BestHistory[i - 1]);

            model.StopCommand.Execute(null);
            Pump(() => !model.IsRunning, "поиск остановится");
        }

        [AvaloniaFact]
        public void RefusesToSearchWithoutFigures()
        {
            var (_, model) = Open();
            SetCounts(model);

            model.StartCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(model.IsRunning);
            Assert.Null(model.Best);
            Assert.Contains("фигура", model.Status);
        }

        [AvaloniaFact]
        public void ResetSetsAllFigureCountsToZero()
        {
            var (window, model) = Open();
            var reset = window.GetLogicalDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, "Обнулить"));

            Assert.Contains(model.Figures, figure => figure.Count > 0);
            Assert.True(model.ResetCountsCommand.CanExecute(null));

            reset.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.All(model.Figures, figure => Assert.Equal(0, figure.Count));
            Assert.Contains("Всего 0 фигур", model.TotalText);
        }

        [AvaloniaFact]
        public void ResetIsDisabledWhileSearching()
        {
            var (_, model) = Open();
            SetEndlessTask(model);

            model.StartCommand.Execute(null);
            Pump(() => model.IsRunning, "поиск запустится");
            Assert.False(model.ResetCountsCommand.CanExecute(null));

            model.StopCommand.Execute(null);
            Pump(() => !model.IsRunning, "поиск остановится");
            Assert.True(model.ResetCountsCommand.CanExecute(null));
        }

        [AvaloniaFact]
        public void CanSearchAgainAfterTheFirstRun()
        {
            var (_, model) = Open();
            SetCounts(model, 0, 0, 0, 9);

            model.StartCommand.Execute(null);
            Pump(() => !model.IsRunning, "первый поиск завершится");
            int first = model.BestArea;

            SetCounts(model, 0, 0, 0, 0, 0, 0, 4);
            model.StartCommand.Execute(null);
            Pump(() => !model.IsRunning, "второй поиск завершится");

            Assert.Equal(36, first);
            Assert.Equal(36, model.BestArea);
            Assert.Equal(4, model.Best!.Placements.Count);
        }
    }
}
