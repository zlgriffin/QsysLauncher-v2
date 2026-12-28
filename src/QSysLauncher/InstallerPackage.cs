using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace QSysLauncher
{
    /// <summary>Finds, unpacks and starts a Designer installer that the browser downloaded from QSC.</summary>
    internal static class InstallerPackage
    {
        private static readonly Guid DownloadsFolderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");

        /// <summary>The user's Downloads folder, where browsers save files by default.</summary>
        public static string DownloadsFolder()
        {
            if (SHGetKnownFolderPath(DownloadsFolderId, 0, IntPtr.Zero, out IntPtr path) == 0)
            {
                try { return Marshal.PtrToStringUni(path) ?? ""; }
                finally { Marshal.FreeCoTaskMem(path); }
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        /// <summary>Where downloaded installers are unpacked.</summary>
        public static string UnpackFolder(string version) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "QSysLauncher", "Installers", version);

        /// <summary>
        /// True if a file name is the installer zip for a version, for example
        /// "Q-SYS_Designer_Installer_10.5.2.zip" or the browser's "... (1).zip" copy of it.
        /// </summary>
        public static bool IsZipFor(string fileName, string version)
        {
            return Regex.IsMatch(fileName,
                @"^Q-?SYS[ _]Designer[ _](Installer[ _])?v?" + Regex.Escape(version) + @"( ?\(\d+\))?\.zip$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        /// <summary>
        /// The newest complete installer zip for a version in a folder, or null if there is
        /// none (or the browser is still writing it).
        /// </summary>
        public static string? FindZip(string folder, string version)
        {
            string[] files;
            try
            {
                if (!Directory.Exists(folder)) return null;
                files = Directory.GetFiles(folder, "*.zip");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }

            return files
                .Where(f => IsZipFor(Path.GetFileName(f), version))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault(IsCompleteZip);
        }

        // A zip's index is at its end, so it only opens once the whole file has been written
        private static bool IsCompleteZip(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    return zip.Entries.Count > 0;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>
        /// Unpacks a zip into a folder, replacing what was there. Entries may not escape the
        /// folder. <paramref name="progress"/> is told how far along it is, from 0 to 1.
        /// </summary>
        public static void Extract(string zipPath, string folder, Action<double>? progress = null)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            string root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";

            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                long total = Math.Max(1, zip.Entries.Sum(e => e.Length));
                long done = 0;
                int lastReported = -1;
                var buffer = new byte[1024 * 1024];

                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string target = Path.GetFullPath(Path.Combine(root, entry.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("The zip contains a file outside its own folder: " + entry.FullName);
                    }

                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(target);
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    using (Stream source = entry.Open())
                    using (var destination = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        int read;
                        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            destination.Write(buffer, 0, read);
                            done += read;

                            // Report whole percents only, so a large file does not flood the window
                            int percent = (int)(done * 100 / total);
                            if (percent != lastReported)
                            {
                                lastReported = percent;
                                progress?.Invoke(Math.Min(1.0, (double)done / total));
                            }
                        }
                    }
                    File.SetLastWriteTime(target, entry.LastWriteTime.DateTime);
                }
            }
        }

        /// <summary>The switch that makes QSC's installer run without showing its own windows.</summary>
        public const string SilentArguments = "/s";

        /// <summary>The launcher's own folder for files its sign-in window downloads.</summary>
        public static string LauncherDownloadsFolder() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "QSysLauncher", "Downloads");

        /// <summary>A complete installer zip for a version that was downloaded earlier, if there is one.</summary>
        public static string? FindExistingZip(string version) =>
            FindZip(LauncherDownloadsFolder(), version) ?? FindZip(DownloadsFolder(), version);

        /// <summary>
        /// The Designer installer in an unpacked folder, or null if there is not exactly one
        /// obvious choice. QSC's zip also holds installers for Administrator, UCI Viewer and
        /// Control for MTR, which are not wanted here.
        /// </summary>
        public static string? FindInstaller(string folder)
        {
            List<string> programs = Directory.GetFiles(folder, "*.exe", SearchOption.AllDirectories).ToList();
            if (programs.Count == 0) return null;
            if (programs.Count == 1) return programs[0];

            List<string> designer = programs
                .Where(p => Regex.IsMatch(Path.GetFileName(p), @"^Q-?SYS[ _]Designer[ _](Installer|Setup)", RegexOptions.IgnoreCase))
                .ToList();
            if (designer.Count == 1) return designer[0];
            if (designer.Count > 1) return null;

            List<string> named = programs
                .Where(p => Regex.IsMatch(Path.GetFileName(p), "install|setup", RegexOptions.IgnoreCase))
                .ToList();
            return named.Count == 1 ? named[0] : null;
        }

        /// <summary>
        /// The name of the company that signed a program, if its signature is valid;
        /// null if it is unsigned or the signature does not check out.
        /// </summary>
        public static string? ValidSigner(string path)
        {
            if (!HasValidSignature(path)) return null;
            try
            {
                using (var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
                {
                    return certificate.GetNameInfo(X509NameType.SimpleName, false);
                }
            }
            catch (CryptographicException)
            {
                return null;
            }
        }

        /// <summary>True if a signer name is QSC's.</summary>
        public static bool IsQscSigner(string? signer)
        {
            return signer != null && Regex.IsMatch(signer, @"^(QSC\b|Q-SYS\b)", RegexOptions.IgnoreCase);
        }

        /// <summary>Starts an installer. Windows asks for administrator approval itself.</summary>
        public static Process? Start(string installerPath, string arguments)
        {
            return Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = arguments,
                WorkingDirectory = Path.GetDirectoryName(installerPath) ?? "",
                UseShellExecute = true,
            });
        }

        /// <summary>Opens a web address in the default browser, or a folder in File Explorer.</summary>
        public static void Open(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true })?.Dispose();
            }
            catch (Win32Exception)
            {
                // Nothing is registered to open it; the window says what to do by hand
            }
        }

        private static bool HasValidSignature(string path)
        {
            var fileInfo = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
                pcwszFilePath = path,
            };
            IntPtr filePtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            try
            {
                Marshal.StructureToPtr(fileInfo, filePtr, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = 2,             // no prompts
                    fdwRevocationChecks = 0,
                    dwUnionChoice = 1,          // a file
                    pFile = filePtr,
                    dwProvFlags = 0x10,         // no online revocation check
                };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                return WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0;
            }
            finally
            {
                Marshal.DestroyStructure(filePtr, typeof(WINTRUST_FILE_INFO));
                Marshal.FreeHGlobal(filePtr);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContextFlags;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WINTRUST_DATA data);

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(
            [MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
    }
}
