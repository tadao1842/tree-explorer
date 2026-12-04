# Tree Explorer — .NET Framework 4.8

Windows の詳細表示を、**フォルダーとファイルが一体になった折りたたみツリー**として使うファイルマネージャーです。フォルダーを開くたびに一覧を切り替える代わりに、複数の階層を同じ一覧で展開できます。

`.treeignore` に gitignore 風のルールを書くことで、生成物やログなどを表示から除外できます。除外してもディスク上のファイルは変更されません。

この `feature/net48` ブランチは、WPF / **.NET Framework 4.8** 版です。`main` の .NET 10 版と同じツリー表示・除外ルール・基本ファイル操作を引き継いでいます。外部 NuGet パッケージは使用していません。

## 起動

**実行環境:** Windows 10 / 11 と .NET Framework 4.8（4.8.1 も可）。実行する PC に .NET 10 Desktop Runtime / SDK は不要です。

**開発環境:** Visual Studio 2019 **16.11** と「.NET デスクトップ開発」ワークロード、.NET Framework 4.8 SDK / Targeting Pack。Git はテストに使用します。ビルドにも .NET 10 SDK は不要です。

1. Visual Studio Installer で上記のワークロードと4.8開発ツールを有効にします。
2. `TreeExplorer.sln` を Visual Studio 2019 で開きます。
3. `TreeExplorer` をスタートアッププロジェクトにして、`Debug` または `Release` / `Any CPU` を選びます。
4. 「ビルド → ソリューションのビルド」、または F5 で実行します。

コマンドでビルドする場合は、**Developer PowerShell for VS 2019** を開き、リポジトリのルートで実行します。

```powershell
msbuild TreeExplorer.sln /t:Rebuild /p:Configuration=Release /m
& .\src\TreeExplorer\bin\Release\net48\TreeExplorer.exe .\examples\demo
```

任意のフォルダーを引数として渡せます。省略時はユーザーフォルダーを表示します。

```powershell
& .\src\TreeExplorer\bin\Release\net48\TreeExplorer.exe "C:\Projects"
```

ビルド済みの `src\TreeExplorer\bin\Release\net48\TreeExplorer.exe` をダブルクリックしても起動できます。標準エクスプローラーのアイコンは EXE に埋め込まれています。

## 複数項目の操作

Ctrl / Shift で複数選択し、Ctrl+X → 貼り付け先で Ctrl+V、またはドラッグでまとめて移動できます。Delete は選択全体をごみ箱へ送ります。コピー・移動・削除は選択全体を Windows シェルの1回の処理にまとめ、共通の進捗表示・競合確認を使用します。親フォルダーと子項目の同時選択は親だけを処理します。

キャンセル後も一覧を再読込します。移動が途中まで完了した場合やスキップした項目がある場合は、切り取り情報を保持します。処理はトランザクションではないため、完了した移動・削除はキャンセルで巻き戻りません。ごみ箱へ送れない場合の Windows の警告は維持します。

## 操作

- フォルダーの矢印、ダブルクリック、Enter で展開・折りたたみ。ファイルはダブルクリックまたは Enter で Windows の関連付けに従って開きます。
- 名前・更新日時・種類・サイズの列を表示。列のソートは各階層の兄弟項目に適用し、フォルダーを先に並べます。
- アドレスバー、戻る・進む・上へ、クイックアクセス、フォルダー選択で表示ルートを変更できます。
- Ctrl / Shift による複数選択、コピー、切り取り、貼り付け、名前変更、新規フォルダー、ごみ箱への移動に対応します。
- 標準エクスプローラーとのファイルのコピー・貼り付け、およびファイルパス形式のドラッグ＆ドロップに対応します。同じドライブ内は移動、別ドライブはコピー。Ctrl でコピー、Shift で移動を指定できます。
- 貼り付け・新規フォルダー・`.treeignore` 編集の対象は選択フォルダーです。ファイル選択時はその親、未選択時は表示ルートになります。ドラッグ先がフォルダー行でなければ表示ルートが対象です。
- 「除外項目を表示」で `.treeignore` の対象を薄く表示。「隠し項目」は Windows の Hidden / System 属性を持つ項目の表示を切り替えます。
- 右クリックから Windows 標準のプロパティを開いたり、標準エクスプローラーで項目を表示したりできます。
- 変更監視によって開いている階層を更新します。F5 による手動更新も可能です。

| キー | 操作 |
| --- | --- |
| → / ← | 展開・子項目へ / 折りたたみ・親項目へ |
| Enter | フォルダーを展開 / ファイルを開く |
| Ctrl+L | アドレスバー |
| Ctrl+F | 展開済みの項目を名前で絞り込む |
| Alt+← / Alt+→ / Alt+↑ | 戻る / 進む / 親フォルダーをルートにする |
| Ctrl+C / Ctrl+X / Ctrl+V | コピー / 切り取り / 貼り付け |
| Ctrl+Shift+N | 新規フォルダー |
| F2 | 名前変更 |
| Delete | ごみ箱へ移動（確認あり） |
| Alt+Enter | プロパティ |
| F5 | 更新 |

## `.treeignore`

```gitignore
# 生成物・依存関係・ログを隠す
node_modules/
build/
*.log

# 特定のログは表示する
!important.log

# この .treeignore と同じ階層だけを対象にする
/local-settings.json

# 任意の深さにある cache フォルダーを隠す
**/cache/
```

表示ルートから下にある各 `.treeignore` を読み込みます。下位フォルダーのルールは親のルールに追加され、後の一致が優先されます。表示ルートより上の `.treeignore`、`.gitignore`、Git のグローバル設定は読みません。

| 書き方 | 意味 |
| --- | --- |
| `# comment` | コメント |
| `*.log` | 各階層の一致するファイル・フォルダー |
| `build/` | 同名のフォルダーだけ |
| `/build/` | ルールのある階層の同名フォルダーだけ |
| `src/generated/` | ルールのあるフォルダーからの相対パス |
| `**/cache/` | 任意の深さの cache フォルダー |
| `a/**/b` | a と b の間に 0 個以上の階層 |
| `?`, `[abc]`, `[0-9]`, `[!a]` | 1 文字・文字集合・範囲・否定集合 |
| `!important.log` | 前の除外を取り消す |
| `\#name`, `\!name`, `file\[1\].txt` | 特殊文字を文字どおりに扱う |

除外されたフォルダーは探索しないため、その中のファイルだけを `!` で復活させることはできません。親フォルダーも表示対象にしてください。この挙動は [Git の gitignore 仕様](https://git-scm.com/docs/gitignore) に合わせています。

Windows 向けに大文字・小文字を区別しません。パス区切りには `/` を使い、`\` はエスケープに使います。POSIX 文字クラス（`[[:digit:]]` など）は未対応です。Git の完全な互換実装を意図するものではありません。

アプリ内のエディターでルールを保存すると即座に再適用されます。右クリックの「この項目を .treeignore に追加」は、選択項目の親に、その項目だけを対象とするルールを追記します。

4.8 版では正規表現の照合に 100ms の上限を設けています。複雑なルールで上限を超えた項目は非表示にせず、警告とともに表示します。

## サンプル

`examples/demo` を開くと、次の挙動を確認できます。

1. `docs` と `src` を同時に展開できます。
2. `build` と `debug.log` は非表示です。
3. `important.log` は `!` により表示されます。
4. `docs/draft-plan.txt` は `docs/.treeignore` により非表示です。
5. 「除外項目を表示」をオンにすると、除外された項目も確認できます。

## テストと配布用ビルド

以下も Developer PowerShell for VS 2019 で実行します。NuGet パッケージの復元は不要です。

```powershell
# ビルド
msbuild TreeExplorer.sln /t:Rebuild /p:Configuration=Release /m

# Framework CLR 上で実行するコアテスト
& .\tests\TreeExplorer.Core.Tests\bin\Release\net48\TreeExplorer.Core.Tests.exe

# ウィンドウを開かずに実際の WPF 画面・ツリーモデルを検証
& .\tests\TreeExplorer.Desktop.Tests\bin\Release\net48\TreeExplorer.Desktop.Tests.exe artifacts/net48-preview.png

# 配布フォルダーと ZIP を生成（アプリのビルドも実行）
msbuild build/Package.proj /p:Configuration=Release
```

`exe` だけでなく、次の 3 ファイルを同じフォルダーに置いてください。`.pdb` はデバッグ用で、通常の実行には不要です。

```text
TreeExplorer.exe
TreeExplorer.exe.config
TreeExplorer.Core.dll
```

Any CPU ビルドで、64bit Windows では64bitプロセスとして動作します。配布先には .NET Framework 4.8 以上が必要です。Framework ランタイムの同梱は行いません。`.NET 10` 版と出力フォルダー・ZIP名を分けてあります。

テストはルール照合、階層スコープ、実フォルダーの読み込み、隠し属性、キャンセル、パスの包含判定、ファイル名の検証を対象にします。一般的なパターンは一時リポジトリを作り `git check-ignore` と照合します。テスト用ファイルは OS の一時フォルダーに残し、診断に利用できます。

4.8 版では相対パスの互換処理・照合タイムアウトのテストを追加しました。デスクトップテストは Framework CLR とターゲットを検証し、標準フォルダーダイアログの初期設定、実際の WPF モデルの展開・絞り込み・更新・除外表示、画面のオフスクリーン描画を確認します。ユーザーによるクリック操作やシェルのコピー・削除ダイアログは別途手動確認が必要です。

GitHub Actions の Windows ワークフローを同梱しています。GitHub に登録後、push / pull request ごとにビルド、テスト、配布フォルダーの生成を実行します。

GitHub の `windows-2019` イメージは[提供終了](https://github.blog/changelog/2025-04-15-upcoming-breaking-changes-and-releases-for-github-actions/)のため、通常の CI は `windows-2022` の MSBuild と、検証用に取得する VS2019 世代の Roslyn 3.11 コンパイラーで実行します。開発用プロジェクトに追加パッケージは必要ありません。VS2019本体でのCIは、ラベル `vs2019` を付けた Windows x64 の self-hosted runner を用意し、手動ワークフロー `Visual Studio 2019 native build` を実行できます。

## 構成

```text
src/TreeExplorer.Core/        .treeignore・ディレクトリ読み込み・パス検証
src/TreeExplorer/             WPF UI・ツリー状態・Windows シェルとの連携
tests/TreeExplorer.Core.Tests/ 外部パッケージ不要の自動テスト
tests/TreeExplorer.Desktop.Tests/ WPF・Windows ダイアログの統合テスト
TreeExplorer.sln             Visual Studio 2019 ソリューション
build/                      共通アセンブリ情報・配布用 MSBuild ターゲット
examples/demo/               表示・除外の確認用サンプル
docs/                       設計・手動確認項目
.github/workflows/          Windows CI
```

## 現時点の範囲

通常のファイルシステムを対象にしています。Windows 標準エクスプローラーの全機能を実装したものではありません。

- 標準のシェル拡張右クリックメニュー、クイックアクセスのピン留め、タブ、プレビュー、サムネイル、ZIP 内閲覧、ライブラリや「PC」の仮想フォルダーは未対応です。
- 絞り込み対象は現在展開されている一覧です。ディスク全体の再帰検索や Windows Search との連携はありません。
- ジャンクション・シンボリックリンクは循環を避けるためインライン展開しません。「ここをルートにする」で明示的に開けます。
- 自動監視は最大 128 フォルダーです。ネットワークドライブなどで通知を取得できないときは F5 で更新します。
- アプリ内の操作取り消し（Ctrl+Z）、永続的な表示設定の保存、完全削除のショートカットは未実装です。
- 名前・列幅などの外観は標準エクスプローラーに寄せていますが、独立した WPF アプリです。OS の既定ファイルマネージャー登録やレジストリ変更は行いません。

## GitHub に登録するとき

この版は `feature/net48` ブランチです。`main` には元の .NET 10 版を残しています。GitHub で空のリポジトリを作成し、その URL を指定してください。

```powershell
git remote add origin https://github.com/YOUR_ACCOUNT/YOUR_REPOSITORY.git
git push -u origin feature/net48
```

リモート URL は未設定です。公開ライセンスも未指定なので、公開して第三者の再利用を許可する場合は、方針に合う LICENSE を追加してください。
