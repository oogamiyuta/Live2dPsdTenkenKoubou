Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.RegularExpressions

' 無料版の基本点検: レイヤー数・重複レイヤー名・空レイヤー・非表示レイヤー・命名規則の基本。
' 詳細点検(クリッピング/ブレンドモード・左右命名・必須パーツ候補・フォルダ構造)は有料版のみ。
Public Module BasicChecker

    Public Function Check(doc As PsdDocument, Optional options As BasicCheckOptions = Nothing) As CheckReport
        If options Is Nothing Then options = New BasicCheckOptions()
        Dim report As New CheckReport With {.Document = doc}
        report.Items.Add(CheckFormat(doc))
        report.Items.Add(CheckLayerCount(doc, options))
        report.Items.Add(CheckDuplicateNames(doc, options))
        report.Items.Add(CheckEmptyLayers(doc))
        report.Items.Add(CheckHiddenLayers(doc, options))
        report.Items.Add(CheckNaming(doc, options))
        If doc.ParseWarnings.Count > 0 Then
            report.Items.Add(New CheckItem("読み取り", "読み取り時の注意", CheckStatus.Warn,
                String.Join(" / ", doc.ParseWarnings),
                "PSDを保存し直してから、もう一度点検してください。直らない場合はファイルが壊れている可能性があります。"))
        End If
        Return report
    End Function

    Private Function CheckFormat(doc As PsdDocument) As CheckItem
        Dim problems As New List(Of String)()
        Dim status = CheckStatus.Ok
        If doc.ColorMode <> 3 Then
            problems.Add("カラーモードがRGBではありません(" & doc.ColorModeName & ")")
            status = CheckStatus.Error
        End If
        If doc.Depth <> 8 Then
            problems.Add("ビット深度が8bitではありません(" & doc.Depth.ToString() & "bit)")
            If status = CheckStatus.Ok Then status = CheckStatus.Warn
        End If
        If doc.Width < 500 OrElse doc.Height < 500 Then
            problems.Add("キャンバスが小さめです(" & doc.Width.ToString() & "x" & doc.Height.ToString() & ")")
            If status = CheckStatus.Ok Then status = CheckStatus.Warn
        End If
        Dim dpiText = If(doc.HorizontalDpi.HasValue, " / " & Math.Round(doc.HorizontalDpi.Value).ToString() & "dpi", "")
        Dim detail = If(doc.IsPsb, "PSB", "PSD") & " " & doc.Width.ToString() & "x" & doc.Height.ToString() &
                     " / " & doc.ColorModeName & " / " & doc.Depth.ToString() & "bit" & dpiText
        If problems.Count > 0 Then detail &= "。" & String.Join("、", problems)
        Dim fix = If(status = CheckStatus.Ok,
                     "このままで問題ありません。Live2D Cubismへの取り込みはRGB・8bitが基本です。",
                     "Photoshop等でRGBカラー・8bit/チャンネルに変換して保存し直してください。キャンバスはモデルの用途に合わせて大きめが安全です。")
        Return New CheckItem("ファイル形式", "形式・キャンバス", status, detail, fix)
    End Function

    Private Function CheckLayerCount(doc As PsdDocument, options As BasicCheckOptions) As CheckItem
        Dim real = doc.RealLayers.Count
        Dim folders = doc.Folders.Count
        Dim detail = "レイヤー " & real.ToString() & "枚 / フォルダ " & folders.ToString() & "個"
        Dim status = CheckStatus.Ok
        Dim fix = "このままで問題ありません。"
        If real = 0 Then
            status = CheckStatus.Error
            detail &= "。レイヤーがありません(統合済みの可能性があります)"
            fix = "レイヤーを分けた状態のPSDを用意してください。統合済みPSDはLive2Dでパーツ分けできません。"
        ElseIf real = 1 Then
            status = CheckStatus.Warn
            detail &= "。レイヤーが1枚だけです"
            fix = "パーツ分け前の統合PSDではないか確認してください。Live2D用は目・口・髪などを分けるのが基本です。"
        ElseIf real > options.MaxLayersError Then
            status = CheckStatus.Error
            detail &= "。レイヤー数が多すぎます(目安 " & options.MaxLayersError.ToString() & "枚以下)"
            fix = "不要なレイヤーを削除・統合し、パーツ単位に整理してください。数が多いと取り込みや管理が重くなります。"
        ElseIf real > options.MaxLayersWarn Then
            status = CheckStatus.Warn
            detail &= "。レイヤー数が多めです(目安 " & options.MaxLayersWarn.ToString() & "枚以下)"
            fix = "統合できるレイヤーがないか確認してください。意図した数なら問題ありません。"
        End If
        Return New CheckItem("レイヤー数", "レイヤー数", status, detail, fix)
    End Function

    Private Function CheckDuplicateNames(doc As PsdDocument, options As BasicCheckOptions) As CheckItem
        Dim groups = doc.NamedLayers.
            GroupBy(Function(l) l.Name.Trim(), StringComparer.OrdinalIgnoreCase).
            Where(Function(g) g.Count() > 1).
            OrderByDescending(Function(g) g.Count()).
            ToList()
        If groups.Count = 0 Then
            Return New CheckItem("重複名", "重複レイヤー名", CheckStatus.Ok,
                "重複するレイヤー名はありません。",
                "このままで問題ありません。名前が一意だと取り込み後のパーツ特定が楽になります。")
        End If
        Dim listed = groups.Take(10).Select(Function(g) "「" & g.Key & "」x" & g.Count().ToString())
        Dim detail = "重複が " & groups.Count.ToString() & "種類あります: " & String.Join("、", listed)
        If groups.Count > 10 Then detail &= " ほか"
        Dim status = If(options.DuplicateIsError, CheckStatus.Error, CheckStatus.Warn)
        Return New CheckItem("重複名", "重複レイヤー名", status, detail,
            "重複しているレイヤー・フォルダの名前を、部位が分かる一意の名前に変えてください(例: 目_L、目_R)。")
    End Function

    Private Function CheckEmptyLayers(doc As PsdDocument) As CheckItem
        Dim empties = doc.RealLayers.Where(Function(l) l.IsEmptyCandidate).ToList()
        If empties.Count = 0 Then
            Return New CheckItem("空レイヤー", "空レイヤー候補", CheckStatus.Ok,
                "空レイヤーの候補はありません。",
                "このままで問題ありません。")
        End If
        Dim adjustmentOnly = empties.All(Function(l) l.HasAdjustmentKey)
        Dim listed = empties.Take(10).Select(Function(l) "「" & l.Name & "」")
        Dim detail = "空レイヤーの候補が " & empties.Count.ToString() & "枚あります: " & String.Join("、", listed)
        If empties.Count > 10 Then detail &= " ほか"
        detail &= "。範囲が無い、または描画データが無いレイヤーです(ピクセル内容までは判定していません)"
        Dim status = If(adjustmentOnly, CheckStatus.Warn, CheckStatus.Error)
        Return New CheckItem("空レイヤー", "空レイヤー候補", status, detail,
            "不要なら削除してください。調整レイヤー等で意図したものなら、取り込み時にどう扱うか決めておくと安全です。")
    End Function

    Private Function CheckHiddenLayers(doc As PsdDocument, options As BasicCheckOptions) As CheckItem
        Dim hidden = doc.NamedLayers.Where(Function(l) Not l.IsVisible).ToList()
        Dim transparent = doc.RealLayers.Where(Function(l) l.IsVisible AndAlso l.Opacity = 0).ToList()
        If hidden.Count = 0 AndAlso transparent.Count = 0 Then
            Return New CheckItem("非表示", "非表示レイヤー", CheckStatus.Ok,
                "非表示レイヤーはありません。",
                "このままで問題ありません。")
        End If
        Dim parts As New List(Of String)()
        If hidden.Count > 0 Then
            parts.Add("非表示が " & hidden.Count.ToString() & "件: " &
                      String.Join("、", hidden.Take(10).Select(Function(l) "「" & l.Name & "」")))
        End If
        If transparent.Count > 0 Then
            parts.Add("不透明度0%が " & transparent.Count.ToString() & "件: " &
                      String.Join("、", transparent.Take(10).Select(Function(l) "「" & l.Name & "」")))
        End If
        Dim status = If(options.HiddenIsError, CheckStatus.Error, CheckStatus.Warn)
        Return New CheckItem("非表示", "非表示レイヤー", status, String.Join("。", parts),
            "下書き・差分など納品に不要なものは削除し、必要なものは表示に戻してください。意図して隠す場合は納品先と取り決めておくと安全です。")
    End Function

    Private ReadOnly DefaultNamePattern As New Regex(
        "^(レイヤー|Layer|グループ|Group|背景|Background)\s*\d*$|^(レイヤー|Layer|背景|Background)\s*\d*\s*(のコピー| copy)$|^コピー$|^copy$",
        RegexOptions.IgnoreCase)

    Private Function CheckNaming(doc As PsdDocument, options As BasicCheckOptions) As CheckItem
        Dim errors As New List(Of String)()
        Dim warns As New List(Of String)()
        Dim forbidden = New Char() {"/"c, "\"c, ":"c, "*"c, "?"c, """"c, "<"c, ">"c, "|"c}
        For Each layer In doc.NamedLayers
            Dim name = layer.Name
            If String.IsNullOrWhiteSpace(name) Then
                errors.Add("名前が空のレイヤーがあります")
                Continue For
            End If
            If name.IndexOfAny(forbidden) >= 0 Then
                errors.Add("「" & name & "」にファイル名に使えない記号が含まれます")
            End If
            If name <> name.Trim() Then
                warns.Add("「" & name & "」の前後に空白があります")
            End If
            If DefaultNamePattern.IsMatch(name.Trim()) Then
                warns.Add("「" & name & "」は既定名のままです")
            End If
            If name.Length > options.MaxNameLength Then
                warns.Add("「" & name & "」が長すぎます(" & name.Length.ToString() & "文字)")
            End If
            If options.NamingStrict AndAlso name.Contains(" ") Then
                warns.Add("「" & name & "」に半角スペースが含まれます")
            End If
            If options.NamingStrict AndAlso name.Any(Function(c) AscW(c) >= &HFF01 AndAlso AscW(c) <= &HFF5E) Then
                warns.Add("「" & name & "」に全角英数字・記号が含まれます")
            End If
        Next
        If errors.Count = 0 AndAlso warns.Count = 0 Then
            Return New CheckItem("命名", "命名規則(基本)", CheckStatus.Ok,
                "名前の付け方に基本的な問題はありません。",
                "このままで問題ありません。部位が分かる名前だと、モデリング側の作業が速くなります。")
        End If
        Dim all = errors.Concat(warns).Distinct().ToList()
        Dim detail = String.Join("。", all.Take(12))
        If all.Count > 12 Then detail &= "。ほか " & (all.Count - 12).ToString() & "件"
        Dim status = If(errors.Count > 0, CheckStatus.Error, CheckStatus.Warn)
        Return New CheckItem("命名", "命名規則(基本)", status, detail,
            "既定名(レイヤー 1等)は部位名に変え、前後の空白と使えない記号を除いてください。左右は目_L / 目_Rのようにそろえると分かりやすくなります。")
    End Function
End Module

Public Module ReportText
    Public Function FormatReport(report As CheckReport, Optional includePath As Boolean = False) As String
        Dim lines As New List(Of String)()
        Dim doc = report.Document
        lines.Add("Live2D用PSD点検工房 点検レポート")
        lines.Add("プリセット: " & report.PresetName)
        If doc IsNot Nothing Then
            lines.Add("ファイル: " & If(includePath, doc.FilePath, doc.FileName))
            lines.Add("形式: " & If(doc.IsPsb, "PSB", "PSD") & " " & doc.Width.ToString() & "x" & doc.Height.ToString() &
                      " / " & doc.ColorModeName & " / " & doc.Depth.ToString() & "bit / レイヤー " &
                      doc.RealLayers.Count.ToString() & "枚 / フォルダ " & doc.Folders.Count.ToString() & "個")
        End If
        lines.Add(report.SummaryText())
        lines.Add("")
        For Each item In report.Items
            lines.Add(item.Symbol & " [" & item.Category & "] " & item.Title)
            lines.Add("  " & item.Detail)
            lines.Add("  直し方: " & item.Fix)
        Next
        lines.Add("")
        lines.Add("※レイヤー情報だけを読み取って点検しています。ピクセル内容(塗り残し・線の乱れ等)は判定できません。元ファイルは変更していません。")
        Return String.Join(Environment.NewLine, lines)
    End Function
End Module
