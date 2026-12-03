using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace AIQuotaMonitor;

internal static class ClaudeCliTerminal
{
    internal const int Width = 120;
    internal const int Height = 42;

    public static async Task<T> RunAsync<T>(string executable, string directory,
        Func<ChannelReader<string>, StreamWriter, CancellationToken, Task<T>> read, CancellationToken token)
    {
        Check(CreatePipe(out var inputRead, out var inputWrite, 0, 0));
        using var keyboard = inputWrite;
        using var consoleInput = inputRead;
        Check(CreatePipe(out var outputRead, out var outputWrite, 0, 0));
        using var display = outputRead;
        using var consoleOutput = outputWrite;
        Marshal.ThrowExceptionForHR(CreatePseudoConsole(new Size(Width, Height), consoleInput, consoleOutput,
            0, out var console));

        var output = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        var started = false;
        try
        {
            using var child = Start(executable, directory, console);
            consoleInput.Dispose();
            consoleOutput.Dispose();
            using var writer = new StreamWriter(new FileStream(keyboard, FileAccess.Write), new UTF8Encoding(false))
                { AutoFlush = true };
            _ = Task.Run(() => Drain(display, output.Writer));
            _ = CompleteWhenExitedAsync(child, output.Writer);
            started = true;
            try
            {
                return await read(output.Reader, writer, token).ConfigureAwait(false);
            }
            finally
            {
                if (child is not null)
                    LocalProcess.Stop(child);
            }
        }
        finally
        {
            if (!started)
                consoleOutput.Dispose();
            ClosePseudoConsole(console);
        }
    }

    // The pseudoconsole keeps its output open after the CLI exits, so end the read when the process does.
    private static async Task CompleteWhenExitedAsync(Process? child, ChannelWriter<string> output)
    {
        try
        {
            if (child is not null)
                await child.WaitForExitAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or
            System.ComponentModel.Win32Exception) { }

        await Task.Delay(500).ConfigureAwait(false); // Let the last frame reach the reader.
        output.TryComplete();
    }

    private static void Drain(SafeFileHandle pipe, ChannelWriter<string> output)
    {
        try
        {
            using var reader = new StreamReader(new FileStream(pipe, FileAccess.Read), Encoding.UTF8);
            var buffer = new char[2048];
            int count;
            while ((count = reader.Read(buffer, 0, buffer.Length)) != 0)
                output.TryWrite(new string(buffer, 0, count));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
        finally
        {
            output.TryComplete();
        }
    }

    private static Process? Start(string executable, string directory, nint console)
    {
        const int extendedStartupInfo = 0x00080000;
        const int pseudoconsoleAttribute = 0x00020016;
        nuint bytes = 0;
        InitializeProcThreadAttributeList(0, 1, 0, ref bytes);
        var attributes = Marshal.AllocHGlobal(checked((nint)bytes));
        try
        {
            Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref bytes));
            try
            {
                Check(UpdateProcThreadAttribute(attributes, 0, pseudoconsoleAttribute, console,
                    (nuint)IntPtr.Size, 0, 0));
                // Null standard handles keep the CLI on the pseudoconsole even if this process's own are redirected.
                const int useStdHandles = 0x00000100;
                var startup = new StartupInfoEx
                {
                    Size = Marshal.SizeOf<StartupInfoEx>(), Attributes = attributes, Flags = useStdHandles
                };
                var command = new StringBuilder(
                    $"\"{executable}\" --safe-mode --strict-mcp-config --mcp-config \"{{\\\"mcpServers\\\":{{}}}}\"" +
                    " --settings \"{\\\"remoteControlAtStartup\\\":false}\"");
                Check(CreateProcess(executable, command, 0, 0, false, extendedStartupInfo, 0, directory, ref startup,
                    out var process));
                try
                {
                    return Process.GetProcessById(process.Id);
                }
                catch (ArgumentException)
                {
                    // The CLI already exited; the closed output reports it as a failed read.
                    return null;
                }
                finally
                {
                    CloseHandle(process.Thread);
                    CloseHandle(process.Handle);
                }
            }
            finally
            {
                DeleteProcThreadAttributeList(attributes);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(attributes);
        }
    }

    private static void Check(bool success)
    {
        if (!success)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Size(short Columns, short Rows);

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, ReservedSize;
        public nint ReservedBytes, StandardInput, StandardOutput, StandardError, Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Handle, Thread;
        public int Id, ThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint attributes, int size);

    [DllImport("kernel32.dll")]
    private static extern int CreatePseudoConsole(Size size, SafeFileHandle input, SafeFileHandle output, uint flags,
        out nint console);

    [DllImport("kernel32.dll")]
    private static extern void ClosePseudoConsole(nint console);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint attributes, int count, int flags, ref nuint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint attributes, uint flags, nuint attribute, nint value,
        nuint size, nint previous, nint returned);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint attributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string application, StringBuilder command, nint processAttributes,
        nint threadAttributes, bool inheritHandles, int flags, nint environment, string directory,
        ref StartupInfoEx startup, out ProcessInfo process);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
