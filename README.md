# Tree Explorer

Windows の詳細表示を、**フォルダーとファイルが一体になった折りたたみツリー**として使うファイルマネージャーです。フォルダーを開くたびに一覧を切り替える代わりに、複数の階層を同じ一覧で展開できます。

`.treeignore` に gitignore 風のルールを書くことで、生成物やログなどを表示から除外できます。除外してもディスク上のファイルは変更されません。

現在は Windows 向けの初期実装です。WPF / .NET 10 製で、外部 NuGet パッケージは使用していません。

## 起動

必要な環境: Windows 10 / 11、.NET 10 SDK、Git（テストで使用）。

リポジトリのルートで実行します。

```powershell
dotnet build TreeExplorer.slnx -c Release -m:1
dotnet run --project src/TreeExplorer -c Release -- .\examples\demo
```

任意のフォルダーを引数として渡せます。省略時はユーザーフォルダーを表示します。

```powershell
dotnet run --project src/TreeExplorer -c Release -- "C:\Projects"
```

ビルド済みの `src\TreeExplorer\bin\Release\net10.0-windows\TreeExplorer.exe` からも起動できます。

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

## サンプル

`examples/demo` を開くと、次の挙動を確認できます。

1. `docs` と `src` を同時に展開できます。
2. `build` と `debug.log` は非表示です。
3. `important.log` は `!` により表示されます。
4. `docs/draft-plan.txt` は `docs/.treeignore` により非表示です。
5. 「除外項目を表示」をオンにすると、除外された項目も確認できます。

## テストと配布用ビルド

```powershell
# 例外で失敗する依存パッケージ不要のコンソールテスト
dotnet run --project tests/TreeExplorer.Core.Tests -c Release

# .NET 10 Desktop Runtime がある Windows 向けのフォルダー出力
dotnet publish src/TreeExplorer -c Release --self-contained false -o artifacts/TreeExplorer

# フォルダー全体を ZIP 化
Compress-Archive -Path artifacts/TreeExplorer/* -DestinationPath artifacts/TreeExplorer-win-x64.zip -Force
```

`exe` だけでなく、出力フォルダー全体を配布してください。上記は Windows x64 の開発環境からの出力を想定しています。ランタイム同梱版やインストーラーはまだ用意していません。

テストはルール照合、階層スコープ、実フォルダーの読み込み、隠し属性、キャンセル、パスの包含判定、ファイル名の検証を対象にします。一般的なパターンは一時リポジトリを作り `git check-ignore` と照合します。テスト用ファイルは OS の一時フォルダーに残し、診断に利用できます。

GitHub Actions の Windows ワークフローを同梱しています。GitHub に登録後、push / pull request ごとにビルド、テスト、配布フォルダーの生成を実行します。

## 構成

```text
src/TreeExplorer.Core/        .treeignore・ディレクトリ読み込み・パス検証
src/TreeExplorer/             WPF UI・ツリー状態・Windows シェルとの連携
tests/TreeExplorer.Core.Tests/ 外部パッケージ不要の自動テスト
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

ローカルリポジトリの `main` ブランチを使います。GitHub で空のリポジトリを作成し、その URL を指定してください。

```powershell
git remote add origin https://github.com/YOUR_ACCOUNT/YOUR_REPOSITORY.git
git push -u origin main
```

リモート URL は未設定です。公開ライセンスも未指定なので、公開して第三者の再利用を許可する場合は、方針に合う LICENSE を追加してください。
