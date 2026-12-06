using System.Text;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The Windows host's writer of the standard error (design §2.2.2, question E13): the default handler writes its reports through
// it, without System.Console. The tests run apart from the others (StandardErrorGroup).
[Collection(StandardErrorGroup.Name)]
public sealed class Win32StandardErrorTests(UiThreadFixture ui)
{
    /// <summary>
    /// While a Windows host lives, the default handler writes each report to the process's standard error, redirected here to a
    /// file, in UTF-8; disposing the host puts back the writer it replaced (design §2.2.2, question E13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread of the headless session, whose writer of the standard error is <see langword="null"/>. The process's
    ///   standard error is a new file for the test, and the handle before is put back after it. The count of written reports at
    ///   1, so that the report is written on one line.
    ///
    /// Steps:
    /// - Make a host, and pass a report whose message holds characters outside ASCII to
    ///   <see cref="ErrorReporting.DefaultHandler"/>. Dispose the host, and read the writer; then read the file.
    ///
    /// Expected:
    /// - The file holds, in UTF-8, the line "Another exception was reported: Effect, Owner, System.FormatException: 書式 é" and a
    ///   line break, and nothing else.
    /// - After the disposal, the writer is <see langword="null"/> again.
    /// </remarks>
    [Fact]
    public void DefaultHandler_WithAHost_WritesToTheRedirectedStandardErrorInUtf8() =>
        ui.Invoke(() =>
        {
            Assert.Null(ErrorReporting.StandardError);
            string path = Path.Combine(Path.GetTempPath(), $"xylemui-stderr-{Guid.NewGuid():N}.txt");
            HANDLE previous = GetStdHandle(STD.STD_ERROR_HANDLE);
            int written = ErrorReporting.WrittenCount;
            Action<string>? writerAfter;
            try
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                {
                    Assert.True(SetStdHandle(STD.STD_ERROR_HANDLE, (HANDLE)file.SafeFileHandle.DangerousGetHandle()));
                    ErrorReporting.WrittenCount = 1;
                    using (new Win32PlatformApp())
                    {
                        ErrorReporting.DefaultHandler(new ErrorReport(new FormatException("書式 é"), ExceptionSource.Effect, "Owner"));
                    }

                    writerAfter = ErrorReporting.StandardError;
                    Assert.True(SetStdHandle(STD.STD_ERROR_HANDLE, previous));
                }

                Assert.Equal(
                    "Another exception was reported: Effect, Owner, System.FormatException: 書式 é" + Environment.NewLine,
                    Encoding.UTF8.GetString(File.ReadAllBytes(path))
                );
                Assert.Null(writerAfter);
            }
            finally
            {
                _ = SetStdHandle(STD.STD_ERROR_HANDLE, previous);
                ErrorReporting.WrittenCount = written;
                File.Delete(path);
            }
        });
}
