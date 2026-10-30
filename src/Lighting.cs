using System;
using System.Collections.Generic;
using System.Threading.Tasks;
namespace EmberRGB {
 public interface ILighting : IDisposable {
  string Firmware {get;}
  List<AuraZone> Zones {get;}
  bool HardwareEffects {get;}
  Task DiscoverAsync();
  Task ApplyAsync(IEnumerable<AuraZone> zones,byte red,byte green,byte blue,int mode);
 }
}
