Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text

' PSD/PSBの自前解析。外部ライブラリは使わない(判断理由はTHIRD_PARTY_NOTICES.md)。
' Adobe公開のファイル形式仕様に基づき、ヘッダ・画像リソース(解像度のみ)・
' レイヤーレコード(名前・範囲・表示・不透明度・クリッピング・ブレンドモード・
' フォルダ区切り・追加情報キー)だけを読み取る。ピクセル内容は読まない。
' 元ファイルは読み取り専用で開き、一切変更しない。
Public Module PsdParser

    Private Class BeReader
        Private ReadOnly _stream As Stream

        Public Sub New(stream As Stream)
            _stream = stream
        End Sub

        Public ReadOnly Property Position As Long
            Get
                Return _stream.Position
            End Get
        End Property

        Public ReadOnly Property Length As Long
            Get
                Return _stream.Length
            End Get
        End Property

        Public Sub SeekTo(pos As Long)
            If pos < 0 OrElse pos > _stream.Length Then
                Throw New InvalidDataException("ファイル内の位置が範囲外です。PSDが壊れている可能性があります。")
            End If
            _stream.Position = pos
        End Sub

        Public Sub Skip(count As Long)
            If count < 0 Then Throw New InvalidDataException("不正な長さが記録されています。")
            SeekTo(Position + count)
        End Sub

        Public Function ReadBytesExact(count As Integer) As Byte()
            If count < 0 Then Throw New InvalidDataException("不正な長さが記録されています。")
            Dim buf(count - 1) As Byte
            Dim read = 0
            While read < count
                Dim n = _stream.Read(buf, read, count - read)
                If n = 0 Then Throw New InvalidDataException("ファイルが途中で終わっています。PSDが壊れている可能性があります。")
                read += n
            End While
            Return buf
        End Function

        Public Function ReadByteValue() As Integer
            Dim b = _stream.ReadByte()
            If b < 0 Then Throw New InvalidDataException("ファイルが途中で終わっています。PSDが壊れている可能性があります。")
            Return b
        End Function

        Public Function U16() As Integer
            Dim b = ReadBytesExact(2)
            Return (CInt(b(0)) << 8) Or CInt(b(1))
        End Function

        Public Function I16() As Integer
            Dim v = U16()
            If v >= 32768 Then v -= 65536
            Return v
        End Function

        Public Function U32() As Long
            Dim b = ReadBytesExact(4)
            Return (CLng(b(0)) << 24) Or (CLng(b(1)) << 16) Or (CLng(b(2)) << 8) Or CLng(b(3))
        End Function

        Public Function I32() As Integer
            Dim v = U32()
            If v >= 2147483648L Then v -= 4294967296L
            Return CInt(v)
        End Function

        Public Function U64() As Long
            Dim hi = U32()
            Dim lo = U32()
            If hi > 0 Then Throw New InvalidDataException("ファイルが大きすぎて読み取れません。")
            Return lo
        End Function

        Public Function Ascii4() As String
            Dim b = ReadBytesExact(4)
            Return Encoding.ASCII.GetString(b)
        End Function
    End Class

    Public Function Parse(path As String) As PsdDocument
        If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("ファイルが指定されていません。")
        If Not File.Exists(path) Then Throw New FileNotFoundException("ファイルが見つかりません: " & IO.Path.GetFileName(path))

        Dim doc As New PsdDocument With {
            .FilePath = path,
            .FileName = IO.Path.GetFileName(path),
            .FileSize = New FileInfo(path).Length}

        Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            Dim r As New BeReader(fs)
            ParseHeader(r, doc)
            ' カラーモードデータ
            Dim colorModeLen = r.U32()
            r.Skip(colorModeLen)
            ' 画像リソース(解像度だけ拾う)
            Dim resourcesLen = r.U32()
            Dim resourcesEnd = r.Position + resourcesLen
            If resourcesEnd > r.Length Then Throw New InvalidDataException("画像リソースの長さが不正です。")
            ParseImageResources(r, doc, resourcesEnd)
            r.SeekTo(resourcesEnd)
            ' レイヤーとマスク情報
            Dim layerMaskLen = If(doc.IsPsb, r.U64(), r.U32())
            If layerMaskLen = 0 Then
                doc.ParseWarnings.Add("レイヤー情報がありません。統合済みPSDの可能性があります。")
                Return doc
            End If
            Dim layerMaskEnd = r.Position + layerMaskLen
            If layerMaskEnd > r.Length Then Throw New InvalidDataException("レイヤー情報の長さが不正です。")
            ParseLayerInfo(r, doc, layerMaskEnd)
        End Using
        Return doc
    End Function

    Private Sub ParseHeader(r As BeReader, doc As PsdDocument)
        If r.Length < 26 Then Throw New InvalidDataException("PSDファイルとして短すぎます。")
        Dim sig = r.Ascii4()
        If sig <> "8BPS" Then Throw New InvalidDataException("PSD/PSBファイルではありません(署名が違います)。")
        doc.Version = r.U16()
        If doc.Version <> 1 AndAlso doc.Version <> 2 Then
            Throw New InvalidDataException("対応していないPSDバージョンです: " & doc.Version.ToString())
        End If
        r.Skip(6) ' 予約領域
        doc.Channels = r.U16()
        doc.Height = r.I32()
        doc.Width = r.I32()
        doc.Depth = r.U16()
        doc.ColorMode = r.U16()
        If doc.Width <= 0 OrElse doc.Height <= 0 OrElse doc.Width > 300000 OrElse doc.Height > 300000 Then
            Throw New InvalidDataException("キャンバスサイズが不正です。")
        End If
        If doc.Channels < 1 OrElse doc.Channels > 56 Then
            doc.ParseWarnings.Add("チャンネル数が通常の範囲外です: " & doc.Channels.ToString())
        End If
    End Sub

    Private Sub ParseImageResources(r As BeReader, doc As PsdDocument, sectionEnd As Long)
        Try
            While r.Position + 12 <= sectionEnd
                Dim sig = r.Ascii4()
                If sig <> "8BIM" AndAlso sig <> "PHUT" Then Exit While
                Dim id = r.U16()
                ' Pascal文字列の名前(偶数長へパディング、空でも1バイト)
                Dim nameLen = r.ReadByteValue()
                Dim nameField = 1 + nameLen
                If nameField Mod 2 = 1 Then nameField += 1
                r.Skip(nameField - 1)
                Dim dataLen = r.U32()
                Dim dataStart = r.Position
                If dataStart + dataLen > sectionEnd Then Exit While
                If id = 1005 AndAlso dataLen >= 16 Then
                    ' 解像度: 水平解像度(16.16固定小数点), 単位, 幅単位, 垂直解像度...
                    Dim hResRaw = r.U32()
                    Dim hResUnit = r.U16()
                    r.Skip(2)
                    Dim dpi = hResRaw / 65536.0
                    If hResUnit = 2 Then dpi *= 2.54 ' pixels/cm -> dpi
                    If dpi > 0 AndAlso dpi < 10000 Then doc.HorizontalDpi = dpi
                End If
                Dim padded = dataLen + (dataLen Mod 2)
                r.SeekTo(dataStart + padded)
            End While
        Catch ex As InvalidDataException
            doc.ParseWarnings.Add("画像リソースの一部を読み取れませんでした。")
        End Try
    End Sub

    Private Sub ParseLayerInfo(r As BeReader, doc As PsdDocument, sectionEnd As Long)
        Dim layerInfoLen = If(doc.IsPsb, r.U64(), r.U32())
        If layerInfoLen = 0 Then
            doc.ParseWarnings.Add("レイヤー情報が空です。統合済みPSDの可能性があります。")
            Return
        End If
        Dim layerInfoEnd = r.Position + layerInfoLen
        If layerInfoEnd > sectionEnd + 1 Then
            doc.ParseWarnings.Add("レイヤー情報の長さがセクションを超えています。")
        End If
        Dim countRaw = r.I16()
        Dim count = Math.Abs(countRaw)
        If count > 10000 Then Throw New InvalidDataException("レイヤー数が異常です: " & count.ToString())
        For i = 0 To count - 1
            doc.Layers.Add(ParseLayerRecord(r, doc, i))
        Next
        ' チャンネルのピクセルデータは読まない(点検対象外)。
    End Sub

    Private Function ParseLayerRecord(r As BeReader, doc As PsdDocument, index As Integer) As PsdLayerInfo
        Dim layer As New PsdLayerInfo With {.Index = index}
        layer.Top = r.I32()
        layer.Left = r.I32()
        layer.Bottom = r.I32()
        layer.Right = r.I32()
        Dim channelCount = r.U16()
        If channelCount > 64 Then Throw New InvalidDataException("レイヤーのチャンネル数が異常です。")
        For c = 0 To channelCount - 1
            layer.ChannelIds.Add(CShort(r.I16()))
            Dim len = If(doc.IsPsb, r.U64(), r.U32())
            layer.ChannelDataLengths.Add(len)
        Next
        Dim blendSig = r.Ascii4()
        If blendSig <> "8BIM" AndAlso blendSig <> "8B64" Then
            doc.ParseWarnings.Add("レイヤー " & (index + 1).ToString() & " のブレンド署名が通常と違います。")
        End If
        layer.BlendModeKey = r.Ascii4()
        layer.Opacity = r.ReadByteValue()
        layer.Clipping = r.ReadByteValue()
        layer.Flags = r.ReadByteValue()
        r.ReadByteValue() ' フィラー
        Dim extraLen = r.U32()
        Dim extraEnd = r.Position + extraLen
        If extraEnd > r.Length Then Throw New InvalidDataException("レイヤーの追加情報の長さが不正です。")

        ' レイヤーマスクデータ
        Dim maskLen = r.U32()
        layer.HasMask = maskLen > 0
        r.Skip(maskLen)
        ' ブレンド範囲
        Dim rangesLen = r.U32()
        r.Skip(rangesLen)
        ' レイヤー名(Pascal文字列、4バイト境界へパディング)。本当の名前はluni側。
        Dim nameLen = r.ReadByteValue()
        Dim nameBytes = r.ReadBytesExact(nameLen)
        Dim nameField = ((1 + nameLen + 3) \ 4) * 4
        r.Skip(nameField - 1 - nameLen)
        layer.Name = DecodeLegacyName(nameBytes)

        ' 追加レイヤー情報
        While r.Position + 12 <= extraEnd
            Dim sig = r.Ascii4()
            If sig <> "8BIM" AndAlso sig <> "8B64" Then Exit While
            Dim key = r.Ascii4()
            Dim dataLen As Long
            If doc.IsPsb AndAlso IsLongLengthKey(key) Then
                dataLen = r.U64()
            Else
                dataLen = r.U32()
            End If
            Dim dataStart = r.Position
            If dataStart + dataLen > extraEnd Then
                doc.ParseWarnings.Add("レイヤー「" & layer.Name & "」の追加情報(" & key.Trim() & ")の長さが不正です。")
                Exit While
            End If
            layer.AdditionalKeys.Add(key)
            If key = "luni" AndAlso dataLen >= 4 Then
                Dim charCount = r.U32()
                If charCount >= 0 AndAlso charCount <= 10000 AndAlso 4 + charCount * 2 <= dataLen Then
                    Dim bytes = r.ReadBytesExact(CInt(charCount * 2))
                    Dim unicodeName = Encoding.BigEndianUnicode.GetString(bytes).TrimEnd(ChrW(0))
                    If unicodeName.Length > 0 Then layer.Name = unicodeName
                End If
            ElseIf key = "lsct" AndAlso dataLen >= 4 Then
                layer.SectionType = r.I32()
            End If
            Dim padded = dataLen + (dataLen Mod 2)
            Dim nextPos = dataStart + padded
            If nextPos > extraEnd Then nextPos = extraEnd
            r.SeekTo(nextPos)
        End While
        r.SeekTo(extraEnd)
        Return layer
    End Function

    Private Function IsLongLengthKey(key As String) As Boolean
        ' PSBで8バイト長になるキー(Adobe仕様)。
        Dim keys = {"LMsk", "Lr16", "Lr32", "Layr", "mt16", "mt32", "Mtrn", "Alph", "FMsk", "lnk2", "FEid", "FXid", "PxSD"}
        Return Array.IndexOf(keys, key) >= 0
    End Function

    Private Function DecodeLegacyName(bytes As Byte()) As String
        ' 旧形式の名前はシステムエンコーディング依存のため、ASCII以外は置き換える。
        ' 日本語名はluni(Unicode名)で上書きされる。
        Dim sb As New StringBuilder()
        For Each b In bytes
            If b >= 32 AndAlso b < 127 Then
                sb.Append(ChrW(b))
            Else
                sb.Append("?"c)
            End If
        Next
        Return sb.ToString()
    End Function

    Public Function ColorModeDisplayName(mode As Integer) As String
        Select Case mode
            Case 0 : Return "Bitmap"
            Case 1 : Return "グレースケール"
            Case 2 : Return "インデックスカラー"
            Case 3 : Return "RGB"
            Case 4 : Return "CMYK"
            Case 7 : Return "マルチチャンネル"
            Case 8 : Return "ダブルトーン"
            Case 9 : Return "Lab"
            Case Else : Return "不明(" & mode.ToString() & ")"
        End Select
    End Function

    Public Function BlendModeDisplayName(key As String) As String
        If key Is Nothing Then Return "不明"
        Select Case key
            Case "norm" : Return "通常"
            Case "pass" : Return "通過(フォルダ)"
            Case "mul " : Return "乗算"
            Case "scrn" : Return "スクリーン"
            Case "over" : Return "オーバーレイ"
            Case "sLit" : Return "ソフトライト"
            Case "hLit" : Return "ハードライト"
            Case "dark" : Return "比較(暗)"
            Case "lite" : Return "比較(明)"
            Case "diff" : Return "差の絶対値"
            Case "smud" : Return "除外"
            Case "div " : Return "覆い焼きカラー"
            Case "idiv" : Return "焼き込みカラー"
            Case "lddg" : Return "覆い焼き(リニア)"
            Case "lbrn" : Return "焼き込み(リニア)"
            Case "vLit" : Return "ビビッドライト"
            Case "lLit" : Return "リニアライト"
            Case "pLit" : Return "ピンライト"
            Case "hMix" : Return "ハードミックス"
            Case "hue " : Return "色相"
            Case "sat " : Return "彩度"
            Case "colr" : Return "カラー"
            Case "lum " : Return "輝度"
            Case "diss" : Return "ディザ合成"
            Case "bhd " : Return "背後"
            Case "clrD" : Return "カラー比較(明)"
            Case "dkCl" : Return "カラー比較(暗)"
            Case "fsub" : Return "減算"
            Case "fdiv" : Return "除算"
            Case Else : Return key.Trim()
        End Select
    End Function
End Module
