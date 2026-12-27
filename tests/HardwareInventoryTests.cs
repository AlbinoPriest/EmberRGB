using System;
using System.Collections.Generic;
using EmberRGB;

class HardwareInventoryTests
{
    static void Check(bool condition, string failure)
    {
        if (!condition)
            throw new Exception(failure);
    }

    static void Graphics()
    {
        var integrated = new GraphicsAdapterInfo { Name = "Integrated", Luid = "0x00000000_0x00001234" };
        var discrete = new GraphicsAdapterInfo
        {
            Name = "Discrete",
            Luid = "0x00000012_0x00001234",
            DedicatedVideoBytes = 8000000000,
        };
        var adapters = new List<GraphicsAdapterInfo> { integrated, discrete };
        Check(
            GraphicsAdapterInfo.Dashboard(adapters) == discrete,
            "Dashboard identity must survive enumeration reordering."
        );
        Check(
            GraphicsAdapterInfo.MatchesSensor(adapters, discrete, "discrete"),
            "Known model lost its readings."
        );
        Check(
            !GraphicsAdapterInfo.MatchesSensor(adapters, discrete, "Integrated"),
            "Integrated sensors were attributed to discrete GPU."
        );
        adapters.Add(new GraphicsAdapterInfo { Name = "Discrete", Luid = "0x00000000_0x00001235" });
        Check(
            !GraphicsAdapterInfo.MatchesSensor(adapters, discrete, "Discrete"),
            "Same-model adapters require a stronger identity."
        );

        var counters = new Dictionary<string, double>
        {
            { "pid_400_luid_0x00000012_0x00001234_phys_0_eng_1_engtype_3D", 22 },
            { "pid_401_luid_0x00000012_0x00001234_phys_0_eng_1_engtype_3D", 18 },
            { "pid_400_luid_0x00000012_0x00001234_phys_0_eng_2_engtype_Copy", 25 },
            { "pid_400_luid_0x00000012_0x00001234_phys_1_eng_1_engtype_3D", 30 },
            { "pid_400_luid_0x00000000_0x00001234_phys_0_eng_1_engtype_3D", 0 },
            { "pid_121_luid_0xz_0x54321_phys_0_eng_1_engtype_3D", 100 },
        };
        var totals = new AdapterLoad();
        foreach (var counter in counters)
            totals.Add(counter.Key.Substring(counter.Key.IndexOf("_luid_") + 1), counter.Value);
        var loads = totals.ByAdapter();
        Check(
            loads.Count == 2 && loads[discrete.Luid] == 40,
            "Busiest-engine aggregation or upper LUID word lost."
        );
        Check(loads[integrated.Luid] == 0, "A valid zero must stay zero.");
        Check(!loads.ContainsKey(adapters[2].Luid), "An absent adapter must stay unavailable.");
    }

    static void Storage()
    {
        var storage = new VolumeInventory();
        storage.AddDisk("diskA", "Same SSD");
        storage.AddDisk("diskB", "Same SSD");
        storage.AddPartition("p1", "diskA");
        storage.AddPartition("p2", "diskA");
        storage.AddPartition("p3", "diskB");
        storage.AddVolumePartition("volC", "p1");
        storage.AddVolumePartition("volC", "p2");
        storage.AddVolumePartition("volD", "p1");
        storage.AddVolumePartition("volD", "p3");
        storage.AddVolumePartition("volE", "p1");
        storage.AddVolumePartition("volE", "missing");
        storage.Resolve("C:", "volC");
        storage.Resolve("D:", "volD");
        storage.Resolve("E:", "volE");
        Check(storage.Model(@"c:\") == "Same SSD", "Verified disk mount lost.");
        Check(
            storage.Model("D:") == null,
            "A spanned volume cannot acquire one model, even with identical drives."
        );
        Check(
            storage.Model("E:") == null && storage.Model("F:") == null,
            "Missing association assigned a model."
        );
    }

    static void Memory()
    {
        Check(
            MemoryModuleInfo.Model(" Microsoft Corporation ", "None   ") == "Microsoft Corporation",
            "Placeholder RAM part number appeared in the model."
        );
        Check(
            MemoryModuleInfo.Model("To Be Filled By O.E.M.", "Unknown") == "",
            "Unreported RAM produced an invented model."
        );
        Check(
            MemoryModuleInfo.Model(" N/A ", "DDR5-6000  \0") == "DDR5-6000",
            "Valid part number was lost or left padded."
        );
        var modules = new List<MemoryModuleInfo>
        {
            new MemoryModuleInfo("DDR", "34", "5600"),
            new MemoryModuleInfo("DDR", "34", "5600"),
        };
        Check(MemoryModuleInfo.CommonRate(modules) == 5600, "Uniform configured DDR speed lost.");
        modules[1] = new MemoryModuleInfo("DDR", "34", "5200");
        Check(
            !MemoryModuleInfo.CommonRate(modules).HasValue,
            "Mixed DIMMs reported a common configured rate."
        );
        modules[1] = new MemoryModuleInfo("DDR", "34", "0");
        Check(!MemoryModuleInfo.CommonRate(modules).HasValue, "Unknown speed reported as measured zero.");
        modules[1] = new MemoryModuleInfo("Unknown", "0", "5600");
        Check(!MemoryModuleInfo.CommonRate(modules).HasValue, "Unknown memory type reported as DDR.");
    }

    static int Main()
    {
        try
        {
            Graphics();
            Storage();
            Memory();
            Console.WriteLine(
                "PASS: physical adapter identity, per-engine load, zero/missing data, volume mapping and configured RAM speed"
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
