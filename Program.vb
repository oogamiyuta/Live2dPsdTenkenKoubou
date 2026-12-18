Imports System
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Windows.Forms

Public Module Program
    <STAThread>
    Public Sub Main(args As String())
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        Dim selftestIndex = Array.IndexOf(args, "--selftest")
        If selftestIndex >= 0 Then
            Dim output = Path.Combine(AppContext.BaseDirectory, "selftest-result.txt")
            If selftestIndex + 1 < args.Length AndAlso Not args(selftestIndex + 1).StartsWith("--") Then
                output = args(selftestIndex + 1)
            End If
            Environment.Exit(SelfTest.Run(output))
            Return
        End If

        Dim form As New MainForm()
        If Array.IndexOf(args, "--demo") >= 0 Then
            AddHandler form.Shown, Sub(s, e) form.LoadSample()
        End If

        Dim shotIndex = Array.IndexOf(args, "--screenshot")
        If shotIndex >= 0 AndAlso shotIndex + 1 < args.Length Then
            Dim shotPath = args(shotIndex + 1)
            Dim timer As New Timer With {.Interval = 1500}
            AddHandler timer.Tick, Sub(s, e)
                                       timer.Stop()
                                       Using bmp As New Bitmap(form.Width, form.Height)
                                           form.DrawToBitmap(bmp, New Rectangle(0, 0, form.Width, form.Height))
                                           bmp.Save(shotPath, ImageFormat.Png)
                                       End Using
                                       form.Close()
                                   End Sub
            AddHandler form.Shown, Sub(s, e) timer.Start()
        End If

        Application.Run(form)
    End Sub
End Module
