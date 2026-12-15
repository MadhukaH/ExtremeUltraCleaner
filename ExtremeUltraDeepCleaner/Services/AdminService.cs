using System.Diagnostics;
using System.Security.Principal;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Abstraction for administrator privilege detection and on-demand UAC elevation.
    /// </summary>
    public interface IAdminService
    {
        bool IsRunningAsAdmin();
        void RequestElevation();
        bool TryRequestElevation();
    }

    public class AdminService : IAdminService
    {
        public bool IsRunningAsAdmin()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public void RequestElevation() => _ = TryRequestElevation();

        /// <summary>
        /// Prompts Windows UAC to relaunch the current executable elevated.
        /// Returns true if the elevated process started (UAC approved), false if cancelled or failed.
        /// </summary>
        public bool TryRequestElevation()
        {
            var exe = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(exe))
                return false;

            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = true,
                Verb = "runas"
            };
            try
            {
                var proc = Process.Start(psi);
                return proc != null;
            }
            catch
            {
                // User declined UAC (ERROR_CANCELLED = 1223) or launch failed
                return false;
            }
        }
    }
}
