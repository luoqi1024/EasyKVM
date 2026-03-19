using System.IO;

namespace EasyKVM.Core.InputLeap;

public static class InputLeapBinaryLocator
{
    public static InputLeapInstallation Resolve(string? explicitRootDirectory = null)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in EnumerateCandidates(explicitRootDirectory))
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var normalizedCandidate = Path.GetFullPath(candidate);
            if (!visited.Add(normalizedCandidate))
            {
                continue;
            }

            if (TryCreateInstallation(normalizedCandidate, out var installation))
            {
                return installation;
            }
        }

        throw new DirectoryNotFoundException(
            "无法定位 Input Leap 安装目录。请确认 bin\\InputLeap 存在，或通过参数显式指定 --input-leap-root。");
    }

    private static IEnumerable<string> EnumerateCandidates(string? explicitRootDirectory)
    {
        if (!string.IsNullOrWhiteSpace(explicitRootDirectory))
        {
            yield return explicitRootDirectory;
        }

        yield return Path.Combine(Environment.CurrentDirectory, "bin", "InputLeap");
        yield return Path.Combine(AppContext.BaseDirectory, "bin", "InputLeap");
        yield return Environment.CurrentDirectory;
        yield return AppContext.BaseDirectory;

        foreach (var root in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            var current = new DirectoryInfo(root);
            while (current is not null)
            {
                yield return Path.Combine(current.FullName, "bin", "InputLeap");
                current = current.Parent;
            }
        }
    }

    private static bool TryCreateInstallation(string candidateRoot, out InputLeapInstallation installation)
    {
        if (File.Exists(Path.Combine(candidateRoot, "input-leaps.exe")) &&
            File.Exists(Path.Combine(candidateRoot, "input-leapc.exe")))
        {
            installation = new InputLeapInstallation(
                candidateRoot,
                Path.Combine(candidateRoot, "input-leaps.exe"),
                Path.Combine(candidateRoot, "input-leapc.exe"),
                Path.Combine(candidateRoot, "input-leapd.exe"));
            return true;
        }

        var nestedInputLeapRoot = Path.Combine(candidateRoot, "InputLeap");
        if (File.Exists(Path.Combine(nestedInputLeapRoot, "input-leaps.exe")) &&
            File.Exists(Path.Combine(nestedInputLeapRoot, "input-leapc.exe")))
        {
            installation = new InputLeapInstallation(
                nestedInputLeapRoot,
                Path.Combine(nestedInputLeapRoot, "input-leaps.exe"),
                Path.Combine(nestedInputLeapRoot, "input-leapc.exe"),
                Path.Combine(nestedInputLeapRoot, "input-leapd.exe"));
            return true;
        }

        installation = null!;
        return false;
    }
}
