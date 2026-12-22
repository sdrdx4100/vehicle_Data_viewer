Windows x64 用の単体 EXE と、起動診断ができるフォルダー版 ZIP を配布します。どちらもランタイムとサンプルを同梱しています。配布ファイルは未署名です。

| 同梱ランタイム | 単体 EXE | フォルダー版 |
| --- | --- | --- |
| .NET 8（標準） | VehicleViewer.exe | VehicleViewer-win-x64.zip |
| .NET 10 | VehicleViewer-net10.exe | VehicleViewer-net10-win-x64.zip |

.NET 10 で画面が開かない場合は .NET 8 をお試しください。ZIP は別々のフォルダーにすべて展開し、VehicleViewer.exe を起動します。Diagnose.cmd から起動すると起動段階と終了コードを記録できます。

両版で同梱の MDF 3 / 4 サンプルを含むセルフテストを実行します。Mdf4Net が依存する Microsoft.Bcl.AsyncInterfaces 11.0.1 は .NET 8 をサポート対象に含めていません。MDF 読み込みで問題がある場合は .NET 10 版もお試しください。
