# Mouse Macro Studio の開発手順

Windows x64 向けの C# / WPF アプリです。Windows 11 で .NET Framework 4.8 系のコンパイラを使って検証しました。NuGet、Python、外部サービスは使いません。

## ビルド

リポジトリのルートから PowerShell で実行します。

```powershell
Set-Location .\studio
.\build.ps1
```

成果物は `studio\dist\MouseMacroStudio.exe` です。システムの UI Automation 型ライブラリからビルド時にクライアント宣言を生成し、アイコンや XAML と一緒に EXE に埋め込みます。配布用の `dist\MouseMacroStudio.exe` は検証したファイルをコピーしたものです。ビルドだけでリポジトリ直下の配布用ファイルは変更されません。

## テスト

```powershell
.\build.ps1 -Tests -Preview
.\build\Preview.exe
.\build\Probe.exe .\dist\MouseMacroStudio.exe
```

1. `-Tests` で旧データ変換、ホットキー、保存と復旧、書き出しと読み込み、再生リスト、画像照合、重複候補などのオフラインテストが走ります。再実行は `.\build\Probe.exe --offline` です。
2. `Preview.exe` はサンプルデータで行の複製・削除・移動・取り消しを検証し、通常表示、ダークモード、小さい画面の例を `build\preview-*.png` に出力します。実データを使いません。
3. 最後のテストはロック解除済みのデスクトップで実行します。製品 EXE 内の WinForms 練習画面 A・B とテスト用 WPF アプリ C を別プロセスで起動します。テスト中はこれらの画面を手前に出さずに待ちます。実際のアプリや実ゲームに送信するテストは含みません。

テストは入力文字、ボタンのカウント、動く星の回数、左・右・中クリック、再出現を待つ探索、チェック切替、リスト選択、停止、サイズ違い、同名項目、他処理との競合を照合します。操作後の前面状態の変化は検出用のコールバックで模擬し、再送しないことを検証します。人の入力がなかった回はカーソル座標、前面ウィンドウ、クリップボードの更新番号も前後で比較します。

手で確認する場合は `.\dist\MouseMacroStudio.exe --trial` で初期状態から試せます。保存済みデータは読み書きしません。実際に起動したウィンドウを操作するため、まず練習画面を使ってください。

## 実装の分担

| ファイル | 役割 |
| --- | --- |
| `Model.cs` | マクロと再生リスト、JSON 保存、バックアップ、旧版からの移行 |
| `Studio.cs`, `Editor.cs`, `Dialogs.cs`, `Actions.cs` | 編集、記録、再生、検証、実行履歴の UI |
| `Theme.xaml`, `Welcome.xaml`, `Style.cs`, `Widgets.cs` | 配色、部品、初期画面 |
| `Capture.cs`, `Pointer.cs` | 記録中のマウスフック、ホットキー、入力を受け取らないガイドとポインター |
| `Binding.cs`, `Windows.cs` | 対象の識別、デスクトップと前面の確認、ウィンドウ単位の競合防止、クライアント座標 |
| `Automation.cs` | UIA の Invoke、Toggle、SelectionItem、Value による直接操作 |
| `IconFinder.cs` | 対象のクライアント領域の取得、目印の照合と重複の検出 |
| `Playback.cs` | 再生計画のスナップショット、直前の再確認、待機、停止、結果 |
| `Practice.cs`, `SandboxDemo.cs` | 練習画面とマクロ例 |

再生時は操作先を実行ファイルのパス、クラス、タイトルで照合し、実行中はハンドル、プロセス ID と開始時刻も確認します。UIA は作業スレッドで使用し、自動フォーカスを無効にします。クリックの送信前に対象をもう一度照合します。物理マウスやキー入力へ切り替える経路はありません。画像の探索は同じ倍率を前提にした画素比較です。実行先アプリ固有の結果まで一律には検証できません。
