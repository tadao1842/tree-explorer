# 設計

## ツリー表示

実体は WPF DataGrid とフラットな表示行コレクションです。モデル側には親・子・深さ・展開状態を持ち、展開済みの部分だけを一覧に投影します。名前列のインデントと矢印が階層を表し、その他の列はすべての階層で揃います。

ディレクトリの列挙は展開時にバックグラウンドで実行します。ルート変更や更新では以前の読み込みをキャンセルし、世代番号でも古い結果の反映を防ぎます。再展開時はディスクから再取得します。更新時は展開中のパスと選択パスを復元します。

ソートは同じ親の中で行います。DataGrid 自体に全行をソートさせると親子関係が崩れるため、Sorting イベントでモデルから再投影します。

## 除外ルール

IgnoreRules はイミュータブルなルール列です。ディレクトリを読むときにその場所の `.treeignore` を追加し、子に渡します。兄弟間でルールが混ざりません。

各ルールには基準フォルダー、正規表現、フォルダー専用フラグ、否定フラグを保持します。.NET Framework 4.8 には NonBacktracking がないため、照合時間を 100ms に制限します。時間切れの項目は表示に残して警告を出します。パターンはルートから各階層で評価し、除外した親の中には入りません。

非表示項目の表示は探索時のオプションで、ファイル削除・移動とは独立しています。ステータスの除外数は読み込んだ階層内の直接の除外対象数であり、除外ディレクトリ配下の全ファイル数ではありません。

## Windows 連携

- 関連付け起動: ProcessStartInfo / UseShellExecute
- アイコン: SHGetFileInfo、拡張子単位の上限付きキャッシュ
- プロパティ: ShellExecuteEx の properties verb
- コピー・移動・ごみ箱: IFileOperation の Windows シェルダイアログ（選択全体をキューに登録し、PerformOperations は1回）
- フォルダー選択: Windows の IFileDialog / CLSID_FileOpenDialog（FOS_PICKFOLDERS）。アドレスバー付き標準ダイアログを維持
- クリップボード: FileDrop + Preferred DropEffect
- 変更監視: FileSystemWatcher（非再帰、最大 128 個）

シェルの長時間操作は専用 STA スレッドで実行します。操作中の二重実行・終了は抑止し、完了後は実際のディスク状態を再読込します。キャンセルや部分成功時にも再読込を行います。

複数選択に親フォルダーと子項目が含まれる場合は親だけを操作します。名前変更・新規作成では区切り文字、相対パス移動、Windows の予約名を検証します。転送先が転送元自身またはその配下になる場合は拒否します。

## 一括ファイル操作

`BatchFileOperations` は移動先の包含チェック・同一フォルダーへのコピー名決定を全項目について行ってからシェル操作を生成します。`ShellFileOperation` は項目をキューに登録し、最後に1回だけ実行します。登録途中の失敗なら実行しません。COM オブジェクトは同じ STA 上で解放し、進捗・確認ダイアログにはアプリのウィンドウハンドルを渡します。

[Windows IFileOperation](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-ifileoperation) の進捗・競合 UI を使用します。ごみ箱と取り消し情報のフラグを有効にし、完全削除警告を残します。確認やエラー表示を一律抑止するフラグは使用しません。実行の HRESULT が成功でも `GetAnyOperationsAborted` を確認し、途中キャンセルを成功扱いしません。移動後も転送元が残っている場合はクリップボードを消しません。操作全体の原子性やロールバックはありません。

`TopLevelPaths` はパスを正規化してハッシュ集合に格納し、各項目の祖先だけを調べます。選択項目の総当たり比較を避け、元の選択順序を保ちます。

コアテストには WPF に依存しない `BatchFileOperations.cs` をリンクして実装そのものを検証します。偽のバックエンドで実行回数・重複・登録失敗・キャンセルを検証し、専用 STA 上では一時ファイルを使って実際のシェルによる一括コピー・移動を検証します。ネイティブ削除はキューへの登録と未実行時の破棄までを検証し、ごみ箱への実行や確認 UI は手動確認とします。

## Framework 4.8 の互換処理

- すべてのプロジェクトは従来形式の .NET Framework `.csproj` です。`TargetFrameworkVersion=v4.8`、`LangVersion=8.0` を共通指定し、Visual Studio 2019 16.11 の MSBuild / C# コンパイラーでビルドします。実行時は Framework CLR v4 を使用します。
- `.slnx` と SDK 形式を `.sln` / 従来形式に変更し、`global.json`、暗黙の using、record の互換マーカーを廃止しました。モデルは読み取り専用プロパティと通常のコンストラクターを持つクラスです。
- 旧 SDK の NuGet / WPF 中間生成物と混ざらないよう、中間出力は `obj/vs2019/`、実行ファイルは従来と同じ `bin/<Configuration>/net48/` に出力します。
- `PathUtilities.GetRelativePath` はドライブ・UNC 共有の境界、大文字小文字、親相対パスを処理します。URI 化を避け、`#`・`%`・日本語をそのまま保持します。
- 新しい API の文字列スライス、非ジェネリック TaskCompletionSource、ProcessStartInfo.ArgumentList などを Framework 対応の呼び出しに置き換えています。
- `App.config` はランタイムを4.8に指定し、[長いパスの互換スイッチ](https://learn.microsoft.com/en-us/dotnet/framework/configure-apps/file-schema/runtime/appcontextswitchoverrides-element)を設定します。ネイティブシェル側のパス制限は別途存在します。
- フォルダー選択には [Common Item Dialog](https://learn.microsoft.com/en-us/windows/win32/shell/common-file-dialog) を使用します。COM オブジェクトは作成側が解放し、キャンセルはエラー扱いにしません。

## 開発上の留意点

- テストは通常のコンソールアプリです。`dotnet test` ではなく README のビルド後 EXE 実行手順を使ってください。
- NuGet.Config はパッケージソースを空にしています。Visual Studio の .NET Framework 4.8 SDK / Targeting Pack の参照アセンブリを使用します。パッケージ復元や .NET SDK は不要です。
- 新しいソースや XAML を追加したときは、従来形式の `.csproj` の Compile / Page / Resource 項目にも追加してください。Visual Studio の「項目の追加」はこれを自動で行います。
- `build/Package.proj` は MSBuild でアプリをビルドし、必要なファイルを配布フォルダーへコピーして ZIP 化します。
- UI と Windows シェル操作は別途手動確認が必要です。`docs/manual-test.md` を使います。
