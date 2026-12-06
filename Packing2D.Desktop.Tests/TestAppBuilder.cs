using Avalonia;
using Avalonia.Headless;
using Packing2D.Desktop;
using Packing2D.Desktop.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace Packing2D.Desktop.Tests
{
    /// <summary>
    /// </summary>
    public static class TestAppBuilder
    {
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }
}
