using System;
using Avalonia;

namespace MultiShare
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Secrets.Protector = new DpapiProtector();
            Core.Init(AppContext.BaseDirectory);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.AngleEgl, Win32RenderingMode.Software } })
                .LogToTrace();
        }
    }
}
