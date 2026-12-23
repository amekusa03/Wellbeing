# Wellbeing

Ubuntu（GNOME）の「ウェルビーイング」設定に着想を得た、**Windows 向けのデジタルウェルビーイング・デスクトップアプリ**です。  
PC の利用時間をローカルに記録し、1日の上限管理・画面のグレースケール化・運動休憩や目の休憩リマインダーで、無理のない作業習慣をサポートします。

---

## ダウンロード（Windows 向け実行ファイル）

.NET ランタイムの事前インストールは不要です（自己完結型の単一実行ファイルとして配布しています）。

1. **[Releases ページ（最新版）](https://github.com/amekusa03/Wellbeing/releases/latest)** を開く
2. Assets から **`Wellbeing.exe`**（または **`Wellbeing-win-x64.zip`**）をダウンロード
3. `Wellbeing.exe` をダブルクリックして起動

> [!NOTE]
> 初回起動時に Windows Defender SmartScreen の警告（「Windows によって PC が保護されました」）が表示された場合は、**「詳細情報」→「実行」** をクリックして起動してください。

### 動作環境
- Windows 10 / Windows 11（64bit / x64）

---

## 主な機能

### 1. スクリーンタイム計測と週間履歴グラフ
- アプリ起動中のアクティブな PC 操作時間を自動計測（2分以上無操作の場合はアイドルとして一時停止）。
- 月曜〜日曜の **週間棒グラフ**、**1日平均・週合計**、**前週 / 次週 / 今週の切り替え** に対応。
- サイドバーから **記録の ON/OFF**、**履歴の自動保持期間（30 / 90 / 180 / 365 日間）**、**履歴の全クリア** が可能。

### 2. 1日のスクリーンタイム上限と通知
- 1日の利用上限を **1時間〜12時間（30分刻み）** で設定・ON/OFF 可能。
- ダッシュボードの進捗バーおよび週間グラフ上の **上限ライン（破線）** に反映。
- 上限到達時に 1日1回のみ通知を表示。

### 3. 上限到達時の画面グレースケール化
- 1日の上限に達した際に、Windows の Magnification API を用いて画面全体を自動で白黒表示に切り替え。
- 翌日への切り替わり・設定 OFF・アプリ終了時に自動で元のカラー表示へ復元。
- サイドバーの **「グレースケールをテスト」** や、適用中の **「今日は一時解除」** にも対応。

### 4. 運動・休憩リマインダー（Movement Reminders）
- ON/OFF トグルおよびプリセット（25分ごとに5分 / 30分ごとに5分 / 45分ごとに5分 / 50分ごとに5分 / 60分ごとに10分）＋カスタム設定（間隔 10〜120分・休憩 1〜30分）に対応。
- 通知から **「休憩する」「後で通知 (5分)」「スキップ」** を選択可能。

### 5. 目の休憩リマインダー（Eyesight Reminders）
- 運動休憩とは独立して ON/OFF 可能（20-20-20 ルール等に対応）。
- 15 / 20 / 30 分ごとのリマインドと、**20秒 / 30秒のカウントダウン** を案内。

### 6. サウンド通知・非ブロッキング通知・タスクトレイ常駐
- フォーカスを奪わない右下の **非ブロッキング・トースト通知** を採用。
- 休憩の開始・終了時および上限到達時の **通知音 ON/OFF** に対応。
- ウィンドウの「×」ボタンで閉じても **タスクトレイに常駐** して計測・リマインダーを継続。
  - トレイアイコンの **ダブルクリック**：ダッシュボードを再表示
  - トレイアイコンの **右クリック**：ダッシュボード表示 / 運動休憩 / 目の休憩 / グレースケール一時解除 / **終了**

---

## プライバシーとデータ保存先

利用履歴や設定はすべてお使いの PC 内にのみ保存され、外部サーバーへの送信は一切行いません。

- 保存先: `%LOCALAPPDATA%\Wellbeing\activity.json`

---

## 開発者向け（ソースからのビルド）

### 必要環境
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（Windows デスクトップ開発）
- Visual Studio または `dotnet` CLI

### ビルド・実行
```powershell
dotnet build Wellbeing/Wellbeing.csproj
dotnet run --project Wellbeing/Wellbeing.csproj
```

### 単一実行ファイル（`.exe`）の生成
```powershell
dotnet publish Wellbeing/Wellbeing.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true
```

### 新しいリリースの公開方法
`v*` 形式の Git タグをプッシュすると、GitHub Actions（`.github/workflows/release.yml`）が自動で Windows 向け実行ファイルをビルドし、GitHub Releases に公開します。

```bash
git tag v1.0.0
git push origin v1.0.0
```
