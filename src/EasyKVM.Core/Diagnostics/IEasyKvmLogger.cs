namespace EasyKVM.Core.Diagnostics;

public interface IEasyKvmLogger
{
    void Log(EasyKvmLogLevel level, string message, Exception? exception = null);
}
