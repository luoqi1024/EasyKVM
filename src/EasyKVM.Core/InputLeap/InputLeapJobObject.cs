using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace EasyKVM.Core.InputLeap;

internal sealed class InputLeapJobObject : IDisposable
{
    private IntPtr _handle;
    private bool _disposed;

    public InputLeapJobObject()
    {
        _handle = InputLeapJobObjectNativeMethods.CreateJobObject(IntPtr.Zero, $"EasyKVM-{Guid.NewGuid():N}");
        if (_handle == IntPtr.Zero)
        {
            ThrowWin32Exception("CreateJobObject");
        }

        var limitInformation = new InputLeapJobObjectNativeMethods.JobObjectExtendedLimitInformation
        {
            BasicLimitInformation = new InputLeapJobObjectNativeMethods.JobObjectBasicLimitInformation
            {
                LimitFlags = InputLeapJobObjectNativeMethods.JobObjectLimitKillOnJobClose
            }
        };

        var size = Marshal.SizeOf<InputLeapJobObjectNativeMethods.JobObjectExtendedLimitInformation>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(limitInformation, buffer, fDeleteOld: false);
            if (!InputLeapJobObjectNativeMethods.SetInformationJobObject(
                    _handle,
                    InputLeapJobObjectNativeMethods.JobObjectInfoClassExtendedLimitInformation,
                    buffer,
                    (uint)size))
            {
                ThrowWin32Exception("SetInformationJobObject");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Assign(Process process)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(process);

        if (!InputLeapJobObjectNativeMethods.AssignProcessToJobObject(_handle, process.Handle))
        {
            ThrowWin32Exception("AssignProcessToJobObject");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_handle != IntPtr.Zero)
        {
            InputLeapJobObjectNativeMethods.CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }

        _disposed = true;
    }

    private static void ThrowWin32Exception(string apiName)
    {
        var errorCode = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        throw new Win32Exception(errorCode, $"{apiName} 调用失败，Win32Error={errorCode}");
    }
}
