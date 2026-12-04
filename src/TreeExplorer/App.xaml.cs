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
        private readonly bool openWindowOnStartup;
        public App() : this(true) { }
        // The offscreen test host needs application resources without launching a window.
        internal App(bool openWindowOnStartup) { this.openWindowOnStartup = openWindowOnStartup; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (!openWindowOnStartup) return;
            var root = e.Args.FirstOrDefault() ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var window = new MainWindow(root);
            MainWindow = window;
            window.Show();
        }
    }
}
