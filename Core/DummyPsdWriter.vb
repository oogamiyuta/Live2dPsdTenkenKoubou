Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text

' テスト・サンプル用のダミーPSD生成。自前生成したダミーだけを使うための部品。
' ピクセルデータは中身のないダミーのため、Photoshop等で開く用途には使えない。
' 本ツールの点検(レイヤー情報の読み取り)を確認するためのもの。
Public Class DummyLayerSpec
    Public Property Name As String = "レイヤー"
    Public Property Width As Integer = 100
    Public Property Height As Integer = 100
    Public Property Visible As Boolean = True
    Public Property BlendModeKey As String = "norm"
    Public Property Opacity As Integer = 255
    Public Property Clipping As Integer = 0
    Public Property SectionType As Integer?
    Public Property HasMask As Boolean = False
    Public Property EmptyData As Boolean = False
    Public Property ExtraKeys As New List(Of String)()

    Public Sub New()
    End Sub

    Public Sub New(name As String)
        Me.Name = name
    End Sub
End Class

Public Module DummyPsdWriter

    Public Function CreateBytes(canvasWidth As Integer, canvasHeight As Integer,
                                layers As List(Of DummyLayerSpec),
                                Optional colorMode As Integer = 3,
                                Optional depth As Integer = 8,
                                Optional dpi As Double = 300) As Byte()
        Using ms As New MemoryStream()
            ' ヘッダ
            WriteAscii(ms, "8BPS")
            WriteU16(ms, 1)
            ms.Write(New Byte(5) {}, 0, 6)
            WriteU16(ms, 3)
            WriteI32(ms, canvasHeight)
            WriteI32(ms, canvasWidth)
            WriteU16(ms, depth)
            WriteU16(ms, colorMode)
            ' カラーモードデータ
            WriteU32(ms, 0)
            ' 画像リソース(解像度1005のみ)
            Using res As New MemoryStream()
                WriteAscii(res, "8BIM")
                WriteU16(res, 1005)
                res.WriteByte(0)
                res.WriteByte(0) ' 名前フィールドは偶数長
                WriteU32(res, 16)
                WriteU32(res, CLng(Math.Round(dpi * 65536.0)))
                WriteU16(res, 1) ' pixels/inch
                WriteU16(res, 1)
                WriteU32(res, CLng(Math.Round(dpi * 65536.0)))
                WriteU16(res, 1)
                WriteU16(res, 1)
                Dim resBytes = res.ToArray()
                WriteU32(ms, resBytes.Length)
                ms.Write(resBytes, 0, resBytes.Length)
            End Using
            ' レイヤー情報
            Using layerInfo As New MemoryStream()
                WriteI16(layerInfo, layers.Count)
                For Each spec In layers
                    WriteLayerRecord(layerInfo, spec)
                Next
                ' チャンネルデータ(ダミー)
                For Each spec In layers
                    Dim channelCount = If(spec.HasMask, 5, 4)
                    For c = 0 To channelCount - 1
                        WriteU16(layerInfo, 0) ' 圧縮方式: raw
                        Dim dataLen = ChannelDataLength(spec) - 2
                        If dataLen > 0 Then
                            Dim zeros(CInt(dataLen) - 1) As Byte
                            layerInfo.Write(zeros, 0, zeros.Length)
                        End If
                    Next
                Next
                Dim layerInfoBytes = layerInfo.ToArray()
                Dim paddedLen = layerInfoBytes.Length + (layerInfoBytes.Length Mod 2)
                Using layerMask As New MemoryStream()
                    WriteU32(layerMask, paddedLen)
                    layerMask.Write(layerInfoBytes, 0, layerInfoBytes.Length)
                    If paddedLen > layerInfoBytes.Length Then layerMask.WriteByte(0)
                    WriteU32(layerMask, 0) ' グローバルレイヤーマスク情報
                    Dim lmBytes = layerMask.ToArray()
                    WriteU32(ms, lmBytes.Length)
                    ms.Write(lmBytes, 0, lmBytes.Length)
                End Using
            End Using
            ' 合成画像データ(ダミー、raw)
            WriteU16(ms, 0)
            Dim pixelBytes = CLng(canvasWidth) * CLng(canvasHeight) * 3L
            Dim chunk(65535) As Byte
            Dim remaining = pixelBytes
            While remaining > 0
                Dim n = CInt(Math.Min(remaining, chunk.Length))
                ms.Write(chunk, 0, n)
                remaining -= n
            End While
            Return ms.ToArray()
        End Using
    End Function

    Public Sub WriteFile(path As String, canvasWidth As Integer, canvasHeight As Integer,
                         layers As List(Of DummyLayerSpec),
                         Optional colorMode As Integer = 3,
                         Optional depth As Integer = 8,
                         Optional dpi As Double = 300)
        File.WriteAllBytes(path, CreateBytes(canvasWidth, canvasHeight, layers, colorMode, depth, dpi))
    End Sub

    Private Function ChannelDataLength(spec As DummyLayerSpec) As Long
        If spec.EmptyData OrElse spec.Width <= 0 OrElse spec.Height <= 0 Then Return 2
        Return 12
    End Function

    Private Sub WriteLayerRecord(ms As MemoryStream, spec As DummyLayerSpec)
        Dim isFolderLike = spec.SectionType.HasValue
        Dim w = If(isFolderLike, 0, spec.Width)
        Dim h = If(isFolderLike, 0, spec.Height)
        WriteI32(ms, 0)
        WriteI32(ms, 0)
        WriteI32(ms, h)
        WriteI32(ms, w)
        Dim channelIds As New List(Of Integer) From {-1, 0, 1, 2}
        If spec.HasMask Then channelIds.Add(-2)
        WriteU16(ms, channelIds.Count)
        For Each id In channelIds
            WriteI16(ms, id)
            WriteU32(ms, ChannelDataLength(spec))
        Next
        WriteAscii(ms, "8BIM")
        WriteAscii(ms, PadKey(spec.BlendModeKey))
        ms.WriteByte(CByte(Math.Max(0, Math.Min(255, spec.Opacity))))
        ms.WriteByte(CByte(spec.Clipping))
        Dim flags = 8 Or If(spec.Visible, 0, 2)
        ms.WriteByte(CByte(flags))
        ms.WriteByte(0)
        Using extra As New MemoryStream()
            If spec.HasMask Then
                WriteU32(extra, 24)
                extra.Write(New Byte(23) {}, 0, 24)
            Else
                WriteU32(extra, 0)
            End If
            WriteU32(extra, 0) ' ブレンド範囲
            ' 旧形式の名前(ASCII化、4バイト境界)
            Dim legacy = LegacyName(spec.Name)
            extra.WriteByte(CByte(legacy.Length))
            extra.Write(legacy, 0, legacy.Length)
            Dim nameField = ((1 + legacy.Length + 3) \ 4) * 4
            For i = 1 + legacy.Length To nameField - 1
                extra.WriteByte(0)
            Next
            ' luni(Unicode名)
            Dim nameBytes = Encoding.BigEndianUnicode.GetBytes(spec.Name)
            WriteAscii(extra, "8BIM")
            WriteAscii(extra, "luni")
            WriteU32(extra, 4 + nameBytes.Length)
            WriteU32(extra, spec.Name.Length)
            extra.Write(nameBytes, 0, nameBytes.Length)
            If (4 + nameBytes.Length) Mod 2 = 1 Then extra.WriteByte(0)
            ' lsct(フォルダ区切り)
            If spec.SectionType.HasValue Then
                WriteAscii(extra, "8BIM")
                WriteAscii(extra, "lsct")
                WriteU32(extra, 12)
                WriteI32(extra, spec.SectionType.Value)
                WriteAscii(extra, "8BIM")
                WriteAscii(extra, PadKey(spec.BlendModeKey))
            End If
            For Each key In spec.ExtraKeys
                WriteAscii(extra, "8BIM")
                WriteAscii(extra, PadKey(key))
                WriteU32(extra, 4)
                WriteU32(extra, 0)
            Next
            Dim extraBytes = extra.ToArray()
            WriteU32(ms, extraBytes.Length)
            ms.Write(extraBytes, 0, extraBytes.Length)
        End Using
    End Sub

    Private Function PadKey(key As String) As String
        If key Is Nothing Then key = "norm"
        If key.Length > 4 Then Return key.Substring(0, 4)
        Return key.PadRight(4)
    End Function

    Private Function LegacyName(name As String) As Byte()
        Dim bytes As New List(Of Byte)()
        For Each ch In name
            If AscW(ch) >= 32 AndAlso AscW(ch) < 127 Then
                bytes.Add(CByte(AscW(ch)))
            Else
                bytes.Add(CByte(AscW("?"c)))
            End If
            If bytes.Count >= 200 Then Exit For
        Next
        Return bytes.ToArray()
    End Function

    Private Sub WriteAscii(ms As MemoryStream, text As String)
        Dim b = Encoding.ASCII.GetBytes(text)
        ms.Write(b, 0, b.Length)
    End Sub

    Private Sub WriteU16(ms As MemoryStream, value As Integer)
        ms.WriteByte(CByte((value >> 8) And &HFF))
        ms.WriteByte(CByte(value And &HFF))
    End Sub

    Private Sub WriteI16(ms As MemoryStream, value As Integer)
        WriteU16(ms, value And &HFFFF)
    End Sub

    Private Sub WriteU32(ms As MemoryStream, value As Long)
        ms.WriteByte(CByte((value >> 24) And &HFF))
        ms.WriteByte(CByte((value >> 16) And &HFF))
        ms.WriteByte(CByte((value >> 8) And &HFF))
        ms.WriteByte(CByte(value And &HFF))
    End Sub

    Private Sub WriteI32(ms As MemoryStream, value As Integer)
        WriteU32(ms, CLng(value) And &HFFFFFFFFL)
    End Sub
End Module

' サンプル(ダミー)PSDのレイヤー構成。画面デモとselftestで共通に使う。
Public Module SamplePsd
    Public Function SampleLayers() As List(Of DummyLayerSpec)
        ' 下から上の順で記録される。
        Return New List(Of DummyLayerSpec) From {
            New DummyLayerSpec("</Layer group>") With {.SectionType = 3},
            New DummyLayerSpec("体") With {.Width = 600, .Height = 900},
            New DummyLayerSpec("腕_R") With {.Width = 200, .Height = 500},
            New DummyLayerSpec("腕_L") With {.Width = 200, .Height = 500},
            New DummyLayerSpec("服") With {.Width = 650, .Height = 700, .Clipping = 0},
            New DummyLayerSpec("影") With {.Width = 650, .Height = 700, .BlendModeKey = "mul ", .Clipping = 1},
            New DummyLayerSpec("体フォルダ") With {.SectionType = 1, .BlendModeKey = "pass"},
            New DummyLayerSpec("</Layer group>") With {.SectionType = 3},
            New DummyLayerSpec("後髪") With {.Width = 700, .Height = 800},
            New DummyLayerSpec("顔") With {.Width = 500, .Height = 550},
            New DummyLayerSpec("目_R") With {.Width = 120, .Height = 80},
            New DummyLayerSpec("目_L") With {.Width = 120, .Height = 80},
            New DummyLayerSpec("眉_R") With {.Width = 110, .Height = 30},
            New DummyLayerSpec("眉_L") With {.Width = 110, .Height = 30},
            New DummyLayerSpec("鼻") With {.Width = 40, .Height = 60},
            New DummyLayerSpec("口") With {.Width = 90, .Height = 50},
            New DummyLayerSpec("前髪") With {.Width = 720, .Height = 420},
            New DummyLayerSpec("レイヤー 1") With {.Width = 0, .Height = 0, .EmptyData = True},
            New DummyLayerSpec("下書き") With {.Width = 800, .Height = 1200, .Visible = False},
            New DummyLayerSpec("頭フォルダ") With {.SectionType = 1, .BlendModeKey = "pass"}
        }
    End Function

    Public Function WriteSampleFile() As String
        Dim dir = IO.Path.Combine(IO.Path.GetTempPath(), "Live2dPsdTenkenKoubou")
        IO.Directory.CreateDirectory(dir)
        Dim path = IO.Path.Combine(dir, "sample-dummy.psd")
        DummyPsdWriter.WriteFile(path, 1024, 1536, SampleLayers())
        Return path
    End Function
End Module
