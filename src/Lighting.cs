using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace EmberRGB
{
    public sealed class LightingValue
    {
        public AuraZone Zone;
        public byte Red,
            Green,
            Blue;
        public int Mode;
    }

    public interface IMultiZoneLighting
    {
        Task ApplyValuesAsync(IEnumerable<LightingValue> values);
    }

    public interface ILighting : IDisposable
    {
        string Firmware { get; }
        List<AuraZone> Zones { get; }
        bool HardwareEffects { get; }
        Task DiscoverAsync();
        Task ApplyAsync(IEnumerable<AuraZone> zones, byte red, byte green, byte blue, int mode);
    }
}
