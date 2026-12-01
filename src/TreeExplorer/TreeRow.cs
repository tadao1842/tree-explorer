using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using TreeExplorer.Core;

namespace TreeExplorer
{
    public sealed class TreeRow : INotifyPropertyChanged
    {
        public TreeRow(Entry entry, TreeRow? parent, int depth, IgnoreRules inherited)
        {
            Entry = entry; Parent = parent; Depth = depth; Inherited = inherited; ChildRules = inherited;
        }
        public Entry Entry { get; }
        public string FullPath => Entry.FullPath;
        public string Name => Entry.Name;
        public bool IsDirectory => Entry.IsDirectory;
        public bool CanExpand => IsDirectory && !Entry.IsLink;
        public bool IsIgnored => Entry.IsIgnored || Parent?.IsIgnored == true;
        public double TextOpacity => IsIgnored || Entry.IsHidden ? 0.5 : 1;
        public TreeRow? Parent { get; }
        public int Depth { get; }
        public Thickness Indent => new Thickness(Depth * 20, 0, 0, 0);
        public IgnoreRules Inherited { get; }
        public IgnoreRules ChildRules { get; set; }
        public List<TreeRow> Children { get; } = new List<TreeRow>();
        public bool Loaded { get; set; }
        public int IgnoredCount { get; set; }
        public string? Warning { get; set; }
        public string Details => FullPath + (Entry.IsLink ? "\nリンク先は「ここをルートにする」で開けます。" : "") +
            (IsIgnored ? "\n.treeignore により除外される項目" : "") + (Warning is null ? "" : "\n" + Warning);
        public string Kind => Entry.IsLink ? "リンク / ジャンクション" : IsDirectory ? "ファイル フォルダー" :
            Path.GetExtension(Name).Length > 0 ? Path.GetExtension(Name).Substring(1).ToUpperInvariant() + " ファイル" : "ファイル";
        public string ModifiedText => Entry.Modified.ToString("yyyy/MM/dd  HH:mm");
        public string SizeText => IsDirectory ? "" : Entry.Size < 1024 ? $"{Entry.Size:N0} B" :
            Entry.Size < 1024 * 1024 ? $"{Math.Ceiling(Entry.Size / 1024d):N0} KB" : $"{Entry.Size / (1024d * 1024):N1} MB";
        public ImageSource? Icon => ShellIcons.Get(FullPath, IsDirectory);
        private bool expanded;
        public bool IsExpanded
        {
            get => expanded;
            set { expanded = value; Notify(); Notify(nameof(ExpandGlyph)); }
        }
        private bool loading;
        public bool IsLoading
        {
            get => loading;
            set { loading = value; Notify(nameof(ExpandGlyph)); }
        }
        public string ExpandGlyph => !CanExpand ? "" : IsLoading ? "\uE712" : IsExpanded ? "\uE70D" : "\uE76C";
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Notify([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
