using Packing2D.Storage;

namespace Packing2D.Desktop.ViewModels
{
    public sealed partial class MainWindowViewModel
    {
        private readonly TaskStore store;
        private Calculation? current;
        private bool storageBusy;
        private bool loading;
        private string taskName = "";
        private string? selectedTask;
        private string[] savedNames = Array.Empty<string>();
        private string storageMessage = "";

        public RelayCommand SaveCommand { get; }
        public RelayCommand LoadCommand { get; }

        public string TaskName
        {
            get => taskName;
            set
            {
                if (SetProperty(ref taskName, value))
                    SaveCommand.RaiseCanExecuteChanged();
            }
        }

        public string? SelectedTask
        {
            get => selectedTask;
            set
            {
                if (SetProperty(ref selectedTask, value))
                    LoadCommand.RaiseCanExecuteChanged();
            }
        }

        public string[] SavedNames
        {
            get => savedNames;
            private set => SetProperty(ref savedNames, value);
        }

        public string StorageMessage
        {
            get => storageMessage;
            private set => SetProperty(ref storageMessage, value);
        }

        private async Task ReadNamesAsync()
        {
            storageBusy = true;
            try
            {
                SavedNames = await Task.Run(store.ListNames);
            }
            catch (Exception error)
            {
                StorageMessage = $"Не удалось прочитать список задач. {error.Message}";
            }
            finally
            {
                storageBusy = false;
                UpdateAvailability();
            }
        }

        private async Task SaveAsync()
        {
            var calculation = current!;
            string name = TaskName.Trim();
            storageBusy = true;
            UpdateAvailability();
            StorageMessage = $"Сохраняется поколение {calculation.State.Report.Generation}…";
            try
            {
                await Task.Run(() => store.Save(name, calculation));
                SavedNames = await Task.Run(store.ListNames);
                SelectedTask = name;
                StorageMessage = $"«{name}» сохранена. Поколение {calculation.State.Report.Generation}.";
            }
            catch (Exception error)
            {
                StorageMessage = $"Не удалось сохранить задачу. {error.Message}";
            }
            finally
            {
                storageBusy = false;
                UpdateAvailability();
            }
        }

        private async Task LoadAsync()
        {
            string name = SelectedTask!;
            loading = storageBusy = true;
            UpdateAvailability();
            Calculation calculation;
            try
            {
                calculation = await Task.Run(() => store.Load(name));
            }
            catch (Exception error)
            {
                StorageMessage = $"Не удалось загрузить задачу. {error.Message}";
                return;
            }
            finally
            {
                loading = storageBusy = false;
                UpdateAvailability();
            }

            var parameters = calculation.Parameters;
            var algorithm = parameters.Algorithm;
            PopulationSize = algorithm.PopulationSize;
            EliteCount = algorithm.EliteCount;
            TournamentSize = algorithm.TournamentSize;
            CrossoverProbability = algorithm.CrossoverProbability;
            MutationProbability = algorithm.MutationProbability;
            UseHeuristicSeeding = algorithm.UseHeuristicSeeding;
            ThreadCount = parameters.ThreadCount;
            Seed = parameters.RequestedSeed;
            GenerationsPerEpoch = parameters.GenerationsPerEpoch;
            RequestTimeout = parameters.RequestTimeout;
            ServiceAddresses = string.Join(Environment.NewLine, parameters.Addresses);
            var figures = calculation.State.Report.Best.Placements.Select(p => p.Figure).ToArray();
            foreach (var row in Figures)
                row.Count = figures.Count(f => f == row.Figure);

            TaskName = name;
            StorageMessage = $"«{name}» загружена. Поколение {calculation.State.Report.Generation}.";
            await RunAsync(figures, parameters, calculation.State);
        }
    }
}
