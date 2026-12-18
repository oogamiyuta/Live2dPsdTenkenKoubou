Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography

' 意図した出力が出るかの自動検証。自前生成のダミーPSDだけを使う。
Public Module SelfTest
    Private ReadOnly _results As New List(Of String)()
    Private _passed As Integer
    Private _failed As Integer

    Private Sub Expect(name As String, condition As Boolean, Optional detail As String = "")
        If condition Then
            _passed += 1
            _results.Add("PASS: " & name)
        Else
            _failed += 1
            _results.Add("FAIL: " & name & If(detail = "", "", " (" & detail & ")"))
        End If
    End Sub

    Private Function ItemByTitle(report As CheckReport, title As String) As CheckItem
        Return report.Items.FirstOrDefault(Function(i) i.Title = title)
    End Function

    Private Function HashOf(path As String) As String
        Using sha = SHA256.Create(), fs = File.OpenRead(path)
            Return Convert.ToHexString(sha.ComputeHash(fs))
        End Using
    End Function

    Public Function Run(outputPath As String) As Integer
        _results.Clear()
        _passed = 0
        _failed = 0
        Dim dir = Path.Combine(Path.GetTempPath(), "Live2dPsdTenkenKoubou-selftest-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            RunChecks(dir)
        Catch ex As Exception
            Expect("selftest実行中に例外が出ない", False, ex.ToString())
        Finally
            Try
                Directory.Delete(dir, True)
            Catch
            End Try
        End Try
        Dim summary = "selftest: " & _passed.ToString() & "/" & (_passed + _failed).ToString() & " passed"
        _results.Add(summary)
        Dim text = String.Join(Environment.NewLine, _results)
        If Not String.IsNullOrWhiteSpace(outputPath) Then
            File.WriteAllText(outputPath, text, New Text.UTF8Encoding(False))
        End If
        Console.WriteLine(text)
        Return If(_failed = 0, 0, 1)
    End Function

    Private Sub RunChecks(dir As String)
        ' 1. サンプルPSDの解析
        Dim samplePath = Path.Combine(dir, "sample.psd")
        DummyPsdWriter.WriteFile(samplePath, 1024, 1536, SamplePsd.SampleLayers())
        Dim hashBefore = HashOf(samplePath)
        Dim doc = PsdParser.Parse(samplePath)
        Expect("ヘッダ(幅・高さ・深度・RGB)が読める",
               doc.Width = 1024 AndAlso doc.Height = 1536 AndAlso doc.Depth = 8 AndAlso doc.ColorMode = 3)
        Expect("解像度300dpiが読める",
               doc.HorizontalDpi.HasValue AndAlso Math.Abs(doc.HorizontalDpi.Value - 300.0) < 1.0)
        Expect("レイヤー数(実レイヤー16・フォルダ2)",
               doc.RealLayers.Count = 16 AndAlso doc.Folders.Count = 2,
               doc.RealLayers.Count.ToString() & "/" & doc.Folders.Count.ToString())
        Expect("日本語レイヤー名(luni)が読める",
               doc.Layers.Any(Function(l) l.Name = "前髪"))
        Expect("非表示レイヤーを検出できる",
               doc.Layers.Any(Function(l) l.Name = "下書き" AndAlso Not l.IsVisible))
        Expect("空レイヤー候補を検出できる",
               doc.Layers.Any(Function(l) l.Name = "レイヤー 1" AndAlso l.IsEmptyCandidate))
        Expect("フォルダ終端マーカーを区別できる",
               doc.Layers.Where(Function(l) l.IsFolderEnd).Count() = 2)
        Expect("ブレンドモードキー(乗算)が読める",
               doc.Layers.Any(Function(l) l.Name = "影" AndAlso l.BlendModeKey = "mul " AndAlso l.BlendModeName() = "乗算"))
        Expect("クリッピングフラグが読める",
               doc.Layers.Any(Function(l) l.Name = "影" AndAlso l.IsClipped))

        ' 2. 基本点検の判定
        Dim report = BasicChecker.Check(doc)
        Expect("重複名なしは○", ItemByTitle(report, "重複レイヤー名").Status = CheckStatus.Ok)
        Expect("空レイヤーありは×", ItemByTitle(report, "空レイヤー候補").Status = CheckStatus.Error)
        Expect("非表示ありは△", ItemByTitle(report, "非表示レイヤー").Status = CheckStatus.Warn)
        Expect("既定名(レイヤー 1)は命名△", ItemByTitle(report, "命名規則(基本)").Status = CheckStatus.Warn)
        Expect("形式RGB・8bitは○", ItemByTitle(report, "形式・キャンバス").Status = CheckStatus.Ok)
        Expect("レポート文に○△×と直し方が入る",
               ReportText.FormatReport(report).Contains("直し方:") AndAlso
               ReportText.FormatReport(report).Contains("×"))
        Expect("点検しても元ファイルが変わらない", HashOf(samplePath) = hashBefore)

        ' 3. 重複・禁止記号・CMYK・1枚だけ
        Dim dupPath = Path.Combine(dir, "dup.psd")
        DummyPsdWriter.WriteFile(dupPath, 800, 800, New List(Of DummyLayerSpec) From {
            New DummyLayerSpec("目"), New DummyLayerSpec("目"), New DummyLayerSpec("a/b")})
        Dim dupReport = BasicChecker.Check(PsdParser.Parse(dupPath))
        Expect("重複名ありは×", ItemByTitle(dupReport, "重複レイヤー名").Status = CheckStatus.Error)
        Expect("禁止記号入り名前は命名×", ItemByTitle(dupReport, "命名規則(基本)").Status = CheckStatus.Error)

        Dim cmykPath = Path.Combine(dir, "cmyk.psd")
        DummyPsdWriter.WriteFile(cmykPath, 800, 800, New List(Of DummyLayerSpec) From {
            New DummyLayerSpec("顔"), New DummyLayerSpec("体")}, colorMode:=4)
        Dim cmykReport = BasicChecker.Check(PsdParser.Parse(cmykPath))
        Expect("CMYKは形式×", ItemByTitle(cmykReport, "形式・キャンバス").Status = CheckStatus.Error)

        Dim singlePath = Path.Combine(dir, "single.psd")
        DummyPsdWriter.WriteFile(singlePath, 800, 800, New List(Of DummyLayerSpec) From {New DummyLayerSpec("統合")})
        Dim singleReport = BasicChecker.Check(PsdParser.Parse(singlePath))
        Expect("レイヤー1枚は△", ItemByTitle(singleReport, "レイヤー数").Status = CheckStatus.Warn)

        ' 4. 不正ファイル
        Dim notPsd = Path.Combine(dir, "not.psd")
        File.WriteAllText(notPsd, "これはPSDではありません")
        Dim threw = False
        Try
            PsdParser.Parse(notPsd)
        Catch ex As InvalidDataException
            threw = True
        End Try
        Expect("PSDでないファイルはエラーになる", threw)

        Dim truncated = Path.Combine(dir, "truncated.psd")
        Dim bytes = DummyPsdWriter.CreateBytes(100, 100, SamplePsd.SampleLayers())
        File.WriteAllBytes(truncated, bytes.Take(60).ToArray())
        threw = False
        Try
            PsdParser.Parse(truncated)
        Catch ex As InvalidDataException
            threw = True
        End Try
        Expect("途中で切れたPSDはエラーになる", threw)

        ' 5. 自社広告の検証
        Dim ads = New List(Of HouseAdItem) From {
            New HouseAdItem("有料版の案内", "https://yuta-vtuber.booth.pm/")}
        ads.AddRange(HouseAds.CommonItems())
        Expect("自社広告項目がすべてhttpsで有効", HouseAds.Validate(ads).Count = 0)
    End Sub
End Module
