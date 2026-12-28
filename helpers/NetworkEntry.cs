using EmberRGB;

[assembly: System.Reflection.AssemblyTitle("EmberRGB network details")]
[assembly: System.Reflection.AssemblyDescription("Local, read-only per-app network accounting")]
[assembly: System.Reflection.AssemblyVersion("0.19.5.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.19.5.0")]

static class NetworkEntry
{
    static int Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--approved-install")
            return NetworkRegistration.Approved(args);
        if (args.Length == 2 && args[0] == "--account-broker")
            return NetworkRegistration.AccountWorker(args[1]);
        if (args.Length == 2 && args[0] == "--install")
            return NetworkRegistration.Install(args[1], false);
        if (args.Length == 2 && args[0] == "--remove")
            return NetworkRegistration.Install(args[1], true);
        if (args.Length == 2 && args[0] == "--broker")
            return NetworkRegistration.Broker(args[1]);
        return NetworkHelper.Run(args);
    }
}
