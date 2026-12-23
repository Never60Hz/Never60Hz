// Tells whether a monitor is plugged into the motherboard while the PC has a graphics card. Queries only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace PCMonitor
{
    // One graphics chip, as Windows lists it.
    public class Adapter
    {
        public string Id, Name = "";
        public bool Integrated;                  // built into the processor, so its ports are on the motherboard
    }

    public static class Ports
    {
        // Full-size desktops only. All-in-ones, mini PCs and laptops can have ports wired to the built-in graphics on purpose.
        static readonly int[] DesktopCases = { 3, 4, 5, 6, 7, 15 };

        public static bool IsDesktop(IEnumerable<int> cases, int systemType)
        {
            var list = cases.ToList();
            return systemType != 2 && list.Count > 0 && list.All(DesktopCases.Contains);      // 2 = mobile
        }

        // Sets Motherboard on each display: true or false when it is certain, null when it isn't.
        public static void Mark(List<DisplayReading> displays, IList<Adapter> adapters, bool desktop)
        {
            bool sure = desktop && adapters.Any(a => !a.Integrated) && displays.All(d => d.Connector != "Built in");
            foreach (var d in displays)
            {
                var a = adapters.FirstOrDefault(x => x.Id == d.Adapter);
                d.Motherboard = sure && a != null && d.Connector != "Wireless" ? a.Integrated : (bool?)null;
            }
        }
    }

    public class PortReader
    {
        [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFactory
        {
            [PreserveSig] int CreateAdapterList(uint count, [In] ref Guid attribute, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object list);
        }
        [ComImport, Guid("526c7776-40e9-459b-b711-f32ad76dfc28"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IList
        {
            [PreserveSig] int GetAdapter(uint index, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object adapter);
            [PreserveSig] uint GetAdapterCount();
        }
        [ComImport, Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAdapter
        {
            [PreserveSig] [return: MarshalAs(UnmanagedType.U1)] bool IsValid();
            [PreserveSig] [return: MarshalAs(UnmanagedType.U1)] bool IsAttributeSupported([In] ref Guid attribute);
            [PreserveSig] [return: MarshalAs(UnmanagedType.U1)] bool IsPropertySupported(uint property);
            [PreserveSig] int GetProperty(uint property, UIntPtr size, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] data);
            [PreserveSig] int GetPropertySize(uint property, out UIntPtr size);
        }
        [DllImport("dxcore.dll")] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int DXCoreCreateAdapterFactory([In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

        const uint Luid = 0, Description = 2, IsHardware = 11, IsIntegrated = 12;      // DXCoreAdapterProperty

        bool? desktop; string pc = "";
        List<Adapter> adapters = new List<Adapter>();
        string readFor, problem = "";
        DateTime readAt;

        public void Read(List<DisplayReading> displays, StringBuilder log)
        {
            if (!desktop.HasValue) desktop = ReadDesktop();
            // The list only changes with a driver or a card, so a look now and then is enough.
            string now = string.Join(" ", displays.Select(d => d.Adapter).Distinct());
            if (desktop.Value && (now != readFor || (DateTime.UtcNow - readAt).TotalSeconds > 30))
            {
                adapters = new List<Adapter>(); problem = "";
                try { adapters = ReadAdapters(); }
                catch (Exception ex) { problem = ", " + ex.GetType().Name + ": " + ex.Message; }      // Windows 10 before version 2004 has no dxcore.dll
                readFor = now; readAt = DateTime.UtcNow;
            }
            Ports.Mark(displays, adapters, desktop.Value);
            log.AppendLine("Ports: " + pc + (desktop.Value ? ", desktop" : ", not checked") + problem + string.Concat(adapters.Select(a => ", " + a.Name + " [" + a.Id + "] " + (a.Integrated ? "built in" : "card"))));
        }

        bool ReadDesktop()
        {
            try
            {
                var cases = new List<int>(); int type = 0;
                using (var q = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                    foreach (ManagementObject m in q.Get()) cases.AddRange(((ushort[])m["ChassisTypes"] ?? new ushort[0]).Select(x => (int)x));
                using (var q = new ManagementObjectSearcher("SELECT PCSystemType FROM Win32_ComputerSystem"))
                    foreach (ManagementObject m in q.Get()) type = Convert.ToInt32(m["PCSystemType"] ?? 0);
                pc = "case " + string.Join(" ", cases) + ", type " + type;
                return Ports.IsDesktop(cases, type);
            }
            catch (Exception ex) { pc = "case unknown (" + ex.Message + ")"; return false; }
        }

        static List<Adapter> ReadAdapters()
        {
            var found = new List<Adapter>();
            var graphics = new Guid("8c47866b-7583-450d-f0f0-6bada895af4b");      // can draw, which leaves out display-only adapters such as USB docks
            Guid f = typeof(IFactory).GUID, l = typeof(IList).GUID, a = typeof(IAdapter).GUID;
            object factory, list = null;
            Check(DXCoreCreateAdapterFactory(ref f, out factory));
            try
            {
                Check(((IFactory)factory).CreateAdapterList(1, ref graphics, ref l, out list));
                uint n = ((IList)list).GetAdapterCount();
                for (uint i = 0; i < n; i++)
                {
                    object one;
                    Check(((IList)list).GetAdapter(i, ref a, out one));
                    try
                    {
                        var x = (IAdapter)one;
                        if (Get(x, IsHardware, 1)[0] == 0) continue;
                        var id = Get(x, Luid, 8);
                        found.Add(new Adapter { Id = DisplayReader.AdapterId(BitConverter.ToUInt32(id, 0), BitConverter.ToInt32(id, 4)), Integrated = Get(x, IsIntegrated, 1)[0] != 0, Name = Name(x) });
                    }
                    finally { Marshal.ReleaseComObject(one); }
                }
            }
            finally { if (list != null) Marshal.ReleaseComObject(list); Marshal.ReleaseComObject(factory); }
            return found;
        }

        static byte[] Get(IAdapter x, uint property, int size)
        {
            var data = new byte[size];
            Check(x.GetProperty(property, (UIntPtr)size, data));
            return data;
        }

        static string Name(IAdapter x)
        {
            UIntPtr size;
            return x.GetPropertySize(Description, out size) == 0 ? Encoding.UTF8.GetString(Get(x, Description, (int)size)).TrimEnd('\0') : "graphics";
        }

        static void Check(int result) { if (result < 0) Marshal.ThrowExceptionForHR(result); }
    }
}
