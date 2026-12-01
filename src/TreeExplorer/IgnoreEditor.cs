using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TreeExplorer
{
    internal sealed class IgnoreEditor : Window
    {
        private readonly string path;
        private readonly TextBox editor;
        private readonly string? original;

        public IgnoreEditor(string path)
        {
            this.path = path;
            Title = ".treeignore を編集";
            Width = 700; Height = 540; MinWidth = 500; MinHeight = 350;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.White;
            var panel = new DockPanel { Margin = new Thickness(20) };
            var header = new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(header, Dock.Top); panel.Children.Add(header);
            var hint = new TextBlock { Text = "1 行に 1 ルール。*.log · node_modules/ · **/cache/ · !keep.log\nこのフォルダー以下の表示に適用します。ファイルは削除されません。", Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var save = new Button { Content = "保存して適用", Padding = new Thickness(16, 8, 16, 8) };
            save.Click += Save;
            buttons.Children.Add(save); buttons.Children.Add(new Button { Content = "キャンセル", IsCancel = true });
            DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
            editor = new TextBox { AcceptsReturn = true, AcceptsTab = true, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 14, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            try
            {
                original = File.Exists(path) ? File.ReadAllText(path) : null;
                editor.Text = original ?? "# このフォルダー以下で非表示にする項目\n# node_modules/\n# *.log\n";
            }
            catch (Exception ex) { editor.Text = ex.Message; editor.IsReadOnly = true; save.IsEnabled = false; }
            panel.Children.Add(editor); Content = panel;
            Loaded += (_, eventArgs) => editor.Focus();
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            try
            {
                var current = File.Exists(path) ? File.ReadAllText(path) : null;
                if (current != original && MessageBox.Show(this, "このファイルは別のアプリで変更されています。現在の編集内容で上書きしますか？", "外部での変更", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                File.WriteAllText(path, editor.Text, new UTF8Encoding(false));
                DialogResult = true;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "保存できません", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
