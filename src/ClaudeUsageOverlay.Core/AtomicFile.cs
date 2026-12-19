using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ClaudeUsageOverlay.Core;

/// <summary>Writes files via temp file and rename, so a reader never sees a half-written file.</summary>
public static partial class AtomicFile
{
    private const int ReplaceAttempts = 5;

    public static void WriteAllBytes(string path, byte[] content)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temporaryPath, content);
            if (OperatingSystem.IsWindows() && TryPosixRename(temporaryPath, fullPath))
            {
                return;
            }

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temporaryPath, fullPath, overwrite: true);
                    return;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < ReplaceAttempts)
                {
                    Thread.Sleep(10 * attempt);
                }
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    /// <summary>Reads a file while allowing a concurrent atomic replace; null when it does not exist.</summary>
    public static byte[]? TryReadAllBytes(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Replaces the target with POSIX semantics (Windows 10 1709+): unlike MoveFileEx this succeeds while
    /// a reader holds the target open with FILE_SHARE_DELETE, which the overlay does. False when unsupported.
    /// </summary>
    private static bool TryPosixRename(string source, string target)
    {
        const uint Delete = 0x00010000;
        const uint Synchronize = 0x00100000;
        const uint ShareAll = 0x7;
        const uint OpenExisting = 3;
        const int FileRenameInfoEx = 22;
        const uint ReplaceIfExists = 0x1;
        const uint PosixSemantics = 0x2;

        using var handle = CreateFile(source, Delete | Synchronize, ShareAll, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return false;
        }

        // FILE_RENAME_INFO: DWORD Flags; (pad) HANDLE RootDirectory; DWORD FileNameLength; WCHAR FileName[].
        var nameBytes = Encoding.Unicode.GetBytes(target);
        var nameOffset = IntPtr.Size * 2 + 4;
        var buffer = new byte[nameOffset + nameBytes.Length + 2];
        BitConverter.TryWriteBytes(buffer.AsSpan(0, 4), ReplaceIfExists | PosixSemantics);
        BitConverter.TryWriteBytes(buffer.AsSpan(IntPtr.Size * 2, 4), (uint)nameBytes.Length);
        nameBytes.CopyTo(buffer, nameOffset);

        // On failure (older Windows, other file system, foreign lock) the caller falls back to MoveFileEx with retries.
        return SetFileInformationByHandle(handle, FileRenameInfoEx, buffer, (uint)buffer.Length);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle file, int informationClass, byte[] information, uint size);
}
