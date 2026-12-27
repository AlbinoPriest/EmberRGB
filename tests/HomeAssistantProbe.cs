using System;
using EmberRGB;

public static class HomeAssistantProbe
{
    public static int Main()
    {
        Console.WriteLine("Read-only Home Assistant / RustDesk inventory");
        Console.WriteLine("RustDesk: " + new HomeAssistantWindowsActions().RustDeskStatus());
        Console.WriteLine(
            "Protected RustDesk executable: "
                + (HomeAssistantWindowsActions.RustDeskExecutable() ?? "Not verified")
        );
        Console.WriteLine("EmberRGB bridge installed/running: " + HomeAssistantSetup.Installed);
        Console.WriteLine("Bridge service SID: " + HomeAssistantSetup.ServiceSid.Value);
        return 0;
    }
}
