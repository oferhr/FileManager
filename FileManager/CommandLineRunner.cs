using System;
using System.Configuration;
using System.IO;
using System.Linq;
using FileManager.Services;

namespace FileManager
{
    /// <summary>
    /// Runs a single action without showing the UI, for unattended use (e.g. Windows Task Scheduler).
    /// </summary>
    /// <remarks>
    /// Usage: FileManager.exe /excelnames
    /// Runs SetExcelNames (renames using the codes workbook in ExcelPath) on the folders saved as checked
    /// in the "שמות אקסל" tab.
    /// Exit codes: 0 = success, 1 = error (see logs folder), 2 = unknown argument,
    /// 3 = action disabled in actions.json.
    /// </remarks>
    internal static class CommandLineRunner
    {
        public const int ExitSuccess = 0;
        public const int ExitError = 1;
        public const int ExitUnknownArgument = 2;
        public const int ExitActionDisabled = 3;

        private const string Source = "CommandLineRunner";

        /// <summary>
        /// Returns true when the given argument is a command-line switch this runner handles.
        /// </summary>
        public static bool IsSwitch(string arg)
        {
            return !string.IsNullOrWhiteSpace(arg) && (arg.StartsWith("/") || arg.StartsWith("-"));
        }

        /// <summary>
        /// Executes the action named by the switch and returns the process exit code.
        /// </summary>
        public static int Run(string arg)
        {
            var name = arg.TrimStart('/', '-').Trim().ToLowerInvariant();
            var loggingService = new LoggingService();

            switch (name)
            {
                case "excelnames":
                    return RunSetExcelNames(loggingService);
                default:
                    loggingService.LogWarning($"Unknown command-line argument '{arg}'. Supported: /excelnames", Source);
                    return ExitUnknownArgument;
            }
        }

        private static int RunSetExcelNames(ILoggingService loggingService)
        {
            try
            {
                loggingService.LogInfo("Scheduled SetExcelNames started", Source);

                var actionConfigService = new ActionConfigService(loggingService);
                if (!actionConfigService.IsActionEnabled(ActionNames.SetExcelNames))
                {
                    loggingService.LogInfo($"Skipping action '{ActionNames.SetExcelNames}' — disabled in actions.json", Source);
                    return ExitActionDisabled;
                }

                var basePath = ConfigurationManager.AppSettings["basePath"];
                var configPath = ConfigurationManager.AppSettings["ConfigPath"];
                if (string.IsNullOrWhiteSpace(basePath) || !Directory.Exists(basePath))
                {
                    loggingService.LogWarning($"basePath '{basePath}' is missing or does not exist", Source);
                    return ExitError;
                }

                var excelPath = ConfigurationManager.AppSettings["ExcelPath"];
                if (string.IsNullOrWhiteSpace(excelPath) || !File.Exists(excelPath))
                {
                    loggingService.LogWarning($"ExcelPath '{excelPath}' is missing or does not exist", Source);
                    return ExitError;
                }

                var configurationService = new ConfigurationService(configPath, loggingService);
                var fileService = new FileService(true, loggingService);
                var excelService = new ExcelService(
                    basePath,
                    excelPath,
                    fileService,
                    configurationService,
                    loggingService,
                    interactive: false);

                // Same folders the UI would have checked: saved selection that still exists under basePath
                var folderSettings = configurationService.GetFolderSettings();
                var saved = folderSettings.Count == 0 ? string.Empty : folderSettings.First().ExcelFolders;
                var existing = Directory.GetDirectories(basePath).Select(Path.GetFileName);
                var checkedItems = (saved ?? string.Empty)
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Intersect(existing)
                    .ToList();

                if (checkedItems.Count == 0)
                {
                    // Also covers an unreadable folders config, so report it rather than look successful
                    loggingService.LogWarning("No existing folders are selected for SetExcelNames", Source);
                    return ExitError;
                }

                excelService.SetExcelNames(checkedItems);

                loggingService.LogInfo($"Scheduled SetExcelNames finished ({checkedItems.Count} folders)", Source);
                return ExitSuccess;
            }
            catch (Exception ex)
            {
                loggingService.LogError("Scheduled SetExcelNames failed", ex);
                return ExitError;
            }
        }
    }
}
