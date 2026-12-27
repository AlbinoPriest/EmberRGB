using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace EmberRGB
{
    internal static class AsusBoardSource
    {
        static readonly Guid SensorCollectionClass = new Guid("2627F8BE-4482-4081-BC62-8A12CA24BDF8");
        const string ServiceName = "asComSvc";

        internal static IList<SensorReading> Read(string board)
        {
            var rows = new List<SensorReading>();
            if (!AsusBoardTelemetry.Supports(board))
                return rows;
            var clock = Stopwatch.StartNew();
            object manager = null,
                collection = null;
            try
            {
                using (var service = new ServiceController(ServiceName))
                    if (service.Status != ServiceControllerStatus.Running)
                        return rows;
                manager = Activator.CreateInstance(Type.GetTypeFromCLSID(SensorCollectionClass));
                collection = Property(manager, "Sensors");
                if (collection == null)
                    return rows;
                int count = Convert.ToInt32(Property(collection, "Count"));
                if (count < 1 || count > 128)
                    return rows;
                for (int i = 0; i < count && clock.ElapsedMilliseconds < 450; i++)
                {
                    object item = null;
                    try
                    {
                        item = Property(collection, "Item", i);
                        if (item == null)
                            continue;
                        uint id = Convert.ToUInt32(Property(item, "id"));
                        string label = Property(item, "name") as string;
                        if (!AsusBoardTelemetry.Matches(id, label))
                            continue;
                        object current = Property(item, "current");
                        if (current == null)
                            continue;
                        var row = AsusBoardTelemetry.Map(board, id, label, Convert.ToUInt32(current));
                        if (row != null)
                            rows.Add(row);
                    }
                    finally
                    {
                        Release(item);
                    }
                }
                if (clock.ElapsedMilliseconds < 450)
                    return rows;
            }
            catch (COMException) { }
            catch (TargetInvocationException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            catch (OverflowException) { }
            catch (FormatException) { }
            finally
            {
                Release(collection);
                Release(manager);
            }
            return new List<SensorReading>();
        }

        static object Property(object target, string name, params object[] args)
        {
            return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, args);
        }

        static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value))
                Marshal.ReleaseComObject(value);
        }
    }
}
