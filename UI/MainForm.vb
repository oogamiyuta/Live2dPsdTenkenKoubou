Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

Public Class MainForm
Inherits Form

Private ReadOnly _pathBox As New TextBox()
Private ReadOnly _summaryLabel As New Label()
Private ReadOnly _resultGrid As New DataGridView()
Private ReadOnly _layerGrid As New DataGridView()

Public Sub New()
Text = "Live2D用PSD点検工房(無料版)"
Width = 1180
Height = 780
MinimumSize = New Size(900, 600)
StartPosition = FormStartPosition.CenterScreen
Font = New Font("Yu Gothic UI", 10.0F)
AllowDrop = True
AddHandler DragEnter, AddressOf HandleDragEnter
AddHandler DragDrop, AddressOf HandleDragDrop

Dim top As New Panel With {.Dock = DockStyle.Top,.Height = 104,.Padding = New Padding(12, 10, 12, 6)}
Dim title As New Label With {
.Text = "Live2D用PSD点検工房(無料版) - 納品前の基本点検",
.Font = New Font("Yu Gothic UI", 15.0F, FontStyle.Bold),
.Dock = DockStyle.Top,.Height = 34}
Dim note As New Label With {
.Text = "PSD/PSBを1つ選ぶと、レイヤー数・重複名・空レイヤー・非表示・命名を○△×で点検します。元ファイルは変更しません。ドラッグ&ドロップも使えます。",
.Dock = DockStyle.Top,.Height = 26}
Dim row As New Panel With {.Dock = DockStyle.Fill}
_pathBox.Dock = DockStyle.Fill
_pathBox.ReadOnly = True
_pathBox.PlaceholderText = "点検するPSD/PSBファイル"
Dim browse As New Button With {.Text = "ファイルを選ぶ",.Dock = DockStyle.Right,.Width = 140}
AddHandler browse.Click, AddressOf OnBrowse
Dim sample As New Button With {.Text = "サンプルで試す",.Dock = DockStyle.Right,.Width = 150}
AddHandler sample.Click, Sub(s, e) LoadSample()
row.Controls.Add(_pathBox)
row.Controls.Add(sample)
row.Controls.Add(browse)
top.Controls.Add(row)
top.Controls.Add(note)
top.Controls.Add(title)

_summaryLabel.Dock = DockStyle.Top
_summaryLabel.Height = 34
_summaryLabel.Padding = New Padding(12, 6, 12, 0)
_summaryLabel.Font = New Font("Yu Gothic UI", 12.0F, FontStyle.Bold)
_summaryLabel.Text = "ファイルを選ぶと点検結果が表示されます。有料版ではフォルダ一括・詳細点検・PDF/CSVレポートが使えます。"

Dim split As New SplitContainer With {.Dock = DockStyle.Fill,.Orientation = Orientation.Vertical}
split.Panel1.Controls.Add(_resultGrid)
split.Panel2.Controls.Add(_layerGrid)
SetupResultGrid()
SetupLayerGrid()
AddHandler split.SizeChanged, Sub(s, e)
If split.Width > 400 Then split.SplitterDistance = CInt(split.Width * 0.62)
End Sub

Dim ads = New List(Of HouseAdItem) From {
New HouseAdItem("有料版(2,980円): フォルダ一括点検・クリッピング/ブレンド/左右命名/必須パーツ/フォルダ構造の詳細点検・PDF/CSVレポート・プリセット BOOTHで見る",
"https://yuta-vtuber.booth.pm/")}
ads.AddRange(HouseAds.CommonItems())

Controls.Add(split)
Controls.Add(_summaryLabel)
Controls.Add(top)
Controls.Add(New HouseAdBanner(ads))
End Sub

Private Sub SetupResultGrid()
_resultGrid.Dock = DockStyle.Fill
_resultGrid.ReadOnly = True
_resultGrid.AllowUserToAddRows = False
_resultGrid.AllowUserToDeleteRows = False
_resultGrid.RowHeadersVisible = False
_resultGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
_resultGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect
_resultGrid.Columns.Add("status", "判定")
_resultGrid.Columns.Add("title", "項目")
_resultGrid.Columns.Add("detail", "詳細")
_resultGrid.Columns.Add("fix", "直し方")
_resultGrid.Columns(0).Width = 52
_resultGrid.Columns(1).Width = 140
_resultGrid.Columns(2).Width = 260
_resultGrid.Columns(3).AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
For Each col As DataGridViewColumn In _resultGrid.Columns
col.DefaultCellStyle.WrapMode = DataGridViewTriState.True
Next
_resultGrid.Columns(0).DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter
_resultGrid.Columns(0).DefaultCellStyle.Font = New Font("Yu Gothic UI", 14.0F, FontStyle.Bold)
End Sub

Private Sub SetupLayerGrid()
_layerGrid.Dock = DockStyle.Fill
_layerGrid.ReadOnly = True
_layerGrid.AllowUserToAddRows = False
_layerGrid.AllowUserToDeleteRows = False
_layerGrid.RowHeadersVisible = False
_layerGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect
_layerGrid.Columns.Add("name", "レイヤー名(上から)")
_layerGrid.Columns.Add("visible", "表示")
_layerGrid.Columns.Add("size", "サイズ")
_layerGrid.Columns(0).AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
_layerGrid.Columns(1).Width = 60
_layerGrid.Columns(2).Width = 110
End Sub

Private Sub OnBrowse(sender As Object, e As EventArgs)
Using dlg As New OpenFileDialog()
dlg.Title = "点検するPSD/PSBを選んでください"
dlg.Filter = "Photoshopファイル(*.psd;*.psb)|*.psd;*.psb|すべてのファイル(*.*)|*.*"
If dlg.ShowDialog(Me) = DialogResult.OK Then Inspect(dlg.FileName)
End Using
End Sub

Private Sub HandleDragEnter(sender As Object, e As DragEventArgs)
If e.Data.GetDataPresent(DataFormats.FileDrop) Then e.Effect = DragDropEffects.Copy
End Sub

Private Sub HandleDragDrop(sender As Object, e As DragEventArgs)
Dim files = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
If files IsNot Nothing AndAlso files.Length > 0 Then Inspect(files(0))
End Sub

Public Sub LoadSample()
Try
Inspect(SamplePsd.WriteSampleFile(), "sample-dummy.psd(サンプル)")
_summaryLabel.Text &= " (サンプルは自前生成のダミーPSDです)"
Catch ex As Exception
MessageBox.Show(Me, ex.Message, "サンプル生成に失敗しました", MessageBoxButtons.OK, MessageBoxIcon.Warning)
End Try
End Sub

Public Sub Inspect(path As String, Optional displayPath As String = Nothing)
_pathBox.Text = If(displayPath, path)
Try
Dim doc = PsdParser.Parse(path)
Dim report = BasicChecker.Check(doc)
ShowReport(report)
Catch ex As Exception
_summaryLabel.Text = "読み取れませんでした: " & ex.Message
_resultGrid.Rows.Clear()
_layerGrid.Rows.Clear()
End Try
End Sub

Private Sub ShowReport(report As CheckReport)
_summaryLabel.Text = report.SummaryText() &
" レイヤー " & report.Document.RealLayers.Count.ToString() & "枚 / フォルダ " &
report.Document.Folders.Count.ToString() & "個 / " &
report.Document.Width.ToString() & "x" & report.Document.Height.ToString()
_resultGrid.Rows.Clear()
For Each item In report.Items
Dim idx = _resultGrid.Rows.Add(item.Symbol, item.Title, item.Detail, item.Fix)
Dim row = _resultGrid.Rows(idx)
Select Case item.Status
Case CheckStatus.Ok
row.DefaultCellStyle.BackColor = Color.FromArgb(232, 245, 233)
Case CheckStatus.Warn
row.DefaultCellStyle.BackColor = Color.FromArgb(255, 248, 225)
Case CheckStatus.Error
row.DefaultCellStyle.BackColor = Color.FromArgb(255, 235, 238)
End Select
Next
_layerGrid.Rows.Clear()
' ファイル内は下から上の順なので、表示は逆順(上から)にする。
For i = report.Document.Layers.Count - 1 To 0 Step -1
Dim layer = report.Document.Layers(i)
If layer.IsFolderEnd Then Continue For
Dim displayName = If(layer.IsFolder, "" & layer.Name, layer.Name)
Dim size = If(layer.IsFolder, "-", layer.Width.ToString() & "x" & layer.Height.ToString())
Dim idx = _layerGrid.Rows.Add(displayName, If(layer.IsVisible, "表示", "非表示"), size)
If Not layer.IsVisible Then
_layerGrid.Rows(idx).DefaultCellStyle.ForeColor = Color.Gray
End If
If layer.IsEmptyCandidate Then
_layerGrid.Rows(idx).DefaultCellStyle.BackColor = Color.FromArgb(255, 235, 238)
End If
Next
End Sub
End Class
