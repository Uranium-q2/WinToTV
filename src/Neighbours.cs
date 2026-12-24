using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinToTV
{
    /// <summary>Translates between IP and MAC addresses using Windows' own neighbour (ARP) table.</summary>
    static class Neighbours
    {
        [DllImport("iphlpapi.dll")] static extern int SendARP(int destination, int source, byte[] mac, ref int length);
        [DllImport("iphlpapi.dll")] static extern int GetIpNetTable(IntPtr table, ref int size, bool order);

        public static string MacOf(IPAddress address)
        {
            byte[] mac = new byte[6];
            int n = 6;
            return SendARP(BitConverter.ToInt32(address.GetAddressBytes(), 0), 0, mac, ref n) == 0 && n == 6 ? BitConverter.ToString(mac) : "";
        }

        /// <summary>Nudges every address on small home networks so Windows learns their MACs, then looks one up.</summary>
        public static IPAddress Locate(string mac, out IPAddress local)
        {
            local = null;
            IPAddress found = null;
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation u in n.GetIPProperties().UnicastAddresses)
                {
                    if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    uint mask = ToNumber(u.IPv4Mask), own = ToNumber(u.Address);
                    uint hosts = ~mask;
                    if (mask == 0 || hosts < 2 || hosts > 1023) continue;
                    try
                    {
                        using (UdpClient udp = new UdpClient(new IPEndPoint(u.Address, 0)))
                            for (uint i = 1; i < hosts; i++)
                            {
                                try { udp.Send(new byte[1], 1, new IPEndPoint(ToAddress((own & mask) + i), 9)); } catch (SocketException) { }
                            }
                    }
                    catch (SocketException) { continue; }
                    for (int attempt = 0; attempt < 4 && found == null; attempt++) { Thread.Sleep(500); found = Lookup(mac, own & mask, mask); }
                    if (found != null) { local = u.Address; return found; }
                }
            }
            return null;
        }

        static IPAddress Lookup(string mac, uint network, uint mask)
        {
            int size = 0;
            GetIpNetTable(IntPtr.Zero, ref size, false);
            size += 4096;
            IntPtr table = Marshal.AllocHGlobal(size);
            try
            {
                if (GetIpNetTable(table, ref size, false) != 0) return null;
                int count = Marshal.ReadInt32(table);
                for (int i = 0; i < count; i++)
                {
                    IntPtr row = IntPtr.Add(table, 4 + i * 24);
                    if (Marshal.ReadInt32(row, 4) != 6 || Marshal.ReadInt32(row, 20) == 2) continue;
                    byte[] m = new byte[6];
                    Marshal.Copy(IntPtr.Add(row, 8), m, 0, 6);
                    IPAddress a = new IPAddress(BitConverter.GetBytes(Marshal.ReadInt32(row, 16)));
                    if (BitConverter.ToString(m) == mac && (ToNumber(a) & mask) == network) return a;
                }
                return null;
            }
            finally { Marshal.FreeHGlobal(table); }
        }

        static uint ToNumber(IPAddress a) { byte[] b = a.GetAddressBytes(); return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]; }
        static IPAddress ToAddress(uint n) { return new IPAddress(new byte[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }); }
    }
}
