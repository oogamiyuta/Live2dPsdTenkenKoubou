# THIRD_PARTY_NOTICES

## 外部ライブラリ判断(2026-12-18)

本製品は外部ライブラリを一切同梱・参照していません。PSD/PSB解析はAdobe公開のファイル形式仕様に基づく自前実装(Core/PsdParser.vb)です。NuGetパッケージも使用していないため、Central Package Managementやロックファイルの対象依存はありません。

検討した候補と不採用理由:

- Magick.NET(ImageMagickの.NETラッパー、Apache-2.0): 商用販売は可能だが、ネイティブDLL同梱で配布サイズが大きく、ピクセル描画まで行う本製品には過剰。レイヤー名・フォルダ区切り等のメタデータ取得も本製品の要件にそのまま合わない。
- Aspose.PSD for .NET(商用ライセンス): 有料ライセンス購入が必要で、支出承認なしには採用できない。
- Aspose.PSD FOSS for .NET(MITと案内): 新しく実績・保守継続が未確認のため、販売製品の基盤には採用しない。
- AGPL系のPSD解析ライブラリ: 有料版(非公開・EULA)と両立しないため回避。

自前解析の制限はREADME.md「PSD解析方式と制限」に明記しています(ピクセル内容の判定不可など)。

## その他

- .NET 10 / Windows Forms(Microsoft、MITライセンスのランタイムを別途インストールして使用)
- Inno Setup(インストーラー作成に使用、配布物にはインストーラー生成物のみ含む)
