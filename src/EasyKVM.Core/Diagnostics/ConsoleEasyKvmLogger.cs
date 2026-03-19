using System.Globalization;

namespace EasyKVM.Core.Diagnostics;

public sealed class ConsoleEasyKvmLogger : IEasyKvmLogger
{
    public void Log(EasyKvmLogLevel level, string message, Exception? exception = null)
    {
        var timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture);
        Console.WriteLine($"[{timestamp}] [{level}] {message}");

        if (exception is not null)
        {
            Console.WriteLine(exception);
        }
    }
}
