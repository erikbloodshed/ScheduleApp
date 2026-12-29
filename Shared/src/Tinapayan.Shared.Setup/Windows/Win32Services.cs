using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Windows services through the service control manager's own functions (advapi32), as the app's API's is set: by its
/// virtual account, starting with Windows, started again a minute after it stops on a failure (three times a day), as the
/// MSI set it (installer/Package.wxs).
/// </summary>
public sealed partial class Win32Services : IServiceManager
{
    private const uint ScManagerConnect = 0x0001;
    private const uint ScManagerCreateService = 0x0002;
    private const uint ServiceQueryConfig = 0x0001;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ServiceStart = 0x0010;
    private const uint ServiceStop = 0x0020;
    private const uint DeleteAccess = 0x10000;
    private const uint ServiceWin32OwnProcess = 0x10;
    private const uint ServiceAutoStart = 2;
    private const uint ServiceDemandStart = 3;
    private const uint ServiceErrorNormal = 1;
    private const uint ServiceNoChange = 0xFFFFFFFF;
    private const uint ServiceConfigDescription = 1;
    private const uint ServiceConfigFailureActions = 2;
    private const uint ServiceControlStop = 1;
    private const int ErrorServiceDoesNotExist = 1060;
    private const int ErrorServiceNotActive = 1062;
    private const int ErrorServiceAlreadyRunning = 1056;
    private const int ErrorServiceCannotAcceptControl = 1061;
    private const uint ScStatusProcessInfo = 0;
    private const uint Synchronize = 0x00100000;
    private const uint WaitObject0 = 0;

    private static readonly TimeSpan WaitFor = TimeSpan.FromMinutes(2);

    public ServiceConfig? Query(string name)
    {
        using var manager = Open(ScManagerConnect);
        using var service = OpenService(manager, name, ServiceQueryConfig, missingIsNull: true);
        if (service is null)
        {
            return null;
        }

        var (commandLine, account, displayName, startType) = ReadConfig(service);
        return new ServiceConfig(name, displayName, ReadDescription(service), commandLine, account, startType == ServiceAutoStart);
    }

    public ServiceState State(string name)
    {
        using var manager = Open(ScManagerConnect);
        using var service = OpenService(manager, name, ServiceQueryStatus, missingIsNull: true);
        if (service is null)
        {
            return ServiceState.Missing;
        }

        return CurrentState(service) switch
        {
            1 => ServiceState.Stopped,
            4 => ServiceState.Running,
            _ => ServiceState.Changing,
        };
    }

    public void Create(ServiceConfig config)
    {
        using var manager = Open(ScManagerConnect | ScManagerCreateService);
        var handle = CreateServiceW(manager.Value, config.Name, config.DisplayName, ServiceQueryConfig | ServiceChangeConfig | ServiceStart | ServiceQueryStatus,
            ServiceWin32OwnProcess, config.StartsWithWindows ? ServiceAutoStart : ServiceDemandStart, ServiceErrorNormal, config.CommandLine,
            null, IntPtr.Zero, null, config.Account, null);
        if (handle == IntPtr.Zero)
        {
            throw Failed($"make the service {config.Name}");
        }

        using var service = new Handle(handle);
        SetDescriptionAndRecovery(service, config);
    }

    public void Configure(ServiceConfig config)
    {
        using var manager = Open(ScManagerConnect);
        using var service = OpenService(manager, config.Name, ServiceChangeConfig | ServiceStart, missingIsNull: false)!;
        if (!ChangeServiceConfigW(service.Value, ServiceNoChange, config.StartsWithWindows ? ServiceAutoStart : ServiceDemandStart, ServiceNoChange,
                config.CommandLine, null, IntPtr.Zero, null, config.Account, null, config.DisplayName))
        {
            throw Failed($"set the service {config.Name}");
        }

        SetDescriptionAndRecovery(service, config);
    }

    public void Delete(string name)
    {
        using var manager = Open(ScManagerConnect);
        using var service = OpenService(manager, name, DeleteAccess, missingIsNull: true);
        if (service is not null && !DeleteService(service.Value))
        {
            throw Failed($"remove the service {name}");
        }
    }

    public async Task StartAsync(string name, CancellationToken ct)
    {
        using (var manager = Open(ScManagerConnect))
        using (var service = OpenService(manager, name, ServiceStart, missingIsNull: false)!)
        {
            if (!StartServiceW(service.Value, 0, IntPtr.Zero) && Marshal.GetLastWin32Error() != ErrorServiceAlreadyRunning)
            {
                throw Failed($"start the service {name}");
            }
        }

        await WaitForAsync(name, ServiceState.Running, ct).ConfigureAwait(false);
    }

    // Stopped, and its process gone: a service reports itself stopped before its process ends, which can take a while
    // longer (a crash report, for one), and until it ends its files can't be moved: the next step's, or a rollback's.
    public async Task StopAsync(string name, CancellationToken ct)
    {
        // A service still starting or stopping takes no stop (ERROR_SERVICE_CANNOT_ACCEPT_CTRL): asked again until it
        // has settled, as after a start that timed out, which a rollback then stops.
        SafeProcessHandle? process = null;
        var giveUpAt = DateTime.UtcNow + WaitFor;
        while (true)
        {
            using (var manager = Open(ScManagerConnect))
            using (var service = OpenService(manager, name, ServiceStop | ServiceQueryStatus, missingIsNull: true))
            {
                if (service is null)
                {
                    process?.Dispose();
                    return;
                }

                process ??= ProcessOf(service);
                if (ControlService(service.Value, ServiceControlStop, out _))
                {
                    break;
                }

                var error = Marshal.GetLastWin32Error();
                if (error == ErrorServiceNotActive)
                {
                    break;
                }

                if (error != ErrorServiceCannotAcceptControl || DateTime.UtcNow > giveUpAt)
                {
                    process?.Dispose();
                    throw Failed($"stop the service {name}", error);
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), ct).ConfigureAwait(false);
        }

        using (process)
        {
            await WaitForAsync(name, ServiceState.Stopped, ct).ConfigureAwait(false);
            if (process is not null)
            {
                await WaitForExitAsync(process, name, ct).ConfigureAwait(false);
            }
        }
    }

    // The service's process, opened to wait on before it's told to stop (so its id can't be another's by then); null
    // when it has none (stopped already) or it can't be opened.
    private static SafeProcessHandle? ProcessOf(Handle service)
    {
        if (!QueryServiceStatusEx(service.Value, ScStatusProcessInfo, out var status, (uint)Marshal.SizeOf<ServiceStatusProcess>(), out _)
            || status.ProcessId == 0)
        {
            return null;
        }

        var process = OpenProcess(Synchronize, inheritHandle: false, status.ProcessId);
        if (!process.IsInvalid)
        {
            return process;
        }

        process.Dispose();
        return null;
    }

    private static async Task WaitForExitAsync(SafeProcessHandle process, string name, CancellationToken ct)
    {
        var giveUpAt = DateTime.UtcNow + WaitFor;
        while (WaitForSingleObject(process, 0) != WaitObject0)
        {
            if (DateTime.UtcNow > giveUpAt)
            {
                throw new TimeoutException($"The service {name} stopped, but its program didn't end within {WaitFor.TotalMinutes:0} minutes.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false);
        }
    }

    // Polled until it's there, or it settles somewhere else, which for a start is a failure.
    private async Task WaitForAsync(string name, ServiceState wanted, CancellationToken ct)
    {
        var giveUpAt = DateTime.UtcNow + WaitFor;
        while (true)
        {
            var state = State(name);
            if (state == wanted)
            {
                return;
            }

            if (wanted == ServiceState.Running && state is ServiceState.Stopped or ServiceState.Missing)
            {
                throw new InvalidOperationException($"The service {name} stopped as it started.");
            }

            if (DateTime.UtcNow > giveUpAt)
            {
                throw new TimeoutException($"The service {name} didn't {(wanted == ServiceState.Running ? "start" : "stop")} within {WaitFor.TotalMinutes:0} minutes.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false);
        }
    }

    private static unsafe (string CommandLine, string Account, string DisplayName, uint StartType) ReadConfig(Handle service)
    {
        QueryServiceConfigW(service.Value, IntPtr.Zero, 0, out var needed);
        var buffer = Marshal.AllocHGlobal((int)needed);
        try
        {
            if (!QueryServiceConfigW(service.Value, buffer, needed, out _))
            {
                throw Failed("read a service's settings");
            }

            var config = *(QueryServiceConfig*)buffer;
            return (Marshal.PtrToStringUni(config.BinaryPathName) ?? "", Marshal.PtrToStringUni(config.ServiceStartName) ?? "",
                Marshal.PtrToStringUni(config.DisplayName) ?? "", config.StartType);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static unsafe string ReadDescription(Handle service)
    {
        QueryServiceConfig2W(service.Value, ServiceConfigDescription, IntPtr.Zero, 0, out var needed);
        if (needed == 0)
        {
            return "";
        }

        var buffer = Marshal.AllocHGlobal((int)needed);
        try
        {
            return QueryServiceConfig2W(service.Value, ServiceConfigDescription, buffer, needed, out _)
                ? Marshal.PtrToStringUni(*(IntPtr*)buffer) ?? ""
                : "";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static unsafe void SetDescriptionAndRecovery(Handle service, ServiceConfig config)
    {
        var description = Marshal.StringToHGlobalUni(config.Description);
        try
        {
            var info = description;
            if (!ChangeServiceConfig2W(service.Value, ServiceConfigDescription, (IntPtr)(&info)))
            {
                throw Failed($"describe the service {config.Name}");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(description);
        }

        // Started again a minute after each failure, the count of failures going back to none after a day.
        var actions = stackalloc ScAction[3];
        for (var i = 0; i < 3; i++)
        {
            actions[i] = new ScAction { Type = 1, Delay = 60_000 };
        }

        var failure = new ServiceFailureActions { ResetPeriod = 86_400, Actions = 3, ActionList = (IntPtr)actions };
        if (!ChangeServiceConfig2W(service.Value, ServiceConfigFailureActions, (IntPtr)(&failure)))
        {
            throw Failed($"set what the service {config.Name} does when it fails");
        }
    }

    private static uint CurrentState(Handle service) =>
        QueryServiceStatus(service.Value, out var status) ? status.CurrentState : throw Failed("read a service's state");

    private static Handle Open(uint access)
    {
        var manager = OpenSCManagerW(null, null, access);
        return manager == IntPtr.Zero ? throw Failed("reach Windows' services") : new Handle(manager);
    }

    private static Handle? OpenService(Handle manager, string name, uint access, bool missingIsNull)
    {
        var service = OpenServiceW(manager.Value, name, access);
        if (service != IntPtr.Zero)
        {
            return new Handle(service);
        }

        return missingIsNull && Marshal.GetLastWin32Error() == ErrorServiceDoesNotExist ? null : throw Failed($"open the service {name}");
    }

    private static Win32Exception Failed(string what, int? code = null)
    {
        var error = new Win32Exception(code ?? Marshal.GetLastWin32Error());
        return new Win32Exception(error.NativeErrorCode, $"Couldn't {what}: {error.Message}");
    }

    private sealed class Handle(IntPtr value) : IDisposable
    {
        public IntPtr Value { get; } = value;

        public void Dispose() => CloseServiceHandle(Value);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatusProcess
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
        public uint ProcessId;
        public uint ServiceFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryServiceConfig
    {
        public uint ServiceType;
        public uint StartType;
        public uint ErrorControl;
        public IntPtr BinaryPathName;
        public IntPtr LoadOrderGroup;
        public uint TagId;
        public IntPtr Dependencies;
        public IntPtr ServiceStartName;
        public IntPtr DisplayName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScAction
    {
        public uint Type;
        public uint Delay;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceFailureActions
    {
        public uint ResetPeriod;
        public IntPtr RebootMessage;
        public IntPtr Command;
        public uint Actions;
        public IntPtr ActionList;
    }

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenServiceW(IntPtr manager, string serviceName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateServiceW(IntPtr manager, string serviceName, string displayName, uint desiredAccess, uint serviceType,
        uint startType, uint errorControl, string binaryPathName, string? loadOrderGroup, IntPtr tagId, string? dependencies,
        string? serviceStartName, string? password);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfigW(IntPtr service, uint serviceType, uint startType, uint errorControl, string? binaryPathName,
        string? loadOrderGroup, IntPtr tagId, string? dependencies, string? serviceStartName, string? password, string? displayName);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfig2W(IntPtr service, uint infoLevel, IntPtr info);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceConfigW(IntPtr service, IntPtr config, uint size, out uint needed);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceConfig2W(IntPtr service, uint infoLevel, IntPtr buffer, uint size, out uint needed);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteService(IntPtr service);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(IntPtr handle);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool StartServiceW(IntPtr service, uint argumentCount, IntPtr arguments);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ControlService(IntPtr service, uint control, out ServiceStatus status);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatus(IntPtr service, out ServiceStatus status);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatusEx(IntPtr service, uint infoLevel, out ServiceStatusProcess status, uint size, out uint needed);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
}
