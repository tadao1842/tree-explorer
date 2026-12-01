using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace TreeExplorer
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var root = e.Args.FirstOrDefault() ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var window = new MainWindow(root);
            MainWindow = window;
            window.Show();
        }
    }
}
