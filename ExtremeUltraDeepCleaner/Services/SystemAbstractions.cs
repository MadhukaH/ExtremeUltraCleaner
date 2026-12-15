using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Windows;

namespace ExtremeUltraDeepCleaner.Services
{
    // ═══════════════════════════════════════════════════════════════════════════
    // Dispatcher Helper (UI-thread safe & headless unit-test safe)
    // ═══════════════════════════════════════════════════════════════════════════

    public static class DispatcherHelper
    {
        public static void Invoke(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null ||
                dispatcher.CheckAccess() ||
                dispatcher.HasShutdownStarted ||
                dispatcher.HasShutdownFinished ||
                !dispatcher.Thread.IsAlive)
            {
                action();
            }
            else
            {
                try { dispatcher.Invoke(action); }
                catch (TaskCanceledException) { action(); }
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // User Confirmation Abstraction
    // ═══════════════════════════════════════════════════════════════════════════

    public interface IConfirmationService
    {
        bool Confirm(string title, string message, bool isDangerous = false);
        void ShowInfo(string title, string message);
        void ShowWarning(string title, string message);
        void ShowError(string title, string message);
    }

    public sealed class WpfConfirmationService : IConfirmationService
    {
        public bool Confirm(string title, string message, bool isDangerous = false)
        {
            bool confirmed = false;
            DispatcherHelper.Invoke(() =>
            {
                if (CanShowThemedDialog())
                {
                    var dialog = new Views.Dialogs.ConfirmationDialogWindow(
                        title,
                        message,
                        isDangerous ? Views.Dialogs.DialogTone.Danger : Views.Dialogs.DialogTone.Question,
                        showCancelButton: true,
                        confirmLabel: isDangerous ? "Yes, Proceed" : "Continue",
                        cancelLabel: "Cancel");

                    AttachOwnerSafely(dialog);
                    confirmed = dialog.ShowDialog() == true;
                    return;
                }

                var result = MessageBox.Show(
                    message,
                    title,
                    MessageBoxButton.YesNo,
                    isDangerous ? MessageBoxImage.Warning : MessageBoxImage.Question,
                    MessageBoxResult.No);
                confirmed = result == MessageBoxResult.Yes;
            });
            return confirmed;
        }

        public void ShowInfo(string title, string message) =>
            ShowNotification(title, message, Views.Dialogs.DialogTone.Info, MessageBoxImage.Information);

        public void ShowWarning(string title, string message) =>
            ShowNotification(title, message, Views.Dialogs.DialogTone.Warning, MessageBoxImage.Warning);

        public void ShowError(string title, string message) =>
            ShowNotification(title, message, Views.Dialogs.DialogTone.Error, MessageBoxImage.Error);

        private static void ShowNotification(string title, string message, Views.Dialogs.DialogTone tone, MessageBoxImage fallbackIcon)
        {
            DispatcherHelper.Invoke(() =>
            {
                if (CanShowThemedDialog())
                {
                    var dialog = new Views.Dialogs.ConfirmationDialogWindow(
                        title,
                        message,
                        tone,
                        showCancelButton: false,
                        confirmLabel: "OK");

                    AttachOwnerSafely(dialog);
                    dialog.ShowDialog();
                    return;
                }

                MessageBox.Show(message, title, MessageBoxButton.OK, fallbackIcon);
            });
        }

        private static bool CanShowThemedDialog() =>
            Application.Current != null &&
            Application.Current.Resources.MergedDictionaries.Count > 0;

        private static void AttachOwnerSafely(Window dialog)
        {
            try
            {
                var owner = Application.Current?.MainWindow;
                if (owner != null && owner.IsLoaded && owner.IsVisible)
                {
                    dialog.Owner = owner;
                }
                else
                {
                    dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }
            }
            catch
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Process Runner Abstraction (verified exit codes, stdout/stderr, timeout, cancellation)
    // ═══════════════════════════════════════════════════════════════════════════

    public sealed record ProcessExecutionResult(
        bool Started,
        int ExitCode,
        string StandardOutput,
        string StandardError,
        bool TimedOut,
        bool WasCancelled,
        string? ErrorMessage)
    {
        public bool Succeeded => Started && !TimedOut && !WasCancelled && ExitCode == 0;
    }

    public sealed record ShellLaunchResult(bool Launched, string? ErrorMessage);

    public interface IProcessRunner
    {
        Task<ProcessExecutionResult> RunAsync(
            string fileName,
            string arguments,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ShellLaunchResult LaunchShell(string fileName, string arguments = "", bool runAsAdmin = false);
    }

    public sealed class ProcessRunner : IProcessRunner
    {
        private static readonly HashSet<string> TrustedSystem32Tools = new(StringComparer.OrdinalIgnoreCase)
        {
            "ipconfig", "ipconfig.exe",
            "powercfg", "powercfg.exe",
            "vssadmin", "vssadmin.exe",
            "cleanmgr", "cleanmgr.exe",
            "cmd", "cmd.exe",
            "sfc", "sfc.exe",
            "dism", "dism.exe",
            "SystemPropertiesProtection.exe",
            "SystemPropertiesPerformance.exe"
        };

        /// <summary>
        /// Resolves built-in Windows system executables explicitly to %SystemRoot%\System32\...
        /// to prevent PATH or current-directory binary hijacking under elevated privileges.
        /// </summary>
        public static string ResolveTrustedSystemExecutable(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return fileName;

            if (Path.IsPathRooted(fileName) || fileName.Contains(':'))
                return fileName;

            if (TrustedSystem32Tools.Contains(fileName))
            {
                string exeName = fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    ? fileName
                    : fileName + ".exe";
                string candidate = Path.Combine(Environment.SystemDirectory, exeName);
                if (File.Exists(candidate))
                    return candidate;
            }

            return fileName;
        }

        public async Task<ProcessExecutionResult> RunAsync(
            string fileName,
            string arguments,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string resolvedExe = ResolveTrustedSystemExecutable(fileName);

            var psi = new ProcessStartInfo
            {
                FileName = resolvedExe,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            try
            {
                using var process = new Process { StartInfo = psi };
                if (!process.Start())
                {
                    return new ProcessExecutionResult(false, -1, string.Empty, string.Empty, false, false,
                        $"Failed to start process '{fileName}'.");
                }

                // Drain stdout and stderr concurrently to avoid pipe buffer deadlocks
                Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
                Task<string> stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

                using var linkedCts = timeout.HasValue
                    ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                    : null;

                if (linkedCts != null && timeout.HasValue)
                    linkedCts.CancelAfter(timeout.Value);

                var effectiveToken = linkedCts?.Token ?? cancellationToken;

                try
                {
                    await process.WaitForExitAsync(effectiveToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    TryKillProcess(process);
                    string partialOut = await SafeAwaitStringAsync(stdoutTask).ConfigureAwait(false);
                    string partialErr = await SafeAwaitStringAsync(stderrTask).ConfigureAwait(false);

                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }

                    return new ProcessExecutionResult(
                        Started: true,
                        ExitCode: -1,
                        StandardOutput: partialOut,
                        StandardError: partialErr,
                        TimedOut: true,
                        WasCancelled: false,
                        ErrorMessage: $"Process '{fileName} {arguments}' timed out after {timeout?.TotalSeconds:F0}s.");
                }

                string stdout = await stdoutTask.ConfigureAwait(false);
                string stderr = await stderrTask.ConfigureAwait(false);
                int exitCode = process.ExitCode;

                string? errorMsg = exitCode == 0
                    ? null
                    : !string.IsNullOrWhiteSpace(stderr)
                        ? stderr.Trim()
                        : !string.IsNullOrWhiteSpace(stdout)
                            ? stdout.Trim()
                            : $"Process '{fileName}' exited with code {exitCode}.";

                return new ProcessExecutionResult(true, exitCode, stdout, stderr, false, false, errorMsg);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new ProcessExecutionResult(false, -1, string.Empty, string.Empty, false, false, ex.Message);
            }
        }

        public ShellLaunchResult LaunchShell(string fileName, string arguments = "", bool runAsAdmin = false)
        {
            try
            {
                string resolvedExe = ResolveTrustedSystemExecutable(fileName);
                var psi = new ProcessStartInfo
                {
                    FileName = resolvedExe,
                    Arguments = arguments,
                    UseShellExecute = true
                };
                if (runAsAdmin)
                    psi.Verb = "runas";

                using var proc = Process.Start(psi);
                return new ShellLaunchResult(true, null);
            }
            catch (Exception ex)
            {
                return new ShellLaunchResult(false, ex.Message);
            }
        }

        private static void TryKillProcess(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch { }
        }

        private static async Task<string> SafeAwaitStringAsync(Task<string> task)
        {
            try { return await task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch { return string.Empty; }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Windows Service Manager Abstraction
    // ═══════════════════════════════════════════════════════════════════════════

    public sealed record ServiceStopResult(bool Success, bool WasRunning, string? ErrorMessage);
    public sealed record ServiceStartResult(bool Success, string? ErrorMessage);

    public interface IServiceManager
    {
        ServiceControllerStatus? GetStatus(string serviceName);
        Task<ServiceStopResult> StopServiceIfRunningAsync(string serviceName, TimeSpan timeout, CancellationToken cancellationToken = default);
        Task<ServiceStartResult> StartServiceAsync(string serviceName, TimeSpan timeout, CancellationToken cancellationToken = default);
    }

    public sealed class WindowsServiceManager : IServiceManager
    {
        public ServiceControllerStatus? GetStatus(string serviceName)
        {
            try
            {
                using var svc = new ServiceController(serviceName);
                return svc.Status;
            }
            catch
            {
                return null;
            }
        }

        public async Task<ServiceStopResult> StopServiceIfRunningAsync(
            string serviceName,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                using var svc = new ServiceController(serviceName);
                var status = svc.Status;

                if (status == ServiceControllerStatus.Stopped)
                    return new ServiceStopResult(true, WasRunning: false, null);

                bool wasRunning = status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;

                if (status != ServiceControllerStatus.StopPending)
                {
                    if (!svc.CanStop)
                        return new ServiceStopResult(false, wasRunning, $"Service '{serviceName}' cannot be stopped right now (Status: {status}).");

                    svc.Stop();
                }

                var deadline = DateTime.UtcNow + timeout;
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    svc.Refresh();
                    if (svc.Status == ServiceControllerStatus.Stopped)
                        return new ServiceStopResult(true, wasRunning, null);

                    await Task.Delay(250, cancellationToken).ConfigureAwait(false);
                }

                svc.Refresh();
                if (svc.Status == ServiceControllerStatus.Stopped)
                    return new ServiceStopResult(true, wasRunning, null);

                return new ServiceStopResult(false, wasRunning,
                    $"Timed out waiting for service '{serviceName}' to stop (current state: {svc.Status}).");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new ServiceStopResult(false, false, $"Service '{serviceName}': {ex.Message}");
            }
        }

        public async Task<ServiceStartResult> StartServiceAsync(
            string serviceName,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            try
            {
                using var svc = new ServiceController(serviceName);
                if (svc.Status == ServiceControllerStatus.Running)
                    return new ServiceStartResult(true, null);

                if (svc.Status != ServiceControllerStatus.StartPending)
                    svc.Start();

                var deadline = DateTime.UtcNow + timeout;
                while (DateTime.UtcNow < deadline)
                {
                    svc.Refresh();
                    if (svc.Status == ServiceControllerStatus.Running)
                        return new ServiceStartResult(true, null);

                    await Task.Delay(250, cancellationToken).ConfigureAwait(false);
                }

                svc.Refresh();
                if (svc.Status == ServiceControllerStatus.Running)
                    return new ServiceStartResult(true, null);

                return new ServiceStartResult(false,
                    $"Timed out waiting for service '{serviceName}' to start (current state: {svc.Status}).");
            }
            catch (OperationCanceledException)
            {
                return new ServiceStartResult(false, $"Cancelled while starting service '{serviceName}'.");
            }
            catch (Exception ex)
            {
                return new ServiceStartResult(false, $"Failed to start service '{serviceName}': {ex.Message}");
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Windows Recycle Bin Shell API Abstraction (SHQueryRecycleBinW / SHEmptyRecycleBinW)
    // ═══════════════════════════════════════════════════════════════════════════

    public sealed record RecycleBinDriveQuery(string DriveRoot, long SizeBytes, long ItemCount, bool Succeeded, string? ErrorMessage);
    public sealed record RecycleBinEmptyResult(bool Succeeded, int HResult, string? ErrorMessage);

    public interface IRecycleBinApi
    {
        IReadOnlyList<string> GetSupportedDriveRoots();
        RecycleBinDriveQuery QueryDrive(string? driveRoot);
        RecycleBinEmptyResult EmptyDrive(string? driveRoot);
    }

    public sealed class WindowsRecycleBinApi : IRecycleBinApi
    {
        private const uint SHERB_NOCONFIRMATION = 0x00000001;
        private const uint SHERB_NOPROGRESSUI   = 0x00000002;
        private const uint SHERB_NOSOUND        = 0x00000004;

        // Expected empty-bin HRESULT returned by SHEmptyRecycleBinW when bin is already empty
        private const int E_UNEXPECTED = unchecked((int)0x8000FFFF);

        [StructLayout(LayoutKind.Sequential)]
        private struct SHQUERYRBINFO
        {
            public uint cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBinW(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? pszRootPath, uint dwFlags);

        public IReadOnlyList<string> GetSupportedDriveRoots()
        {
            var roots = new List<string>();
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady) continue;
                    if (drive.DriveType is DriveType.Fixed or DriveType.Removable)
                        roots.Add(drive.RootDirectory.FullName);
                }
            }
            catch { }
            return roots;
        }

        public RecycleBinDriveQuery QueryDrive(string? driveRoot)
        {
            try
            {
                var info = new SHQUERYRBINFO
                {
                    cbSize = (uint)Marshal.SizeOf<SHQUERYRBINFO>()
                };

                int hr = SHQueryRecycleBinW(driveRoot, ref info);
                if (hr == 0)
                {
                    return new RecycleBinDriveQuery(
                        driveRoot ?? "All Drives",
                        Math.Max(0, info.i64Size),
                        Math.Max(0, info.i64NumItems),
                        true,
                        null);
                }

                // Drives without an initialized Recycle Bin (e.g., some FAT removable drives) return an error code
                return new RecycleBinDriveQuery(driveRoot ?? "All Drives", 0, 0, false, $"HRESULT 0x{hr:X8}");
            }
            catch (Exception ex)
            {
                return new RecycleBinDriveQuery(driveRoot ?? "All Drives", 0, 0, false, ex.Message);
            }
        }

        public RecycleBinEmptyResult EmptyDrive(string? driveRoot)
        {
            try
            {
                int hr = SHEmptyRecycleBinW(
                    IntPtr.Zero,
                    driveRoot,
                    SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);

                // S_OK (0) or E_UNEXPECTED (commonly returned when bin is already empty on Windows)
                if (hr == 0)
                    return new RecycleBinEmptyResult(true, hr, null);

                // Re-query to check whether bin is already empty
                var postQuery = QueryDrive(driveRoot);
                if (hr == E_UNEXPECTED && postQuery.Succeeded && postQuery.ItemCount == 0)
                    return new RecycleBinEmptyResult(true, 0, null);

                return new RecycleBinEmptyResult(false, hr,
                    $"SHEmptyRecycleBinW failed for '{driveRoot ?? "All"}' (HRESULT 0x{hr:X8}).");
            }
            catch (Exception ex)
            {
                return new RecycleBinEmptyResult(false, -1, ex.Message);
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Windows System Information Provider (Hibernation, Pagefile, OS, Disk Space)
    // ═══════════════════════════════════════════════════════════════════════════

    public sealed record HibernationStatusInfo(
        bool IsEnabled,
        bool HiberfileExists,
        long HiberfileSizeBytes,
        string SummaryText);

    public sealed record PagefileEntry(
        string Path,
        bool IsSystemManaged,
        int InitialSizeMb,
        int MaximumSizeMb,
        long CurrentSizeBytes);

    public sealed record PagefileConfigInfo(
        bool IsAutomaticallyManaged,
        IReadOnlyList<PagefileEntry> Entries,
        long TotalPhysicalMemoryBytes,
        long AvailablePhysicalMemoryBytes,
        long TotalPageFileBytes,
        long AvailablePageFileBytes,
        string SummaryText);

    public interface ISystemInfoProvider
    {
        string GetOsDisplayName();
        string GetSystemDriveRoot();
        long GetDriveFreeSpace(string driveRoot);
        HibernationStatusInfo GetHibernationStatus();
        PagefileConfigInfo GetPagefileConfig();
    }

    public sealed class WindowsSystemInfoProvider : ISystemInfoProvider
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public string GetOsDisplayName()
        {
            try
            {
                var ver = Environment.OSVersion.Version;
                string osName = ver.Major >= 10 && ver.Build >= 22000
                    ? "Windows 11"
                    : ver.Major >= 10
                        ? "Windows 10"
                        : $"Windows {ver.Major}.{ver.Minor}";
                string arch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
                return $"{osName} {arch} (Build {ver.Build})";
            }
            catch
            {
                return "Windows x64";
            }
        }

        public string GetSystemDriveRoot()
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string? root = string.IsNullOrWhiteSpace(winDir) ? @"C:\" : Path.GetPathRoot(winDir);
            return string.IsNullOrWhiteSpace(root) ? @"C:\" : root;
        }

        public long GetDriveFreeSpace(string driveRoot)
        {
            try
            {
                var drive = new DriveInfo(driveRoot);
                return drive.IsReady ? drive.AvailableFreeSpace : 0L;
            }
            catch
            {
                return 0L;
            }
        }

        public HibernationStatusInfo GetHibernationStatus()
        {
            bool? regEnabled = null;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
                if (key?.GetValue("HibernateEnabled") is int val)
                    regEnabled = val != 0;
                else if (key?.GetValue("HibernateEnabledDefault") is int defVal)
                    regEnabled = defVal != 0;
            }
            catch { }

            string hiberPath = Path.Combine(GetSystemDriveRoot(), "hiberfil.sys");
            bool fileExists = false;
            long fileSize = 0;

            try
            {
                var info = new FileInfo(hiberPath);
                if (info.Exists)
                {
                    fileExists = true;
                    fileSize = info.Length;
                }
            }
            catch { }

            bool isEnabled = regEnabled ?? fileExists;
            string summary = isEnabled
                ? fileExists
                    ? $"Enabled — hiberfil.sys size: {Helpers.ByteFormatter.Format(fileSize)}"
                    : "Enabled (hiberfil.sys not currently allocated)"
                : "Disabled — hiberfil.sys not present";

            return new HibernationStatusInfo(isEnabled, fileExists, fileSize, summary);
        }

        public PagefileConfigInfo GetPagefileConfig()
        {
            string[] pagingFiles = Array.Empty<string>();
            string[] existingPageFiles = Array.Empty<string>();

            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management");
                if (key != null)
                {
                    if (key.GetValue("PagingFiles") is string[] pf)
                        pagingFiles = pf;
                    if (key.GetValue("ExistingPageFiles") is string[] epf)
                        existingPageFiles = epf;
                }
            }
            catch { }

            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            bool hasMem = GlobalMemoryStatusEx(ref mem);

            long totalPhys = hasMem ? (long)mem.ullTotalPhys : 0L;
            long availPhys = hasMem ? (long)mem.ullAvailPhys : 0L;
            long totalPf = hasMem ? (long)mem.ullTotalPageFile : 0L;
            long availPf = hasMem ? (long)mem.ullAvailPageFile : 0L;

            return ParsePagefileConfig(pagingFiles, existingPageFiles, totalPhys, availPhys, totalPf, availPf, TryGetFileSize);
        }

        /// <summary>
        /// Parses Windows Registry PagingFiles / ExistingPageFiles entries into structured PagefileConfigInfo.
        /// Public for deterministic unit testing without touching the Registry.
        /// </summary>
        public static PagefileConfigInfo ParsePagefileConfig(
            IReadOnlyList<string> pagingFiles,
            IReadOnlyList<string> existingPageFiles,
            long totalPhysBytes,
            long availPhysBytes,
            long totalCommitLimitBytes,
            long availCommitBytes,
            Func<string, long>? fileSizeResolver = null)
        {
            var entries = new List<PagefileEntry>();
            bool autoManaged = false;

            // Map existing pagefiles (format "\??\C:\pagefile.sys") to normal drive paths
            var existingPaths = existingPageFiles
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.StartsWith(@"\??\", StringComparison.Ordinal) ? s[4..] : s)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var raw in pagingFiles.Where(s => !string.IsNullOrWhiteSpace(s)))
            {
                var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;

                string pathToken = parts[0];
                int initialMb = parts.Length > 1 && int.TryParse(parts[1], out int i) ? i : 0;
                int maxMb = parts.Length > 2 && int.TryParse(parts[2], out int m) ? m : 0;
                bool isAutoToken = pathToken.StartsWith("?:", StringComparison.Ordinal);

                if (isAutoToken)
                {
                    autoManaged = true;
                    if (existingPaths.Count > 0)
                    {
                        foreach (var ep in existingPaths)
                        {
                            long size = fileSizeResolver?.Invoke(ep) ?? 0L;
                            entries.Add(new PagefileEntry(ep, true, 0, 0, size));
                        }
                    }
                    else
                    {
                        entries.Add(new PagefileEntry(pathToken, true, 0, 0, 0L));
                    }
                }
                else
                {
                    bool sysManaged = initialMb == 0 && maxMb == 0;
                    long size = fileSizeResolver?.Invoke(pathToken) ?? 0L;
                    entries.Add(new PagefileEntry(pathToken, sysManaged, initialMb, maxMb, size));
                }
            }

            if (entries.Count == 0 && existingPaths.Count > 0)
            {
                autoManaged = true;
                foreach (var ep in existingPaths)
                {
                    long size = fileSizeResolver?.Invoke(ep) ?? 0L;
                    entries.Add(new PagefileEntry(ep, true, 0, 0, size));
                }
            }

            long totalAllocatedOnDisk = entries.Sum(e => e.CurrentSizeBytes);
            string summary;
            if (entries.Count == 0)
            {
                summary = "No active pagefile configured.";
            }
            else
            {
                string mode = autoManaged ? "System-managed" : "Custom configured";
                string paths = string.Join(", ", entries.Select(e =>
                    e.CurrentSizeBytes > 0
                        ? $"{e.Path} ({Helpers.ByteFormatter.Format(e.CurrentSizeBytes)})"
                        : e.Path));
                summary = $"{mode}: {paths}";
            }

            if (totalPhysBytes > 0)
            {
                summary += $" | RAM: {Helpers.ByteFormatter.Format(totalPhysBytes)} (Avail: {Helpers.ByteFormatter.Format(availPhysBytes)})";
            }

            return new PagefileConfigInfo(
                autoManaged,
                entries,
                totalPhysBytes,
                availPhysBytes,
                totalCommitLimitBytes,
                availCommitBytes,
                summary);
        }

        private static long TryGetFileSize(string path)
        {
            try
            {
                var info = new FileInfo(path);
                return info.Exists ? info.Length : 0L;
            }
            catch
            {
                return 0L;
            }
        }
    }
}
