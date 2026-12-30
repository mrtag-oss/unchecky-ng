namespace UncheckyNG.Setup;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var selfName = Path.GetFileName(Environment.ProcessPath ?? string.Empty);
        var isUninstall = string.Equals(selfName, "Uninstall.exe", StringComparison.OrdinalIgnoreCase) ||
                          args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) ||
                                        a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));

        var isSilent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase) ||
                                     a.Equals("--silent", StringComparison.OrdinalIgnoreCase) ||
                                     a.Equals("/quiet", StringComparison.OrdinalIgnoreCase));

        var customDir = ParseDirArg(args);

        if (isSilent)
        {
            try
            {
                if (isUninstall)
                {
                    var uOpts = new UninstallOptions
                    {
                        InstallDir = customDir ?? SetupEngine.GetInstalledDirOrDefault(),
                        RemoveHostsBlock = !HasFlag(args, "--keep-hosts"),
                        RemoveUserData = HasFlag(args, "--remove-data"),
                        UnregisterFromWindows = !HasFlag(args, "--no-register"),
                        ScheduleSelfDelete = !HasFlag(args, "--no-self-delete")
                    };
                    SetupEngine.Uninstall(uOpts);
                    return 0;
                }
                else
                {
                    var iOpts = new InstallOptions
                    {
                        InstallDir = customDir ?? SetupEngine.GetExistingInstallDir() ?? SetupEngine.GetDefaultInstallDir(),
                        CreateStartMenuShortcut = !HasFlag(args, "--no-startmenu"),
                        CreateDesktopShortcut = !HasFlag(args, "--no-desktop"),
                        EnableAutostart = !HasFlag(args, "--no-autostart"),
                        ApplyHostsBlock = HasFlag(args, "--apply-hosts"),
                        CleanLegacySystemBlocks = HasFlag(args, "--clean-system-blocks"),
                        LaunchAfterInstall = !HasFlag(args, "--no-launch"),
                        RegisterInWindows = !HasFlag(args, "--no-register")
                    };
                    var res = SetupEngine.Install(iOpts);
                    if (iOpts.LaunchAfterInstall)
                        SetupEngine.LaunchInstalledApp(res.InstalledExePath);
                    return 0;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"UncheckyNG Setup error: {ex.Message}");
                return 1;
            }
        }

        ApplicationConfiguration.Initialize();
        if (isUninstall)
        {
            using var form = new UninstallForm(customDir ?? SetupEngine.GetInstalledDirOrDefault());
            Application.Run(form);
        }
        else
        {
            using var form = new SetupForm();
            Application.Run(form);
        }
        return 0;
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));

    private static string? ParseDirArg(string[] args)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith("/D=", StringComparison.OrdinalIgnoreCase))
                return arg[3..].Trim('"');
            if (arg.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
                return arg[6..].Trim('"');
        }
        return null;
    }
}
