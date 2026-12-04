using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TreeExplorer.Core;

namespace TreeExplorer
{
    public partial class MainWindow : Window
    {
        private readonly ObservableCollection<TreeRow> visibleRows = new ObservableCollection<TreeRow>();
        private readonly List<string> history = new List<string>();
        private readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        private readonly DispatcherTimer refreshTimer = new DispatcherTimer() { Interval = TimeSpan.FromMilliseconds(700) };
        private readonly DispatcherTimer filterTimer = new DispatcherTimer() { Interval = TimeSpan.FromMilliseconds(180) };
        private CancellationTokenSource loading = new CancellationTokenSource();
        private TreeRow? root;
        private string rootPath = "";
        private int historyIndex = -1;
        private int generation;
        private bool ready;
        private bool fileOperation;
        private bool refreshing;
        private string sortColumn = "Name";
        private bool descending;
        private Point dragStart;
        private bool canDrag;

        public MainWindow(string initialPath)
        {
            InitializeComponent();
            FilesGrid.ItemsSource = visibleRows;
            PlacesList.ItemsSource = GetPlaces();
            refreshTimer.Tick += async (_, eventArgs) => { refreshTimer.Stop(); if (!fileOperation) await Refresh(); };
            filterTimer.Tick += (_, eventArgs) => { filterTimer.Stop(); RebuildRows(); };
            Loaded += async (_, eventArgs) =>
            {
                ready = true;
                await Navigate(initialPath);
            };
        }

        private sealed class Place
        {
            public string Name { get; }
            public string Path { get; }
            public string Glyph { get; }

            public Place(string name, string path, string glyph)
            {
                Name = name;
                Path = path;
                Glyph = glyph;
            }
        }
        private static IEnumerable<Place> GetPlaces()
        {
            yield return new Place("ホーム", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "\uE80F");
            yield return new Place("デスクトップ", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE7F4");
            yield return new Place("ドキュメント", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5");
            yield return new Place("ピクチャ", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uEB9F");
            foreach (var drive in DriveInfo.GetDrives()) yield return new Place(drive.Name, drive.RootDirectory.FullName, "\uEDA2");
        }

        private async Task Navigate(string path, bool addHistory = true)
        {
            if (fileOperation) return;
            try
            {
                path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
                if (!Directory.Exists(path)) throw new DirectoryNotFoundException("フォルダが見つからないか、アクセスできません。");
                rootPath = path;
                FilterBox.Clear();
                if (addHistory && (historyIndex < 0 || !history[historyIndex].Equals(path, StringComparison.OrdinalIgnoreCase)))
                {
                    history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1);
                    history.Add(path);
                    historyIndex = history.Count - 1;
                }
                AddressBox.Text = rootPath;
                RootTitle.Text = new DirectoryInfo(path).Name;
                RootTitle.ToolTip = path;
                Title = $"{RootTitle.Text} — Tree Explorer";
                BackButton.IsEnabled = historyIndex > 0;
                ForwardButton.IsEnabled = historyIndex < history.Count - 1;
                await Refresh(false);
            }
            catch (Exception ex) { ShowError(ex); AddressBox.Text = rootPath; }
        }

        private async Task Refresh(bool preserve = true)
        {
            if (!ready || fileOperation || rootPath.Length == 0) return;
            var expanded = preserve && root != null ? Walk(root).Where(row => row.IsExpanded).Select(row => row.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var selected = SelectedPaths();
            loading.Cancel();
            loading.Dispose();
            loading = new CancellationTokenSource();
            var token = loading.Token;
            var current = ++generation;
            refreshing = true;
            StopWatchers();
            SetNotice(null);
            StatusText.Text = "フォルダーを読み込み中…";
            var newRoot = new TreeRow(new Entry(rootPath, Path.GetFileName(rootPath), true, false, false, false, DateTime.MinValue, 0), null, -1, IgnoreRules.Empty) { IsExpanded = true };
            try
            {
                await Load(newRoot, token);
                await RestoreExpanded(newRoot, expanded, token);
                if (current != generation) return;
                root = newRoot;
                RebuildRows(selected);
                StartWatchers();
                if (root.Warning != null) SetNotice(root.Warning);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (current == generation)
                {
                    root = null;
                    visibleRows.Clear();
                    EmptyText.Text = "フォルダーを読み込めません";
                    EmptyText.Visibility = Visibility.Visible;
                    SetNotice(ex.Message);
                    StatusText.Text = "読み込みに失敗しました。F5 で再試行できます。";
                }
            }
            finally { if (current == generation) refreshing = false; }
        }

        private async Task Load(TreeRow row, CancellationToken token)
        {
            row.IsLoading = true;
            var showIgnored = ShowIgnoredBox.IsChecked == true;
            var showHidden = ShowHiddenBox.IsChecked == true;
            try
            {
                var snapshot = await Task.Run(() => DirectoryReader.Read(row.FullPath, row.Inherited, showIgnored, showHidden, token), token);
                token.ThrowIfCancellationRequested();
                row.Children.Clear();
                row.ChildRules = snapshot.Rules;
                row.IgnoredCount = snapshot.IgnoredCount;
                row.Warning = snapshot.Warning;
                foreach (var entry in snapshot.Entries) row.Children.Add(new TreeRow(entry, row, row.Depth + 1, snapshot.Rules));
                row.Loaded = true;
            }
            finally { row.IsLoading = false; }
        }

        private async Task RestoreExpanded(TreeRow parent, HashSet<string> expanded, CancellationToken token)
        {
            foreach (var row in parent.Children.Where(row => row.CanExpand && expanded.Contains(row.FullPath)))
            {
                token.ThrowIfCancellationRequested();
                row.IsExpanded = true;
                try { await Load(row, token); await RestoreExpanded(row, expanded, token); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { row.Warning = ex.Message; row.IsExpanded = false; }
            }
        }

        private static IEnumerable<TreeRow> Walk(TreeRow parent)
        {
            foreach (var child in parent.Children)
            {
                yield return child;
                foreach (var descendant in Walk(child)) yield return descendant;
            }
        }

        private IEnumerable<TreeRow> Sort(IEnumerable<TreeRow> rows)
        {
            var grouped = rows.OrderBy(row => !row.IsDirectory);
            Func<TreeRow, IComparable> key;
            switch (sortColumn)
            {
                case "Size": key = row => row.Entry.Size; break;
                case "Modified": key = row => row.Entry.Modified; break;
                case "Kind": key = row => row.Kind; break;
                default: key = row => row.Name; break;
            }
            return descending ? grouped.ThenByDescending(key).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase) :
                grouped.ThenBy(key).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase);
        }

        private void RebuildRows(string[]? restoreSelection = null)
        {
            if (root is null) return;
            var selection = restoreSelection ?? SelectedPaths();
            var filter = FilterBox.Text.Trim();
            var rows = Project(root, filter);
            visibleRows.Clear();
            foreach (var row in rows) visibleRows.Add(row);
            var selectionSet = selection.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var row in visibleRows.Where(row => selectionSet.Contains(row.FullPath))) FilesGrid.SelectedItems.Add(row);
            EmptyText.Text = filter.Length > 0 ? "展開済みの項目に一致するものがありません" : "表示する項目がありません";
            EmptyText.Visibility = visibleRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateStatus();
        }

        private List<TreeRow> Project(TreeRow parent, string filter)
        {
            var result = new List<TreeRow>();
            foreach (var row in Sort(parent.Children))
            {
                var children = row.IsExpanded ? Project(row, filter) : new List<TreeRow>();
                if (filter.Length == 0 || row.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0 || children.Count > 0)
                { result.Add(row); result.AddRange(children); }
            }
            return result;
        }

        private async Task Toggle(TreeRow row)
        {
            if (!row.CanExpand || refreshing || fileOperation) return;
            row.IsExpanded = !row.IsExpanded;
            var current = generation;
            if (row.IsExpanded && !row.IsLoading)
            {
                var expanded = Walk(row).Where(child => child.IsExpanded).Select(child => child.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                try { await Load(row, loading.Token); await RestoreExpanded(row, expanded, loading.Token); }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { row.IsExpanded = false; row.Warning = ex.Message; SetNotice(ex.Message); }
            }
            if (current != generation) return;
            RebuildRows();
            StartWatchers();
            if (row.Warning != null) SetNotice(row.Warning);
        }

        private void StartWatchers()
        {
            StopWatchers();
            if (root is null) return;
            // Watch only loaded directories, never recursively scan an entire drive.
            var directories = new[] { root }.Concat(Walk(root).Where(row => row.Loaded && row.IsExpanded)).Take(128);
            foreach (var row in directories)
            {
                try
                {
                    var watcher = new FileSystemWatcher(row.FullPath)
                    {
                        IncludeSubdirectories = false,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes
                    };
                    watcher.Changed += Watcher_Changed;
                    watcher.Created += Watcher_Changed;
                    watcher.Deleted += Watcher_Changed;
                    watcher.Renamed += Watcher_Changed;
                    watcher.Error += (_, eventArgs) => Dispatcher.BeginInvoke(new Action(() => SetNotice("変更の監視が中断されました。F5 で更新してください。")));
                    watcher.EnableRaisingEvents = true;
                    watchers.Add(watcher);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                { SetNotice("この場所の変更は自動検出できません。F5 で更新してください。"); }
            }
        }

        private void Watcher_Changed(object sender, FileSystemEventArgs e) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!ready) return;
            refreshTimer.Stop();
            refreshTimer.Start();
        }));
        private void StopWatchers() { foreach (var watcher in watchers) watcher.Dispose(); watchers.Clear(); }
        private string[] SelectedPaths() => FilesGrid.SelectedItems.Cast<TreeRow>().Select(row => row.FullPath).ToArray();
        private TreeRow? Selected => FilesGrid.SelectedItem as TreeRow;
        private string TargetDirectory => Selected is { IsDirectory: true } row ? row.FullPath : Selected?.Parent?.FullPath ?? rootPath;

        private void UpdateStatus()
        {
            var ignored = root is null ? 0 : root.IgnoredCount + Walk(root).Where(row => row.IsExpanded).Sum(row => row.IgnoredCount);
            StatusText.Text = $"{visibleRows.Count:N0} 項目を表示" + (FilesGrid.SelectedItems.Count > 0 ? $"  ·  {FilesGrid.SelectedItems.Count:N0} 項目を選択" : "") +
                $"  ·  読み込み済みフォルダー内で {ignored:N0} 項目が除外対象";
        }
        private void SetNotice(string? message) { NoticeText.Text = message; NoticeBorder.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible; }
        private void ShowError(Exception ex) => MessageBox.Show(this, ex.Message, "Tree Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        private void Guard(Action action) { try { action(); } catch (Exception ex) { ShowError(ex); } }

        private async Task FileAction(Func<Task> action)
        {
            if (fileOperation || refreshing || root is null) return;
            fileOperation = true;
            StopWatchers();
            refreshTimer.Stop();
            StatusText.Text = "ファイルを操作しています…";
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { ShowError(ex); }
            finally { fileOperation = false; await Refresh(); }
        }

        private async void Expand_Click(object sender, RoutedEventArgs e) { e.Handled = true; if (((FrameworkElement)sender).DataContext is TreeRow row) await Toggle(row); }
        private async void Open_Click(object sender, RoutedEventArgs e) => await OpenSelected();
        private async Task OpenSelected()
        {
            var row = Selected;
            if (row is null) return;
            if (row.CanExpand) await Toggle(row);
            else if (row.IsDirectory) await Navigate(row.FullPath);
            else Guard(() => ShellServices.Open(row.FullPath));
        }
        private async void Files_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Ancestor<Button>(e.OriginalSource as DependencyObject) != null) return;
            if (Ancestor<DataGridRow>(e.OriginalSource as DependencyObject) != null) await OpenSelected();
        }
        private async void Address_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; await Navigate(AddressBox.Text); FilesGrid.Focus(); } }
        private async void Back_Click(object sender, RoutedEventArgs e) { if (historyIndex > 0 && !fileOperation) await Navigate(history[--historyIndex], false); }
        private async void Forward_Click(object sender, RoutedEventArgs e) { if (historyIndex + 1 < history.Count && !fileOperation) await Navigate(history[++historyIndex], false); }
        private async void Up_Click(object sender, RoutedEventArgs e) { if (Directory.GetParent(rootPath) is { } parent) await Navigate(parent.FullName); }
        private async void Refresh_Click(object sender, RoutedEventArgs e) => await Refresh();
        private async void Options_Changed(object sender, RoutedEventArgs e) { if (ready) await Refresh(); }
        private async void Places_Changed(object sender, SelectionChangedEventArgs e) { if (ready && PlacesList.SelectedItem is Place place) { await Navigate(place.Path); PlacesList.SelectedIndex = -1; } }
        private async void ChooseRoot_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var path = FolderPicker.Show(this, rootPath);
                if (path != null) await Navigate(path);
            }
            catch (Exception ex) { ShowError(ex); }
        }
        private void Filter_Changed(object sender, TextChangedEventArgs e)
        {
            if (!ready) return;
            FilterPlaceholder.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            filterTimer.Stop(); filterTimer.Start();
        }
        private void Files_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (ready && !refreshing && !fileOperation) UpdateStatus(); }
        private void Files_Sorting(object sender, DataGridSortingEventArgs e)
        {
            e.Handled = true;
            descending = sortColumn == e.Column.SortMemberPath && !descending;
            sortColumn = e.Column.SortMemberPath;
            foreach (var column in FilesGrid.Columns) column.SortDirection = null;
            e.Column.SortDirection = descending ? ListSortDirection.Descending : ListSortDirection.Ascending;
            RebuildRows();
        }
        private void Collapse_Click(object sender, RoutedEventArgs e) { if (root is null) return; foreach (var row in Walk(root)) row.IsExpanded = false; RebuildRows(); StartWatchers(); }
        private async void SetRoot_Click(object sender, RoutedEventArgs e) { if (Selected is { IsDirectory: true } row) await Navigate(row.FullPath); }
        private void Reveal_Click(object sender, RoutedEventArgs e) => Guard(() => ShellServices.Reveal(Selected?.FullPath ?? rootPath));
        private void Properties_Click(object sender, RoutedEventArgs e) => Guard(() => ShellServices.Properties(Selected?.FullPath ?? rootPath, this));
        private void CopyPath_Click(object sender, RoutedEventArgs e) => Guard(() => Clipboard.SetText(string.Join(Environment.NewLine, SelectedPaths())));
        private void Copy_Click(object sender, RoutedEventArgs e) => Copy(false);
        private void Cut_Click(object sender, RoutedEventArgs e) => Copy(true);
        private void Copy(bool cut) => Guard(() =>
        {
            var paths = SelectedPaths();
            if (paths.Length == 0) return;
            var collection = new StringCollection(); collection.AddRange(PathSafety.TopLevelPaths(paths));
            var data = new DataObject(); data.SetFileDropList(collection);
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 1)));
            Clipboard.SetDataObject(data, true);
            StatusText.Text = $"{paths.Length} 項目を{(cut ? "切り取り" : "コピー")}しました。貼り付け先を選択してください。";
        });
        private async void Paste_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsFileDropList()) return;
                var data = Clipboard.GetDataObject();
                var paths = Clipboard.GetFileDropList().Cast<string>().ToArray();
                var move = data?.GetData("Preferred DropEffect") is MemoryStream stream && stream.ToArray() is byte[] bytes && bytes.Length >= 4 && BitConverter.ToInt32(bytes, 0) == 2;
                var target = TargetDirectory;
                await FileAction(async () =>
                {
                    await ShellServices.Transfer(paths, target, move, new WindowInteropHelper(this).Handle);
                    if (move && !paths.Any(path => File.Exists(path) || Directory.Exists(path)) && Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList().Cast<string>().SequenceEqual(paths)) Clipboard.Clear();
                });
            }
            catch (Exception ex) { ShowError(ex); }
        }
        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            var paths = SelectedPaths();
            if (paths.Length == 0) return;
            if (MessageBox.Show(this, $"選択した {PathSafety.TopLevelPaths(paths).Length} 項目をごみ箱へ移動しますか？", "ごみ箱へ移動", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await FileAction(() => ShellServices.Recycle(paths, new WindowInteropHelper(this).Handle));
        }
        private async void Rename_Click(object sender, RoutedEventArgs e)
        {
            var row = Selected;
            if (FilesGrid.SelectedItems.Count != 1 || row is null) return;
            var name = Prompt("名前の変更", "新しい名前", row.Name);
            if (name is null || name == row.Name) return;
            await FileAction(() =>
            {
                var destination = PathSafety.ValidateName(Path.GetDirectoryName(row.FullPath)!, name);
                if (row.IsDirectory) Directory.Move(row.FullPath, destination); else File.Move(row.FullPath, destination);
                return Task.CompletedTask;
            });
        }
        private async void NewFolder_Click(object sender, RoutedEventArgs e)
        {
            var target = TargetDirectory;
            var name = Prompt("新規フォルダー", "フォルダー名", "新しいフォルダー");
            if (name is null) return;
            await FileAction(() =>
            {
                var destination = PathSafety.ValidateName(target, name);
                if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("同じ名前の項目が既に存在します。");
                Directory.CreateDirectory(destination);
                return Task.CompletedTask;
            });
        }
        private async void EditIgnore_Click(object sender, RoutedEventArgs e)
        {
            var path = Path.Combine(TargetDirectory, ".treeignore");
            var editor = new IgnoreEditor(path) { Owner = this };
            if (editor.ShowDialog() == true) await Refresh();
        }
        private async void IgnoreSelected_Click(object sender, RoutedEventArgs e)
        {
            var rows = FilesGrid.SelectedItems.Cast<TreeRow>().ToArray();
            if (rows.Length == 0) return;
            await FileAction(() =>
            {
                foreach (var group in rows.GroupBy(row => Path.GetDirectoryName(row.FullPath)!))
                {
                    var path = Path.Combine(group.Key, ".treeignore");
                    var existing = File.Exists(path) ? File.ReadAllText(path) : "";
                    var lines = group.Select(row => "/" + EscapePattern(row.Name) + (row.IsDirectory ? "/" : ""));
                    File.AppendAllText(path, (existing.Length > 0 && !existing.EndsWith("\n", StringComparison.Ordinal) ? Environment.NewLine : "") + string.Join(Environment.NewLine, lines) + Environment.NewLine, new UTF8Encoding(false));
                }
                return Task.CompletedTask;
            });
        }
        private static string EscapePattern(string value) => string.Concat(value.Select(ch => "*?[]\\ #!".IndexOf(ch) >= 0 ? "\\" + ch : ch.ToString()));

        private string? Prompt(string title, string label, string initial)
        {
            var dialog = new Window { Title = title, Owner = this, Width = 440, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, FontFamily = FontFamily, Background = Brushes.White };
            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 10) });
            var input = new TextBox { Text = initial };
            panel.Children.Add(input);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
            ok.Click += (_, eventArgs) => dialog.DialogResult = true;
            buttons.Children.Add(ok); buttons.Children.Add(new Button { Content = "キャンセル", IsCancel = true });
            panel.Children.Add(buttons); dialog.Content = panel;
            dialog.Loaded += (_, eventArgs) => { input.Focus(); input.SelectAll(); };
            return dialog.ShowDialog() == true ? input.Text : null;
        }

        private async void Window_KeyDown(object sender, KeyEventArgs e)
        {
            var control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            var alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (control && key == Key.L) { AddressBox.Focus(); AddressBox.SelectAll(); e.Handled = true; return; }
            if (control && key == Key.F) { FilterBox.Focus(); FilterBox.SelectAll(); e.Handled = true; return; }
            if (key == Key.F5) { e.Handled = true; await Refresh(); return; }
            if (alt)
            {
                e.Handled = true;
                if (key == Key.Left) Back_Click(this, e);
                else if (key == Key.Right) Forward_Click(this, e);
                else if (key == Key.Up) Up_Click(this, e);
                else if (key == Key.Enter) Properties_Click(this, e);
                else e.Handled = false;
                return;
            }
            if (Keyboard.FocusedElement is TextBox) return;
            e.Handled = true;
            if (control && key == Key.C) Copy(false);
            else if (control && key == Key.X) Copy(true);
            else if (control && key == Key.V) Paste_Click(this, e);
            else if (control && shift && key == Key.N) NewFolder_Click(this, e);
            else if (key == Key.F2) Rename_Click(this, e);
            else if (key == Key.Delete) Delete_Click(this, e);
            else if (key == Key.Enter) await OpenSelected();
            else if (key == Key.Right && Selected is { } right)
            {
                if (right.CanExpand && !right.IsExpanded) await Toggle(right);
                else if (right.IsExpanded && right.Children.Count > 0) SelectRow(visibleRows.SkipWhile(row => row != right).Skip(1).FirstOrDefault());
            }
            else if (key == Key.Left && Selected is { } left)
            {
                if (left.IsExpanded) await Toggle(left);
                else if (left.Parent != root) SelectRow(left.Parent);
            }
            else e.Handled = false;
        }
        private void SelectRow(TreeRow? row) { if (row is null) return; FilesGrid.SelectedItem = row; FilesGrid.ScrollIntoView(row); }

        private static T? Ancestor<T>(DependencyObject? element) where T : DependencyObject
        {
            while (element != null)
            {
                if (element is T target) return target;
                element = (element is Visual || element is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            }
            return null;
        }
        private void Files_RightClick(object sender, MouseButtonEventArgs e)
        {
            var row = Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);
            if (row is null) FilesGrid.UnselectAll();
            else if (!row.IsSelected) FilesGrid.SelectedItem = row.Item;
        }
        private void Context_Opened(object sender, RoutedEventArgs e)
        {
            var menu = (ContextMenu)sender;
            var selected = Selected != null;
            foreach (var item in menu.Items.OfType<MenuItem>())
            {
                var header = item.Header.ToString();
                item.IsEnabled = header switch
                {
                    "ここをルートにする" => Selected?.IsDirectory == true,
                    "名前の変更" => FilesGrid.SelectedItems.Count == 1,
                    "開く / 展開・折りたたみ" => selected,
                    "切り取り" => selected,
                    "コピー" => selected,
                    "パスをコピー" => selected,
                    "ごみ箱へ移動" => selected,
                    "この項目を .treeignore に追加" => selected,
                    _ => true
                };
            }
        }
        private void Files_MouseDown(object sender, MouseButtonEventArgs e)
        {
            dragStart = e.GetPosition(FilesGrid);
            canDrag = Ancestor<DataGridRow>(e.OriginalSource as DependencyObject) != null && Ancestor<Button>(e.OriginalSource as DependencyObject) is null;
        }
        private void Files_MouseMove(object sender, MouseEventArgs e)
        {
            if (!canDrag || e.LeftButton != MouseButtonState.Pressed || fileOperation) return;
            var point = e.GetPosition(FilesGrid);
            if (Math.Abs(point.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var paths = SelectedPaths(); if (paths.Length == 0) return;
            canDrag = false;
            var data = new DataObject(DataFormats.FileDrop, PathSafety.TopLevelPaths(paths));
            DragDrop.DoDragDrop(FilesGrid, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        private string DropTarget(DragEventArgs e) => Ancestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item is TreeRow { IsDirectory: true } row ? row.FullPath : rootPath;
        private void Files_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = DragDropEffects.None;
            if (!fileOperation && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            {
                var target = DropTarget(e);
                if (!paths.Any(path => PathSafety.IsSameOrDescendant(target, path)))
                {
                    var move = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey) ||
                        !e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) && paths.All(path => string.Equals(Path.GetPathRoot(path), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase));
                    var wanted = move ? DragDropEffects.Move : DragDropEffects.Copy;
                    e.Effects = e.AllowedEffects.HasFlag(wanted) ? wanted : e.AllowedEffects & DragDropEffects.Copy;
                }
            }
            e.Handled = true;
        }
        private async void Files_Drop(object sender, DragEventArgs e)
        {
            Files_DragOver(sender, e);
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (e.Effects == DragDropEffects.None || paths is null) return;
            var target = DropTarget(e);
            var move = e.Effects == DragDropEffects.Move;
            await FileAction(() => ShellServices.Transfer(paths, target, move, new WindowInteropHelper(this).Handle));
        }
        private void Help_Click(object sender, RoutedEventArgs e) => MessageBox.Show(this,
            "フォルダーは矢印・ダブルクリック・Enter で展開 / 折りたたみます。\n← / → キーでもツリーを操作できます。\n\n.treeignore は、そのファイルのあるフォルダー以下に適用されます。\n*.log、build/、**/cache/、!keep.log などが使えます。\n除外は表示だけに作用し、ファイルを変更しません。\n\nCtrl+L: アドレス  /  Ctrl+F: 展開済み項目の絞り込み\nF5: 更新  /  F2: 名前変更  /  Delete: ごみ箱へ\nCtrl+C / X / V: コピー / 切り取り / 貼り付け\nCtrl+Shift+N: 新規フォルダー\n\n貼り付け・新規フォルダー・ルール編集の対象は、選択フォルダー\n（ファイル選択時はその親、未選択時はルート）です。\nドラッグ: 同じドライブ内では移動、別ドライブへはコピー。\nCtrl+ドラッグ: コピー  /  Shift+ドラッグ: 移動。\n\n標準のシェル拡張メニューが必要な場合は、右クリックから\n「標準エクスプローラーで表示」を選択してください。",
            "Tree Explorer の使い方", MessageBoxButton.OK, MessageBoxImage.Information);
        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (fileOperation) { e.Cancel = true; SetNotice("ファイル操作の完了後に閉じてください。"); return; }
            ready = false; loading.Cancel(); StopWatchers(); refreshTimer.Stop(); filterTimer.Stop();
        }
    }
}
