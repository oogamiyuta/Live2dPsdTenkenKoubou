Imports System
Imports System.Collections.Generic
Imports System.Linq

' 点検結果の状態。画面・レポートでは○△×で表示する。
Public Enum CheckStatus
    Ok
    Warn
    [Error]
End Enum

Public Module CheckStatusText
    Public Function Symbol(status As CheckStatus) As String
        Select Case status
            Case CheckStatus.Ok
                Return "○"
            Case CheckStatus.Warn
                Return "△"
            Case Else
                Return "×"
        End Select
    End Function

    Public Function Label(status As CheckStatus) As String
        Select Case status
            Case CheckStatus.Ok
                Return "問題なし"
            Case CheckStatus.Warn
                Return "要確認"
            Case Else
                Return "要修正"
        End Select
    End Function
End Module

' PSD/PSBのレイヤーレコードから読み取った情報。ピクセル内容は保持しない。
Public Class PsdLayerInfo
    Public Property Index As Integer
    Public Property Name As String = ""
    Public Property Top As Integer
    Public Property Left As Integer
    Public Property Bottom As Integer
    Public Property Right As Integer
    Public Property ChannelIds As New List(Of Short)()
    Public Property ChannelDataLengths As New List(Of Long)()
    Public Property BlendModeKey As String = ""
    Public Property Opacity As Integer = 255
    Public Property Clipping As Integer
    Public Property Flags As Integer
    Public Property HasMask As Boolean
    ' lsct(セクションディバイダ)の種別。0=通常、1=開いたフォルダ、2=閉じたフォルダ、3=フォルダ終端。
    Public Property SectionType As Integer?
    Public Property AdditionalKeys As New List(Of String)()

    Public ReadOnly Property Width As Integer
        Get
            Return Right - Left
        End Get
    End Property

    Public ReadOnly Property Height As Integer
        Get
            Return Bottom - Top
        End Get
    End Property

    Public ReadOnly Property IsFolder As Boolean
        Get
            Return SectionType.HasValue AndAlso (SectionType.Value = 1 OrElse SectionType.Value = 2)
        End Get
    End Property

    Public ReadOnly Property IsFolderEnd As Boolean
        Get
            Return SectionType.HasValue AndAlso SectionType.Value = 3
        End Get
    End Property

    ' flagsのbit1が立っていると非表示。
    Public ReadOnly Property IsVisible As Boolean
        Get
            Return (Flags And 2) = 0
        End Get
    End Property

    Public ReadOnly Property IsClipped As Boolean
        Get
            Return Clipping <> 0
        End Get
    End Property

    ' 空レイヤーの候補。範囲が無い、または全チャンネルのデータが圧縮方式の2バイトだけの場合。
    ' 調整レイヤー等は範囲が無くても正常なことがあるため、断定ではなく候補として扱う。
    Public ReadOnly Property IsEmptyCandidate As Boolean
        Get
            If IsFolder OrElse IsFolderEnd Then Return False
            If Width <= 0 OrElse Height <= 0 Then Return True
            If ChannelDataLengths.Count = 0 Then Return True
            Return ChannelDataLengths.All(Function(n) n <= 2)
        End Get
    End Property

    Public ReadOnly Property HasAdjustmentKey As Boolean
        Get
            Dim keys = {"levl", "curv", "brit", "blnc", "hue ", "hue2", "selc", "thrs", "nvrt", "post", "grdm", "phfl", "mixr", "clrL", "vibA", "blwh", "expA"}
            Return AdditionalKeys.Any(Function(k) keys.Contains(k))
        End Get
    End Property

    Public ReadOnly Property HasTextKey As Boolean
        Get
            Return AdditionalKeys.Contains("TySh")
        End Get
    End Property

    Public ReadOnly Property HasSmartObjectKey As Boolean
        Get
            Return AdditionalKeys.Contains("SoLd") OrElse AdditionalKeys.Contains("PlLd") OrElse AdditionalKeys.Contains("SoLE")
        End Get
    End Property

    Public Function BlendModeName() As String
        Return PsdParser.BlendModeDisplayName(BlendModeKey)
    End Function
End Class

Public Class PsdDocument
    Public Property FilePath As String = ""
    Public Property FileName As String = ""
    Public Property FileSize As Long
    Public Property Version As Integer
    Public Property Channels As Integer
    Public Property Width As Integer
    Public Property Height As Integer
    Public Property Depth As Integer
    Public Property ColorMode As Integer
    Public Property HorizontalDpi As Double?
    Public Property Layers As New List(Of PsdLayerInfo)()
    Public Property ParseWarnings As New List(Of String)()

    Public ReadOnly Property IsPsb As Boolean
        Get
            Return Version = 2
        End Get
    End Property

    Public ReadOnly Property ColorModeName As String
        Get
            Return PsdParser.ColorModeDisplayName(ColorMode)
        End Get
    End Property

    ' フォルダ終端マーカーを除いたレイヤー(フォルダ自体を含む)。
    Public ReadOnly Property NamedLayers As List(Of PsdLayerInfo)
        Get
            Return Layers.Where(Function(l) Not l.IsFolderEnd).ToList()
        End Get
    End Property

    Public ReadOnly Property RealLayers As List(Of PsdLayerInfo)
        Get
            Return Layers.Where(Function(l) Not l.IsFolder AndAlso Not l.IsFolderEnd).ToList()
        End Get
    End Property

    Public ReadOnly Property Folders As List(Of PsdLayerInfo)
        Get
            Return Layers.Where(Function(l) l.IsFolder).ToList()
        End Get
    End Property
End Class

Public Class CheckItem
    Public Property Category As String = ""
    Public Property Title As String = ""
    Public Property Status As CheckStatus = CheckStatus.Ok
    Public Property Detail As String = ""
    Public Property Fix As String = ""
    Public Property Target As String = ""

    Public Sub New()
    End Sub

    Public Sub New(category As String, title As String, status As CheckStatus, detail As String, fix As String)
        Me.Category = category
        Me.Title = title
        Me.Status = status
        Me.Detail = detail
        Me.Fix = fix
    End Sub

    Public ReadOnly Property Symbol As String
        Get
            Return CheckStatusText.Symbol(Status)
        End Get
    End Property
End Class

Public Class CheckReport
    Public Property Document As PsdDocument
    Public Property Items As New List(Of CheckItem)()
    Public Property PresetName As String = "基本点検"

    Public ReadOnly Property OkCount As Integer
        Get
            Return Items.Where(Function(i) i.Status = CheckStatus.Ok).Count()
        End Get
    End Property

    Public ReadOnly Property WarnCount As Integer
        Get
            Return Items.Where(Function(i) i.Status = CheckStatus.Warn).Count()
        End Get
    End Property

    Public ReadOnly Property ErrorCount As Integer
        Get
            Return Items.Where(Function(i) i.Status = CheckStatus.Error).Count()
        End Get
    End Property

    Public ReadOnly Property Overall As CheckStatus
        Get
            If ErrorCount > 0 Then Return CheckStatus.Error
            If WarnCount > 0 Then Return CheckStatus.Warn
            Return CheckStatus.Ok
        End Get
    End Property

    Public Function SummaryText() As String
        Dim name = If(Document Is Nothing, "", Document.FileName)
        Return name & " : 総合 " & CheckStatusText.Symbol(Overall) & " " & CheckStatusText.Label(Overall) &
               " (○ " & OkCount.ToString() & " / △ " & WarnCount.ToString() & " / × " & ErrorCount.ToString() & ")"
    End Function
End Class

' 基本点検のしきい値。有料版のプリセットからも使う。
Public Class BasicCheckOptions
    Public Property MaxLayersWarn As Integer = 300
    Public Property MaxLayersError As Integer = 1000
    Public Property HiddenIsError As Boolean = False
    Public Property DuplicateIsError As Boolean = True
    Public Property NamingStrict As Boolean = False
    Public Property MaxNameLength As Integer = 64
End Class
