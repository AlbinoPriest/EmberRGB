using EmberRGB;
[assembly:System.Reflection.AssemblyTitle("EmberRGB network details")]
[assembly:System.Reflection.AssemblyDescription("Local, read-only per-app network accounting")]
[assembly:System.Reflection.AssemblyVersion("0.11.1.0")]
[assembly:System.Reflection.AssemblyFileVersion("0.11.1.0")]
static class NetworkEntry {static int Main(string[] args){if(args.Length==2&&args[0]=="--install")return NetworkRegistration.Install(args[1],false);if(args.Length==2&&args[0]=="--remove")return NetworkRegistration.Install(args[1],true);if(args.Length==2&&args[0]=="--broker")return NetworkRegistration.Broker(args[1]);return NetworkHelper.Run(args);}}
