using System;
using System.ServiceProcess;

namespace EmberRGB
{
    public sealed class HomeAssistantService : ServiceBase
    {
        HomeAssistantBridge bridge;

        public HomeAssistantService()
        {
            ServiceName = HomeAssistantSetup.ServiceName;
            CanStop = true;
            CanShutdown = true;
            AutoLog = false;
        }

        protected override void OnStart(string[] args)
        {
            string owner = HomeAssistantSetup.OwnerSid;
            if (owner == null)
                throw new InvalidOperationException("The bridge owner is not configured.");
            bridge = new HomeAssistantBridge(owner, new HomeAssistantWindowsActions());
            bridge.Start();
        }

        protected override void OnStop()
        {
            if (bridge != null)
            {
                bridge.Dispose();
                bridge = null;
            }
        }

        protected override void OnShutdown()
        {
            OnStop();
        }

        public static int Main(string[] args)
        {
            if (args.Length == 2 && (args[0] == "--install" || args[0] == "--remove"))
                return HomeAssistantSetup.Install(args[1], args[0] == "--remove");
            if (Environment.UserInteractive)
                return 2;
            ServiceBase.Run(new HomeAssistantService());
            return 0;
        }
    }
}
