using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TreeExplorer;

internal static class Program
{
    private static int passed;
    private static int failed;

    [STAThread]
    private static int Main(string[] args)
    {
        try { return RunMain(args); }
        catch (Exception ex)
        {
            for (Exception? current = ex; current != null; current = current.InnerException)
            {
                Console.Error.WriteLine(current.GetType().FullName);
                Console.Error.WriteLine(current.Message);
            }
            return 1;
        }
    }

    private static int RunMain(string[] args)
    {
        // Use the real WPF view/model on the Framework CLR without opening a desktop window.
        var app = new App(false); app.InitializeComponent();
        // Closing the offscreen test window must not stop the dispatcher before Run completes.
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame();
        var task = Run(args);
        _ = task.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)));
        Dispatcher.PushFrame(frame);
        try { task.GetAwaiter().GetResult(); }
        catch (Exception ex) { failed++; Console.Error.WriteLine(ex); }
        app.Shutdown();
        Console.WriteLine($"{passed} desktop checks passed; {failed} failed. CLR: {Environment.Version}");
        return failed == 0 ? 0 : 1;
    }

    private static void Check(string name, Action action)
    {
        try { action(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception ex) { failed++; Console.Error.WriteLine("FAIL " + name + ": " + ex.Message); }
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static object? Invoke(MainWindow window, string name, params object?[] arguments) =>
        typeof(MainWindow).GetMethod(name, PrivateInstance)!.Invoke(window, arguments);
    private static Task InvokeAsync(MainWindow window, string name, params object?[] arguments) => (Task)Invoke(window, name, arguments)!;
    private static void Set(MainWindow window, string name, object value) => typeof(MainWindow).GetField(name, PrivateInstance)!.SetValue(window, value);

    private static async Task Run(string[] args)
    {
        var fixture = Path.Combine(Path.GetTempPath(), "TreeExplorer.Desktop.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(fixture, "src", "components"));
        Directory.CreateDirectory(Path.Combine(fixture, "docs"));
        Directory.CreateDirectory(Path.Combine(fixture, "build"));
        File.WriteAllText(Path.Combine(fixture, ".treeignore"), "build/\n*.log\n!important.log\n");
        File.WriteAllText(Path.Combine(fixture, "docs", ".treeignore"), "draft-*\n");
        foreach (var path in new[] { "debug.log", "important.log", "README.txt", @"src\main.cs", @"src\components\FolderRow.txt", @"docs\notes.txt", @"docs\draft-plan.txt" })
            File.WriteAllText(Path.Combine(fixture, path), "fixture");

        Check("Framework target and Framework CLR", () =>
        {
            Require(Environment.Version.Major == 4, "Tests are not running on the Framework CLR");
            Require(typeof(App).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName == ".NETFramework,Version=v4.8", "Wrong app target");
        });
        Check("Native folder picker configuration and initial folder", () =>
        {
            var dialog = FolderPicker.CreateDialog(fixture);
            try
            {
                dialog.GetOptions(out var flags);
                Require((flags & 0x868) == 0x868, "Missing folder picker options");
                dialog.GetFolder(out var folder);
                try
                {
                    folder.GetDisplayName(0x80058000, out var name);
                    try { Require(string.Equals(Marshal.PtrToStringUni(name), fixture, StringComparison.OrdinalIgnoreCase), "Wrong initial folder"); }
                    finally { Marshal.FreeCoTaskMem(name); }
                }
                finally { Marshal.FinalReleaseComObject(folder); }
            }
            finally { Marshal.FinalReleaseComObject(dialog); }
        });
        var window = new MainWindow(fixture);
        try
        {
            Set(window, "ready", true);
            await InvokeAsync(window, "Navigate", fixture, true);
            var grid = (DataGrid)window.FindName("FilesGrid");
            var rows = (ObservableCollection<TreeRow>)grid.ItemsSource;
            Check("Initial tree and ignore rules", () => Require(rows.Count == 5 && rows.Any(row => row.Name == "important.log") && !rows.Any(row => row.Name == "debug.log"), "Wrong initial rows"));
            Check("Embedded window icon", () => Require(window.Icon != null, "Missing icon"));
            await InvokeAsync(window, "Toggle", rows.Single(row => row.Name == "docs"));
            await InvokeAsync(window, "Toggle", rows.Single(row => row.Name == "src"));
            await InvokeAsync(window, "Toggle", rows.Single(row => row.Name == "components"));
            Check("Multiple expanded folders and nested exclusions", () => Require(rows.Count == 10 && rows.Single(row => row.Name == "FolderRow.txt").Depth == 2 && !rows.Any(row => row.Name == "draft-plan.txt"), "Wrong expanded tree"));

            ((TextBox)window.FindName("FilterBox")).Text = "FolderRow";
            Invoke(window, "RebuildRows", new object?[] { null });
            Check("Filtering retains ancestors", () => Require(rows.Select(row => row.Name).SequenceEqual(new[] { "src", "components", "FolderRow.txt" }), "Wrong filter result"));
            ((TextBox)window.FindName("FilterBox")).Clear();
            Invoke(window, "RebuildRows", new object?[] { null });
            grid.SelectedItem = rows.Single(row => row.Name == "FolderRow.txt");
            await InvokeAsync(window, "Refresh", true);
            Check("Refresh preserves expansion and selection", () => Require(rows.Count == 10 && grid.SelectedItem is TreeRow { Name: "FolderRow.txt" }, "Lost tree state"));

            Set(window, "ready", false);
            ((CheckBox)window.FindName("ShowIgnoredBox")).IsChecked = true;
            Set(window, "ready", true);
            await InvokeAsync(window, "Refresh", true);
            Check("Show excluded files and directories", () => Require(rows.Count == 13 && rows.Count(row => row.IsIgnored) == 3, "Wrong ignored rows"));
            Set(window, "ready", false);
            ((CheckBox)window.FindName("ShowIgnoredBox")).IsChecked = false;
            Set(window, "ready", true);
            await InvokeAsync(window, "Refresh", true);

            await InvokeAsync(window, "Toggle", rows.Single(row => row.Name == "src"));
            File.WriteAllText(Path.Combine(fixture, "src", "new.txt"), "new entry");
            await InvokeAsync(window, "Toggle", rows.Single(row => row.Name == "src"));
            Check("Re-expansion discovers filesystem changes", () => Require(rows.Any(row => row.Name == "new.txt"), "Stale folder listing"));
            Set(window, "descending", true);
            Invoke(window, "RebuildRows", new object?[] { null });
            Check("Sort preserves tree hierarchy", () =>
            {
                foreach (var row in rows.Where(row => row.Depth > 0))
                    Require(rows.IndexOf(row.Parent!) < rows.IndexOf(row) && rows.IndexOf(row.Parent!) >= 0, "Child appears before parent");
            });
            Set(window, "descending", false);
            Invoke(window, "RebuildRows", new object?[] { null });
            var imagePath = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(fixture, "net48-preview.png");
            Check("Render the actual WPF view without a desktop window", () =>
            {
                // Use a short sample address in the preview, not the temporary test path.
                ((TextBox)window.FindName("AddressBox")).Text = @"C:\Projects\demo";
                ((TextBlock)window.FindName("RootTitle")).Text = "demo";
                var surface = (FrameworkElement)window.Content;
                surface.Width = 1180; surface.Height = 700;
                surface.Measure(new Size(1180, 700)); surface.Arrange(new Rect(0, 0, 1180, 700)); surface.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    surface.InvalidateMeasure();
                    surface.Measure(new Size(1180, 700));
                    surface.Arrange(new Rect(0, 0, 1180, 700));
                    surface.UpdateLayout();
                }));
                Console.WriteLine("Columns: " + string.Join(", ", grid.Columns.Select(column => column.Header + "=" + column.ActualWidth)));
                var bitmap = new RenderTargetBitmap(1180, 700, 96, 96, PixelFormats.Pbgra32);
                var backdrop = new DrawingVisual();
                using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1180, 700));
                bitmap.Render(backdrop); bitmap.Render(surface);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
                using var output = File.Create(imagePath); encoder.Save(output);
                Require(output.Length > 1000, "Empty preview image");
                Console.WriteLine("Preview: " + imagePath);
            });
        }
        finally { Invoke(window, "StopWatchers"); window.Close(); }
    }
}
