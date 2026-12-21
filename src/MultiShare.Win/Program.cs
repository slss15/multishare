using System;
using System.Windows.Forms;

namespace MultiShare
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Secrets.Protector = new DpapiProtector();
            Core.Init(AppContext.BaseDirectory);
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
