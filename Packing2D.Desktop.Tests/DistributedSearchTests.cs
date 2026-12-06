using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.Hosting;
using Packing2D.Desktop.ViewModels;
using Xunit;

namespace Packing2D.Desktop.Tests
{
    /// <summary>
    /// Управляющее приложение вместе с настоящим вычислительным сервисом,
    /// который слушает порт на этом компьютере.
    /// </summary>
    public class DistributedSearchTests
    {
        private static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static (IHost Host, string Address) StartService()
        {
            int port = FreePort();
            string address = $"127.0.0.1:{port}";
            var host = Packing2D.Server.Program
                .CreateHostBuilder(new[] { "--urls", "http://" + address })
                .Build();
            host.Start();
            return (host, address);
        }

        private static MainWindowViewModel Open()
        {
            var model = new MainWindowViewModel();
            var window = new MainWindow { DataContext = model };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            return model;
        }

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

        /// <summary>Площадь недостижима, поиск идёт до остановки пользователем</summary>
        private static void SetEndlessTask(MainWindowViewModel model)
        {
            int[] counts = { 3, 0, 0, 10, 0, 0, 30 };
            for (int i = 0; i < model.Figures.Count; i++)
                model.Figures[i].Count = counts[i];
            model.PopulationSize = 60;
            model.GenerationsPerEpoch = 10;
        }

        [AvaloniaTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void SavedSearchContinuesFromANewWindow(bool distributed)
        {
            string directory = Directory.CreateTempSubdirectory().FullName;
            string path = Path.Combine(directory, "задачи.db");
            var (host, address) = distributed ? StartService() : (null, "");
            var (otherHost, otherAddress) = distributed ? StartService() : (null, "");
            using var service = host;
            using var otherService = otherHost;
            var first = new MainWindowViewModel(new Storage.TaskStore(path));
            var window = new MainWindow { DataContext = first };
            MainWindowViewModel? second = null;
            var reopened = new MainWindow();
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                SetEndlessTask(first);
                first.PopulationSize = 12;
                first.EliteCount = 0;
                first.TournamentSize = 3;
                first.CrossoverProbability = 0.6;
                first.MutationProbability = 0.7;
                first.ThreadCount = 2;
                first.Seed = 0;
                first.UseHeuristicSeeding = false;
                first.GenerationsPerEpoch = 2;
                first.RequestTimeout = 19;
                first.ServiceAddresses = distributed ? address + Environment.NewLine + otherAddress : "";
                var buttons = window.GetLogicalDescendants().OfType<Button>();
                var save = buttons.Single(b => Equals(b.Content, "Сохранить"));
                Assert.False(save.IsEffectivelyEnabled);
                first.StartCommand.Execute(null);
                Pump(() => first.Generation >= 2, "завершится эпоха");
                var name = window.GetLogicalDescendants().OfType<TextBox>().Single(b => Equals(b.Watermark, "Имя новой задачи"));
                name.Text = "Расчёт №3";
                Pump(() => save.IsEffectivelyEnabled, "можно сохранить во время расчёта");
                save.Command!.Execute(null);
                first.StopCommand.Execute(null);
                Pump(() => !first.IsRunning && first.SavedNames.Contains("Расчёт №3"), "запись будет завершена");
                window.Close();

                var snapshot = new Storage.TaskStore(path).Load("Расчёт №3");
                Assert.Equal(distributed ? 2 : 1, snapshot.State.Islands.Length);
                second = new MainWindowViewModel(new Storage.TaskStore(path));
                reopened.DataContext = second;
                reopened.Show();
                Pump(() => second.SavedNames.Length == 1, "появится список из базы");
                var list = reopened.GetLogicalDescendants().OfType<ComboBox>().Single();
                list.SelectedItem = "Расчёт №3";
                var load = reopened.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Загрузить и продолжить"));
                Pump(() => load.IsEffectivelyEnabled, "можно загрузить выбранную задачу");
                load.Command!.Execute(null);
                Pump(() => second.Generation > snapshot.State.Report.Generation, "расчёт продвинется дальше сохранённого поколения");
                second.StopCommand.Execute(null);
                Pump(() => !second.IsRunning, "повторный поиск остановится");

                Assert.True(second.Best!.IsFeasible());
                Assert.True(second.BestArea <= snapshot.State.Report.BestArea);
                Assert.Equal(first.ServiceAddresses, second.ServiceAddresses);
                Assert.Equal(first.Figures.Select(f => f.Count), second.Figures.Select(f => f.Count));
                Assert.Equal(first.PopulationSize, second.PopulationSize);
                Assert.Equal(first.EliteCount, second.EliteCount);
                Assert.Equal(first.TournamentSize, second.TournamentSize);
                Assert.Equal(first.CrossoverProbability, second.CrossoverProbability);
                Assert.Equal(first.MutationProbability, second.MutationProbability);
                Assert.Equal(first.UseHeuristicSeeding, second.UseHeuristicSeeding);
                Assert.Equal(first.ThreadCount, second.ThreadCount);
                Assert.Equal(first.Seed, second.Seed);
                Assert.Equal(first.RequestTimeout, second.RequestTimeout);
                Assert.Equal(first.GenerationsPerEpoch, second.GenerationsPerEpoch);
            }
            finally
            {
                first.StopCommand.Execute(null);
                second?.StopCommand.Execute(null);
                reopened.Close();
                if (window.IsVisible)
                    window.Close();
                Directory.Delete(directory, true);
            }
        }

        [AvaloniaFact]
        public void ServiceListIsEditableInTheWindow()
        {
            var model = new MainWindowViewModel();
            var window = new MainWindow { DataContext = model };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var box = window.GetLogicalDescendants().OfType<TextBox>().Single(b => b.AcceptsReturn);
            box.Text = "localhost:5000\nlocalhost:5001";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("localhost:5000\nlocalhost:5001", model.ServiceAddresses);
        }

        [AvaloniaFact]
        public void SearchRunsOnRemoteServices()
        {
            var (first, a) = StartService();
            var (second, b) = StartService();
            using (first)
            using (second)
            {
                var model = Open();
                SetEndlessTask(model);
                model.ServiceAddresses = $"{a}\n{b}";

                model.StartCommand.Execute(null);
                Pump(() => model.BestHistory.Length >= 3, "придут результаты нескольких эпох");

                Assert.Contains("распределённый", model.Status);
                Assert.Contains("2 из 2", model.ServicesText);
                Assert.True(model.Generation >= 30);

                model.StopCommand.Execute(null);
                Pump(() => !model.IsRunning, "поиск остановится");

                Assert.True(model.Best!.IsFeasible());
                Assert.Equal(43, model.Best.Placements.Count);
                Assert.Contains("остановлен", model.Status);
            }
        }

        [AvaloniaFact]
        public void FindsOptimumOnRemoteService()
        {
            var (host, address) = StartService();
            using (host)
            {
                var model = Open();
                for (int i = 0; i < model.Figures.Count; i++)
                    model.Figures[i].Count = i == 3 ? 16 : 0;
                model.ServiceAddresses = address;

                model.StartCommand.Execute(null);
                Pump(() => !model.IsRunning, "поиск завершится");

                Assert.True(model.Best!.IsOptimal);
                Assert.Contains("оптимальное", model.Status);
            }
        }

        [AvaloniaFact]
        public void DeadServiceIsSkipped()
        {
            var (host, alive) = StartService();
            using (host)
            {
                var model = Open();
                SetEndlessTask(model);
                model.ServiceAddresses = $"127.0.0.1:{FreePort()}\n{alive}";

                model.StartCommand.Execute(null);
                Pump(() => model.ServicesText.Contains("1 из 2") && model.BestHistory.Length >= 2,
                    "недоступный сервис будет отключён, а поиск продолжится");

                Assert.True(model.IsRunning);

                model.StopCommand.Execute(null);
                Pump(() => !model.IsRunning, "поиск остановится");
                Assert.True(model.Best!.IsFeasible());
            }
        }

        [AvaloniaFact]
        public void ServiceThatStopsMidwayDoesNotLoseTheBestSolution()
        {
            var (host, address) = StartService();
            var model = Open();
            SetEndlessTask(model);
            model.ServiceAddresses = address;

            model.StartCommand.Execute(null);
            Pump(() => model.BestHistory.Length >= 2, "придут первые результаты");
            var best = model.Best;

            // Останавливаем сервис, не блокируя поток интерфейса: ответ
            // на текущий запрос должен дойти до управляющего приложения
            var stopping = host.StopAsync();
            Pump(() => stopping.IsCompleted, "сервис остановится");
            host.Dispose();
            Pump(() => !model.IsRunning, "поиск прекратится из-за отказа сервиса");

            Assert.NotNull(model.Best);
            Assert.True(model.Best!.Area <= best!.Area);
            Assert.Contains("Все сервисы недоступны", model.Status);
            Assert.Contains("0 из 1", model.ServicesText);
        }

        [AvaloniaFact]
        public void NoServiceAnswersAtAll()
        {
            var model = Open();
            SetEndlessTask(model);
            model.ServiceAddresses = $"127.0.0.1:{FreePort()}";

            model.StartCommand.Execute(null);
            Pump(() => !model.IsRunning, "поиск прекратится");

            Assert.Null(model.Best);
            Assert.Contains("Ни один сервис не ответил", model.Status);
        }

        [AvaloniaFact]
        public void WrongAddressIsReported()
        {
            var model = Open();
            SetEndlessTask(model);
            model.ServiceAddresses = "ftp://somewhere";

            model.StartCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(model.IsRunning);
            Assert.Contains("Неверный адрес", model.Status);
        }
    }
}
