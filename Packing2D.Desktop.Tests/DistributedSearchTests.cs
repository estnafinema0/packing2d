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
