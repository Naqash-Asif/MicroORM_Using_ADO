using System.Text;

namespace MicroORM_Using_ADO
{
    public static class ExceptionLogger
    {
        private static readonly SemaphoreSlim _semaphore = new(1, 1);
        public static async Task LogExceptionAsync(Exception exception, string methodName, IConfiguration configuration, string? additionalInfo = null)
        {
            try
            {
                var logFolderPath = configuration["LoggingSettings:LogFolderPath"];
                if (string.IsNullOrWhiteSpace(logFolderPath))
                    return;
                if (!Directory.Exists(logFolderPath))
                    Directory.CreateDirectory(logFolderPath);
                var fileName = $"Error_{DateTime.Now:yyyyMMdd_HHmmss_fff}.txt";
                var fullPath = Path.Combine(logFolderPath, fileName);
                var logBuilder = new StringBuilder();
                logBuilder.AppendLine("========================================");
                logBuilder.AppendLine("EXCEPTION LOG");
                logBuilder.AppendLine("========================================");
                logBuilder.AppendLine($"Date & Time   : {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}");
                logBuilder.AppendLine($"Method Name  : {methodName}");
                logBuilder.AppendLine();

                logBuilder.AppendLine("Exception Message:");
                logBuilder.AppendLine(exception.Message);
                logBuilder.AppendLine();

                logBuilder.AppendLine("Stack Trace:");
                logBuilder.AppendLine(exception.StackTrace);

                if (exception.InnerException != null)
                {
                    logBuilder.AppendLine();
                    logBuilder.AppendLine("Inner Exception:");
                    logBuilder.AppendLine(exception.InnerException.Message);
                    logBuilder.AppendLine(exception.InnerException.StackTrace);
                }

                if (!string.IsNullOrWhiteSpace(additionalInfo))
                {
                    logBuilder.AppendLine();
                    logBuilder.AppendLine("Additional Info:");
                    logBuilder.AppendLine(additionalInfo);
                }

                logBuilder.AppendLine("========================================");

                await _semaphore.WaitAsync();
                try
                {
                    await File.WriteAllTextAsync(fullPath, logBuilder.ToString());
                }
                finally
                {
                    _semaphore.Release();
                }
            }
            catch
            {
            }
        }
    }
}
